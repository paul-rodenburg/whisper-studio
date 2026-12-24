#if SMOKE_TEST
using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Graphics.Imaging;
using Windows.System;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private async Task Capture(string name, Microsoft.UI.Xaml.FrameworkElement? element = null)
    {
        await Task.Delay(350);
        var target = new RenderTargetBitmap();
        if (element == null) await target.RenderAsync(Root, 1140, 0);
        else await target.RenderAsync(element);
        var buffer = await target.GetPixelsAsync();
        using var output = File.Create($"artifacts/{name}.png").AsRandomAccessStream();
        var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output);
        encoder.SetPixelData(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
            (uint)target.PixelWidth, (uint)target.PixelHeight, 96, 96, buffer.ToArray());
        await encoder.FlushAsync();
    }

    private async Task TestLanguageSearchAsync()
    {
        ModelPicker.SelectedIndex = 0;
        LanguagePanel.Background = Root.Background;
        await Capture("language-picker");
        LanguageMenu.ShowAt(LanguagePicker);
        await Task.Delay(500);
        if (LanguageResults.Items.Count != Language.Whisper.Length ||
            LanguageSearch.FocusState == Microsoft.UI.Xaml.FocusState.Unfocused)
            throw new Exception("Search box was not ready on opening.");
        await Capture("language-list", LanguagePanel);
        LanguageSearch.Text = " dutCH ";
        await Task.Delay(150);
        if (LanguageResults.Items.Count != 1 || (LanguageResults.SelectedItem as Language)?.Code != "nl")
            throw new Exception("Case-insensitive language search failed.");
        await Capture("language-search", LanguagePanel);
        HandleLanguageKey(VirtualKey.Enter);
        await Task.Delay(400);
        if (whisperLanguage.Code != "nl" || LanguageLabel.Text != "Dutch") throw new Exception("Enter failed.");
        LanguageMenu.ShowAt(LanguagePicker);
        await Task.Delay(500);
        if (LanguageSearch.Text.Length > 0 || (LanguageResults.SelectedItem as Language) != whisperLanguage)
            throw new Exception("Reopening did not restore the full list and selected language.");
        LanguageSearch.Text = "zzzzzz";
        await Task.Delay(150);
        HandleLanguageKey(VirtualKey.Enter);
        if (LanguageResults.Items.Count != 0 || !LanguageMenu.IsOpen || whisperLanguage.Code != "nl")
            throw new Exception("Empty search changed selection.");
        LanguageSearch.Text = "EN";
        await Task.Delay(150);
        if ((LanguageResults.SelectedItem as Language)?.Code != "en") throw new Exception("Language code search failed.");
        HandleLanguageKey(VirtualKey.Down);
        if (LanguageResults.SelectedIndex != 1) throw new Exception("Arrow navigation failed.");
        HandleLanguageKey(VirtualKey.Up);
        HandleLanguageKey(VirtualKey.Escape);
        await Task.Delay(400);
        if (LanguageMenu.IsOpen || whisperLanguage.Code != "nl") throw new Exception("Escape changed selection.");
        ModelPicker.SelectedItem = Speech.Model.All.First(m => m.Family == ModelFamily.Cohere);
        LanguageMenu.ShowAt(LanguagePicker);
        await Task.Delay(500);
        if (LanguageResults.Items.Count != 15 || SelectedLanguage.Code != null ||
            Language.Search("Swedish", Language.Cohere).Length != 0)
            throw new Exception("Cohere languages were not filtered.");
        SelectLanguage(Language.Cohere.First(l => l.Code == "fr"));
        await Task.Delay(350);
        ModelPicker.SelectedItem = Speech.Model.All.First(m => m.IsParakeet);
        if (LanguagePicker.IsEnabled || LanguageLabel.Text != Language.Parakeet[0].Name)
            throw new Exception("Parakeet language mode changed.");
        ModelPicker.SelectedIndex = 0;
        if (LanguageLabel.Text != "Dutch") throw new Exception("Whisper selection was lost.");
        SelectLanguage(Language.Whisper[0]);
        File.AppendAllText("artifacts/smoke.log", "Language search PASS\n");
    }

    private async Task TestSidebarAsync()
    {
        Sidebar.SelectedItem = Sidebar.SettingsItem;
        WhisperSection.IsExpanded = ParakeetSection.IsExpanded = false;
        CohereSection.IsExpanded = true;
        await Capture("cohere-settings");
        if (!CohereSection.IsExpanded || WhisperSection.IsExpanded || ParakeetSection.IsExpanded)
            throw new Exception("Independent expanders failed.");
        CohereSection.IsExpanded = false;
        await Task.Delay(350);
        if (CohereSection.IsExpanded) throw new Exception("Cohere did not collapse.");
        WhisperSection.IsExpanded = ParakeetSection.IsExpanded = CohereSection.IsExpanded = SpeakerSection.IsExpanded = true;
        await Task.Delay(350);
        foreach (bool open in new[] { true, false, true })
        {
            Sidebar.IsPaneOpen = open;
            await Capture(open ? "settings" : "settings-compact");
            if (Sidebar.IsPaneOpen != open || SettingsPane.Visibility != Microsoft.UI.Xaml.Visibility.Visible)
                throw new Exception("Sidebar did not switch display mode in Settings.");
            foreach (var row in modelRows)
            {
                var left = row.TransformToVisual(SettingsPane).TransformPoint(default).X;
                var right = SettingsPane.ActualWidth - left - row.ActualWidth;
                File.AppendAllText("artifacts/smoke.log", $"Pane open={open}, left={left:F1}, right={right:F1}\n");
                if (left < 0 || right < 0 || row.ActualWidth <= 0 || Math.Abs(left - right) > 2)
                    throw new Exception("Settings model actions are off screen or misaligned.");
            }
        }
    }

    private async Task TestSettingsAsync()
    {
        await TestSidebarAsync();
        if (SettingsPane.Visibility != Microsoft.UI.Xaml.Visibility.Visible || WhisperRows.Children.Count != 3 ||
            ParakeetRows.Children.Count != 1 || CohereRows.Children.Count != 1)
            throw new Exception("Sidebar or model grouping failed");

        var parakeet = Speech.Model.All.First(m => m.IsParakeet);
        if (parakeet.Cached)
        {
            ModelAction(parakeet);
            if (Model != parakeet || ReadSelection() != parakeet || LanguagePicker.IsEnabled)
                throw new Exception("Saved model selection failed.");
        }
        var testDirectory = Directory.CreateTempSubdirectory("WhisperModelTest-");
        var testModel = Speech.Model.All[0] with { CacheDirectory = testDirectory.FullName };
        try
        {
            var task = DownloadAsync(testModel);
            ModelAction(testModel);
            await task;
            if (download != null || testDirectory.GetFiles().Length > 0)
                throw new Exception("Cancelled download left files behind.");
            await DownloadAsync(testModel);
            if (!testModel.Cached) throw new Exception("Model download failed.");
            RemoveModel(testModel);
            if (testModel.Cached) throw new Exception("Model removal failed.");
        }
        finally
        {
            if (File.Exists(testModel.LocalPath)) File.Delete(testModel.LocalPath);
            testDirectory.Delete();
        }
        Sidebar.SelectedItem = TranscribeItem;
        ModelPicker.SelectedIndex = 0;
        if (ReadSelection() != Model || Workspace.Visibility != Microsoft.UI.Xaml.Visibility.Visible)
            throw new Exception("Returning to Transcribe failed.");
        File.AppendAllText("artifacts/smoke.log", "Settings PASS\n");
    }

    private static async IAsyncEnumerable<byte[]> SpeechPackets()
    {
        using var sample = new NAudio.Wave.WaveFileReader("artifacts/jfk.wav");
        var buffer = new byte[3200];
        int count;
        while ((count = await sample.ReadAsync(buffer)) > 0) yield return buffer[..count];
    }

    private async Task TestReviewAsync()
    {
        var target = Path.Combine(dataFolder, "Exports", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(target);
        export = new(target, 1, true);
        SyncOptions();
        IdentifySpeakers.IsChecked = true;
        ModelPicker.SelectedItem = Speech.Model.All.First(m => m.Family == ModelFamily.Cohere);
        SelectLanguage(Language.Cohere.First(l => l.Code == "en"));
        AddPaths([Path.GetFullPath("artifacts/jfk.wav"), Path.GetFullPath("artifacts/test.mp4")]);
        RunOrStop(this, null!);
        while (Busy) await Task.Delay(80);
        if (Directory.GetFiles(target, "*.srt").Length != 2 || !jobs.All(j => j.Stage == Stage.Complete))
            throw new Exception("Batch export failed. " + string.Join(", ", jobs.Select(j => j.Error)));
        var job = jobs.Last();
        Queue.SelectedItem = job;
        await Task.Delay(750);
        await Capture("review");
        if (job.Cues.Count < 2 || !job.Cues[0].HasSpeaker) throw new Exception("Diarization missing.");
        if (player.Source == null || player.PlaybackSession.NaturalDuration < TimeSpan.FromSeconds(20))
            throw new Exception("Player failed to open test media. " + PlayerError.Text);
        player.IsMuted = true;
        SeekCue(new Microsoft.UI.Xaml.Controls.Button { DataContext = job.Cues[1] }, null!);
        await Task.Delay(250);
        player.Pause();
        if (Math.Abs((player.PlaybackSession.Position - job.Cues[1].Start).TotalSeconds) > 1.5)
            throw new Exception("Player failed to seek.");
        ApplyEdit(job, job.Cues[0], "Test sample, test sample.", "Alex", true);
        ToggleFind(this, null!);
        Query.Text = "sample";
        Replacement.Text = "recording";
        await Task.Delay(120);
        if (matches.Count != 2) throw new Exception("Search failed.");
        await Capture("review-search");
        if (highlighted == null) throw new Exception("Match was not highlighted.");
        ReplaceOne(this, null!);
        ReplaceAll(this, null!);
        ClearQueue(this, null!);
        Sidebar.SelectedItem = HistoryItem;
        await Capture("history");
        var entry = history.Single(h => h.Id == job.Id);
        Restore(entry);
        if (Selected?.Cues[0].DisplayText != "Alex: Test recording, test recording." ||
            Selected.Cues.Any(c => c.Speaker == "Speaker 1")) throw new Exception("History edit failed.");
        File.AppendAllText("artifacts/smoke.log", "Playback, history, editing and automatic export PASS\n");
        ClearQueue(this, null!);
        export = new();
        SyncOptions();
        var windows = Microphone.Frame(SpeechPackets(), default);
        var cues = new List<Cue>();
        await Task.Run(async () =>
        {
            using var engine = new Transcriber(Speech.Model.All[0], Device.Available.First(), "en");
            await engine.RunAsync(windows, cues.Add, _ => { }, default);
        });
        if (cues.Count < 2 || cues[^1].End < TimeSpan.FromSeconds(9))
            throw new Exception("Live input windows failed.");
        IdentifySpeakers.IsChecked = false;
        File.AppendAllText("artifacts/smoke.log", "Live PCM input PASS\n");
    }

    private async Task SmokeTestAsync()
    {
        try
        {
            Root.Background = (Microsoft.UI.Xaml.Media.Brush)App.Current.Resources["ApplicationPageBackgroundThemeBrush"];
            File.WriteAllText("artifacts/smoke.log", "");
            if (Environment.GetCommandLineArgs().Contains("--close-only"))
            {
                AddPaths([Path.GetFullPath("artifacts/test.mp4")]);
                await Task.Delay(750);
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--review-only"))
            {
                await Capture("empty");
                await TestReviewAsync();
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--sidebar-only"))
            {
                await TestSidebarAsync();
                File.AppendAllText("artifacts/smoke.log", "Sidebar PASS\n");
                return;
            }
            await TestLanguageSearchAsync();
            if (Environment.GetCommandLineArgs().Contains("--languages-only")) return;
            await Capture("empty");
            await TestSettingsAsync();
            foreach (var index in Speech.Model.All.GroupBy(m => m.Family).Select(g => Array.IndexOf(Speech.Model.All, g.First())))
            {
                ModelPicker.SelectedIndex = index;
                if (Model.Family == ModelFamily.Cohere)
                {
                    if (SelectedLanguage.Code != "fr") throw new Exception("Lost the Cohere language selection.");
                    SelectLanguage(Language.Cohere[0]);
                }
                if (LanguagePicker.IsEnabled == Model.IsParakeet) throw new Exception("Language selection state incorrect");
                AddPaths(new[] { "jfk.wav", "missing.wav", "test.mp4", "test.mp4" }.Select(p => Path.GetFullPath("artifacts/" + p)));
                if (jobs.Count != 3 || !RunButton.IsEnabled) throw new Exception("Failed to prepare queue");
                RunOrStop(this, null!);
                while (Busy) await Task.Delay(80);
                Queue.SelectedIndex = 2;
                await Capture($"batch{index}");
                foreach (var job in jobs) File.AppendAllText("artifacts/smoke.log", $"{Model} {job.Name} {job.Status} {job.Cues.Count} {job.Error}\n");
                if (!new[]{ jobs[0], jobs[2] }.All(j => j.Stage == Stage.Complete && j.Cues.Count > 0) || jobs[1].Stage != Stage.Failed
                     || !CopyButton.IsEnabled || !SaveBatch.IsEnabled || !SaveText.IsEnabled)
                    throw new Exception("Unexpected batch state");
                ClearQueue(this, null!);
            }
            AddPaths([Path.GetFullPath("artifacts/test.mp4")]);
            RunOrStop(this, null!);
            while (Busy && current == null) await Task.Delay(10);
            if (!Busy) throw new Exception("Test missed the active file");
            RunOrStop(this, null!);
            while (Busy) await Task.Delay(50);
            if (jobs[0].Stage != Stage.Stopped || !RunButton.IsEnabled) throw new Exception("Cannot restart after cancellation");
            File.AppendAllText("artifacts/smoke.log", "PASS\n");
        }
        catch (Exception ex) { File.AppendAllText("artifacts/smoke.log", ex.ToString()); }
        finally { if (!closing) Close(); }
    }
}
#endif
