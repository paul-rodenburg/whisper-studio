using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.AppNotifications;
using Microsoft.Windows.AppNotifications.Builder;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private volatile TaskCompletionSource? pauseGate;
    private readonly Stopwatch batchTime = new();
    private Stopwatch? fileTime;
    private int batchTotal, batchIndex;
    private bool registered;
    private string positionText = "";
    private void TogglePause(object sender, RoutedEventArgs args)
    {
        if (batch == null || batch.IsCancellationRequested) return;
        if (pauseGate == null)
        {
            pauseGate = new(TaskCreationOptions.RunContinuationsAsynchronously);
            PauseButton.Content = U("Resume");
            batchTime.Stop();
            fileTime?.Stop();
            StatusLabel.Text = U("Paused") + " · " + positionText;
        }
        else
        {
            batchTime.Start();
            fileTime?.Start();
            ResumeWork();
            StatusLabel.Text = L.Transcribing + " · " + positionText;
        }
    }

    private void ResumeWork()
    {
        var gate = pauseGate;
        pauseGate = null;
        gate?.TrySetResult();
        if (!closing) PauseButton.Content = U("Pause");
    }
    private async Task WaitIfPaused(CancellationToken token)
    {
        while (pauseGate is { } gate) await gate.Task.WaitAsync(token);
        token.ThrowIfCancellationRequested();
    }

    private async IAsyncEnumerable<AudioWindow> Pausable(IAsyncEnumerable<AudioWindow> windows, Job job,
        [EnumeratorCancellation] CancellationToken token)
    {
        var dispatcher = DispatcherQueue;
        await WaitIfPaused(token);
        bool first = true;
        await foreach (var window in windows.WithCancellation(token))
        {
            await WaitIfPaused(token);
            if (first)
            {
                first = false;
                dispatcher.TryEnqueue(() =>
                {
                    if (current == job && !closing && pauseGate == null) StatusLabel.Text = $"{L.Transcribing} · {positionText}";
                });
            }
            yield return window;
            await WaitIfPaused(token);
        }
    }

    // Each queue entry contributes one share. Within the current file use elapsed media time.
    private void BatchStatus(double fraction)
    {
        if (batchTotal <= 1) return;
        double done = Math.Clamp((batchIndex - 1 + fraction) / batchTotal, 0, 1);
        BatchProgress.Value = done * 100;
        string time = L.EstimatingFinish;
        if (done > 0 && pauseGate == null)
        {
            var seconds = batchTime.Elapsed.TotalSeconds * (1 - done) / done;
            time = FormatFinishEstimate(done, DateTime.Now.AddSeconds(Math.Min(seconds, 31536000)));
        }
        BatchLabel.Text = $"{L.FileQueue} · {batchIndex}/{batchTotal} · {time}";
    }

    private async void RetryFailed(object sender, RoutedEventArgs args)
    {
        if (Busy || Selected is not Job job || download != null) return;
        var previous = DevicePicker.SelectedItem;
        try
        {
            if (ReferenceEquals(sender, RetryCpu)) DevicePicker.SelectedItem = Device.Available.First(d => !d.IsGpu);
            if (job.Stage == Stage.Complete && job.Error != null)
            {
                using var source = new CancellationTokenSource();
                batch = source;
                Refresh();
                try { await FinishJobAsync(job); }
                finally { batch = null; if (!closing) Refresh(); }
            }
            else await RunOneAsync(job);
        }
        catch (Exception ex) { await ShowError(ex); }
        finally { if (!closing) DevicePicker.SelectedItem = previous; }
    }

    private void NotifyChanged(object sender, RoutedEventArgs args)
    {
        SavePreferences(preferences with { FileAlerts = FileNotify.IsChecked == true, BatchAlerts = BatchNotify.IsChecked == true });
        if (preferences.FileAlerts || preferences.BatchAlerts) RegisterAlerts();
        else UnregisterAlerts();
    }

    private void RegisterAlerts()
    {
#if SMOKE_TEST
        if (!Environment.GetCommandLineArgs().Contains("--notify-only")) return;
#endif
        if (registered || !(preferences.FileAlerts || preferences.BatchAlerts)) return;
        try
        {
            var manager = AppNotificationManager.Default;
            manager.NotificationInvoked += NotificationInvoked;
            try { manager.Register(); registered = true; }
            catch { manager.NotificationInvoked -= NotificationInvoked; throw; }
        }
        catch (Exception ex) { StatusLabel.Text = ex.Message; }
    }

    private void NotificationInvoked(AppNotificationManager sender, AppNotificationActivatedEventArgs args) =>
        DispatcherQueue.TryEnqueue(() => { if (!closing) { Sidebar.SelectedItem = TranscribeItem; Activate(); } });

    private void UnregisterAlerts()
    {
        if (!registered) return;
        try
        {
            AppNotificationManager.Default.NotificationInvoked -= NotificationInvoked;
            AppNotificationManager.Default.Unregister();
        }
        catch (Exception ex) { Debug.WriteLine(ex.Message); }
        registered = false;
    }

    private void Notify(string title, string detail)
    {
        if (!registered || closing) return;
        try { AppNotificationManager.Default.Show(new AppNotificationBuilder().AddText(title).AddText(detail).BuildNotification()); }
        catch (Exception ex) { Debug.WriteLine(ex.Message); }
    }
}
