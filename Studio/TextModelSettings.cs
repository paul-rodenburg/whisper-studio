using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;

namespace WhisperStudio;

public sealed partial class MainWindow
{
#if SMOKE_TEST
    private readonly OllamaRuntime ollama = new(Path.GetFullPath("artifacts/ollama-smoke/local"));
#else
    private readonly OllamaRuntime ollama = new();
#endif
    private CancellationTokenSource? textOperation;
    private CancellationTokenSource? catalogRequest;
    private string? runtimeVersion;
    private OllamaModel[] localModels = [];
    private string[] families = OllamaCatalog.OfflineFamilies.Keys.ToArray();
    private string TranslationModel => studioOptions.TranslationModel ?? studioOptions.LocalModel;
    private string SummaryModel => studioOptions.SummaryModel ??
        (OllamaModel.TranslationOnly(studioOptions.LocalModel) ? "" : studioOptions.LocalModel);

    private void InitializeTextModels()
    {
        FamilySearch.Text = "qwen3";
        SetVariants(OllamaCatalog.Fallback(FamilySearch.Text));
        RenderTextModels();
    }

    private OllamaTag[] availableTags = [];
    private void SetVariants(OllamaTag[] tags)
    {
        availableTags = tags;
        ApplyVariantFilter();
    }

    private void ApplyVariantFilter()
    {
        var tags = availableTags;
        if (!advanced && tags.Length > 1)
        {
            var simple = tags.Where(t => !t.Name.Split(':').Last().Contains('-')).ToArray();
            if (simple.Length > 0) tags = simple;
        }
        var previous = (TextVariant.SelectedItem as OllamaTag)?.Name;
        TextVariant.ItemsSource = tags;
        TextVariant.SelectedItem = tags.FirstOrDefault(t => t.Name == previous) ?? tags.FirstOrDefault();
        RefreshTextControls();
    }

    private void RefreshTextControls()
    {
        if (TextModelsSection == null) return;
        bool unlocked = !Busy && textOperation == null;
        InstallRuntime.IsEnabled = RefreshRuntime.IsEnabled = unlocked;
        bool canEdit = unlocked && runtimeVersion != null;
        LocalModels.IsHitTestVisible = canEdit;
        LocalModels.Opacity = canEdit ? 1 : .6;
        foreach (var button in TextPicks.Children.OfType<Button>()) button.IsEnabled = textOperation == null;
        FamilySearch.IsEnabled = TextVariant.IsEnabled = textOperation == null;
        var tag = TextVariant.SelectedItem as OllamaTag;
        bool installed = tag != null && localModels.Any(m => SameTag(m.Name, tag.Name));
        PullModel.Content = installed ? L.Installed : L.Download;
        PullModel.IsEnabled = unlocked && !installed && runtimeVersion != null && tag != null;
    }

    private static bool SameTag(string value, string name) =>
        string.Equals(value.Contains(':') ? value : value + ":latest", name, StringComparison.OrdinalIgnoreCase);

    private void RenderTextPicks()
    {
        TextPicks.Children.Clear();
        void Add(FrameworkElement element, int row, int column)
        {
            Grid.SetRow(element, row);
            Grid.SetColumn(element, column);
            TextPicks.Children.Add(element);
        }
        Add(new TextBlock { Text = L.Translation, VerticalAlignment = VerticalAlignment.Center }, 1, 0);
        Add(new TextBlock { Text = L.TextSummary, VerticalAlignment = VerticalAlignment.Center }, 2, 0);
        foreach (var label in Enum.GetValues<ModelLabel>())
        {
            int column = (int)label + 1;
            var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
            header.Children.Add(new FontIcon { Glyph = ModelPicks.Glyph(label), FontSize = 13 });
            header.Children.Add(new TextBlock { Text = ModelPicks.Title(label), FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold });
            Add(header, 0, column);
            AddPick(ModelPicks.Translation, L.Translation, 1);
            AddPick(ModelPicks.Summary, L.TextSummary, 2);

            void AddPick(ModelPicks picks, string task, int row)
            {
                string tag = picks[label]!;
                var button = new Button { Content = tag, HorizontalAlignment = HorizontalAlignment.Stretch };
                AutomationProperties.SetName(button, $"{task} · {ModelPicks.Title(label)} · {tag}");
                button.Click += async (_, _) =>
                {
                    if (textOperation != null) return;
                    FamilySearch.Text = tag[..tag.IndexOf(':')];
                    await BrowseAsync(FamilySearch.Text, preferred: tag);
                };
                Add(button, row, column);
            }
        }
    }

