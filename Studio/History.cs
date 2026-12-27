using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WhisperStudio.Speech;
using WinRT.Interop;

namespace WhisperStudio;

public sealed record SavedTranscript(Guid Id, string Path, string Engine, DateTimeOffset SavedAt, bool Recording, bool Complete, Cue[] Cues, Bookmark[]? Bookmarks = null, JobOptions? Options = null, Dictionary<string,int>? SpeakerColors = null)
{
    [JsonIgnore] public string Name => System.IO.Path.GetFileName(Path);
    [JsonIgnore] public string Date => SavedAt.LocalDateTime.ToString("g");
    [JsonIgnore] public Cue? Match { get; init; }
    [JsonIgnore] public string Preview => (Complete ? "" : L.Partial + " · ") +
        (Match == null ? Cues.FirstOrDefault()?.DisplayText ?? L.NoSpeech : $"{Match.Timestamp} · {Match.DisplayText}");
}

public sealed partial class MainWindow
{
#if SMOKE_TEST
    private static readonly string dataFolder = Path.GetFullPath("artifacts/test-history");
#else
    private static readonly string dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Whisper Studio");
#endif
    private string Archive => Path.Combine(dataFolder, "History");
    private string Recordings => Path.Combine(dataFolder, "Recordings");
    private string Preferences => Path.Combine(dataFolder, "export.json");
    private string EntryPath(Guid id) => Path.Combine(Archive, $"{id:N}.json");
    private List<SavedTranscript> history = [];
    private sealed record ExportOptions(string? Folder = null, int Format = 0, bool Enabled = false);
    private ExportOptions export = new();
    private bool syncingOptions;
    private string? saveWarning;

    private static void WriteJson<T>(string file, T data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp = file + "." + Guid.NewGuid() + ".partial";
        try
        {
            using (var stream = File.Create(temp)) JsonSerializer.Serialize(stream, data);
            File.Move(temp, file, true);
        }
        finally { File.Delete(temp); }
    }

    private void SaveHistory(Job job, bool checkpoint = false)
    {
        if (checkpoint && DateTime.UtcNow - job.LastSaved < TimeSpan.FromSeconds(4)) return;
        if (job.Cues.Count == 0 && !job.Recording && job.Stage != Stage.Complete && job.LastSaved == default && !File.Exists(EntryPath(job.Id))) return;
        try
        {
            WriteJson(EntryPath(job.Id), new SavedTranscript(job.Id, job.Path, job.Engine, DateTimeOffset.Now,
                job.Recording, job.Stage == Stage.Complete && !job.Partial, job.Cues.ToArray(), job.Bookmarks.ToArray(), job.Options, job.SpeakerColors));
            job.LastSaved = DateTime.UtcNow;
            if (HistoryPage.Visibility == Visibility.Visible) LoadHistory();
        }
        catch (Exception ex) { StatusLabel.Text = saveWarning = $"{L.History} · {L.Failed} · {ex.Message}"; }
    }

    private void LoadHistory()
    {
        history.Clear();
        int unreadable = 0;
        try
        {
            if (Directory.Exists(Archive))
            foreach (var file in Directory.EnumerateFiles(Archive, "*.json"))
            {
                try
                {
                    using var stream = File.OpenRead(file);
                    var entry = JsonSerializer.Deserialize<SavedTranscript>(stream);
                    if (entry?.Cues == null || string.IsNullOrEmpty(entry.Path) || EntryPath(entry.Id) != file) { unreadable++; continue; }
                    history.Add(entry);
                }
                catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { unreadable++; }
            }
        }
        catch (Exception ex) { HistoryEmpty.Text = ex.Message; return; }
        FilterHistory(null!, null!);
        if (unreadable > 0) HistoryEmpty.Text = $"{L.History} · {L.Failed} · {unreadable}";
    }

