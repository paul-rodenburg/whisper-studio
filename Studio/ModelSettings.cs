using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class MainWindow
{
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
        if (Workspace == null || SettingsPane == null) return;
        bool history = ReferenceEquals(args.SelectedItem, HistoryItem);
        Workspace.Visibility = args.IsSettingsSelected || history ? Visibility.Collapsed : Visibility.Visible;
        HistoryPage.Visibility = history ? Visibility.Visible : Visibility.Collapsed;
        if (Workspace.Visibility == Visibility.Collapsed) player.Pause();
        if (history) LoadHistory();
        SettingsPane.Visibility = args.IsSettingsSelected ? Visibility.Visible : Visibility.Collapsed;
        RefreshModels();
    }

    private void InitializeModels()
    {
        initializingModels = true;
        foreach (var model in Speech.Model.All.Append(Speech.Model.Speakers))
        {
            var row = new ModelRow(model);
            row.ActionRequested += ModelAction;
            row.DeleteRequested += ConfirmDeletion;
            modelRows.Add(row);
            var group = model.Family switch
            {
                ModelFamily.Whisper => WhisperRows,
                ModelFamily.Parakeet => ParakeetRows,
                ModelFamily.Cohere => CohereRows,
                ModelFamily.Diarization => SpeakerRows,
                _ => throw new ArgumentOutOfRangeException(nameof(model))
            };
            group.Children.Add(row);
        }
        ModelPicker.ItemsSource = Speech.Model.All;
        ModelPicker.SelectedItem = ReadSelection();
        WhisperSection.IsExpanded = Model.Family == ModelFamily.Whisper;
        ParakeetSection.IsExpanded = Model.Family == ModelFamily.Parakeet;
        CohereSection.IsExpanded = Model.Family == ModelFamily.Cohere;
        initializingModels = false;
    }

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
            preferenceError = "Could not read the previous selection. " + ex.Message;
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
            preferenceError = "This selection applies only to this session. " + ex.Message;
        }
    }

    private void RefreshModels()
    {
        if (ModelPicker?.SelectedItem is not Model selected) return;
        var installed = modelRows.Where(row => row.Item.Cached).ToList();
        string SummaryFor(ModelFamily family, string languages)
        {
            var count = installed.Count(r => r.Item.Family == family);
            return $"{languages}  ·  {count} installed" + (selected.Family == family ? $"  ·  {selected.Name} selected" : "");
        }
        WhisperSummary.Text = SummaryFor(ModelFamily.Whisper, "Automatic or manual language selection");
        ParakeetSummary.Text = SummaryFor(ModelFamily.Parakeet, "Auto-detect only · 25 languages");
        CohereSummary.Text = SummaryFor(ModelFamily.Cohere, "Auto-detect or choose from 14 languages");
        StorageSummary.Text = $"{installed.Count} installed  ·  {installed.Sum(r => r.Item.Bytes) / 1e6:0} MB";
        ModelsNotice.Message = Busy ? $"Stop transcription before changing models. The current batch uses {selected.Name}."
            : preferenceError ?? "";
        ModelsNotice.IsOpen = ModelsNotice.Message.Length > 0;
        foreach (var row in modelRows)
            row.Update(row.Item == selected, Busy || download != null, row.Item == downloading, downloadPercent);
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
            if (model == Speech.Model.Speakers) return;
            ModelPicker.SelectedItem = model;
            return;
        }
        try { await DownloadAsync(model); }
        catch (Exception ex) { await ShowError(ex); }
    }

    private async Task DownloadAsync(Model model)
    {
        using var source = new CancellationTokenSource();
        download = source;
        downloading = model;
        downloadPercent = null;
        StatusLabel.Text = $"Preparing {model.Name}…";
        Refresh();
        try
        {
            var dispatcher = DispatcherQueue;
            await Task.Run(() => model.EnsureAsync(
                message => dispatcher.TryEnqueue(() =>
                {
                    if (download == source && !closing) StatusLabel.Text = message;
                }), source.Token,
                percent => dispatcher.TryEnqueue(() =>
                {
                    if (download != source || closing) return;
                    downloadPercent = percent;
                    foreach (var row in modelRows.Where(r => r.Item == model))
                        row.Update(model == Model, true, true, percent);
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
                Refresh();
                Summary();
            }
        }
    }

    private Model? ReplacementFor(Model model) =>
        Speech.Model.All.FirstOrDefault(m => m != model && m.Cached);

    private async void ConfirmDeletion(Model model)
    {
        if (Busy || download != null || !model.Cached) return;
        string message = $"This removes {model.Bytes / 1e6:0} MB from this PC. You can download the model again at any time.";
        if (model == Model)
            message += ReplacementFor(model) is { } next ? $" {next.Name} will be selected."
                : " With no models installed, the next transcription will download the selected model.";
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, Title = $"Delete {model.Name}?", Content = message,
            PrimaryButtonText = "Delete", CloseButtonText = "Cancel", DefaultButton = ContentDialogButton.Close
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        try { RemoveModel(model); }
        catch (Exception ex) { await ShowError(ex); }
    }

    private void RemoveModel(Model model)
    {
        if (Busy || download != null) return;
        File.Delete(model.LocalPath);
        if (model == Model && ReplacementFor(model) is { } next) ModelPicker.SelectedItem = next;
        RefreshModels();
        Summary();
    }
}
