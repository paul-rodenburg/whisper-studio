using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using Windows.Storage;
using Windows.Storage.Pickers;
using WhisperStudio.Speech;
using WinRT.Interop;

namespace WhisperStudio;

public sealed partial class MainWindow : Window
{
    private readonly ObservableCollection<Job> jobs = [];
    private CancellationTokenSource? batch;
    private Job? current;
    private Job? Selected => Queue.SelectedItem as Job;
    private Model Model => (Model)ModelPicker.SelectedItem;
    private bool Busy => batch != null;
    private bool closing;
    private nint Handle => WindowNative.GetWindowHandle(this);

    [DllImport("user32.dll")]
    private static extern uint GetDpiForWindow(nint hwnd);

    public MainWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(Caption);
        var scale = GetDpiForWindow(Handle) / 96d;
        var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        int w = Math.Min((int)(1280 * scale), area.Width);
        int h = Math.Min((int)(740 * scale), area.Height);
        AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.PreferredMinimumWidth = Math.Min(w, (int)(880 * scale));
            presenter.PreferredMinimumHeight = Math.Min(h, (int)(570 * scale));
        }
        InitializeAppearance();
        InitializeUpdates();
        Queue.ItemsSource = jobs;
        InitializeReview();
        LoadOptions();
        InitializeModels();
        InitializeWorkflow();
        InitializeTextModels();
        InitializeStudio();
        Root.Loaded += InitializeDevices;
        AppWindow.Closing += (_, e) =>
        {
            if (!live) return;
            e.Cancel = true;
            closeAfterRecording = true;
            StopRecording();
        };
        Closed += (_, _) =>
        {
            closing = true;
            ShutdownStudio();
            watchTimer?.Stop();
            RememberTranscriptionSettings();
            SaveQueue();
            if (current != null) SaveHistory(current);
            batch?.Cancel();
            download?.Cancel();
            textOperation?.Cancel();
            catalogRequest?.Cancel();
            ollama.Dispose();
            PlayerView.SetMediaPlayer(null);
            player.Dispose();
        };
        AddPaths(Environment.GetCommandLineArgs().Skip(1).Where(File.Exists));
    }

    private async void InitializeDevices(object sender, RoutedEventArgs args)
    {
        Root.Loaded -= InitializeDevices;
        DevicePicker.ItemsSource = await Task.Run(() => Device.Available);
        DevicePicker.SelectedIndex = 0;
        RefreshHardware();
        Refresh();
        await StartupUpdatesAsync();
#if SMOKE_TEST
        await SmokeTestAsync();
#endif
    }

    private void ModelChanged(object sender, SelectionChangedEventArgs args)
    {
        if (ModelPicker.SelectedItem is not Model model) return;
        foreach (var row in modelRows) row.ShowVariant(model);
        ToolTipService.SetToolTip(ModelPicker, model.Name);
        LanguageLabel.Text = SelectedLanguage.Name;
        SaveSelection(model);
        Refresh();
        Summary();
    }

    private void Summary()
    {
        if (Busy || download != null) return;
        var pending = jobs.Count(j => j.Stage != Stage.Complete);
        var state = jobs.Count == 0 ? L.Ready : pending == 0 ? L.AllDone : $"{L.Queued} · {pending}";
        StatusLabel.Text = !Model.Cached ? $"{state}  ·  {L.FirstUse} · {Model.Bytes / 1e6:0} MB"
            : !Model.CanSelectLanguage ? $"{state}  ·  {Model.GroupName} · {SelectedLanguage.Name}" : state;
    }

    private void Refresh()
    {
        int pending = jobs.Count(j => j.Stage != Stage.Complete);
        CountLabel.Text = jobs.Count.ToString();
        EmptyQueue.Visibility = jobs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CleanAudio.IsEnabled = !Busy;
        ClearButton.IsEnabled = !Busy && jobs.Count > 0;
        AddButton.IsEnabled = DevicePicker.IsEnabled = !Busy;
        ModelPicker.IsEnabled = !Busy && download == null;
        LanguagePicker.IsEnabled = !Busy && Model.CanSelectLanguage;
        LanguageHeader.Opacity = LanguagePicker.IsEnabled ? 1 : 0.5;
        RunButton.IsEnabled = Busy ? !batch!.IsCancellationRequested : download == null && pending > 0 && DevicePicker.SelectedItem != null;
        RunText.Text = Busy ? L.Stop : pending > 1 ? L.All : L.Transcribe;
        RunIcon.Glyph = Busy ? "\uE71A" : "\uE768";
        BusyRing.IsActive = Busy || download != null;
        BusyRing.Visibility = BusyRing.IsActive ? Visibility.Visible : Visibility.Collapsed;
        RecordingControls();
        RefreshModels();
        RefreshTextControls();
        RefreshStudio();
        ShowSelected();
    }

    private void ShowSelected()
    {
        var job = Selected;
        ReviewJob(job);
        if (Lines.ItemsSource != job?.Cues) Lines.ItemsSource = job?.Cues;
        bool hasText = job?.Cues.Count > 0;
        UpdateReview(job, hasText);
        CleanupPreview.IsEnabled = !Busy && job != null && File.Exists(job.Path);
        UndoButton.Visibility = job?.Deletions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        CopyButton.IsEnabled = SaveText.IsEnabled = SaveSrt.IsEnabled = SaveVtt.IsEnabled = SaveMarkdown.IsEnabled = SaveWord.IsEnabled = hasText;
        SaveBatch.IsEnabled = !Busy && jobs.Any(j => j.Stage == Stage.Complete && j.Cues.Count > 0);
        ExportButton.IsEnabled = hasText || SaveBatch.IsEnabled;
        Failure.IsOpen = job?.Error != null;
        Failure.Message = job?.Error ?? "";
        EmptyTranscript.Visibility = hasText || job?.Error != null ? Visibility.Collapsed : Visibility.Visible;
        (EmptyTitle.Text, EmptyHint.Text) = job?.Stage switch
        {
            Stage.Complete when job.Deletions.Count > 0 => (L.Empty, L.UndoDelete),
            Stage.Complete => (L.NoSpeech, L.TryAnother),
            Stage.Running => (L.Listening, L.FirstSegment),
            Stage.Stopped => (L.Stopped, L.Restart),
            Stage.Waiting => (L.Waiting, Busy ? L.Queued : L.Begin),
            _ => (L.Empty, L.EmptyHint)
        };
    }

    private void SelectJob(object sender, SelectionChangedEventArgs args) => ShowSelected();

    private void AddPaths(IEnumerable<string> paths)
    {
        int skipped = 0;
        var seen = jobs.Where(j => !j.Archived).Select(j => j.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Job? first = null;
        foreach (var path in paths)
        {
            if (!Media.Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase) || !seen.Add(path))
            {
                skipped++;
                continue;
            }
            var job = new Job(path);
            jobs.Add(job);
            first ??= job;
        }
        if (first != null) { Queue.SelectedItem = first; ReviewTabs.SelectedItem = ReviewTabs.Items[0]; }
        Refresh();
        Summary();
        if (skipped > 0) StatusLabel.Text = string.Format(L.Skipped, skipped);
    }

    private async void AddFiles(object sender, RoutedEventArgs e) => await PickFilesAsync();
    private async Task PickFilesAsync()
    {
        try
        {
            var picker = new FileOpenPicker();
            InitializeWithWindow.Initialize(picker, Handle);
            foreach (var extension in Media.Extensions) picker.FileTypeFilter.Add(extension);
            var files = await picker.PickMultipleFilesAsync();
            if (!Busy) AddPaths(files.Select(f => f.Path));
        }
        catch (Exception ex) { await ShowError(ex); }
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.AcceptedOperation = !Busy && e.DataView.Contains(StandardDataFormats.StorageItems)
            ? DataPackageOperation.Copy : DataPackageOperation.None;
    }

    private async void OnDrop(object sender, DragEventArgs e)
    {
        try
        {
            if (Busy || !e.DataView.Contains(StandardDataFormats.StorageItems)) return;
            var files = await e.DataView.GetStorageItemsAsync();
            if (!Busy) AddPaths(files.OfType<StorageFile>().Select(f => f.Path));
        }
        catch (Exception ex) { await ShowError(ex); }
    }

    private void RemoveJob(object sender, RoutedEventArgs e)
    {
        if (((Button)sender).DataContext is Job job) RemoveQueuedJob(job);
    }

    private void RemoveQueuedJob(Job job)
    {
        if (!job.CanRemove || !jobs.Contains(job)) return;
        int index = jobs.IndexOf(job);
        jobs.Remove(job);
        if (Selected == null && jobs.Count > 0) Queue.SelectedIndex = Math.Clamp(index, 0, jobs.Count - 1);
        Refresh();
        Summary();
    }

    private void ClearQueue(object sender, RoutedEventArgs e)
    {
        jobs.Clear();
        Refresh();
        Summary();
    }

    private async Task<Transcriber> LoadEngineAsync(Model model, Device device, string? language, bool speakers, CancellationTokenSource source, string? vocabulary = null)
    {
        var token = source.Token;
        var speakerModel = selectedSpeaker;
        IProgress<string> status = new Progress<string>(message =>
        {
            if (batch == source && !token.IsCancellationRequested) StatusLabel.Text = DownloadStatus(message);
        });
        await Task.Run(async () =>
        {
            await model.EnsureAsync(status.Report, token);
            if (speakers) await speakerModel.EnsureAsync(status.Report, token);
        }, token);
        RefreshModels();
        StatusLabel.Text = $"{L.Loading} {model.Name}…";
        vocabulary ??= studioOptions.Vocabulary;
        return await Task.Run(() => new Transcriber(model, device, language, speakers, vocabulary, speakerModel), token);
    }

    private Func<string>? progressText;

    private void UpdateProgressText(Func<string> message)
    {
        progressText = message;
        EtaLabel.Text = message();
    }

    private static string FormatFinishEstimate(double fraction, DateTime finish) =>
        $"{fraction.ToString("P0", L.Culture)} · {L.Format(L.EstimatedFinish, finish.ToString("t", L.Culture))}";

    private async Task ProcessAudioAsync(Transcriber engine, Job job, IAsyncEnumerable<AudioWindow> audio, CancellationTokenSource source, TimeSpan playbackOffset = default)
    {
        var dispatcher = DispatcherQueue;
        var speakerLabel = L.Speaker;
        TimeSpan? duration = null;
        var rangeStart = job.Options.Start;
        if (!job.Recording)
        {
            var end = job.Options.End ?? await Media.DurationAsync(job.Path, source.Token);
            duration = end - rangeStart;
        }
        var stopwatch = fileTime = System.Diagnostics.Stopwatch.StartNew();
        if (!job.Recording)
        {
            PauseButton.Visibility = Visibility.Visible;
            StatusLabel.Text = $"{U("Decoding")} · {positionText}";
        }
        TranscriptionProgress.Visibility = Visibility.Visible;
        FileProgress.IsIndeterminate = duration == null;
        FileProgress.Value = 0;
        UpdateProgressText(() => L.EstimatingFinish);
        await Task.Run(() => engine.RunAsync(audio,
            cue => dispatcher.TryEnqueue(() =>
            {
                if (closing || batch != source) return;
                // Keep generated names consistent within a recording, even if the UI language changes.
                if (cue.Speaker?.StartsWith("Speaker ", StringComparison.Ordinal) == true)
                    cue = cue with { Speaker = speakerLabel + cue.Speaker[7..] };
                var offset = playbackOffset;
                job.Cues.Add(cue with { Start = cue.Start + offset, End = cue.End + offset,
                    Words = cue.Words?.Select(w => w with { Start = w.Start + offset, End = w.End + offset }).ToArray() });
                SaveHistory(job, checkpoint: true);
                if (Selected != job) return;
                ShowSelected();
                if (selectedSegment == null) Lines.ScrollIntoView(job.Cues[^1]);
            }),
            elapsed => dispatcher.TryEnqueue(() =>
            {
                if (!closing && job.Stage == Stage.Running)
                {
                    job.Update(Stage.Running, elapsed: elapsed + playbackOffset);
                    if (!job.Recording)
                    {
                        job.ResumeAt = elapsed + playbackOffset;
                        if (DateTime.UtcNow - job.LastQueueSave >= TimeSpan.FromSeconds(4))
                        {
                            SaveQueue();
                            job.LastQueueSave = DateTime.UtcNow;
                        }
                    }
                    if (duration is { TotalSeconds: > 0 } total && elapsed.TotalSeconds > 0)
                    {
                        double fraction = Math.Clamp((elapsed + playbackOffset - rangeStart).TotalSeconds / total.TotalSeconds, 0, 1);
                        FileProgress.Value = fraction * 100;
                        BatchStatus(fraction);
                        double remaining = stopwatch.Elapsed.TotalSeconds * Math.Max(0, (total - elapsed - playbackOffset + rangeStart).TotalSeconds) / elapsed.TotalSeconds;
                        var finish = DateTime.Now.AddSeconds(remaining);
                        UpdateProgressText(() => FormatFinishEstimate(fraction, finish));
                    }
                    else UpdateProgressText(() => L.Format(L.TranscribedDuration, elapsed.ToString("c")));
                }
            }), source.Token), source.Token);
        source.Token.ThrowIfCancellationRequested();
    }

    private async void RunOrStop(object sender, RoutedEventArgs e)
    {
        if (download != null || live) return;
        if (batch != null)
        {
            batch.Cancel();
            StatusLabel.Text = L.Stopping;
            Refresh();
            return;
        }

        await RunJobsAsync(jobs.Where(j => j.Stage != Stage.Complete).ToArray());
    }

    private sealed record EngineSettings(Model Model, string? Language, bool Speakers, string Vocabulary);

    private EngineSettings ResolveEngine(JobOptions options)
    {
        var model = options.ModelPath == null ? Model :
            Speech.Model.All.FirstOrDefault(m => m.RemotePath == options.ModelPath)
                ?? throw new InvalidDataException(L.TryAnother);
        string? language = DefaultLanguage(model).Code;
        if (!model.CanSelectLanguage && options.Language is string requested && requested != (language ?? ""))
            throw new InvalidDataException(L.TryAnother);
        if (model.CanSelectLanguage && options.Language is string code)
        {
            var languages = model.Family == ModelFamily.Cohere ? Language.Cohere : Language.Whisper;
            language = code == "" ? null : code;
            if (!languages.Any(l => l.Code == language)) throw new InvalidDataException(L.TryAnother);
        }
        var vocabulary = model.Family != ModelFamily.Whisper || string.IsNullOrWhiteSpace(options.Terms)
            ? studioOptions.Vocabulary : $"{studioOptions.Vocabulary} {options.Terms}".Trim();
        return new(model, language, options.Speakers ?? (IdentifySpeakers.IsChecked == true), vocabulary);
    }

    private async Task RunJobsAsync(Job[] work)
    {
        if (Busy || download != null || work.Length == 0 || DevicePicker.SelectedItem is not Device device) return;
        saveWarning = null;
        RememberTranscriptionSettings();
        using var source = new CancellationTokenSource();
        var token = source.Token;
        batch = source;
        Refresh();
        batchTotal = work.Length;
        batchIndex = 0;
        BatchProgress.Visibility = BatchLabel.Visibility = ShowIf(batchTotal > 1);
        batchTime.Restart();
        Transcriber? engine = null;
        EngineSettings? loaded = null;
        try
        {
            int i = 0;
            foreach (var job in work)
            {
                token.ThrowIfCancellationRequested();
                if (!jobs.Contains(job)) { batchTotal--; continue; }
                current = job;
                job.Update(Stage.Running);
                Queue.SelectedItem = job;
                Queue.ScrollIntoView(job);
                ShowSelected();
                TranscriptionProgress.Visibility = Visibility.Collapsed;
                var position = positionText = $"{L.File} {++i} / {work.Length}  ·  {job.Name}";
                batchIndex = i;
                BatchStatus(0);
                StatusLabel.Text = position;
                try
                {
                    var options = job.Options;
                    var settings = ResolveEngine(options);
                    var (model, language, speakers, vocabulary) = settings;
                    bool cleanup = options.Cleanup ?? (CleanAudio.IsChecked == true);
                    var media = new FileInfo(job.Path);
                    if (!media.Exists) throw new FileNotFoundException(L.Missing, job.Path);
                    if (options.Start < TimeSpan.Zero || options.End <= options.Start)
                        throw new InvalidDataException(L.InvalidRange);
                    if (engine == null || settings != loaded)
                    {
                        engine?.Dispose();
                        engine = null;
                        engine = await LoadEngineAsync(model, device, language, speakers, source, vocabulary);
                        loaded = settings;
                    }
                    token.ThrowIfCancellationRequested();
                    // Retain the previous profile format for full-file checkpoints.
                    string profile = System.Text.Json.JsonSerializer.Serialize(new { model.RemotePath, language, speakers, cleanup, Vocabulary = vocabulary });
                    if (options.Start != TimeSpan.Zero || options.End != null)
                        profile += $"|{options.Start.Ticks}|{options.End?.Ticks}";
                    if (job.Profile != profile || media.Length != job.SourceLength ||
                        media.LastWriteTimeUtc != job.SourceWriteTime || speakers ||
                        job.ResumeAt < options.Start || job.ResumeAt >= options.End)
                    {
                        if (job.Cues.Count > 0) job.Id = Guid.NewGuid();
                        job.ResumeAt = options.Start;
                        job.Cues.Clear();
                    }
                    else
                    {
                        while (job.Cues.Count > 0 && job.Cues[^1].End > job.ResumeAt) job.Cues.RemoveAt(job.Cues.Count - 1);
                    }
                    job.Profile = profile;
                    job.SourceLength = media.Length;
                    job.SourceWriteTime = media.LastWriteTimeUtc;
                    job.Engine = model.Name;
                    job.Deletions.Clear();
                    StatusLabel.Text = position;
                    ShowSelected();
                    var start = job.ResumeAt;
                    var audio = Media.DecodeAsync(job.Path, token, start, options.End - start, cleanup);
                    await ProcessAudioAsync(engine, job, Pausable(audio, job, token), source, start);
                    await WaitIfPaused(token);
                    PauseButton.Visibility = Visibility.Collapsed;
                    fileTime = null;
                    if (preferences.Summarize || preferences.Translate)
                    {
                        engine.Dispose();
                        engine = null;
                    }
                    await FinishJobAsync(job);
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    job.Update(Stage.Failed, Describe(ex));
                    SaveHistory(job);
                }
                PauseButton.Visibility = Visibility.Collapsed;
                BatchStatus(1);
                if (preferences.FileAlerts) Notify(job.Name, job.Status);
                current = null;
                SaveQueue();
                ShowSelected();
            }
            var failures = work.Count(j => j.Stage == Stage.Failed);
            if (preferences.BatchAlerts && work.Length > 1)
                Notify(L.FileQueue, $"{L.Complete} · {work.Count(j => j.Stage == Stage.Complete)}   {L.Failed} · {work.Count(j => j.Error != null)}");
            StatusLabel.Text = saveWarning ?? ($"{L.Complete} · {work.Count(j => j.Stage == Stage.Complete)}" + (failures > 0 ? $"  ·  {L.Failed} · {failures}" : ""));
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            current?.Update(Stage.Stopped);
            if (current != null && !closing) SaveHistory(current);
            StatusLabel.Text = L.Stopped + " · " + L.Restart;
        }
        catch (Exception ex)
        {
            current?.Update(Stage.Failed, Describe(ex));
            StatusLabel.Text = L.Transcribe + " · " + L.Failed;
            await ShowError(ex);
        }
        finally
        {
            engine?.Dispose();
            batchTime.Stop();
            fileTime = null;
            batchTotal = 0;
            ResumeWork();
            BatchLabel.Visibility = BatchProgress.Visibility = PauseButton.Visibility = Visibility.Collapsed;
            TranscriptionProgress.Visibility = Visibility.Collapsed;
            current = null;
            batch = null;
            SaveQueue();
            if (!closing) Refresh();
        }
    }

    private async void CopyTranscript(object sender, RoutedEventArgs e)
    {
        if (Selected is not Job job) return;
        try
        {
            var data = new DataPackage();
            data.SetText(Transcript.Render(job.Cues));
            Clipboard.SetContent(data);
            Clipboard.Flush();
            if (!Busy) StatusLabel.Text = L.Copied;
        }
        catch (Exception ex) { await ShowError(ex); }
    }

    private async void SaveTranscript(object sender, RoutedEventArgs e)
    {
        if (Selected is not Job job) return;
        try
        {
            var item = (MenuFlyoutItem)sender;
            string extension = (string)item.Tag;
            bool timestamps = true, speakers = true;
            if (extension is ".md" or ".docx")
            {
                var timeOption = new CheckBox { Content = L.FeatureIncludetimestamps, IsChecked = true };
                var speakerOption = new CheckBox { Content = L.FeatureIncludespeakerlabels, IsChecked = true };
                var options = new StackPanel();
                options.Children.Add(timeOption);
                options.Children.Add(speakerOption);
                if (await FeatureDialog(L.Export, options, L.Save).ShowAsync() != ContentDialogResult.Primary) return;
                timestamps = timeOption.IsChecked == true;
                speakers = speakerOption.IsChecked == true;
            }
            var picker = new FileSavePicker { SuggestedFileName = Path.GetFileNameWithoutExtension(job.Name) };
            InitializeWithWindow.Initialize(picker, Handle);
            picker.FileTypeChoices.Add(item.Text, new[] { extension });
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;
            if (extension == ".docx") await FileIO.WriteBytesAsync(file, DocumentExport.Word(job.Cues, timestamps, speakers));
            else await FileIO.WriteTextAsync(file, extension == ".md"
                ? DocumentExport.Markdown(job.Cues, timestamps, speakers) : Transcript.Render(job.Cues, extension));
            if (!Busy) StatusLabel.Text = $"{L.Saved} · {file.Name}";
        }
        catch (Exception ex) { await ShowError(ex); }
    }

    private async void ExportAll(object sender, RoutedEventArgs e)
    {
        try
        {
            var picker = new FolderPicker();
            InitializeWithWindow.Initialize(picker, Handle);
            picker.FileTypeFilter.Add("*");
            var folder = await picker.PickSingleFolderAsync();
            if (folder == null) return;
            var results = jobs.Where(j => j.Stage == Stage.Complete && j.Cues.Count > 0)
                .Select(j => (j.Name, Text: Transcript.Render(j.Cues))).ToArray();
            foreach (var result in results) await Transcript.SaveUniqueAsync(folder.Path, result.Name, result.Text);
            StatusLabel.Text = $"{L.Exported} · {results.Length} · {folder.Name}";
        }
        catch (Exception ex) { await ShowError(ex); }
    }

    private async Task ShowError(Exception ex)
    {
        if (closing) return;
#if SMOKE_TEST
        File.AppendAllText("artifacts/smoke.log", ex.ToString());
        await Task.CompletedTask;
#else
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme, FlowDirection = Sidebar.FlowDirection,
            Title = "Whisper Studio", Content = Describe(ex), CloseButtonText = L.Close
        };
        await dialog.ShowAsync();
#endif
    }
}