    private void FilterHistory(object sender, TextChangedEventArgs args)
    {
        var query = HistoryFilter.Text.Trim();
        var rows = history.Select(h => h with { Match = query.Length == 0 ? null : h.Cues.FirstOrDefault(c =>
                c.DisplayText.Contains(query, StringComparison.OrdinalIgnoreCase)) })
            .Where(h => query.Length == 0 || h.Match != null || h.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(h => h.SavedAt).ToArray();
        HistoryList.ItemsSource = rows;
        HistoryEmpty.Text = query.Length == 0 ? L.EmptyHistory : L.NoResults;
        HistoryEmpty.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OpenHistory(object sender, ItemClickEventArgs args)
    {
        var entry = (SavedTranscript)args.ClickedItem;
        string search = HistoryFilter.Text.Trim();
        Restore(entry);
        if (search.Length == 0 || Selected is not Job job) return;
        var cue = job.Cues.FirstOrDefault(c => c.DisplayText.Contains(search, StringComparison.OrdinalIgnoreCase));
        if (cue == null) return;
        Lines.ScrollIntoView(cue);
        if (player.Source != null) player.PlaybackSession.Position = cue.Start;
        if (!cue.Text.Contains(search, StringComparison.OrdinalIgnoreCase)) return;
        FindPanel.Visibility = Visibility.Visible;
        Query.Text = search;
        UpdateMatches();
    }

    private void Restore(SavedTranscript entry)
    {
        var job = jobs.FirstOrDefault(j => j.Id == entry.Id);
        if (job == null)
        {
            job = new Job(entry.Path) { Id = entry.Id, Engine = entry.Engine, Recording = entry.Recording, Archived = true, Partial = !entry.Complete, Options = entry.Options ?? new(), SpeakerColors = entry.SpeakerColors ?? new() };
            foreach (var cue in entry.Cues) job.Cues.Add(cue);
            job.Bookmarks.AddRange(entry.Bookmarks ?? []);
            job.Update(Stage.Complete);
            jobs.Add(job);
        }
        Sidebar.SelectedItem = TranscribeItem;
        Queue.SelectedItem = job;
        Queue.ScrollIntoView(job);
        Refresh();
        Summary();
    }

    private async void DeleteHistory(object sender, RoutedEventArgs args)
    {
        var entry = (SavedTranscript)((Button)sender).DataContext;
        if (Busy) { await ShowError(new InvalidOperationException(L.Busy)); return; }
        bool recorded = entry.Recording && Path.GetDirectoryName(entry.Path) == Recordings && File.Exists(entry.Path);
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme, FlowDirection = Sidebar.FlowDirection,
            Title = L.RemoveHistory,
            Content = recorded ? string.Format(L.RemoveRecording, entry.Name)
                : string.Format(L.RemoveSaved, entry.Name),
            PrimaryButtonText = L.Delete, CloseButtonText = L.Cancel, DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            if (jobs.FirstOrDefault(j => j.Id == entry.Id) is Job open) jobs.Remove(open);
            if (recorded) File.Delete(entry.Path);
            foreach (var version in Versions(entry.Id)) File.Delete(version);
            File.Delete(EntryPath(entry.Id));
            LoadHistory();
            Refresh();
            Summary();
        }
        catch (Exception ex) { await ShowError(ex); }
    }

    private void LoadOptions()
    {
        try
        {
            if (File.Exists(Preferences)) export = JsonSerializer.Deserialize<ExportOptions>(File.ReadAllText(Preferences)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { export = new(); }
        SyncOptions();
    }

    private void SyncOptions()
    {
        syncingOptions = true;
        AutoFormat.SelectedIndex = Math.Clamp(export.Format, 0, 2);
        FolderLabel.Text = export.Folder ?? L.FolderHint;
        ToolTipService.SetToolTip(FolderLabel, FolderLabel.Text);
        AutoExport.IsEnabled = export.Folder != null;
        AutoExport.IsOn = export.Folder != null && export.Enabled;
        syncingOptions = false;
    }

    private async void SetOptions(ExportOptions options)
    {
        try { WriteJson(Preferences, options); export = options; }
        catch (Exception ex) { await ShowError(ex); }
        SyncOptions();
    }

    private async void PickAutoFolder(object sender, RoutedEventArgs args)
    {
        try
        {
            var picker = new FolderPicker();
            InitializeWithWindow.Initialize(picker, Handle);
            picker.FileTypeFilter.Add("*");
            var folder = await picker.PickSingleFolderAsync();
            if (folder != null) SetOptions(export with { Folder = folder.Path, Enabled = true });
        }
        catch (Exception ex) { await ShowError(ex); }
    }

    private void AutoToggled(object sender, RoutedEventArgs args)
    {
        if (!syncingOptions) SetOptions(export with { Enabled = AutoExport.IsOn });
    }

    private void FormatChanged(object sender, SelectionChangedEventArgs args)
    {
        if (!syncingOptions) SetOptions(export with { Format = AutoFormat.SelectedIndex });
    }

    private async Task FinishJobAsync(Job job)
    {
        job.Update(Stage.Complete);
        SaveHistory(job);
        var settings = job.Options.ExportFormat is int format
            ? new ExportOptions(job.Options.ExportFolder ?? export.Folder, format, format >= 0) : export;
        if (!settings.Enabled || job.Cues.Count == 0) return;
        try
        {
            if (settings.Folder == null) throw new InvalidOperationException(L.Folder);
            if (Busy) StatusLabel.Text = $"{L.AutoExport} · {job.Name}";
            string extension = settings.Format switch { 1 => ".srt", 2 => ".vtt", _ => ".txt" };
            // A retry after a failed AI step must not export the original twice.
            if (!job.Exported) await Transcript.SaveUniqueAsync(settings.Folder, job.Name, Transcript.Render(job.Cues, extension), extension);
            job.Exported = true;
            if (preferences.Translate || preferences.Summarize)
                await AutoProcess(job, settings.Folder, extension, batch?.Token ?? CancellationToken.None);
            job.Update(Stage.Complete);
        }
        catch (OperationCanceledException) when (batch?.IsCancellationRequested == true)
        {
            job.Update(Stage.Complete, L.AutoExport + " · " + L.Stopped);
        }
        catch (Exception ex)
        {
            job.Update(Stage.Complete, L.AutoExport + " · " + L.Failed + " · " + ex.Message);
            saveWarning = L.AutoExport + " · " + L.Failed;
        }
    }
}
