#if SMOKE_TEST
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private async Task TestVersionsAsync()
    {
        Sidebar.SelectedItem = Sidebar.SettingsItem;
        await Task.Delay(350);
        var saved = updatePreferences;
        try
        {
            Prereleases.IsOn = !saved.Prereleases;
            await Task.Delay(150);
            if (ReadLocal(UpdatePreferences, new UpdatePreferencesData()).Prereleases == saved.Prereleases) throw new Exception("Prerelease choice was not saved.");
            loadVersions = _ => Task.FromResult<PublishedVersion[]>([
                new(Velopack.SemanticVersion.Parse("99.0.0"), "v99", false, DateTimeOffset.Now, "", "https://example.com", true),
                new(Velopack.SemanticVersion.Parse("1.1.0-beta.1"), "v1.1-beta", true, DateTimeOffset.Now, "## 42", "https://example.com", true),
                new(Velopack.SemanticVersion.Parse("0.1.0"), "v0.1", false, DateTimeOffset.Now, "", "https://example.com", false)]);
            ChooseVersionClick(this, null!);
            for (int i = 0; i < 80 && !OpenElements().OfType<ContentDialog>().Any(); i++) await Task.Delay(60);
            var dialog = OpenElements().OfType<ContentDialog>().Single();
            await Task.Delay(300);
            var list = ChildrenOf(dialog).OfType<ListView>().Single();
            if (list.Items.Count != 2 || !((string)list.Items[0]).Contains("1.1.0-beta.1") || !((string)list.Items[0]).Contains(U("Prerelease")))
                throw new Exception("The version list must hold earlier versions only.");
            if (Prereleases.IsEnabled || CheckUpdatesButton.IsEnabled) throw new Exception("Updates were not locked while choosing.");
            await Capture("versions", dialog);
            list.SelectedIndex = 1;
            await Task.Delay(150);
            if (dialog.PrimaryButtonText != U("OpenGitHub")) throw new Exception("A version without a feed must open GitHub.");
            dialog.Hide();
            await Task.Delay(450);
            if (!Prereleases.IsEnabled || restoring != null) throw new Exception("Updates stayed locked.");
            loadVersions = _ => throw new HttpRequestException("Test");
            ChooseVersionClick(this, null!);
            await Task.Delay(200);
            if (!UpdateStatus.Text.Contains(U("VersionsFailed"))) throw new Exception("GitHub failure was not explained.");
            UpdatesCard.StartBringIntoView();
            await Capture("updates");
        }
        finally
        {
            Prereleases.IsOn = saved.Prereleases;
            loadVersions = ReleaseCatalog.ListAsync;
        }
    }

    // Shows one real Windows notification and removes it again.
    private async Task TestNotificationsAsync()
    {
        var before = preferences;
        var manager = Microsoft.Windows.AppNotifications.AppNotificationManager.Default;
        try
        {
            preferences = preferences with { FileAlerts = true };
            RegisterAlerts();
            if (!registered) throw new Exception("Notifications could not register. " + StatusLabel.Text);
            Notify("Whisper Studio", "Test");
            int shown = 0;
            for (int i = 0; i < 30 && shown == 0; i++)
            {
                await Task.Delay(100);
                shown = (await manager.GetAllAsync()).Count;
            }
            if (shown == 0) throw new Exception($"Notification was not delivered ({manager.Setting}).");
            File.AppendAllText("artifacts/smoke.log", $"Notifications {manager.Setting} PASS\n");
        }
        finally
        {
            preferences = before;
            await manager.RemoveAllAsync();
            UnregisterAlerts();
            manager.UnregisterAll();
        }
    }

    private async Task TestStudioAsync()
    {
        void Log(string s) => File.AppendAllText("artifacts/smoke.log", s + "\n");
        ClearQueue(this, null!);
        await Capture("studio-start");
        await TestVersionsAsync();
        Sidebar.SelectedItem = ModelsItem;
        await Task.Delay(350);
        if (suggestion == null || string.IsNullOrEmpty(HardwareName.Text)) throw new Exception("Hardware detection failed.");
        Log(HardwareName.Text);
        AdvancedSwitch.IsOn = true;
        await Capture("studio-models");
        if (!advanced) throw new Exception("Advanced mode failed.");
        AdvancedSwitch.IsOn = false;
        Sidebar.SelectedItem = TranscribeItem;
        var model = Speech.Model.All[0];
        SetModelChoices(model);
        SelectLanguage(Language.Whisper.First(l => l.Code == "en"));
        IdentifySpeakers.IsChecked = false;
        export = new();
        var wav = Path.GetFullPath("artifacts/jfk.wav");
        AddPaths([wav, Path.GetFullPath("artifacts/test.mp4")]);
        var job = jobs.First();
        var run = RunJobsAsync(jobs.ToArray());
        for (int i = 0; i < 300 && PauseButton.Visibility == Visibility.Collapsed && Busy; i++) await Task.Delay(10);
        if (!Busy || batchTotal != 2 || PauseButton.Visibility != Visibility.Visible) throw new Exception("No batch controls.");
        TogglePause(this, null!);
        await Capture("studio-paused");
        if (pauseGate == null || !Busy) throw new Exception("Pause failed.");
        TogglePause(this, null!);
        await run;
        if (jobs.Any(j => j.Cues.Count == 0 || j.Stage != Stage.Complete)) throw new Exception("Batch could not resume.");
        Queue.SelectedItem = job;
        for (int i = 0; i < 70 && waveDuration == 0; i++) await Task.Delay(80);
        if (waveDuration <= 0 || Peaks.Data == null || !peaks.Any(v => v > 0)) throw new Exception("No waveform.");
        waveStart = .12; waveEnd = .45; DrawRange();
        if (!UseRange.IsEnabled) throw new Exception("No range action.");
        HighlightPlaying(job, job.Cues[0].Start);
        if (highlighted == null || playingLength >= highlighted.Text.Length) throw new Exception("Playback highlighted a segment instead of a word.");
        TimedWord[] timed = [new("one", TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), 1), new("two", TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(5), 1)];
        if (SpokenRange("one two", timed, TimeSpan.Zero) != (0, 3) || SpokenRange("one two", timed, TimeSpan.FromSeconds(3)) != (0, 3) ||
            SpokenRange("one two", timed, TimeSpan.FromSeconds(4)) != (4, 3) || SpokenRange("one two", timed, TimeSpan.FromSeconds(9)) != (4, 3) ||
            SpokenRange("one two", null, TimeSpan.Zero) != (0, 7)) throw new Exception("Word lookup failed.");
        await Capture("studio-review");
        var original = job.Cues.First();
        if (CueAt(job.Cues, original.Start) != 0) throw new Exception("Cue lookup failed");
        ApplyEdit(job, original, "Updated", "Paul", false);
        var version = ReadLocal<SavedTranscript?>(Versions(job.Id).First(), null)!;
        RestoreVersion(job, version);
        SaveChanges(job);
        if (job.Cues[0].Text != original.Text || Versions(job.Id).Length < 2) throw new Exception("Version restore failed.");
        var refs = ReadEvidence("{\"items\":[{\"id\":0,\"text\":\"Topic\"},{\"id\":99,\"text\":\"Bad\"}]}", [original]);
        if (refs.Single().At != original.Start) throw new Exception("Evidence check failed.");
        job.Translation = "Test";
        PresentResult(job, 1);
        await Task.Delay(180);
        if (ResultText.Text != "Test" || ResultPane.Visibility != Visibility.Visible) throw new Exception("Translation not shown.");
        job.Summary = "## Summary\n\nTest";
        PresentResult(job, 2);
        await Task.Delay(180);
        if (ResultMarkdown.Content == null) throw new Exception("Summary not shown.");
        ReviewTabs.SelectedItem = ReviewTabs.Items[0];
        var absent = Speech.Model.All.First(m => !m.Cached);
        var broken = new Job(wav) { Options = new(ModelPath: absent.RemotePath) };
        jobs.Add(broken);
        broken.Update(Stage.Failed, "Test");
        Queue.SelectedItem = broken;
        await Task.Delay(180);
        if (!Failure.IsOpen || !((string)FixModels.Content).Contains(absent.GroupName) || !RetryFile.IsEnabled ||
            RetryCpu.Visibility != Visibility.Visible) throw new Exception("Error actions are missing.");
        await Capture("studio-error");
        broken.Options = new();
        ShowSelected();
        if ((string)FixModels.Content != U("Models")) throw new Exception("Download offered for an installed model.");
        using var engine = new Transcriber(model, (Device)DevicePicker.SelectedItem, "en");
        double speed = await MeasureSpeed(engine, wav, default);
        if (!double.IsFinite(speed) || speed <= 0) throw new Exception("No benchmark.");
        Log($"Version restore, references, waveform, tabs, batch pause and benchmark {speed:0.0}x PASS");
    }
}
#endif
