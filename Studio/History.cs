using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WhisperStudio.Speech;
using WinRT.Interop;

namespace WhisperStudio;

public sealed record SavedTranscript(Guid Id, string Path, string Engine, DateTimeOffset SavedAt, bool Recording, bool Complete, Cue[] Cues)
{
    [JsonIgnore] public string Name => System.IO.Path.GetFileName(Path);
    [JsonIgnore] public string Date => SavedAt.LocalDateTime.ToString("g");
    [JsonIgnore] public string Preview => (Complete ? "" : "Partial · ") + (Cues.FirstOrDefault()?.DisplayText ?? "No speech detected");
}

public sealed partial class MainWindow
{
#if SMOKE_TEST
    private readonly string dataFolder = Path.GetFullPath("artifacts/test-history");
#else
    private readonly string dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Whisper Studio");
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
        if (job.Cues.Count == 0 && !job.Recording && job.Stage != Stage.Complete) return;
        try
        {
            WriteJson(EntryPath(job.Id), new SavedTranscript(job.Id, job.Path, job.Engine, DateTimeOffset.Now,
                job.Recording, job.Stage == Stage.Complete, job.Cues.ToArray()));
            job.LastSaved = DateTime.UtcNow;
            if (HistoryPage.Visibility == Visibility.Visible) LoadHistory();
        }
        catch (Exception ex) { StatusLabel.Text = saveWarning = $"History save failed · {ex.Message}"; }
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
        if (unreadable > 0) HistoryEmpty.Text = $"Could not read {unreadable} saved transcript(s).";
    }

    private void FilterHistory(object sender, TextChangedEventArgs args)
    {
        var query = HistoryFilter.Text.Trim();
        var rows = history.Where(h => h.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
            h.Cues.Any(c => c.DisplayText.Contains(query, StringComparison.OrdinalIgnoreCase))).OrderByDescending(h => h.SavedAt).ToArray();
        HistoryList.ItemsSource = rows;
        HistoryEmpty.Text = query.Length == 0 ? "No transcripts yet" : "No matching transcripts";
        HistoryEmpty.Visibility = rows.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OpenHistory(object sender, ItemClickEventArgs args) => Restore((SavedTranscript)args.ClickedItem);

    private void Restore(SavedTranscript entry)
    {
        var job = jobs.FirstOrDefault(j => j.Id == entry.Id);
        if (job == null)
        {
            job = new Job(entry.Path) { Id = entry.Id, Engine = entry.Engine, Recording = entry.Recording, Archived = true };
            foreach (var cue in entry.Cues) job.Cues.Add(cue);
            job.Update(Stage.Complete, entry.Complete ? "Saved transcript" : "Saved · Partial transcript");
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
        if (Busy) { await ShowError(new InvalidOperationException("Finish transcription before deleting a saved entry.")); return; }
        bool recorded = entry.Recording && Path.GetDirectoryName(entry.Path) == Recordings && File.Exists(entry.Path);
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, Title = "Delete from history?",
            Content = recorded ? $"Delete the transcript and microphone recording {entry.Name} from this PC?"
                : $"Delete the saved transcript for {entry.Name}? The source file will be kept.",
            PrimaryButtonText = "Delete", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            if (jobs.FirstOrDefault(j => j.Id == entry.Id) is Job open) jobs.Remove(open);
            if (recorded) File.Delete(entry.Path);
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
        FolderLabel.Text = export.Folder ?? "Save each finished transcript to a folder";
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
        job.Update(Stage.Complete, job.Cues.Count == 0 ? "No speech detected" : "Complete");
        SaveHistory(job);
        if (!export.Enabled || export.Folder == null || job.Cues.Count == 0) return;
        try
        {
            string extension = export.Format switch { 1 => ".srt", 2 => ".vtt", _ => ".txt" };
            await Transcript.SaveUniqueAsync(export.Folder, job.Name, Transcript.Render(job.Cues, extension), extension);
            job.Update(Stage.Complete, "Complete · Exported");
        }
        catch (Exception ex)
        {
            job.Update(Stage.Complete, "Complete · Export failed", "Automatic export failed. " + ex.Message);
            saveWarning = "One or more automatic exports failed. Select the affected files for details.";
        }
    }
}
