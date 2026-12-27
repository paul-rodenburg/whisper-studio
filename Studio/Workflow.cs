using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Storage.Pickers;
using WhisperStudio.Speech;
using WinRT.Interop;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private sealed record StudioOptions(string Vocabulary = "", bool Cleanup = false,
        string? WatchFolder = null, string LocalModel = "", string? WhisperLanguage = null,
        string? CohereLanguage = null, bool Speakers = false, string? SpeakerPath = null,
        string? TranslationModel = null, string? SummaryModel = null);
    private sealed record Preset(string Name, string ModelPath, string? Language, bool Speakers,
        ExportOptions Export, string Vocabulary, bool Cleanup, string? SpeakerPath = null)
    {
        public override string ToString() => Name;
    }
    private sealed record PendingJob(Guid Id, string Path, string Engine, Cue[] Cues, Bookmark[] Bookmarks,
        TimeSpan Position, string? Profile, long Length, DateTime WriteTime, JobOptions? Options = null);

    private StudioOptions studioOptions = new();
    private List<Preset> presets = [];
    private readonly Dictionary<string, string> watchedFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> observedFiles = new(StringComparer.OrdinalIgnoreCase);
    private DispatcherTimer? watchTimer = null;
    private bool scanningFolder;
    private bool restoringQueue = false;
    private string StudioOptionsPath => Path.Combine(dataFolder, "workflow.json");
    private string QueuePath => Path.Combine(dataFolder, "queue.json");
    private string PresetsPath => Path.Combine(dataFolder, "presets.json");
    private string WatchPath => Path.Combine(dataFolder, "watch.json");

    private static T ReadLocal<T>(string path, T fallback)
    {
        try { return File.Exists(path) ? JsonSerializer.Deserialize<T>(File.ReadAllText(path)) ?? fallback : fallback; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return fallback; }
    }

    private void InitializeWorkflow()
    {
        studioOptions = ReadLocal(StudioOptionsPath, new StudioOptions());
        SelectSpeaker(studioOptions.SpeakerPath);
        presets = ReadLocal(PresetsPath, new List<Preset>());
        CleanAudio.IsChecked = studioOptions.Cleanup;
        IdentifySpeakers.IsChecked = studioOptions.Speakers;
        whisperLanguage = Language.Whisper.FirstOrDefault(l => l.Code == studioOptions.WhisperLanguage) ?? Language.Whisper[0];
        cohereLanguage = Language.Cohere.FirstOrDefault(l => l.Code == studioOptions.CohereLanguage) ?? Language.Cohere[0];
        LanguageLabel.Text = SelectedLanguage.Name;
#if !SMOKE_TEST
        restoringQueue = true;
        foreach (var item in ReadLocal(QueuePath, Array.Empty<PendingJob>()))
        {
            if (string.IsNullOrWhiteSpace(item.Path)) continue;
            var job = new Job(item.Path)
            {
                Id = item.Id, Engine = item.Engine, ResumeAt = item.Position, Profile = item.Profile,
                SourceLength = item.Length, SourceWriteTime = item.WriteTime, Options = item.Options ?? new()
            };
            foreach (var cue in item.Cues ?? []) job.Cues.Add(cue);
            job.Bookmarks.AddRange(item.Bookmarks ?? []);
            jobs.Add(job);
        }
        restoringQueue = false;
        jobs.CollectionChanged += (_, _) => SaveQueue();
        if (jobs.Count > 0) Queue.SelectedIndex = 0;
        foreach (var item in ReadLocal(WatchPath, new Dictionary<string, string>())) watchedFiles[item.Key] = item.Value;
        watchTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        watchTimer.Tick += WatchFolderTick;
        watchTimer.Start();
#endif
    }

    private void RememberTranscriptionSettings()
    {
        studioOptions = studioOptions with
        {
            WhisperLanguage = whisperLanguage.Code, CohereLanguage = cohereLanguage.Code,
            Cleanup = CleanAudio.IsChecked == true, SpeakerPath = selectedSpeaker.RemotePath, Speakers = IdentifySpeakers.IsChecked == true
        };
        try { WriteJson(StudioOptionsPath, studioOptions); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusLabel.Text = $"{L.Save} · {L.Failed} · {ex.Message}";
        }
    }

    private void SaveQueue()
    {
        if (restoringQueue) return;
        try
        {
            var pending = jobs.Where(j => !j.Archived && !j.Recording && j.Stage != Stage.Complete)
                .Select(j => new PendingJob(j.Id, j.Path, j.Engine, j.Cues.Where(c => c.End <= j.ResumeAt).ToArray(),
                    j.Bookmarks.ToArray(), j.ResumeAt, j.Profile, j.SourceLength, j.SourceWriteTime, j.Options)).ToArray();
            WriteJson(QueuePath, pending);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusLabel.Text = $"{L.FileQueue} · {L.Failed} · {ex.Message}";
        }
    }

    private async void WorkflowSettings(object sender, RoutedEventArgs args)
    {
        if (Busy) return;
        var vocab = new TextBox { Header = L.FeatureCustomvocabularyforWhisper, Text = studioOptions.Vocabulary,
            MaxLength = 1000, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 75 };
        var folder = new TextBox { Header = L.FeatureWatchfolder, Text = studioOptions.WatchFolder ?? "", IsReadOnly = true };
        var choose = new Button { Content = L.Folder };
        var clear = new Button { Content = L.Clear };
        choose.Click += async (_, _) =>
        {
            try
            {
                var picker = new FolderPicker();
                InitializeWithWindow.Initialize(picker, Handle);
                picker.FileTypeFilter.Add("*");
                if (await picker.PickSingleFolderAsync() is { } selected) folder.Text = selected.Path;
            }
            catch (Exception ex) { await ShowError(ex); }
        };
        clear.Click += (_, _) => folder.Text = "";
        var cleanup = new CheckBox { Content = L.FeatureReducenoiseandnormalizevolume, IsChecked = CleanAudio.IsChecked };
        var dialog = FeatureDialog(L.FeatureTranscriptionsettings, Fields(vocab, cleanup, folder, choose, clear, Message(L.WatchHint)), L.Save);
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try
        {
            string? path = string.IsNullOrWhiteSpace(folder.Text) ? null : folder.Text;
            var next = studioOptions with { Vocabulary = vocab.Text.Trim(), Cleanup = cleanup.IsChecked == true,
                WatchFolder = path };
            WriteJson(StudioOptionsPath, next);
            if (!string.Equals(next.WatchFolder, studioOptions.WatchFolder, StringComparison.OrdinalIgnoreCase)) observedFiles.Clear();
            studioOptions = next;
            CleanAudio.IsChecked = next.Cleanup;
        }
        catch (Exception ex) { await ShowError(ex); }
    }

    private async void WatchFolderTick(object? sender, object args)
    {
        if (closing || Busy || scanningFolder || studioOptions.WatchFolder is not { } folder) return;
        scanningFolder = true;
        try
        {
            var found = await Task.Run(() => Directory.EnumerateFiles(folder)
                .Where(path => Media.Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                .Select(path => new FileInfo(path)).Where(file => file.Exists && file.Length > 0)
                .ToDictionary(file => file.FullName, file => $"{file.Length}:{file.LastWriteTimeUtc.Ticks}", StringComparer.OrdinalIgnoreCase));
            if (closing || Busy || studioOptions.WatchFolder != folder) return;
            var ready = found.Where(item => observedFiles.GetValueOrDefault(item.Key) == item.Value &&
                watchedFiles.GetValueOrDefault(item.Key) != item.Value).Select(item => item.Key).ToArray();
            observedFiles.Clear();
            foreach (var item in found) observedFiles[item.Key] = item.Value;
            if (ready.Length == 0) return;
            AddPaths(ready);
            foreach (var path in ready) watchedFiles[path] = found[path];
            WriteJson(WatchPath, watchedFiles);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusLabel.Text = $"{L.FileQueue} · {ex.Message}";
        }
        finally { scanningFolder = false; }
    }

    private async void ManagePresets(object sender, RoutedEventArgs args)
    {
        if (Busy || download != null) return;
        var list = new ComboBox { Header = L.FeatureSavedpresets, ItemsSource = presets.ToArray(), HorizontalAlignment = HorizontalAlignment.Stretch };
        var name = new TextBox { Header = L.FeatureNameforcurrentsettings, MaxLength = 80 };
        var dialog = FeatureDialog(L.FeatureTranscriptionpresets, Fields(list, name), L.FeatureApplypreset);
        dialog.SecondaryButtonText = L.FeatureSavecurrentsettings;
        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.Secondary && !string.IsNullOrWhiteSpace(name.Text))
        {
            var item = new Preset(name.Text.Trim(), Model.RemotePath, SelectedLanguage.Code,
                IdentifySpeakers.IsChecked == true, export, studioOptions.Vocabulary, CleanAudio.IsChecked == true, selectedSpeaker.RemotePath);
            var revised = presets.Where(p => !p.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase)).Append(item).ToList();
            try { WriteJson(PresetsPath, revised); presets = revised; } catch (Exception ex) { await ShowError(ex); }
        }
        else if (result == ContentDialogResult.Primary && list.SelectedItem is Preset chosen)
        {
            if (Speech.Model.All.FirstOrDefault(m => m.RemotePath == chosen.ModelPath) is not Model model) return;
            SetModelChoices(model);
            SelectSpeaker(chosen.SpeakerPath);
            var available = model.Family == ModelFamily.Cohere ? Language.Cohere : Language.Whisper;
            if (model.CanSelectLanguage) SelectLanguage(available.FirstOrDefault(l => l.Code == chosen.Language) ?? available[0]);
            IdentifySpeakers.IsChecked = chosen.Speakers;
            CleanAudio.IsChecked = chosen.Cleanup;
            studioOptions = studioOptions with { Vocabulary = chosen.Vocabulary, Cleanup = chosen.Cleanup };
            RememberTranscriptionSettings();
            SetOptions(chosen.Export);
            Refresh();
        }
    }

    private async void PreviewCleanup(object sender, RoutedEventArgs args)
    {
        if (Selected is not Job job || Busy || !File.Exists(job.Path)) return;
        var from = player.Source == null ? TimeSpan.Zero : player.PlaybackSession.Position;
        player.Pause();
        var temp = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".wav");
        using var source = new CancellationTokenSource();
        batch = source;
        Refresh();
        try
        {
            using (var wav = new NAudio.Wave.WaveFileWriter(temp, new NAudio.Wave.WaveFormat(Media.Rate, 16, 1)))
            {
                await foreach (var window in Media.DecodeAsync(job.Path, source.Token, from, TimeSpan.FromSeconds(12), true))
                    wav.WriteSamples(window.Samples, 0, window.Samples.Length);
            }
            using var preview = new Windows.Media.Playback.MediaPlayer
            {
                Source = Windows.Media.Core.MediaSource.CreateFromUri(new Uri(temp))
            };
            var play = new Button { Content = L.FeaturePlaycleanedpreview };
            play.Click += (_, _) => { preview.PlaybackSession.Position = TimeSpan.Zero; preview.Play(); };
            if (await FeatureDialog(L.FeatureAudiocleanup, Fields(Message(U("CleanupHint")), play),
                    L.FeatureUsecleanup).ShowAsync() == ContentDialogResult.Primary)
            {
                var options = studioOptions with { Cleanup = true };
                WriteJson(StudioOptionsPath, options);
                studioOptions = options;
                CleanAudio.IsChecked = true;
            }
            preview.Pause();
            preview.Source = null;
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        catch (Exception ex) { await ShowError(ex); }
        finally
        {
            batch = null;
            try { File.Delete(temp); } catch (IOException) { }
            if (!closing) Refresh();
        }
    }
}
