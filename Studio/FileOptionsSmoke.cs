#if SMOKE_TEST
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Automation.Provider;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private static IEnumerable<FrameworkElement> ChildrenOf(DependencyObject root)
    {
        if (root is FrameworkElement element) yield return element;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var child in ChildrenOf(VisualTreeHelper.GetChild(root, i))) yield return child;
    }

    private FrameworkElement[] OpenElements() => VisualTreeHelper.GetOpenPopupsForXamlRoot(Root.XamlRoot)
        .SelectMany(p => ChildrenOf(p.Child)).ToArray();

    private async Task TestFileOptionsAsync()
    {
        if (!TryFileTime("1:03.5", out var stamp) || stamp != TimeSpan.FromSeconds(63.5) ||
            TryFileTime("04:66", out _) || TryFileTime("-3:00", out _) || TryFileTime("NaN:00", out _))
            throw new Exception("Invalid time parsing.");
        export = new();
        SetModelChoices(Speech.Model.All[0]);
        SelectLanguage(Language.Whisper.First(l => l.Code == "nl"));
        CleanAudio.IsChecked = IdentifySpeakers.IsChecked = false;
        AddPaths(new[] { "test.mp4", "jfk.wav", "other.flac" }.Select(p => Path.GetFullPath("artifacts/" + p)));
        var first = jobs[0];
        var target = jobs[1];
        var third = jobs[2];
        await Task.Delay(500);
        var row = (ListViewItem)Queue.ContainerFromItem(target);
        var menu = row.ContextFlyout as MenuFlyout ?? throw new Exception("No context menu on the queue item.");
        menu.ShowAt(row);
        await Task.Delay(350);
        if (!menu.IsOpen || menu.Items.Count < 8 || menu.Items[0] is not MenuFlyoutItem item || !item.IsEnabled ||
            item.Text != L.FileOptions + "…" || menu.Items[2].IsEnabled) throw new Exception("File menu state invalid.");
        var presenter = OpenElements().OfType<MenuFlyoutPresenter>().FirstOrDefault();
        if (presenter == null || !ChildrenOf(presenter).Contains(item) || item.ActualWidth <= 0)
            throw new Exception("The file menu did not render.");
        ((IInvokeProvider)FrameworkElementAutomationPeer.CreatePeerForElement(item).GetPattern(PatternInterface.Invoke)).Invoke();
        for (int n = 0; n < 60 && !OpenElements().OfType<ContentDialog>().Any(); n++) await Task.Delay(80);
        await Task.Delay(400);
        var dialog = OpenElements().OfType<ContentDialog>().FirstOrDefault() ?? throw new Exception("File settings did not open.");
        var fields = ChildrenOf((FrameworkElement)dialog.Content).ToArray();
        ComboBox Pick(string label) => fields.OfType<ComboBox>().Single(x => x.Header as string == label);
        TextBox Input(string label) => fields.OfType<TextBox>().Single(x => x.Header as string == label);
        var model = Pick(L.Model);
        var parakeet = Speech.Model.All.First(m => m.IsParakeet);
        model.SelectedItem = parakeet;
        if (Pick(L.Spoken).IsEnabled || Input(L.FileTerms).Visibility != Visibility.Collapsed) throw new Exception("Language restrictions lost.");
        model.SelectedItem = Speech.Model.All[0];
        Pick(L.Spoken).SelectedItem = Language.Whisper.First(l => l.Code == "en");
        Pick(L.FeatureCleanaudio).SelectedIndex = 1;
        Input(L.FileTerms).Text = "Americans";
        Input(L.FileStart).Text = "00:00:02";
        Input(L.FileEnd).Text = "00:00:01";
        await Task.Delay(100);
        if (dialog.IsPrimaryButtonEnabled || dialog.IsSecondaryButtonEnabled) throw new Exception("Reversed file range accepted.");
        Input(L.FileEnd).Text = "00:00:10";
        await Task.Delay(100);
        if (!dialog.IsPrimaryButtonEnabled) throw new Exception("Valid file range rejected.");
        await Capture("file-options", dialog);
        var save = ChildrenOf(dialog).OfType<Button>().First(b => b.Name == "PrimaryButton");
        ((IInvokeProvider)FrameworkElementAutomationPeer.CreatePeerForElement(save).GetPattern(PatternInterface.Invoke)).Invoke();
        for (int n = 0; n < 60 && !target.Customized; n++) await Task.Delay(80);
        if (first.Customized || !target.Customized || target.Options.Language != "en" || target.Options.Cleanup != true ||
            target.Options.Terms != "Americans" || target.Options.ModelPath != Model.RemotePath || SelectedLanguage.Code != "nl")
            throw new Exception("Changed options did not stay with their file.");
        await MoveFileAsync(target, -1);
        await Task.Delay(250);
        if (jobs[0] != target || jobs[1] != first) throw new Exception("Reordering failed.");
        await Capture("queue-file-options");
        string folder = Path.Combine(dataFolder, "Exports", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        ApplyFileOptions(target, target.Options with { ExportFormat = 1, ExportFolder = folder });
        var pending = ReadLocal(QueuePath, Array.Empty<PendingJob>());
        if (pending.Length != 3 || pending[0].Options != target.Options || pending[1].Options != new JobOptions())
            throw new Exception("File settings were not persisted in queue order.");
        await RunOneAsync(target);
        if (target.Stage != Stage.Complete || target.Cues.Count == 0 || target.Cues.Any(c =>
            c.Start < TimeSpan.FromSeconds(2) || c.End > TimeSpan.FromSeconds(10.01)) ||
            first.Stage != Stage.Waiting || third.Stage != Stage.Waiting || !target.Exported ||
            !Directory.EnumerateFiles(folder, "*.srt").Any())
            throw new Exception("Isolated run, clip timing or SRT export failed. " + target.Error);
        var saved = System.Text.Json.JsonSerializer.Deserialize<SavedTranscript>(File.ReadAllText(EntryPath(target.Id)));
        if (saved?.Options != target.Options) throw new Exception("History lost file options.");
        var original = target.Cues.First();
        await RunOneAsync(target);
        if (jobs.Count != 4 || jobs[1].Stage != Stage.Complete || jobs[1].Id == target.Id ||
            target.Cues.First() != original || !File.Exists(EntryPath(target.Id)))
            throw new Exception("Rerun replaced the original file.");
        ApplyFileOptions(first, new(ModelPath: parakeet.RemotePath, End: TimeSpan.FromSeconds(10)));
        ApplyFileOptions(third, new(Cleanup: true));
        ApplyFileOptions(third, new());
        await RunJobsAsync([first, third]);
        if (first.Stage != Stage.Complete || third.Stage != Stage.Complete || first.Engine != parakeet.Name ||
            third.Engine != Model.Name || third.Customized || SelectedLanguage.Code != "nl" || Model != Speech.Model.All[0])
            throw new Exception($"Mixed batch failed: {first.Error} {third.Error}");
        File.AppendAllText("artifacts/smoke.log", "Per-file settings, context menu, clip, SRT, rerun and mixed batch PASS\n");
    }
}
#endif
