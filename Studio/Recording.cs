using Microsoft.UI.Xaml;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private Microphone? microphone;
    private bool live;
    private bool finishingRecording;
    private bool closeAfterRecording;

    private void RecordingControls()
    {
        RecordButton.IsEnabled = live ? !finishingRecording : !Busy && download == null && DevicePicker.SelectedItem != null;
        RecordText.Text = live ? (finishingRecording ? L.Finish : microphone == null ? L.Cancel : L.StopRecording) : L.Record;
        RecordIcon.Glyph = live ? "\uE71A" : "\uE720";
        if (live) RecordIcon.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.IndianRed);
        else RecordIcon.ClearValue(Microsoft.UI.Xaml.Controls.IconElement.ForegroundProperty);
        IdentifySpeakers.IsEnabled = !Busy && download == null;
        if (live) { RunButton.IsEnabled = false; RunText.Text = L.Transcribe; RunIcon.Glyph = "\uE768"; }
        HistoryItem.IsEnabled = !live;
        if (Sidebar.SettingsItem is Microsoft.UI.Xaml.Controls.NavigationViewItem settings) settings.IsEnabled = !live;
    }

    private void StopRecording()
    {
        if (finishingRecording) return;
        finishingRecording = true;
        if (microphone == null) batch?.Cancel();
        else microphone.Stop();
        StatusLabel.Text = L.Finish;
        RecordingControls();
    }

    private async void RecordClick(object sender, RoutedEventArgs args)
    {
        if (live) { StopRecording(); return; }
        if (Busy || download != null) return;
        player.Pause();
        var model = Model;
        var device = (Device)DevicePicker.SelectedItem;
        string? language = SelectedLanguage.Code;
        bool speakers = IdentifySpeakers.IsChecked == true;
        using var source = new CancellationTokenSource();
        var token = source.Token;
        live = true;
        batch = source;
        saveWarning = null;
        Refresh();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        timer.Tick += (_, _) =>
        {
            if (microphone == null || finishingRecording) return;
            StatusLabel.Text = $"{L.Recording} · {microphone.Elapsed:hh\\:mm\\:ss} · {L.RecordingLocal}";
        };
        try
        {
            using var engine = await LoadEngineAsync(model, device, language, speakers, source);
            token.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Recordings);
            var path = Path.Combine(Recordings, $"{L.Recording} {DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}.wav");
            var job = new Job(path) { Recording = true, Engine = model.Name };
            using (var mic = new Microphone(path))
            {
                microphone = mic;
                mic.Start();
                jobs.Add(job);
                current = job;
                job.Update(Stage.Running);
                Queue.SelectedItem = job;
                Queue.ScrollIntoView(job);
                StatusLabel.Text = L.Recording + " · " + L.RecordingLocal;
                timer.Start();
                Refresh();
                await ProcessAudioAsync(engine, job, mic.Windows(token), source);
                timer.Stop();
            }
            microphone = null;
            await FinishJobAsync(job);
            StatusLabel.Text = saveWarning ?? L.RecordingSaved;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            StatusLabel.Text = L.RecordingCanceled;
        }
        catch (Exception ex)
        {
            current?.Update(Stage.Failed, ex.Message);
            if (current != null) SaveHistory(current);
            StatusLabel.Text = L.RecordingFailed;
            if (!closeAfterRecording) await ShowError(ex);
        }
        finally
        {
            timer.Stop();
            TranscriptionProgress.Visibility = Microsoft.UI.Xaml.Visibility.Collapsed;
            microphone = null;
            current = null;
            live = finishingRecording = false;
            batch = null;
            Refresh();
            if (closeAfterRecording) Close();
        }
    }
}
