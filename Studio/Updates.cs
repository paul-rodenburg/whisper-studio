using System.Reflection;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using Velopack;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private UpdateManager updates = new(new ReleaseSource(prereleases: false));
    private bool syncingUpdates;
    private bool checkingUpdates;
    private string UpdatePreferences => Path.Combine(dataFolder, "updates.json");
    private sealed record UpdatePreferencesData(bool Automatic = true, string? SeenVersion = null, bool Prereleases = false);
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

    private void RefreshVersionLabel()
    {
        var version = L.Format(L.AppVersion, InstalledVersion);
        VersionLabel.Text = updates.IsInstalled && !updates.IsPortable ? $"{version} · {L.Installed}" : version;
    }

    private void UpdateHeaderSizeChanged(object sender, SizeChangedEventArgs args)
    {
        if (UpdateActions == null) return;
        bool stacked = args.NewSize.Width < 550;
        Grid.SetRow(UpdateActions, stacked ? 1 : 0);
        Grid.SetColumn(UpdateActions, stacked ? 0 : 1);
        Grid.SetColumnSpan(UpdateActions, stacked ? 2 : 1);
        UpdateActions.Margin = new Thickness(0, stacked ? 12 : 0, 0, 0);
        UpdateActions.Orientation = args.NewSize.Width < 360 ? Orientation.Vertical : Orientation.Horizontal;
    }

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
        Prereleases.IsOn = updatePreferences.Prereleases;
        if (updatePreferences.Prereleases) updates = new(new ReleaseSource(prereleases: true));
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
    private DateTimeOffset? lastUpdateCheck;

    private void RefreshUpdateStatus()
    {
        if (updateStatusText == null) return;
        string message = updateStatusText();
        UpdateStatus.Text = lastUpdateCheck is { } time
            ? $"{message} {L.Format(L.UpdateLastChecked, time.ToLocalTime().ToString("g", L.Culture))}"
            : message;
        UpdateStatus.Visibility = Visibility.Visible;
    }

    private void SetUpdateStatus(Func<string> message)
    {
        updateStatusText = message;
        RefreshUpdateStatus();
    }

    private async Task CheckUpdatesAsync(bool manual)
    {
        if (checkingUpdates || restoring != null || closing) return;
        if (!updates.IsInstalled)
        {
            if (manual) SetUpdateStatus(() => L.UseVelopackSetup);
            return;
        }
        checkingUpdates = true;
        RefreshUpdateControls();
        SetUpdateStatus(() => L.CheckingUpdates);
        try
        {
            var available = await updates.CheckForUpdatesAsync();
            if (closing) return;
            lastUpdateCheck = DateTimeOffset.Now;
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
                    Content = MarkdownView(await NotesForAsync(asset)),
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
                Content = MarkdownView(await NotesForAsync(asset)),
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
        finally
        {
            checkingUpdates = false;
            RefreshUpdateControls();
        }
    }

    private static readonly HttpClient NotesClient = new();
    // The update feed carries the notes. Release tags can be shorter than the version.
    private async Task<string> NotesForAsync(VelopackAsset asset) =>
        string.IsNullOrWhiteSpace(asset.NotesMarkdown) ? await FetchNotesAsync(asset.Version.ToString()) : asset.NotesMarkdown;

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
        if (Busy || download != null) return;
        var model = suggestion ?? Model;
        var options = Speech.Model.All.DistinctBy(m => m.GroupName).ToArray();
        var picker = OptionPicker(L.Model, options, Math.Max(0, Array.IndexOf(options, model)));
        var size = Message("");
        void ShowSize()
        {
            if (picker.SelectedItem is Speech.Model item)
                size.Text = $"{(item.Cached ? L.Installed : L.Download)} · {item.Bytes / 1e6:0} MB";
        }
        picker.SelectionChanged += (_, _) => ShowSize();
        ShowSize();
        var step = FeatureDialog($"{L.GettingStarted} · 1/3", Fields(MarkdownView(L.OnboardingTranscribe), picker, size), L.Use);
        if (await step.ShowAsync() != ContentDialogResult.Primary || picker.SelectedItem is not Speech.Model selected) return;
        Sidebar.SelectedItem = TranscribeItem;
        SetModelChoices(selected);
        if (!selected.Cached)
        {
            if (await FeatureDialog(L.Download, Message($"{selected.Name} · {selected.Bytes / 1e6:0} MB"), L.Download).ShowAsync() != ContentDialogResult.Primary) return;
            try { await DownloadAsync(selected); }
            catch (Exception ex) { await ShowError(ex); return; }
            if (!selected.Cached || closing) return;
        }
        if (await FeatureDialog($"{L.GettingStarted} · 2/3", MarkdownView(L.OnboardingRecord + "\n\n" + L.Drop), L.Add).ShowAsync() != ContentDialogResult.Primary) return;
        await PickFilesAsync();
        if (closing || Busy || !jobs.Any(j => j.Stage == Stage.Waiting)) return;
        var first = jobs.First(j => j.Stage == Stage.Waiting);
        if (await FeatureDialog($"{L.GettingStarted} · 3/3", Message($"{first.Name}\n{selected.Name} · {SelectedLanguage.Name}\n\n{L.OnboardingReview}"), L.OnlyThisFile).ShowAsync() == ContentDialogResult.Primary)
            await RunOneAsync(first);
    }

    private async void GitHubClick(object sender, RoutedEventArgs args) =>
        await Windows.System.Launcher.LaunchUriAsync(new Uri(ReleaseCatalog.Repository));
}
