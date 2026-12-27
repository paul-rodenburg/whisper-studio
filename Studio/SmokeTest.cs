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

    private async Task TestDeletionAsync()
    {
        var job = new Job(Path.GetFullPath("artifacts/test.mp4")) { Engine = "Test" };
        jobs.Add(job);
        job.Update(Stage.Running);
        Queue.SelectedItem = job;
        Refresh();
        StatusLabel.Text = L.Transcribing + "…";
        var first = new Cue(TimeSpan.Zero, TimeSpan.FromSeconds(3), "First part.", "Alex");
        var second = new Cue(first.End, TimeSpan.FromSeconds(6), "Here is the draft draft transcript.", "Lee");
        var third = new Cue(second.End, TimeSpan.FromSeconds(8), "A second speaker joins the conversation.", "Alex");
        job.Cues.Add(first);
        ShowSelected();
        SaveHistory(job);
        await Task.Delay(350);

        Microsoft.UI.Xaml.FrameworkElement Row(int row) =>
            (Microsoft.UI.Xaml.FrameworkElement)((Microsoft.UI.Xaml.Controls.ListViewItem)Lines.ContainerFromIndex(row)).ContentTemplateRoot;
        Microsoft.UI.Xaml.Controls.TextBlock Segment(int row) =>
            (Microsoft.UI.Xaml.Controls.TextBlock)Row(row).FindName("SegmentText");
        Microsoft.UI.Xaml.Controls.Button Trash(int row) =>
            (Microsoft.UI.Xaml.Controls.Button)Row(row).FindName("DeleteSegmentButton");
        void SelectWords(int row, int start, int end)
        {
            var text = Segment(row);
            var origin = text.Inlines[0].ContentStart;
            text.Select(origin.GetPositionAtOffset(start, Microsoft.UI.Xaml.Documents.LogicalDirection.Forward),
                        origin.GetPositionAtOffset(end, Microsoft.UI.Xaml.Documents.LogicalDirection.Forward));
            if (text.SelectedText != text.Text[start..end])
                throw new Exception($"Selection mismatch [{text.SelectedText}], origin={origin.Offset}, start={text.SelectionStart.Offset}");
        }

        DeleteSegment(Trash(0), null!);
        LoadHistory();
        if (job.Cues.Count != 0 || history.Single(h => h.Id == job.Id).Cues.Length != 0 ||
            CopyButton.IsEnabled || UndoButton.Visibility != Microsoft.UI.Xaml.Visibility.Visible)
            throw new Exception("Deleting last live segment failed.");
        job.Cues.Add(second);
        ShowSelected();
        UndoDeletion(this, null!);
        if (!job.Cues.SequenceEqual(new[]{first, second})) throw new Exception("Undo across incoming speech failed.");
        await Task.Delay(200);
        SelectWords(1, 18, 23);
        DeleteText(Segment(1), selectionOnly: true);
        if (job.Cues[1].Text != "Here is the draft transcript.") throw new Exception("Repeated word deletion failed.");
        await Task.Delay(180);
        SelectWords(1, 12, 18);
        DeleteSegment(Trash(1), null!);
        if (job.Cues[1] != second with { Text = "Here is the transcript." }) throw new Exception("Partial deletion lost metadata.");
        job.Cues.Add(third);
        ShowSelected();
        await Task.Delay(150);
        DeleteSegment(Trash(0), null!);
        await Capture("preview-deletion");
        foreach (var ext in new[]{".txt", ".srt", ".vtt"})
        {
            string result = Transcript.Render(job.Cues, ext);
            if (result.Contains("First part") || result.Contains("draft") || !result.Contains("Lee: Here is the transcript.") ||
                !result.Contains("Alex: A second speaker joins the conversation.") || ext != ".txt" && !result.Contains("00:00:03"))
                throw new Exception("Incorrect export " + ext);
        }
        var target = Path.Combine(dataFolder, "Exports", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(target);
        export = new(target, 1, true);
        await FinishJobAsync(job);
        if (File.ReadAllText(Directory.GetFiles(target).Single()) != Transcript.Render(job.Cues, ".srt"))
            throw new Exception("Automatic export did not honor deletions.");
        ToggleFind(this, null!);
        Query.Text = "transcript";
        await Task.Delay(180);
        if (matches.Count != 1) throw new Exception("Find before deletion failed.");
        Segment(0).SelectAll();
        DeleteText(Segment(0), selectionOnly: true);
        if (matches.Count != 0 || job.Cues.Count != 1) throw new Exception("Select all / search refresh failed.");
        LoadHistory();
        if (!history.Single(h => h.Id == job.Id).Cues.SequenceEqual(new[]{third}))
            throw new Exception("Deleted text remained in History.");
        UndoDeletion(this, null!);
        UndoDeletion(this, null!);
        UndoDeletion(this, null!);
        UndoDeletion(this, null!);
        if (!job.Cues.SequenceEqual(new[]{first, second, third})) throw new Exception("Undo order failed.");
        await Task.Delay(150);
        // Select the second Arabic word after a surrogate pair.
        var repeated = new Cue(third.End, TimeSpan.FromSeconds(10), "🌎 عالم عالم", "Sam");
        job.Cues.Add(repeated);
        Lines.ScrollIntoView(repeated);
        await Task.Delay(250);
        SelectWords(3, 8, 12);
        DeleteText(Segment(3), selectionOnly: true);
        if (job.Cues[3].Text != "🌎 عالم") throw new Exception("Unicode selection deletion failed.");
        File.AppendAllText("artifacts/smoke.log", "Live deletion, undo, search, history, TXT, SRT, VTT and automatic export PASS\n");
    }

    private async Task TestAppearanceAsync()
    {
        ModelPicker.SelectedIndex = 0;
        SelectLanguage(Language.Whisper.First(i => i.Code == "nl"));
        Sidebar.SelectedItem = Sidebar.SettingsItem;
        await Task.Delay(350);
        UpdateProgressText(() => FormatFinishEstimate(.5, new DateTime(2026, 1, 1, 14, 30, 0)));
        lastUpdateCheck = new DateTimeOffset(2026, 1, 1, 14, 30, 0, TimeSpan.Zero);
        SetUpdateStatus(() => L.UpToDate);
        for (int i = 0; i < Interfaces.Length; i++)
        {
            var code = Interfaces[i].Code;
            InterfacePicker.SelectedIndex = i;
            ThemePicker.SelectedIndex = i % 3 == 1 ? 2 : 1;
            await Task.Delay(180);
            Root.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Root.ActualTheme == Microsoft.UI.Xaml.ElementTheme.Dark ?
                Windows.UI.Color.FromArgb(255,32,32,32) : Windows.UI.Color.FromArgb(255,243,243,243));
            var saved = ReadAppearance();
            File.AppendAllText("artifacts/smoke.log", $"{code} {PageTitle.Text} {ThemePicker.Header} {LanguageLabel.Text} {Root.ActualTheme}\n");
            var updateBounds = UpdatesCard.TransformToVisual(SettingsPane).TransformBounds(
                new Windows.Foundation.Rect(0, 0, UpdatesCard.ActualWidth, UpdatesCard.ActualHeight));
            if (UpdatesCard.ActualWidth <= 0 || updateBounds.Left < 0 || updateBounds.Right > SettingsPane.ActualWidth + 1)
                throw new Exception("Updates card is outside Settings.");
            if (code is "nl" or "ar") await Capture("settings-" + code);
            foreach (var label in typeof(Labels).GetProperties().Where(p => p.PropertyType == typeof(string)))
                if (string.IsNullOrWhiteSpace((string?)label.GetValue(L))) throw new Exception($"Missing {code} {label.Name}");
            if (AutoUpdateTitle.Text != L.AutomaticUpdates || (string)AutoUpdates.OnContent != L.On ||
                VersionLabel.Text != L.Format(L.AppVersion, InstalledVersion) ||
                !UpdateStatus.Text.StartsWith(L.UpToDate) || !UpdateStatus.Text.Contains(L.Format(L.UpdateLastChecked,
                    lastUpdateCheck.Value.ToLocalTime().ToString("g", L.Culture))) || !EtaLabel.Text.Contains(L.Format(L.EstimatedFinish,
                    new DateTime(2026, 1, 1, 14, 30, 0).ToString("t", L.Culture))) ||
                (code == "nl" && !EtaLabel.Text.Contains("Geschatte eindtijd 14:30")))
                throw new Exception($"Update or progress localization failed for {code}");
            if (PageTitle.Text != L.Transcribe || (string)ThemePicker.Header != L.Theme ||
                L.Code != code || SelectedLanguage.Code != "nl" || saved.Language != code ||
                Root.ActualTheme != saved.Theme || ThemePicker.SelectedIndex != (int)saved.Theme ||
                Sidebar.FlowDirection != (code is "ar" or "ur" ? Microsoft.UI.Xaml.FlowDirection.RightToLeft : Microsoft.UI.Xaml.FlowDirection.LeftToRight))
                throw new Exception($"Appearance failed for {code}");
            if (code is "nl" or "ar" or "bn")
            {
                Sidebar.SelectedItem = TranscribeItem;
                await Capture("transcribe-" + code);
                Sidebar.SelectedItem = Sidebar.SettingsItem;
            }
        }
        ThemePicker.SelectedIndex = 0;
        InterfacePicker.SelectedIndex = 0;
        if (Root.RequestedTheme != Microsoft.UI.Xaml.ElementTheme.Default || ReadAppearance().Theme != Root.RequestedTheme)
            throw new Exception("System theme failed");
        InterfacePicker.SelectedIndex = 1;
        ThemePicker.SelectedIndex = 2;
        File.AppendAllText("artifacts/smoke.log", "Appearance PASS\n");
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
        if (LanguageResults.Items.Count != 15 || LanguageResults.SelectedItem as Language != cohereLanguage ||
            Language.Search("Swedish", Language.Cohere).Length != 0)
            throw new Exception("Cohere languages were not filtered.");
        SelectLanguage(Language.Cohere.First(l => l.Code == "fr"));
        await Task.Delay(350);
        ModelPicker.SelectedItem = Speech.Model.All.First(m => m.IsParakeet);
        if (LanguagePicker.IsEnabled || LanguageLabel.Text != Language.Parakeet[0].Name)
            throw new Exception("Parakeet language mode changed.");
        foreach (var fixedModel in Speech.Model.All.Where(m => m.FixedLanguage != null).DistinctBy(m => m.GroupName))
        {
            ModelPicker.SelectedItem = fixedModel;
            if (Model != fixedModel || LanguagePicker.IsEnabled || SelectedLanguage.Code != fixedModel.FixedLanguage)
                throw new Exception($"Incorrect fixed language for {fixedModel}");
        }
        ModelPicker.SelectedIndex = 0;
        if (LanguageLabel.Text != "Dutch") throw new Exception("Whisper selection was lost.");
        SelectLanguage(Language.Whisper[0]);
        File.AppendAllText("artifacts/smoke.log", "Language search PASS\n");
    }

    private async Task TestSidebarAsync()
    {
        Sidebar.SelectedItem = ModelsItem;
        WhisperSection.IsExpanded = ParakeetSection.IsExpanded = false;
        CohereSection.IsExpanded = true;
        var badges = Speech.Model.All.Select(m => ModelPicks.For(m)).ToArray();
        if (Enum.GetValues<ModelLabel>().Any(label => badges.Count(p => p?.Label == label) != 1) ||
            Speech.Model.SpeakerModels.Count(m => ModelPicks.For(m)?.Label == ModelLabel.Recommended) != 1)
            throw new Exception("Duplicate or missing speech badges.");
        await Capture("cohere-settings");
        if (!CohereSection.IsExpanded || WhisperSection.IsExpanded || ParakeetSection.IsExpanded)
            throw new Exception("Independent expanders failed.");
        CohereSection.IsExpanded = false;
        await Task.Delay(350);
        if (CohereSection.IsExpanded) throw new Exception("Cohere did not collapse.");
        WhisperSection.IsExpanded = ParakeetSection.IsExpanded = CohereSection.IsExpanded = SpeakerSection.IsExpanded = true;
        await Task.Delay(350);
        ModelsPane.ChangeView(null, WhisperSection.TransformToVisual(ModelsPane).TransformPoint(default).Y + ModelsPane.VerticalOffset - 10, null, true);
        await Task.Delay(400);
        foreach (bool open in new[] { true, false, true })
        {
            Sidebar.IsPaneOpen = open;
            await Capture(open ? "settings" : "settings-compact");
            if (Sidebar.IsPaneOpen != open || ModelsPane.Visibility != Microsoft.UI.Xaml.Visibility.Visible)
                throw new Exception("Sidebar did not switch display mode in Settings.");
            var buttonLeft = ModelsFolderButton.TransformToVisual(ModelsPane).TransformPoint(default).X;
            if (ModelsFolderButton.ActualWidth <= 0 || buttonLeft < 0 ||
                buttonLeft + ModelsFolderButton.ActualWidth > ModelsPane.ActualWidth)
                throw new Exception("Open models folder button is outside Settings.");
            foreach (var row in modelRows)
            {
                var left = row.TransformToVisual(ModelsPane).TransformPoint(default).X;
                var right = ModelsPane.ActualWidth - left - row.ActualWidth;
                File.AppendAllText("artifacts/smoke.log", $"Pane open={open}, left={left:F1}, right={right:F1}\n");
                if (left < 0 || right < 0 || row.ActualWidth <= 0 || Math.Abs(left - right) > 2)
                    throw new Exception("Settings model actions are off screen or misaligned.");
            }
        }
    }

    private async Task TestSettingsAsync()
    {
        await TestSidebarAsync();
        if (ModelsPane.Visibility != Microsoft.UI.Xaml.Visibility.Visible || WhisperRows.Children.Count != 12 ||
            ParakeetRows.Children.Count != 4 || CohereRows.Children.Count != 2 || SpeakerRows.Children.Count != 1)
            throw new Exception("Sidebar or model grouping failed");

        ModelsPane.ChangeView(null, CohereSection.TransformToVisual(ModelsPane).TransformPoint(default).Y + ModelsPane.VerticalOffset - 10, null, true);
        await Capture("speech-labels");
        if (ChildrenOf(CohereRows).OfType<ModelBadge>().Count(b => b.Visibility == Microsoft.UI.Xaml.Visibility.Visible) != 2)
            throw new Exception("Cohere labels were not displayed.");
        var tiny = Speech.Model.All.Single(m => m.RemotePath == "q5_1/ggml-tiny.en.bin");
        var tinyRow = modelRows.Single(r => r.Item.GroupName == tiny.GroupName);
        tinyRow.ShowVariant(tiny);
        if (Model == tiny || tinyRow.Item != tiny) throw new Exception("Browsing a variant changed the active model.");
        tinyRow.ShowVariant(Speech.Model.All.First(m => m.GroupName == tiny.GroupName));
        SetModelChoices(tiny);
        if (Model != tiny || ReadSelection() != tiny || LanguagePicker.IsEnabled ||
            tinyRow.Item != tiny)
            throw new Exception("Saved precision or fixed language was lost.");
        SelectSpeaker(Speech.Model.SpeakerModels.Last().RemotePath);
        if (Model != tiny || modelRows.Single(r => r.Item.Family == ModelFamily.Diarization).Item != selectedSpeaker)
            throw new Exception("Speaker and transcription choices must remain independent.");
        SelectSpeaker(null);
        var parakeet = Speech.Model.All.First(m => m.IsParakeet);
        if (parakeet.Cached)
        {
            ModelAction(parakeet);
            if (Model != parakeet || ReadSelection() != parakeet || LanguagePicker.IsEnabled)
                throw new Exception("Saved model selection failed.");
        }
        var testDirectory = Directory.CreateTempSubdirectory("WhisperModelTest-");
        var testModel = tiny with { CacheDirectory = testDirectory.FullName };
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

    private async Task TestWorkflowFeaturesAsync()
    {
        var path = Path.GetFullPath("artifacts/jfk.wav");
        var device = (Device)DevicePicker.SelectedItem;
        var cues = new List<Cue>();
        using (var engine = new Transcriber(Speech.Model.All[0], device, "en", vocabulary: "United States"))
            await Task.Run(() => engine.RunAsync(path, cues.Add, _ => { }, default));
        var words = cues.SelectMany(c => c.Words ?? []).ToArray();
        if (words.Length < 5 || words.Any(w => w.End <= w.Start || w.Confidence is < 0 or > 1))
            throw new Exception($"Invalid timed words ({words.Length}).");

        var duration = TimeSpan.FromSeconds(3);
        int samples = 0;
        await foreach (var segment in Media.DecodeAsync(path, default, TimeSpan.FromSeconds(2), duration, cleanup: true))
            samples += segment.Samples.Length;
        if (Math.Abs(samples - Media.Rate * 3) > 400) throw new Exception($"Unexpected range length {samples}.");

        var cue = new Cue(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(4), "Read *this* & write", "Ada", words);
        string markdown = DocumentExport.Markdown([cue], timestamps: false, speakers: false);
        if (markdown != "Read \\*this\\* & write") throw new Exception("Markdown export lost escaping or field options.");
        using var buffer = new MemoryStream(DocumentExport.Word([cue], timestamps: true, speakers: true));
        using var zip = new System.IO.Compression.ZipArchive(buffer);
        using var doc = zip.GetEntry("word/document.xml")!.Open();
        var body = System.Xml.Linq.XDocument.Load(doc);
        if (!body.Root!.Value.Contains("00:00:01  Ada: Read *this* & write") ||
            zip.GetEntry("[Content_Types].xml") == null || zip.GetEntry("_rels/.rels") == null)
            throw new Exception("Invalid DOCX content.");

        var job = new Job(path) { ResumeAt = cue.End, Profile = "profile", Engine = "Whisper" };
        job.Cues.Add(cue);
        job.Cues.Add(cue with { Start = cue.End, End = TimeSpan.FromSeconds(8) });
        job.Bookmarks.Add(new(cue.Start, "Check this later"));
        jobs.Add(job);
        SaveQueue();
        var pending = ReadLocal(QueuePath, Array.Empty<PendingJob>()).Single(p => p.Id == job.Id);
        if (pending.Cues.Length != 1 || pending.Cues[0].Words?.Length != words.Length ||
            pending.Position != cue.End || pending.Bookmarks.Single().Note != "Check this later")
            throw new Exception("Queue checkpoint did not preserve the last committed range.");
        SaveHistory(job);
        LoadHistory();
        if (history.Single(h => h.Id == job.Id).Bookmarks?.Length != 1)
            throw new Exception("Bookmark not found in history.");

        job.Update(Stage.Complete);
        Queue.SelectedItem = job;
        await Task.Delay(150);
        if (CleanupPreview.IsEnabled == false || ExportButton.IsEnabled == false)
            throw new Exception("Review and export tools are unavailable.");
        Lines.ScrollIntoView(job.Cues[0]);
        await Task.Delay(200);
        var row = Lines.ContainerFromIndex(0) as Microsoft.UI.Xaml.Controls.ListViewItem;
        if ((row?.ContentTemplateRoot as Microsoft.UI.Xaml.FrameworkElement)?.FindName("CueTools") is not Microsoft.UI.Xaml.Controls.DropDownButton tools ||
            tools.Flyout is not Microsoft.UI.Xaml.Controls.MenuFlyout menu ||
            !ReferenceEquals(menu.Items[0].DataContext, job.Cues[0]))
            throw new Exception("Subtitle tools did not receive their row data.");
        job.Cues.Clear();
        var original = cues.First();
        var adjacent = new Cue(TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(19), "Untouched");
        job.Cues.Add(original);
        job.Cues.Add(adjacent);
        ModelPicker.SelectedItem = Speech.Model.All[0];
        SelectLanguage(Language.Whisper.First(l => l.Code == "en"));
        await RetranscribeRange(job, 0, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(10));
        if (job.Cues.Count < 2 || !ReferenceEquals(job.Cues[^1], adjacent) ||
            job.Cues.Take(job.Cues.Count - 1).Any(c => c.Start < TimeSpan.FromSeconds(1) || c.End > TimeSpan.FromSeconds(10)) ||
            ReferenceEquals(job.Cues[0], original))
            throw new Exception("Retried range did not preserve adjacent cues.");

        var ff = new NAudio.Wave.WaveFormat(48000, 16, 2);
        var captureBuffer = new NAudio.Wave.BufferedWaveProvider(ff) { ReadFully = false };
        using (var resampler = new NAudio.Wave.MediaFoundationResampler(captureBuffer, new NAudio.Wave.WaveFormat(16000, 16, 1)))
        {
            for (int i = 0; i < 3; i++)
            {
                var chunk = new byte[19200];
                captureBuffer.AddSamples(chunk, 0, chunk.Length);
                var output = new byte[1024];
                int count, written = 0;
                while ((count = resampler.Read(output, 0, output.Length)) > 0) written += count;
                if (written == 0) throw new Exception("Loopback conversion stopped accepting packets.");
            }
        }
        var watchFolder = Path.Combine(dataFolder, "WatchTest", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(watchFolder);
        var watched = Path.Combine(watchFolder, "incoming.wav");
        File.Copy(path, watched);
        studioOptions = studioOptions with { WatchFolder = watchFolder };
        WatchFolderTick(null, null!);
        while (scanningFolder) await Task.Delay(20);
        if (jobs.Any(j => j.Path == watched)) throw new Exception("Watch folder queued an unverified file.");
        WatchFolderTick(null, null!);
        while (scanningFolder) await Task.Delay(20);
        if (jobs.Count(j => j.Path == watched) != 1) throw new Exception("Watch folder did not enqueue a stable file.");
        ClearQueue(this, null!);
        SaveQueue();
        File.AppendAllText("artifacts/smoke.log", "Workflow PASS\n");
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

    private async Task TestTextModelsAsync()
    {
        var original = studioOptions;
        try
        {
            Sidebar.SelectedItem = ModelsItem;
            TextModelsSection.IsExpanded = true;
            await Task.Delay(400);
            while (textOperation != null || catalogRequest != null) await Task.Delay(100);
            if (families.Length < 6 || TextVariant.Items.Count < 8) throw new Exception("Text catalog is empty.");
            var buttons = TextPicks.Children.OfType<Microsoft.UI.Xaml.Controls.Button>().ToArray();
            if (buttons.Length != 6) throw new Exception("Missing task picks.");
            foreach (var picks in new[] { ModelPicks.Translation, ModelPicks.Summary })
            {
                var tags = OllamaCatalog.Fallback(picks.Recommended.Split(':')[0]);
                foreach (var label in Enum.GetValues<ModelLabel>())
                {
                    var tag = tags.Single(t => t.Name == picks[label]);
                    if (ModelPicks.For(tag)?.Label != label || buttons.Count(b => (string)b.Content == tag.Name) != 1)
                        throw new Exception("Incorrect or duplicate text model badge.");
                }
            }
            if (ModelPicks.For(new OllamaTag("qwen3:4b-q4_K_M")) != null) throw new Exception("A different tag inherited a badge.");
            var recommended = buttons.Single(b => (string)b.Content == ModelPicks.Translation.Recommended);
            var peer = Microsoft.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(recommended);
            ((Microsoft.UI.Xaml.Automation.Provider.IInvokeProvider)peer.GetPattern(Microsoft.UI.Xaml.Automation.Peers.PatternInterface.Invoke)).Invoke();
            await Task.Delay(300);
            while (catalogRequest != null) await Task.Delay(100);
            if (TextVariant.SelectedItem is not OllamaTag pick || pick.Name != ModelPicks.Translation.Recommended ||
                original != studioOptions) throw new Exception("Model preview changed preferences or chose the wrong tag.");
            await BrowseAsync("qwen3:4b-q4_K_M");
            if (TextVariant.SelectedItem is not OllamaTag { Name: "qwen3:4b-q4_K_M" })
                throw new Exception("Exact tag entry failed.");
            await BrowseAsync("example:cloud");
            if (TextVariant.Items.Count != 0 || PullModel.IsEnabled) throw new Exception("Cloud model was selectable.");
            FamilySearch.Text = "translategemma";
            await BrowseAsync(FamilySearch.Text);
            if (TextVariant.Items.Count < 3) throw new Exception("Missing translation sizes.");
            runtimeVersion = OllamaRuntime.Version;
            localModels = [
                new("translategemma:4b", 3298866368, ["completion"], null, null),
                new("qwen3:4b", 2500000000, ["completion"], null, null),
                new("nomic-embed-text:latest", 274000000, ["embedding"], null, null)
            ];
            SaveTextChoices(localModels[0].Name, localModels[1].Name);
            var saved = ReadLocal(StudioOptionsPath, new StudioOptions());
            if (saved.TranslationModel != "translategemma:4b" || saved.SummaryModel != "qwen3:4b" ||
                LocalModels.Children.Count != 3 || PullModel.IsEnabled) throw new Exception("Text model choices were lost.");
            for (int i = 0; i < localModels.Length; i++)
            {
                var row = (Microsoft.UI.Xaml.Controls.Grid)LocalModels.Children[i];
                var actions = (Microsoft.UI.Xaml.Controls.StackPanel)row.Children[1];
                if (actions.Children.Count != new[] { 2, 3, 1 }[i]) throw new Exception("Wrong model capabilities.");
            }
            await Task.Delay(400);
            ModelsPane.ChangeView(null, TextModelsSection.TransformToVisual(ModelsPane).TransformPoint(default).Y + ModelsPane.VerticalOffset - 10, null, true);
            await Capture("text-models");
            InterfacePicker.SelectedIndex = 1;
            ThemePicker.SelectedIndex = 2;
            Sidebar.IsPaneOpen = false;
            Root.Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(255,32,32,32));
            await Capture("text-models-nl");
            if (!ChildrenOf(LocalModels).OfType<Microsoft.UI.Xaml.Controls.TextBlock>().Any(t => t.Text == $"{L.TextSummary} · {L.Recommended}"))
                throw new Exception("Summary badge was not localized.");
            if (TranslationModel != saved.TranslationModel || SummaryModel != saved.SummaryModel ||
                !TextModelSummary.Text.Contains("Samenvatting")) throw new Exception("Changing language lost text model preferences.");
            File.AppendAllText("artifacts/smoke.log", "Text models PASS\n");
        }
        finally
        {
            studioOptions = original;
            WriteJson(StudioOptionsPath, studioOptions);
        }
    }

    private async Task SmokeTestAsync()
    {
        try
        {
            Root.Background = (Microsoft.UI.Xaml.Media.Brush)App.Current.Resources["ApplicationPageBackgroundThemeBrush"];
            File.WriteAllText("artifacts/smoke.log", "");
            if (Environment.GetCommandLineArgs().Contains("--studio-ai-only")) { await TestAiAsync(); return; }
            if (Environment.GetCommandLineArgs().Contains("--notify-only")) { await TestNotificationsAsync(); return; }
            if (Environment.GetCommandLineArgs().Contains("--translations-only")) { await TestTranslationsAsync(); return; }
            if (Environment.GetCommandLineArgs().Contains("--studio-only")) { await TestStudioAsync(); return; }
            if (Environment.GetCommandLineArgs().Contains("--file-options-only"))
            {
                await TestFileOptionsAsync();
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--text-models-only"))
            {
                await TestTextModelsAsync();
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--restore-only"))
            {
                if (L.Code != "nl" || PageTitle.Text != "Transcriberen" || Root.ActualTheme != Microsoft.UI.Xaml.ElementTheme.Dark ||
                    Language.Search("Nederlands", Language.Whisper).FirstOrDefault()?.Code != "nl")
                    throw new Exception("Saved appearance or localized language search failed.");
                File.AppendAllText("artifacts/smoke.log", "Restore appearance PASS\n");
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--deletion-only"))
            {
                await TestDeletionAsync();
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--workflow-only"))
            {
                await TestWorkflowFeaturesAsync();
                return;
            }
            if (Environment.GetCommandLineArgs().Contains("--appearance-only"))
            {
                await TestAppearanceAsync();
                return;
            }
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
            if (Environment.GetCommandLineArgs().Contains("--folder-only"))
            {
                Sidebar.SelectedItem = ModelsItem;
                await Task.Delay(350);
                string cache = Speech.Model.Folder;
                if (Microsoft.UI.Xaml.Controls.ToolTipService.GetToolTip(ModelsFolderButton) as string != cache ||
                    Speech.Model.Catalog.Any(m => Path.GetDirectoryName(m.LocalPath) != cache))
                    throw new Exception("Models folder path does not match the cache.");
                OpenModelsFolder(ModelsFolderButton, null!);
                for (int attempt = 0; attempt < 200 && !ModelsFolderButton.IsEnabled; attempt++)
                    await Task.Delay(50);
                if (!ModelsFolderButton.IsEnabled) throw new TimeoutException("Explorer launch timed out.");
                if (File.ReadAllText("artifacts/smoke.log").Length != 0) throw new Exception("Explorer launch failed.");
                File.AppendAllText("artifacts/smoke.log", $"Open models folder {cache} PASS\n");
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
            if (Environment.GetCommandLineArgs().Contains("--models-only"))
            {
                await TestSettingsAsync();
                return;
            }
            await Capture("empty");
            await TestSettingsAsync();
            foreach (var model in Speech.Model.All.DistinctBy(m => m.Family))
            {
                SetModelChoices(model);
                int index = ModelPicker.SelectedIndex;
                if (Model.Family == ModelFamily.Cohere)
                {
                    if (SelectedLanguage.Code != "fr") throw new Exception("Lost the Cohere language selection.");
                    SelectLanguage(Language.Cohere[0]);
                }
                if (LanguagePicker.IsEnabled != Model.CanSelectLanguage) throw new Exception("Language selection state incorrect");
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