    private void RenderTextModels()
    {
        RenderTextPicks();
        TextModelSummary.Text = TranslationModel.Length + SummaryModel.Length == 0 ? L.OllamaHint :
            $"{L.Translation} · {(TranslationModel.Length == 0 ? "—" : TranslationModel)}     {L.TextSummary} · {(SummaryModel.Length == 0 ? "—" : SummaryModel)}";
        RuntimeTitle.Text = "Ollama " + (runtimeVersion ?? OllamaRuntime.Version);
        RuntimeStatus.Text = runtimeVersion != null ? $"{L.Ready}  ·  {L.Installed} · {localModels.Length}" :
            ollama.Installed ? L.OllamaUnavailable : $"{L.Available}  ·  {OllamaRuntime.ArchiveBytes / 1e9:0.00} GB";
        InstallRuntime.Visibility = runtimeVersion == null && !ollama.Installed ? Visibility.Visible : Visibility.Collapsed;
        LocalModelHeading.Visibility = localModels.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        LocalModels.Children.Clear();
        foreach (var model in localModels)
        {
            var row = new Grid { Style = (Style)Root.Resources["Card"], Padding = new Thickness(14, 10, 10, 10), ColumnSpacing = 8 };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var name = Message(model.Name);
            name.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            var details = Message($"{model.Size / 1e9:0.##} GB" + (model.CanChat ? "" : $" · {L.ChatRequired}"));
            details.FontSize = 12;
            var info = Fields(name, new ModelBadge { DataContext = model }, details);
            info.Spacing = 3;
            row.Children.Add(info);
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(buttons, 1);
            row.Children.Add(buttons);
            if (model.CanChat)
            {
                AddChoice(L.Translation, true, SameTag(TranslationModel, model.Name));
                if (!OllamaModel.TranslationOnly(model.Name))
                    AddChoice(L.TextSummary, false, SameTag(SummaryModel, model.Name));
            }
            var delete = new Button { Content = new FontIcon { Glyph = "\uE74D", FontSize = 16 }, Style = (Style)Application.Current.Resources["SubtleButtonStyle"] };
            AutomationProperties.SetName(delete, $"{L.Delete} {model.Name}");
            ToolTipService.SetToolTip(delete, L.Delete);
            delete.Click += async (_, _) => await DeleteTextModelAsync(model.Name);
            buttons.Children.Add(delete);
            LocalModels.Children.Add(row);

            void AddChoice(string label, bool translation, bool selected)
            {
                var choice = new ToggleButton { Content = label, IsChecked = selected };
                AutomationProperties.SetName(choice, $"{label} · {model.Name}");
                choice.Click += async (_, _) =>
                {
                    if (Busy || textOperation != null || runtimeVersion == null) { choice.IsChecked = selected; return; }
                    var value = selected ? "" : model.Name;
                    try { SaveTextChoices(translation ? value : TranslationModel, translation ? SummaryModel : value); }
                    catch (Exception ex) { choice.IsChecked = selected; await ShowError(ex); }
                };
                buttons.Children.Add(choice);
            }
        }
        RefreshTextControls();
    }

    private void SaveTextChoices(string translation, string summary)
    {
        var options = studioOptions with { LocalModel = "", TranslationModel = translation, SummaryModel = summary };
        WriteJson(StudioOptionsPath, options);
        studioOptions = options;
        RenderTextModels();
    }

    private async void TextModelsExpanding(Expander sender, ExpanderExpandingEventArgs args) => await RefreshOllamaAsync();
    private async void RefreshRuntimeClick(object sender, RoutedEventArgs args) => await RefreshOllamaAsync();

    private async Task RefreshOllamaAsync()
    {
        if (textOperation != null) return;
        var library = BrowseAsync(FamilySearch.Text.Trim(), refreshFamilies: true);
        await ManageOllamaAsync(null, async token =>
        {
            RuntimeStatus.Text = L.Loading;
            runtimeVersion = null;
            localModels = [];
            runtimeVersion = await ollama.ConnectAsync(token);
        });
        await library;
    }

