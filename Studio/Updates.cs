using System.Reflection;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Velopack;
using Velopack.Sources;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private const string Repository = "https://github.com/paul-rodenburg/whisper-studio";
    private readonly UpdateManager updates = new(new GithubSource(Repository, null, false));
    private bool syncingUpdates;
    private bool checkingUpdates;
    private string UpdatePreferences => Path.Combine(dataFolder, "updates.json");
    private sealed record UpdatePreferencesData(bool Automatic = true, string? SeenVersion = null);
    private UpdatePreferencesData updatePreferences = new();
    private string InstalledVersion
    {
        get
        {
            if (updates.CurrentVersion is { } installed) return installed.ToString();
            var assembly = typeof(MainWindow).Assembly;
            var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            return version?.Split('+', 2)[0] ?? assembly.GetName().Version!.ToString(3);
        }
    }

    private void RefreshVersionLabel() => VersionLabel.Text = L.Format(L.AppVersion, InstalledVersion);

    private void InitializeUpdates()
    {
        try
        {
            if (File.Exists(UpdatePreferences))
                updatePreferences = JsonSerializer.Deserialize<UpdatePreferencesData>(File.ReadAllText(UpdatePreferences)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
        RefreshVersionLabel();
        syncingUpdates = true;
        AutoUpdates.IsOn = updatePreferences.Automatic;
        syncingUpdates = false;
    }

    private void SaveUpdatePreferences()
    {
        WriteJson(UpdatePreferences, updatePreferences);
    }

    private async Task StartupUpdatesAsync()
    {
#if SMOKE_TEST
        return;
#else
        if (updatePreferences.SeenVersion != InstalledVersion)
        {
            updatePreferences = updatePreferences with { SeenVersion = InstalledVersion };
            try { SaveUpdatePreferences(); } catch (IOException) { }
            await ShowOnboardingAsync();
        }
        if (updatePreferences.Automatic && updates.IsInstalled && !closing)
            await CheckUpdatesAsync(false);
#endif
    }

    private async void AutoUpdatesChanged(object sender, RoutedEventArgs args)
    {
        if (syncingUpdates) return;
        updatePreferences = updatePreferences with { Automatic = AutoUpdates.IsOn };
        try { SaveUpdatePreferences(); } catch (Exception ex) { await ShowError(ex); }
    }

    private async void CheckUpdatesClick(object sender, RoutedEventArgs args) => await CheckUpdatesAsync(true);

    private Func<string>? updateStatusText;

    private void SetUpdateStatus(Func<string> message)
    {
        updateStatusText = message;
        UpdateStatus.Text = message();
    }

    private async Task CheckUpdatesAsync(bool manual)
    {
        if (checkingUpdates || closing) return;
        if (!updates.IsInstalled)
        {
            if (manual) SetUpdateStatus(() => L.UseVelopackSetup);
            return;
        }
        checkingUpdates = true;
        SetUpdateStatus(() => L.CheckingUpdates);
        try
        {
            var available = await updates.CheckForUpdatesAsync();
            if (available == null) { SetUpdateStatus(() => L.UpToDate); return; }
            var asset = available.TargetFullRelease;
            SetUpdateStatus(() => L.Format(L.UpdateAvailable, asset.Version));
            if (Busy || live || closing) return;
            if (manual)
            {
                var dialog = new ContentDialog
                {
                    XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme, FlowDirection = Sidebar.FlowDirection,
                    Title = L.Format(L.UpdateTo, asset.Version),
                    Content = MarkdownView(await FetchNotesAsync(asset.Version.ToString())),
                    PrimaryButtonText = L.DownloadUpdate, CloseButtonText = L.Later
                };
                if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
            }
            if (Busy || live || closing) return;
            await updates.DownloadUpdatesAsync(available, percent =>
                DispatcherQueue.TryEnqueue(() => SetUpdateStatus(() => L.Format(L.DownloadingUpdate, percent / 100d))));
            SetUpdateStatus(() => L.UpdateDownloaded);
            if (Busy || live || closing) return;
            var restart = new ContentDialog
            {
                XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme, FlowDirection = Sidebar.FlowDirection, Title = L.Format(L.UpdateReady, asset.Version),
                Content = MarkdownView(await FetchNotesAsync(asset.Version.ToString())),
                PrimaryButtonText = L.RestartNow, CloseButtonText = L.Later
            };
            if (await restart.ShowAsync() == ContentDialogResult.Primary && !Busy && !live)
                updates.ApplyUpdatesAndRestart(available);
        }
        catch (Exception ex)
        {
            SetUpdateStatus(() => L.UpdateFailed);
            if (manual && !closing) await ShowError(ex);
        }
        finally { checkingUpdates = false; }
    }

    private static readonly HttpClient NotesClient = new();
    private async Task<string> FetchNotesAsync(string version)
    {
        if (version == InstalledVersion && File.Exists(Path.Combine(AppContext.BaseDirectory, "ReleaseNotes.md")))
            return await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "ReleaseNotes.md"));
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"https://api.github.com/repos/paul-rodenburg/whisper-studio/releases/tags/v{Uri.EscapeDataString(version)}");
            request.Headers.UserAgent.ParseAdd("WhisperStudio");
            using var response = await NotesClient.SendAsync(request);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            return json.RootElement.GetProperty("body").GetString() ?? L.NoReleaseNotes;
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or TaskCanceledException)
        {
            return L.ReleaseNotesUnavailable;
        }
    }

    private static ScrollViewer MarkdownView(string markdown)
    {
        var panel = new StackPanel { Spacing = 8, MaxWidth = 560 };
        foreach (var block in Markdown.Parse(markdown))
        {
            if (block is ListBlock list)
            {
                int number = 0;
                foreach (var item in list.OfType<ListItemBlock>())
                {
                    number++;
                    foreach (var paragraph in item.OfType<LeafBlock>())
                        panel.Children.Add(MarkdownLine(paragraph, list.IsOrdered ? $"{number}. " : "• "));
                }
            }
            else if (block is LeafBlock leaf)
            {
                var line = MarkdownLine(leaf, "");
                if (block is HeadingBlock heading)
                {
                    line.FontSize = Math.Max(16, 26 - heading.Level * 2);
                    line.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                }
                panel.Children.Add(line);
            }
        }
        return new ScrollViewer { Content = panel, MaxHeight = 440, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    }

    private static TextBlock MarkdownLine(LeafBlock leaf, string prefix)
    {
        var text = new TextBlock { TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
        text.Inlines.Add(new Run { Text = prefix });
        if (leaf.Inline != null)
            foreach (var inline in leaf.Inline) AddInline(text, inline);
        else text.Inlines.Add(new Run { Text = leaf.Lines.ToString() });
        return text;
    }

    private static void AddInline(TextBlock text, Markdig.Syntax.Inlines.Inline inline, bool bold = false, bool italic = false)
    {
        if (inline is ContainerInline container)
        {
            bool strong = bold || inline is EmphasisInline { DelimiterCount: >= 2 };
            bool emphasis = italic || inline is EmphasisInline { DelimiterCount: 1 };
            foreach (var child in container) AddInline(text, child, strong, emphasis);
            return;
        }
        string value = inline switch
        {
            LiteralInline literal => literal.Content.ToString(),
            CodeInline code => code.Content,
            LineBreakInline => "\n",
            _ => ""
        };
        text.Inlines.Add(new Run
        {
            Text = value,
            FontWeight = bold ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal,
            FontStyle = italic ? Windows.UI.Text.FontStyle.Italic : Windows.UI.Text.FontStyle.Normal
        });
    }

    private async void ReleaseNotesClick(object sender, RoutedEventArgs args)
    {
        var version = InstalledVersion;
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme, FlowDirection = Sidebar.FlowDirection,
            Title = L.Format(L.ReleaseNotesTitle, version), Content = MarkdownView(await FetchNotesAsync(version)),
            CloseButtonText = L.Close
        };
        await dialog.ShowAsync();
    }

    private async void OnboardingClick(object sender, RoutedEventArgs args) => await ShowOnboardingAsync();

    private async Task ShowOnboardingAsync()
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme, FlowDirection = Sidebar.FlowDirection,
            Title = L.GettingStarted,
            Content = MarkdownView($"### {L.Transcribe}\n{L.OnboardingTranscribe}\n\n### {L.Export}\n{L.OnboardingReview}\n\n### {L.Record}\n{L.OnboardingRecord}"),
            CloseButtonText = L.GetStarted
        };
        await dialog.ShowAsync();
    }

    private async void GitHubClick(object sender, RoutedEventArgs args) =>
        await Windows.System.Launcher.LaunchUriAsync(new Uri(Repository));
}
