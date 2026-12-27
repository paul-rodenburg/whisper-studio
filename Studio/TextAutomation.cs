using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private int ReviewIndex => ReviewTabs.Items.IndexOf(ReviewTabs.SelectedItem);
    private void TabChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args) => UpdateResults();
    private void PresentResult(Job job, int tab)
    {
        if (Selected == job) ReviewTabs.SelectedItem = ReviewTabs.Items[tab];
        UpdateResults();
    }

    private void UpdateResults()
    {
        if (!studioReady) return;
        var job = Selected;
        bool translate = ReviewIndex == 1;
        bool transcript = ReviewIndex <= 0;
        TranscriptBar.Visibility = Lines.Visibility = ShowIf(transcript);
        ResultPane.Visibility = ShowIf(!transcript);
        if (transcript)
        {
            EmptyTranscript.Visibility = ShowIf(job?.Cues.Count is null or 0 && job?.Error == null);
            Failure.Visibility = Visibility.Visible;
            return;
        }
        FindPanel.Visibility = EmptyTranscript.Visibility = Failure.Visibility = Visibility.Collapsed;
        ClearHighlight();
        string? text = translate ? job?.Translation : job?.Summary;
        string model = translate ? TranslationModel : SummaryModel;
        ResultModel.Text = model.Length == 0 ? L.TextModels : model;
        ResultHint.Text = job?.Cues.Count is not > 0 ? L.EmptyHint : model.Length == 0 ? L.PickTextModel :
            job.Name + " · " + (translate ? L.FeatureTranslatetranscript : L.FeatureSummaryandactionitems);
        GenerateResult.Content = Busy ? L.Stop : translate ? L.FeatureTranslate : L.FeatureGenerate;
        GenerateResult.IsEnabled = Busy ? !live : job?.Cues.Count > 0 && download == null;
        SaveResult.IsEnabled = text != null;
        ResultScroll.Visibility = ShowIf(translate);
        ResultMarkdown.Visibility = ShowIf(!translate);
        if (translate) ResultText.Text = text ?? "";
        else if (ResultMarkdown.Tag as string != text)
        {
            ResultMarkdown.Tag = text;
            ResultMarkdown.Content = text == null ? null : MarkdownView(text);
        }
    }

    private void RunResult(object sender, RoutedEventArgs args)
    {
        if (Busy) { RunOrStop(sender, args); return; }
        if (ReviewIndex == 1) TranslateTranscript(sender, args);
        else SummarizeTranscript(sender, args);
    }
    private async void SaveResultClick(object sender, RoutedEventArgs args)
    {
        if (Selected is not Job job) return;
        try
        {
            if (ReviewIndex == 1 && job.Translation != null) await SaveGeneratedTextAsync(job.Name, "-translation", job.TranslationExtension, job.Translation);
            if (ReviewIndex == 2 && job.Summary != null) await SaveGeneratedTextAsync(job.Name, "-summary", ".md", job.Summary);
        }
        catch (Exception ex) { await ShowError(ex); }
    }

    private async void ConfigureAutomation(object sender, RoutedEventArgs args)
    {
        var translate = new CheckBox { Content = L.Translation + " · " + TranslationModel, IsChecked = preferences.Translate };
        var summary = new CheckBox { Content = L.TextSummary + " · " + SummaryModel, IsChecked = preferences.Summarize };
        var from = TranslationLanguage(L.SourceLanguage, preferences.From ?? SelectedLanguage.Code);
        var to = TranslationLanguage(L.FeatureTargetlanguage, preferences.To ?? L.Code);
        var hint = Message("");
        var dialog = FeatureDialog(U("Automation"), Fields(Message(U("AutoTip")), translate, Pair(from, to), summary, hint), L.Save);
        void Validate()
        {
            bool t = translate.IsChecked == true;
            from.IsEnabled = to.IsEnabled = t;
            hint.Text = (t && TranslationModel.Length == 0 || summary.IsChecked == true && SummaryModel.Length == 0)
                ? L.PickTextModel : t && (from.SelectedItem == null || to.SelectedItem == null || from.SelectedItem == to.SelectedItem)
                ? L.TryAnother : "";
            dialog.IsPrimaryButtonEnabled = hint.Text == "";
            // These tasks only run with automatic export, so say so when it is off.
            if (hint.Text == "" && (t || summary.IsChecked == true) && !(export.Enabled && export.Folder != null))
                hint.Text = $"⚠ {L.AutoExport} · {L.Off}\n{L.FolderHint}";
        }
        translate.Click += (_, _) => Validate();
        summary.Click += (_, _) => Validate();
        from.SelectionChanged += (_, _) => Validate();
        to.SelectionChanged += (_, _) => Validate();
        Validate();
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            SavePreferences(preferences with { Translate = translate.IsChecked == true, Summarize = summary.IsChecked == true,
                From = (from.SelectedItem as Language)?.Code, To = (to.SelectedItem as Language)?.Code });
    }

    private async Task AutoProcess(Job job, string folder, string extension, CancellationToken token)
    {
        var cues = job.Cues.ToArray();
        if (await ollama.ConnectAsync(token) == null) throw new InvalidOperationException(L.OllamaUnavailable);
        var stem = Path.GetFileNameWithoutExtension(job.Name);
        var failures = new List<string>();
        async Task Run(string model, string task, string suffix, Func<Task> process)
        {
            // A retry only repeats what failed.
            if (job.SavedResults.Contains(suffix)) return;
            StatusLabel.Text = $"{task} · {job.Name}";
            try
            {
                if (model.Length == 0 || !await ollama.Client.IsLocalChatAsync(model, token)) throw new InvalidOperationException(L.PickTextModel);
                await process();
                job.SavedResults.Add(suffix);
            }
            catch (Exception ex) when (!token.IsCancellationRequested) { failures.Add($"{task} · {ex.Message}"); }
        }
        if (preferences.Translate)
            await Run(TranslationModel, L.Translation, "-translation", async () =>
            {
                var from = Language.Whisper.First(l => l.Code == preferences.From);
                var to = Language.Whisper.First(l => l.Code == preferences.To);
                var result = await TranslateCues(TranslationModel, cues, from, to, to.English, false, extension, token);
                job.Translation = result;
                job.TranslationExtension = extension;
                await Transcript.SaveUniqueAsync(folder, stem + "-translation.txt", result, extension);
            });
        if (preferences.Summarize)
            await Run(SummaryModel, L.TextSummary, "-summary", async () =>
            {
                job.Summary = await SummarizeCues(SummaryModel, cues, token);
                await Transcript.SaveUniqueAsync(folder, stem + "-summary.md", job.Summary, ".md");
            });
        if (failures.Count != 0) throw new InvalidOperationException(string.Join("\n", failures));
    }
}
