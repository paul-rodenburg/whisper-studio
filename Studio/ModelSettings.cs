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
        var installed = modelRows.Where(row => row.Item.Cached).ToList();
        string SummaryFor(ModelFamily family, string languages)
        {
            var count = installed.Count(r => r.Item.Family == family);
            return $"{languages}  ·  {L.Installed} · {count}" + (selected.Family == family ? $"  ·  {L.Selected} · {selected.Name}" : "");
        }
        WhisperSummary.Text = SummaryFor(ModelFamily.Whisper, L.WhisperMode);
        ParakeetSummary.Text = SummaryFor(ModelFamily.Parakeet, L.ParakeetMode);
        CohereSummary.Text = SummaryFor(ModelFamily.Cohere, L.CohereMode);
        StorageSummary.Text = $"{L.Installed} · {installed.Count}  ·  {installed.Sum(r => r.Item.Bytes) / 1e6:0} MB";
        ModelsNotice.Message = Busy ? $"{L.Busy}  ·  {selected.Name}"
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
        string message = string.Format(L.RemoveModel, (model.Bytes / 1e6).ToString("0"));
        if (model == Model)
            message += ReplacementFor(model) is { } next ? $"\n{L.Selected} · {next.Name}"
                : $"\n{L.FirstUse} · {Model.Name}";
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
        if (model == Model && ReplacementFor(model) is { } next) ModelPicker.SelectedItem = next;
        RefreshModels();
        Summary();
    }
}