    private async Task ManageOllamaAsync(string? downloadName, Func<CancellationToken, Task> action)
    {
        if (textOperation != null || closing) return;
        using var source = new CancellationTokenSource();
        textOperation = source;
        TextProblem.Visibility = Visibility.Collapsed;
        if (downloadName != null)
        {
            DownloadPanel.Visibility = Visibility.Visible;
            ShowTextProgress(downloadName, 0, 0);
        }
        RefreshTextControls();
        try
        {
            await action(source.Token);
            if (runtimeVersion != null) localModels = await ollama.Client.ListAsync(source.Token);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        catch (Exception ex)
        {
            if (closing) return;
            if (ex is HttpRequestException { StatusCode: null }) runtimeVersion = null;
            TextProblem.Text = $"{L.Failed} · {ex.Message}";
            TextProblem.Visibility = Visibility.Visible;
        }
        finally
        {
            textOperation = null;
            if (!closing)
            {
                DownloadPanel.Visibility = Visibility.Collapsed;
                RenderTextModels();
            }
        }
    }

    private void ShowTextProgress(string name, long completed, long total)
    {
        bool verify = total > 0 && completed == total;
        TextProgress.IsIndeterminate = total <= 0 || verify;
        TextProgress.Value = total > 0 ? Math.Clamp(100d * completed / total, 0, 100) : 0;
        OllamaStatus.Text = $"{(verify ? L.Verify : L.Downloading)} · {name}" +
            (total > 0 && !verify ? $"  ·  {completed / 1e6:0} / {total / 1e6:0} MB  ·  {TextProgress.Value:0}%" : "");
    }

    private void CancelTextDownload(object sender, RoutedEventArgs args) => textOperation?.Cancel();

    private async void InstallRuntimeClick(object sender, RoutedEventArgs args)
    {
        if (Busy) return;
        await ManageOllamaAsync("Ollama", async token =>
        {
            var progress = new Progress<long>(bytes =>
            {
                if (!closing && textOperation?.Token == token) ShowTextProgress("Ollama", bytes, OllamaRuntime.ArchiveBytes);
            });
            await ollama.InstallAsync(progress, token);
            runtimeVersion = await ollama.ConnectAsync(token);
        });
    }

    private async void PullModelClick(object sender, RoutedEventArgs args)
    {
        if (Busy || TextVariant.SelectedItem is not OllamaTag tag) return;
        await ManageOllamaAsync(tag.Name, token => ollama.Client.PullAsync(tag.Name, new Progress<OllamaProgress>(p =>
        {
            if (!closing && textOperation?.Token == token) ShowTextProgress(tag.Name, p.Completed, p.Total);
        }), token));
    }

    private async Task DeleteTextModelAsync(string name)
    {
        if (Busy || textOperation != null || runtimeVersion == null) return;
        var dialog = FeatureDialog($"{L.Delete} · {name}", Message(L.DeleteOllama), L.Delete);
        dialog.DefaultButton = ContentDialogButton.Close;
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || Busy || closing) return;
        await ManageOllamaAsync(null, async token =>
        {
            await ollama.Client.DeleteAsync(name, token);
            if (!closing) SaveTextChoices(SameTag(TranslationModel, name) ? "" : TranslationModel,
                SameTag(SummaryModel, name) ? "" : SummaryModel);
        });
    }

    private void TagChanged(object sender, SelectionChangedEventArgs args) => RefreshTextControls();

    private void FamilyFocused(object sender, RoutedEventArgs args)
    {
        FamilySearch.ItemsSource = families;
        FamilySearch.IsSuggestionListOpen = true;
    }

    private void FamilySearchChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput) return;
        catalogRequest?.Cancel();
        CatalogWarning.Visibility = Visibility.Collapsed;
        var query = sender.Text.Trim();
        sender.ItemsSource = families.Where(f => f.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        SetVariants(query.Contains(':') && OllamaClient.IsLocalTag(query) ? [new(query)] : []);
    }

    private async void SearchSubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        string family = (args.ChosenSuggestion as string ?? args.QueryText).Trim();
        sender.Text = family;
        await BrowseAsync(family);
    }

    private async Task BrowseAsync(string family, bool refreshFamilies = false, string? preferred = null)
    {
        catalogRequest?.Cancel();
        using var source = new CancellationTokenSource();
        catalogRequest = source;
        var token = source.Token;
        CatalogWarning.Visibility = Visibility.Collapsed;
        CatalogWarning.Text = L.CatalogFallback;
        bool valid = OllamaClient.IsLocalTag(family);
        bool literal = family.Contains(':') || family.StartsWith("hf.co/", StringComparison.OrdinalIgnoreCase);
        SetVariants(!valid ? [] : literal ? [new(family)] :
            OllamaCatalog.OfflineFamilies.ContainsKey(family) ? OllamaCatalog.Fallback(family) : []);
        if (preferred != null)
        {
            var match = TextVariant.Items.OfType<OllamaTag>().FirstOrDefault(t => t.Name == preferred);
            if (match != null) TextVariant.SelectedItem = match;
            else SetVariants([new(preferred)]);
        }
        if (!valid && family.Length > 0) NoLocalTags();
        try
        {
            if (refreshFamilies)
            {
                try { families = await OllamaCatalog.FamiliesAsync(token); }
                catch (Exception) when (!token.IsCancellationRequested) { CatalogWarning.Visibility = Visibility.Visible; }
            }
            if (!valid || literal || token.IsCancellationRequested) return;
            var tags = await OllamaCatalog.TagsAsync(family, token);
            if (token.IsCancellationRequested) return;
            if (preferred != null && !tags.Any(t => t.Name == preferred))
            {
                CatalogWarning.Visibility = Visibility.Visible;
                return;
            }
            SetVariants(tags);
            if (tags.Length == 0) NoLocalTags();
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception)
        {
            if (closing || token.IsCancellationRequested) return;
            SetVariants(OllamaCatalog.Fallback(family));
            CatalogWarning.Visibility = Visibility.Visible;
        }
        finally { if (catalogRequest == source) catalogRequest = null; }

        void NoLocalTags()
        {
            CatalogWarning.Text = L.NoLocalTag;
            CatalogWarning.Visibility = Visibility.Visible;
        }
    }
}
