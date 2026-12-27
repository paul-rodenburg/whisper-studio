#if SMOKE_TEST
using System.Text.RegularExpressions;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    // Opens every page and dialog in Chinese. Latin words that aren't names or units were never translated.
    private async Task TestTranslationsAsync()
    {
        const string names = @"Whisper Studio|OpenAI Whisper|Whisper|Large|Turbo|Medium|Small|Base|Tiny|NVIDIA|GeForce|RTX|Laptop|GPU|CPU|Parakeet|Nemotron|Diarization|JA Dialogue|\bJA\b|Cohere|Transcribe|Nano|OpenAI|Ollama|GitHub|Velopack|TranslateGemma|Qwen|Gemma|Llama|Vulkan|Markdown|SubRip|WebVTT|File Explorer|RAM|VRAM|WER|Ctrl|diarization|hh:mm:ss(\.fff)?|mm:ss|[a-z0-9.-]+:[a-z0-9._-]+|qwen3|" +
            @"\d[\d.]*-beta\.\d|\b(TXT|SRT|VTT|MP4|MP3|WAV|M4A|FLAC|min|Segoe UI)\b|[\w-]+\.(wav|mp4|flac)|[A-Z]:\\.*|\(\.\w+\)|\b(Word|Test|Arial|Georgia|Consolas|Verdana)\b";
        var found = new SortedSet<string>();
        var before = studioOptions;
        void Collect(string where, IEnumerable<FrameworkElement> elements)
        {
            foreach (var element in elements)
            {
                if (element.ActualWidth <= 0 || InterfacePicker.Equals(element)) continue;
                var texts = new List<string?>
                {
                    (element as TextBlock)?.Text, (element as TextBox)?.PlaceholderText,
                    ToolTipService.GetToolTip(element) as string
                };
                if (element is Button or ListViewBase or ComboBox) texts.Add(AutomationProperties.GetName(element));
                if (element is ComboBox combo && combo != InterfacePicker) texts.AddRange(combo.Items.Select(i => i is string or Language ? i.ToString() : null));
                if (element is DropDownButton { Flyout: MenuFlyout menu }) texts.AddRange(menu.Items.OfType<MenuFlyoutItem>().Select(i => i.Text));
                foreach (var text in texts)
                    if (text != null && !Interfaces.Any(i => i.Name == text) && Regex.IsMatch(Regex.Replace(text, names, " "), "[A-Za-z]{3,}"))
                        found.Add($"{where}: {text.ReplaceLineEndings(" ")}");
            }
        }
        async Task Dialog(string name, Action open)
        {
            open();
            for (int i = 0; i < 80 && !OpenElements().OfType<ContentDialog>().Any(); i++) await Task.Delay(60);
            var dialog = OpenElements().OfType<ContentDialog>().FirstOrDefault() ?? throw new Exception(name + " failed to open.");
            await Task.Delay(300);
            Collect(name, ChildrenOf(dialog));
            dialog.Hide();
            player.Pause();
            await Task.Delay(450);
        }
        try
        {
            if (L.Code != "zh") throw new Exception("The app did not start in Chinese.");
            Collect("start", ChildrenOf(Root));
            studioOptions = studioOptions with { TranslationModel = "qwen3:4b", SummaryModel = "qwen3:4b" };
            var path = Path.GetFullPath("artifacts/test.mp4");
            TimedWord[] words = [new("你好", TimeSpan.Zero, TimeSpan.FromSeconds(1), .3f)];
            var other = new Job(path) { Engine = "Whisper" };
            other.Cues.Add(new(TimeSpan.Zero, TimeSpan.FromSeconds(4), "你好", "甲"));
            other.Update(Stage.Complete);
            SaveHistory(other);
            var job = new Job(path) { Engine = "Whisper" };
            job.Cues.Add(new(TimeSpan.Zero, TimeSpan.FromSeconds(4), "你好", "甲", words));
            job.Cues.Add(new(TimeSpan.FromSeconds(4), TimeSpan.FromSeconds(7), "再见", "乙"));
            jobs.Add(job);
            job.Update(Stage.Complete);
            Queue.SelectedItem = job;
            SaveHistory(job);
            Refresh();
            await Task.Delay(500);
            Collect("transcript", ChildrenOf(Root));
            ToggleFind(this, null!);
            await Task.Delay(200);
            Collect("find", ChildrenOf(Root));
            ToggleFind(this, null!);
            foreach (int tab in new[] { 1, 2, 0 })
            {
                ReviewTabs.SelectedItem = ReviewTabs.Items[tab];
                await Task.Delay(200);
                Collect("tab " + tab, ChildrenOf(Root));
            }
            var menu = new MenuFlyout();
            PopulateFileMenu(menu, job);
            foreach (var item in menu.Items.OfType<MenuFlyoutItem>())
                if (Regex.IsMatch(item.Text, "[A-Za-z]{3,}")) found.Add("file menu: " + item.Text);
            foreach (var error in Enum.GetValues<SpeechError>())
            {
                var message = Describe(new SpeechException(error, "42"));
                if (Regex.IsMatch(Regex.Replace(message, names + "|FFmpeg", " "), "[A-Za-z]{3,}")) found.Add("error: " + message);
            }
            var missing = new Job(Path.GetFullPath("artifacts/missing.wav"));
            jobs.Add(missing);
            missing.Update(Stage.Failed, L.Missing);
            Queue.SelectedItem = missing;
            await Task.Delay(300);
            Collect("failed", ChildrenOf(Root));
            Queue.SelectedItem = job;
            await Task.Delay(300);

            var first = new Button { DataContext = job.Cues[0] };
            var plain = new Button { DataContext = job.Cues[1] };
            await Dialog("words", () => ReviewWords(first, null!));
            await Dialog("no words", () => ReviewWords(plain, null!));
            await Dialog("subtitle", () => SubtitleEdit(first, null!));
            await Dialog("bookmark", () => EditBookmark(first, null!));
            await Dialog("bookmarks", () => ShowBookmarks(this, null!));
            await Dialog("edit", () => EditCue(first, null!));
            await Dialog("uncertain", () => UncertainWords(this, null!));
            await Dialog("speakers", () => SpeakerEditor(this, null!));
            await Dialog("subtitles", () => SubtitlePreview(this, null!));
            await Dialog("versions", () => ShowVersions(this, null!));
            await Dialog("compare transcripts", () => CompareTranscripts(this, null!));
            await Dialog("translate", () => TranslateTranscript(this, null!));
            await Dialog("summary", () => SummarizeTranscript(this, null!));
            await Dialog("ask", () => AskTranscript(this, null!));
            await Dialog("file options", () => _ = EditFileOptionsAsync(job));
            await Dialog("cleanup", () => PreviewCleanup(this, null!));
            await Dialog("record", () => RecordClick(this, null!));
            await Dialog("no model", () => _ = OfferTextModelsAsync(L.PickTextModel));
            Sidebar.SelectedItem = HistoryItem;
            await Task.Delay(400);
            Collect("history", new FrameworkElement[] { HistoryFilter, HistoryEmpty });
            Sidebar.SelectedItem = Sidebar.SettingsItem;
            await Task.Delay(400);
            Collect("settings", ChildrenOf(SettingsPane));
            await Dialog("automation", () => ConfigureAutomation(this, null!));
            loadVersions = _ => Task.FromResult<PublishedVersion[]>([
                new(Velopack.SemanticVersion.Parse("99.0.0"), "v99", false, DateTimeOffset.Now, "", "https://example.com", true),
                new(Velopack.SemanticVersion.Parse("1.1.0-beta.1"), "v1.1-beta", true, DateTimeOffset.Now, "## 42", "https://example.com", true),
                new(Velopack.SemanticVersion.Parse("0.1.0"), "v0.1", false, DateTimeOffset.Now, "", "https://example.com", false)]);
            await Dialog("earlier versions", () => ChooseVersionClick(this, null!));
            await Dialog("workflow", () => WorkflowSettings(this, null!));
            await Dialog("presets", () => ManagePresets(this, null!));
            await Dialog("guide", () => _ = ShowOnboardingAsync());
            Sidebar.SelectedItem = ModelsItem;
            foreach (var section in new[] { WhisperSection, ParakeetSection, CohereSection, SpeakerSection, TextModelsSection }) section.IsExpanded = true;
            await Task.Delay(700);
            while (textOperation != null || catalogRequest != null) await Task.Delay(100);
            Collect("models", ChildrenOf(ModelsPane));
            await Dialog("compare models", () => CompareModels(this, null!));
            await Dialog("storage", () => ShowStorage(this, null!));
            await Dialog("benchmark", () => Benchmark(this, null!));
            if (found.Count > 0) throw new Exception("Untranslated text:\n" + string.Join("\n", found));
            File.AppendAllText("artifacts/smoke.log", "Translated pages and dialogs PASS\n");
        }
        finally
        {
            studioOptions = before;
            InterfacePicker.SelectedIndex = 0;
        }
    }
}
#endif
