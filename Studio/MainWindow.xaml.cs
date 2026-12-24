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
        Queue.ItemsSource = jobs;
        InitializeReview();
        LoadOptions();
        InitializeModels();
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
            if (current != null) SaveHistory(current);
            batch?.Cancel();
            download?.Cancel();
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
        Refresh();
#if SMOKE_TEST
        await SmokeTestAsync();
#endif
    }

    private void ModelChanged(object sender, SelectionChangedEventArgs args)
    {
        if (ModelPicker.SelectedItem is not Model model) return;
        LanguageLabel.Text = SelectedLanguage.Name;
        SaveSelection(model);
        Refresh();
        Summary();
    }

    private void Summary()
    {
        if (Busy || download != null) return;
        var pending = jobs.Count(j => j.Stage != Stage.Complete);
        var state = jobs.Count == 0 ? "Ready" : pending == 0 ? "All files complete" : $"{pending} pending";
        StatusLabel.Text = !Model.Cached ? $"{state}  ·  {Model.Bytes / 1e6:0} MB model download on first use"
            : Model.IsParakeet ? $"{state}  ·  Parakeet detects the spoken language automatically" : state;
    }

    private void Refresh()
    {
        int pending = jobs.Count(j => j.Stage != Stage.Complete);
        CountLabel.Text = jobs.Count.ToString();
        EmptyQueue.Visibility = jobs.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        ClearButton.IsEnabled = !Busy && jobs.Count > 0;
        AddButton.IsEnabled = ModelPicker.IsEnabled = DevicePicker.IsEnabled = !Busy;
        LanguagePicker.IsEnabled = !Busy && !Model.IsParakeet;
        LanguageHeader.Opacity = LanguagePicker.IsEnabled ? 1 : 0.5;
        RunButton.IsEnabled = Busy ? !batch!.IsCancellationRequested : download == null && pending > 0 && DevicePicker.SelectedItem != null;
        RunText.Text = Busy ? "Stop" : pending > 1 ? "Transcribe all" : "Transcribe";
        RunIcon.Glyph = Busy ? "\uE71A" : "\uE768";
        BusyRing.IsActive = Busy || download != null;
        BusyRing.Visibility = BusyRing.IsActive ? Visibility.Visible : Visibility.Collapsed;
        RecordingControls();
        RefreshModels();
        ShowSelected();
    }

    private void ShowSelected()
    {
        var job = Selected;
        ReviewJob(job);
        if (Lines.ItemsSource != job?.Cues) Lines.ItemsSource = job?.Cues;
        bool hasText = job?.Cues.Count > 0;
        CopyButton.IsEnabled = SaveText.IsEnabled = SaveSrt.IsEnabled = SaveVtt.IsEnabled = hasText;
        SaveBatch.IsEnabled = !Busy && jobs.Any(j => j.Stage == Stage.Complete && j.Cues.Count > 0);
        ExportButton.IsEnabled = hasText || SaveBatch.IsEnabled;
        Failure.IsOpen = job?.Error != null;
        Failure.Message = job?.Error ?? "";
        EmptyTranscript.Visibility = hasText || job?.Error != null ? Visibility.Collapsed : Visibility.Visible;
        (EmptyTitle.Text, EmptyHint.Text) = job?.Stage switch
        {
            Stage.Complete => ("No speech detected", "Try another language or model."),
            Stage.Running => ("Listening for speech…", "The first segment will appear here shortly."),
            Stage.Stopped => ("Transcription stopped", "Start again to transcribe this file from the beginning."),
            Stage.Waiting => ("Waiting to transcribe", Busy ? "This file is in the queue." : "Choose a model and select Transcribe to begin."),
            _ => ("No transcript yet", "Text will appear here as each file is transcribed.")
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
        if (first != null) Queue.SelectedItem = first;
        Refresh();
        Summary();
        if (skipped > 0) StatusLabel.Text = $"Skipped {skipped} duplicate or unsupported item(s)";
    }

    private async void AddFiles(object sender, RoutedEventArgs e)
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
        if (((Button)sender).DataContext is not Job job || !job.CanRemove) return;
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

    private async Task<Transcriber> LoadEngineAsync(Model model, Device device, string? language, bool speakers, CancellationTokenSource source)
    {
        var token = source.Token;
        IProgress<string> status = new Progress<string>(message =>
        {
            if (batch == source && current == null && !token.IsCancellationRequested) StatusLabel.Text = message;
        });
        await Task.Run(async () =>
        {
            await model.EnsureAsync(status.Report, token);
            if (speakers) await Speech.Model.Speakers.EnsureAsync(status.Report, token);
        }, token);
        RefreshModels();
        StatusLabel.Text = $"Loading {model.Name}…";
        return await Task.Run(() => new Transcriber(model, device, language, speakers), token);
    }

    private async Task ProcessAudioAsync(Transcriber engine, Job job, IAsyncEnumerable<AudioWindow> audio, CancellationTokenSource source)
    {
        var dispatcher = DispatcherQueue;
        await Task.Run(() => engine.RunAsync(audio,
            cue => dispatcher.TryEnqueue(() =>
            {
                if (closing || batch != source) return;
                job.Cues.Add(cue);
                SaveHistory(job, checkpoint: true);
                if (Selected != job) return;
                ShowSelected();
                Lines.ScrollIntoView(cue);
            }),
            elapsed => dispatcher.TryEnqueue(() =>
            {
                if (!closing && job.Stage == Stage.Running)
                    job.Update(Stage.Running, $"{(live ? "Recording" : "Transcribing")} · {elapsed:hh\\:mm\\:ss}");
            }), source.Token), source.Token);
        source.Token.ThrowIfCancellationRequested();
    }

    private async void RunOrStop(object sender, RoutedEventArgs e)
    {
        if (download != null || live) return;
        if (batch != null)
        {
            batch.Cancel();
            StatusLabel.Text = "Stopping…";
            Refresh();
            return;
        }

        var model = Model;
        bool speakers = IdentifySpeakers.IsChecked == true;
        saveWarning = null;
        var language = SelectedLanguage.Code;
        var device = (Device)DevicePicker.SelectedItem;
        var work = jobs.Where(j => j.Stage != Stage.Complete).ToArray();
        using var source = new CancellationTokenSource();
        var token = source.Token;
        batch = source;
        Refresh();
        try
        {
            using var engine = await LoadEngineAsync(model, device, language, speakers, source);
            int i = 0;
            foreach (var job in work)
            {
                token.ThrowIfCancellationRequested();
                if (!jobs.Contains(job)) continue;
                current = job;
                if (job.Cues.Count > 0) job.Id = Guid.NewGuid();
                job.Engine = model.Name;
                job.Cues.Clear();
                job.Update(Stage.Running, "Transcribing…");
                Queue.SelectedItem = job;
                Queue.ScrollIntoView(job);
                ShowSelected();
                StatusLabel.Text = $"File {++i} of {work.Length}  ·  {job.Name}";
                try
                {
                    await ProcessAudioAsync(engine, job, Media.DecodeAsync(job.Path, token), source);
                    await FinishJobAsync(job);
                }
                catch (Exception ex) when (!token.IsCancellationRequested)
                {
                    job.Update(Stage.Failed, "Failed · Select for details", ex.Message);
                    SaveHistory(job);
                }
                current = null;
                ShowSelected();
            }
            var failures = jobs.Count(j => j.Stage == Stage.Failed);
            StatusLabel.Text = saveWarning ?? ($"{work.Count(j => j.Stage == Stage.Complete)} complete" + (failures > 0 ? $"  ·  {failures} failed" : ""));
        }
        catch (Exception) when (token.IsCancellationRequested)
        {
            current?.Update(Stage.Stopped, "Stopped");
            if (current != null && !closing) SaveHistory(current);
            StatusLabel.Text = "Stopped · Unfinished files will restart on the next run";
        }
        catch (Exception ex)
        {
            current?.Update(Stage.Failed, "Failed", ex.Message);
            StatusLabel.Text = "Couldn’t start transcription";
            await ShowError(ex);
        }
        finally
        {
            current = null;
            batch = null;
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
            if (!Busy) StatusLabel.Text = "Transcript copied";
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
            var picker = new FileSavePicker { SuggestedFileName = Path.GetFileNameWithoutExtension(job.Name) };
            InitializeWithWindow.Initialize(picker, Handle);
            picker.FileTypeChoices.Add(item.Text, new[] { extension });
            var file = await picker.PickSaveFileAsync();
            if (file == null) return;
            await FileIO.WriteTextAsync(file, Transcript.Render(job.Cues, extension));
            if (!Busy) StatusLabel.Text = $"Saved {file.Name}";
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
            StatusLabel.Text = $"Exported {results.Length} transcript(s) to {folder.Name}";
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
            XamlRoot = Root.XamlRoot, Title = "Whisper Studio", Content = ex.Message, CloseButtonText = "Close"
        };
        await dialog.ShowAsync();
#endif
    }
}
