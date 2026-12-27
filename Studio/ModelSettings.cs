using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private Model selectedSpeaker = Speech.Model.Speakers;
    private readonly List<ModelRow> modelRows = [];
    private CancellationTokenSource? download;
    private Model? downloading;
    private int? downloadPercent;
    private bool initializingModels;
    private string? preferenceError;

#if SMOKE_TEST
    private readonly string preferencePath = Path.GetFullPath("artifacts/selected-model.test");
#else
    private readonly string preferencePath = Path.Combine(Speech.Model.Folder, "selected-model.txt");
#endif

    private void Navigate(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (Workspace == null || SettingsPane == null || ModelsPane == null) return;
        bool history = ReferenceEquals(args.SelectedItem, HistoryItem);
        bool models = ReferenceEquals(args.SelectedItem, ModelsItem);
        ModelsPane.Visibility = models ? Visibility.Visible : Visibility.Collapsed;
        Workspace.Visibility = args.IsSettingsSelected || history || models ? Visibility.Collapsed : Visibility.Visible;
        HistoryPage.Visibility = history ? Visibility.Visible : Visibility.Collapsed;
        if (Workspace.Visibility == Visibility.Collapsed) player.Pause();
        if (history) LoadHistory();
        if (models) RefreshHardware();
        SettingsPane.Visibility = args.IsSettingsSelected ? Visibility.Visible : Visibility.Collapsed;
        RefreshModels();
    }

    private async void OpenModelsFolder(object sender, RoutedEventArgs args)
    {
        ModelsFolderButton.IsEnabled = false;
        try
        {
            var directory = Directory.CreateDirectory(Speech.Model.Folder);
            var folder = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(directory.FullName);
            if (!await Windows.System.Launcher.LaunchFolderAsync(folder))
                throw new IOException($"{L.ModelsFolderError}\n{directory.FullName}");
        }
        catch (Exception ex) { await ShowError(ex); }
        finally { if (!closing) ModelsFolderButton.IsEnabled = true; }
    }

    private void InitializeModels()
    {
        ToolTipService.SetToolTip(ModelsFolderButton, Speech.Model.Folder);
        initializingModels = true;
        foreach (var variants in Speech.Model.Catalog.GroupBy(m => m.GroupName))
        {
            var row = new ModelRow(variants.ToArray());
            row.VariantChanged += RefreshModels;
            row.ActionRequested += ModelAction;
            row.DeleteRequested += ConfirmDeletion;
            modelRows.Add(row);
            var group = row.Item.Family switch
            {
                ModelFamily.Whisper => WhisperRows,
                ModelFamily.Parakeet => ParakeetRows,
                ModelFamily.Cohere => CohereRows,
                ModelFamily.Diarization => SpeakerRows,
                _ => throw new ArgumentOutOfRangeException(nameof(variants))
            };
            group.Children.Add(row);
        }
        SetModelChoices(ReadSelection());
        WhisperSection.IsExpanded = Model.Family == ModelFamily.Whisper;
        ParakeetSection.IsExpanded = Model.Family == ModelFamily.Parakeet;
        CohereSection.IsExpanded = Model.Family == ModelFamily.Cohere;
        initializingModels = false;
    }

    // Keep the toolbar short: each checkpoint's default plus installed and saved variants.
    private void SetModelChoices(Model selected)
    {
        var choices = Speech.Model.All.GroupBy(m => m.GroupName)
            .SelectMany(group => group.Where((m, i) => i == 0 || m == selected || advanced && m.Cached)).ToArray();
        if (ModelPicker.ItemsSource is not Model[] current || !current.SequenceEqual(choices))
            ModelPicker.ItemsSource = choices;
        ModelPicker.SelectedItem = selected;
    }

    private void SelectSpeaker(string? path)
    {
        selectedSpeaker = Speech.Model.SpeakerModels.FirstOrDefault(m => m.RemotePath == path)
            ?? Speech.Model.SpeakerModels.FirstOrDefault(m => m.Cached) ?? Speech.Model.Speakers;
        foreach (var row in modelRows) row.ShowVariant(selectedSpeaker);
        RefreshModels();
    }

    private Model ActiveModel(Model model) =>
        model.Family == ModelFamily.Diarization ? selectedSpeaker : Model;

    private Model ReadSelection()
    {
        try
        {
            if (File.Exists(preferencePath))
            {
                string saved = File.ReadAllText(preferencePath).Trim();
                var match = Speech.Model.All.FirstOrDefault(m => m.RemotePath == saved);
                if (match != null) return match;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            preferenceError = L.Selected + " · " + L.Failed + " · " + ex.Message;
        }
        return Speech.Model.All.FirstOrDefault(m => m.Cached) ?? Speech.Model.All[0];
    }

    private void SaveSelection(Model model)
    {
        if (initializingModels) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(preferencePath)!);
            File.WriteAllText(preferencePath, model.RemotePath);
            preferenceError = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            preferenceError = L.Save + " · " + L.Failed + " · " + ex.Message;
        }
    }

    private void RefreshModels()
    {
        if (ModelPicker?.SelectedItem is not Model selected) return;
        var installed = Speech.Model.Catalog.Where(m => m.Cached).ToHashSet();
        ToolTipService.SetToolTip(IdentifySpeakers, U("DiarizationTip") + "\n" + L.Format(L.SpeakerTip, selectedSpeaker.Bytes / 1_000_000d));
        ToolTipService.SetToolTip(SpeakerSection, U("DiarizationTip"));
        string SummaryFor(ModelFamily family, string languages)
        {
            var count = installed.Count(r => r.Family == family);
            return $"{languages}  ·  {L.Installed} · {count}" + (selected.Family == family ? $"  ·  {L.Selected} · {(advanced ? selected.Name : selected.GroupName)}" : "");
        }
        WhisperSummary.Text = SummaryFor(ModelFamily.Whisper, L.WhisperMode + "  ·  .en = " + L.LanguageName("en", "English"));
        ParakeetSummary.Text = SummaryFor(ModelFamily.Parakeet, L.Languages25 + " (v3)  ·  " + L.LanguageName("en", "English") + " (v2)  ·  " + L.LanguageName("ja", "Japanese") + " (JA)");
        CohereSummary.Text = SummaryFor(ModelFamily.Cohere, L.CohereMode);
        StorageSummary.Text = $"{L.Installed} · {installed.Count}  ·  {installed.Sum(r => r.Bytes) / 1e6:0} MB";
        ModelsNotice.Message = Busy ? $"{L.Busy}  ·  {selected.Name}"
            : preferenceError ?? "";
        ModelsNotice.IsOpen = ModelsNotice.Message.Length > 0;
        foreach (var row in modelRows)
            row.Update(ActiveModel(row.Item), installed, Busy || download != null, downloading, downloadPercent, advanced);
    }

    private async void ModelAction(Model model)
    {
        if (Busy) return;
        if (downloading == model)
        {
            download?.Cancel();
            return;
        }
        if (download != null) return;
        if (model.Cached)
        {
            if (model.Family == ModelFamily.Diarization)
            {
                SelectSpeaker(model.RemotePath);
                RememberTranscriptionSettings();
            }
            else SetModelChoices(model);
            return;
        }
        try { await DownloadAsync(model); }
        catch (Exception ex) { await ShowError(ex); }
    }

    private static string DownloadStatus(string message)
    {
        if (message.StartsWith("Downloading ", StringComparison.Ordinal)) return L.Downloading + message[11..];
        if (message.StartsWith("Verifying ", StringComparison.Ordinal)) return L.Verify + message[9..];
        if (message == "Connecting to Hugging Face…") return L.Preparing + " Hugging Face";
        return message;
    }

    private async Task DownloadAsync(Model model)
    {
        using var source = new CancellationTokenSource();
        download = source;
        downloading = model;
        downloadPercent = null;
        StatusLabel.Text = $"{L.Preparing} {model.Name}";
        Refresh();
        try
        {
            var dispatcher = DispatcherQueue;
            await Task.Run(() => model.EnsureAsync(
                message => dispatcher.TryEnqueue(() =>
                {
                    if (download == source && !closing) StatusLabel.Text = DownloadStatus(message);
                }), source.Token,
                percent => dispatcher.TryEnqueue(() =>
                {
                    if (download != source || closing) return;
                    downloadPercent = percent;
                    foreach (var row in modelRows.Where(r => r.Item == model))
                        row.ReportProgress(percent);
                })), source.Token);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        finally
        {
            download = null;
            downloading = null;
            downloadPercent = null;
            if (!closing)
            {
                var browsed = modelRows.FirstOrDefault(r => r.Item == model);
                SetModelChoices(Model);
                browsed?.ShowVariant(model);
                Refresh();
                Summary();
            }
        }
    }

    private Model? ReplacementFor(Model model) =>
        (model.Family == ModelFamily.Diarization ? Speech.Model.SpeakerModels : Speech.Model.All)
            .FirstOrDefault(m => m != model && m.Cached);

    private async void ConfirmDeletion(Model model)
    {
        if (Busy || download != null || !model.Cached) return;
        string message = string.Format(L.RemoveModel, (model.Bytes / 1e6).ToString("0"));
        if (model == ActiveModel(model))
            message += ReplacementFor(model) is { } next ? $"\n{L.Selected} · {next.Name}"
                : $"\n{L.FirstUse} · {model.Name}";
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme, FlowDirection = Sidebar.FlowDirection,
            Title = $"{L.Delete} · {model.Name}", Content = message,
            PrimaryButtonText = L.Delete, CloseButtonText = L.Cancel, DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try { RemoveModel(model); }
        catch (Exception ex) { await ShowError(ex); }
    }

    private void RemoveModel(Model model)
    {
        if (Busy || download != null) return;
        File.Delete(model.LocalPath);
        if (model == selectedSpeaker)
        {
            SelectSpeaker(ReplacementFor(model)?.RemotePath ?? model.RemotePath);
            RememberTranscriptionSettings();
        }
        else if (model.Family != ModelFamily.Diarization)
            SetModelChoices(model == Model ? ReplacementFor(model) ?? model : Model);
        RefreshModels();
        Summary();
    }
}
