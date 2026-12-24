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
        RecordText.Text = live ? (finishingRecording ? "Finishing…" : microphone == null ? "Cancel" : "Stop recording") : "Record";
        RecordIcon.Glyph = live ? "\uE71A" : "\uE720";
        if (live) RecordIcon.Foreground = new Microsoft.UI.Xaml.Media.SolidColorBrush(Microsoft.UI.Colors.IndianRed);
        else RecordIcon.ClearValue(Microsoft.UI.Xaml.Controls.IconElement.ForegroundProperty);
        IdentifySpeakers.IsEnabled = !Busy && download == null;
        if (live) { RunButton.IsEnabled = false; RunText.Text = "Transcribe"; RunIcon.Glyph = "\uE768"; }
        HistoryItem.IsEnabled = !live;
        if (Sidebar.SettingsItem is Microsoft.UI.Xaml.Controls.NavigationViewItem settings) settings.IsEnabled = !live;
    }

    private void StopRecording()
    {
        if (finishingRecording) return;
        finishingRecording = true;
        if (microphone == null) batch?.Cancel();
        else microphone.Stop();
        StatusLabel.Text = "Finishing the recording…";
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
            StatusLabel.Text = $"Recording · {microphone.Elapsed:hh\\:mm\\:ss} · Saving audio on this PC";
        };
        try
        {
            using var engine = await LoadEngineAsync(model, device, language, speakers, source);
            token.ThrowIfCancellationRequested();
            Directory.CreateDirectory(Recordings);
            var path = Path.Combine(Recordings, $"Recording {DateTime.Now:yyyy-MM-dd HH-mm-ss-fff}.wav");
            var job = new Job(path) { Recording = true, Engine = model.Name };
            using (var mic = new Microphone(path))
            {
                microphone = mic;
                mic.Start();
                jobs.Add(job);
                current = job;
                job.Update(Stage.Running, "Recording…");
                Queue.SelectedItem = job;
                Queue.ScrollIntoView(job);
                StatusLabel.Text = "Recording · Saving audio on this PC";
                timer.Start();
                Refresh();
                await ProcessAudioAsync(engine, job, mic.Windows(token), source);
                timer.Stop();
            }
            microphone = null;
            await FinishJobAsync(job);
            StatusLabel.Text = saveWarning ?? "Recording saved to History";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            StatusLabel.Text = "Recording cancelled";
        }
        catch (Exception ex)
        {
            current?.Update(Stage.Failed, "Recording failed", ex.Message);
            if (current != null) SaveHistory(current);
            StatusLabel.Text = "Recording failed";
            if (!closeAfterRecording) await ShowError(ex);
        }
        finally
        {
            timer.Stop();
            microphone = null;
            current = null;
            live = finishingRecording = false;
            batch = null;
            Refresh();
            if (closeAfterRecording) Close();
        }
    }
}
