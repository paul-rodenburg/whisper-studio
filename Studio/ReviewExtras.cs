using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private void UpdateReview(Job? job, bool hasText)
    {
        if (!studioReady) return;
        LoadWave(Busy ? null : job);
        ToolsButton.IsEnabled = !Busy && job != null && (hasText || Versions(job.Id).Any());
        FirstFile.Visibility = ShowIf(job == null);
        RetryCpu.Visibility = ShowIf(DevicePicker.SelectedItem is Device { IsGpu: true } && job?.Stage == Stage.Failed);
        RetryFile.IsEnabled = RetryCpu.IsEnabled = FixModels.IsEnabled = !Busy && download == null;
        FixModels.Content = MissingModel(job) is { } missing ? $"{L.Download} · {missing.GroupName}" : U("Models");
        UpdateResults();
    }

    private Model? MissingModel(Job? job)
    {
        if (job?.Stage != Stage.Failed) return null;
        try { return ResolveEngine(job.Options).Model is { Cached: false } model ? model : null; }
        catch (InvalidDataException) { return null; }
    }

    private async void FixModel(object sender, RoutedEventArgs args)
    {
        if (Busy || download != null) return;
        if (MissingModel(Selected) is not { } model) { OpenModels(sender, args); return; }
        try { await DownloadAsync(model); }
        catch (Exception ex) { await ShowError(ex); }
    }

    private string VersionFolder(Guid id) => Path.Combine(Archive, "Versions", id.ToString("N"));
    private string[] Versions(Guid id)
    {
        var path = VersionFolder(id);
        try { return Directory.Exists(path) ? Directory.GetFiles(path, "*.json").OrderDescending().ToArray() : []; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }
    private void SaveVersion(Job job)
    {
        var currentFile = EntryPath(job.Id);
        if (!File.Exists(currentFile)) return;
        try
        {
            var folder = Directory.CreateDirectory(VersionFolder(job.Id));
            var file = Path.Combine(folder.FullName, $"{DateTime.UtcNow.Ticks:D19}.json");
            File.Copy(currentFile, file);
            foreach (var stale in Versions(job.Id).Skip(25)) File.Delete(stale);
        }
        catch (Exception ex) { StatusLabel.Text = $"{U("Versions")} · {ex.Message}"; }
    }

    private static void RestoreVersion(Job job, SavedTranscript saved)
    {
        if (saved.Id != job.Id || saved.Cues == null) throw new InvalidDataException();
        job.Cues.Clear();
        foreach (var cue in saved.Cues) job.Cues.Add(cue);
        job.SpeakerColors = new(saved.SpeakerColors ?? new());
        job.Bookmarks.Clear();
        job.Bookmarks.AddRange(saved.Bookmarks ?? []);
        job.Deletions.Clear();
    }

    private async void ShowVersions(object sender, RoutedEventArgs args)
    {
        if (Busy || Selected is not Job job) return;
        var files = Versions(job.Id);
        if (files.Length == 0) { await FeatureDialog(U("Versions"), Message(U("NoVersions"))).ShowAsync(); return; }
        var picker = OptionPicker(U("Versions"), files.Select((f,i) => $"{i+1} · {File.GetLastWriteTime(f):G}").ToArray());
        var preview = Message("");
        SavedTranscript? version = null;
        var dialog = Wide(U("Versions"), Fields(picker, Scroll(preview, 290)), U("Restore"));
        void Update()
        {
            version = picker.SelectedIndex < 0 ? null : ReadLocal<SavedTranscript?>(files[picker.SelectedIndex], null);
            dialog.IsPrimaryButtonEnabled = version?.Id == job.Id && version.Cues != null;
            preview.Text = dialog.IsPrimaryButtonEnabled && version?.Cues is { } cues ? Transcript.Render(cues) : L.Failed;
        }
        picker.SelectionChanged += (_, _) => Update();
        Update();
        if (await dialog.ShowAsync() != ContentDialogResult.Primary || version == null) return;
        RestoreVersion(job, version);
        SaveChanges(job);
    }

    private async void CompareTranscripts(object sender, RoutedEventArgs args)
    {
        if (Busy || Selected is not Job job) return;
        LoadHistory();
        var choices = history.Where(h => h.Id != job.Id && h.Cues.Length > 0)
            .OrderByDescending(h => h.Path == job.Path).ThenByDescending(h => h.SavedAt).ToArray();
        if (choices.Length == 0)
        {
            await FeatureDialog(U("CompareText"), Message(U("NeedPair"))).ShowAsync();
            return;
        }
        var picker = OptionPicker(L.History, choices.Select(h => $"{h.Engine} · {h.Name} · {h.Date}").ToArray());
        var rows = new ListView { MaxHeight = 370, SelectionMode = ListViewSelectionMode.None };
        void Update()
        {
            if (picker.SelectedIndex < 0) return;
            var other = choices[picker.SelectedIndex];
            var pairs = new List<Grid>();
            int i = 0, j = 0;
            while (i < job.Cues.Count || j < other.Cues.Length)
            {
                var a = i < job.Cues.Count ? job.Cues[i] : null;
                var b = j < other.Cues.Length ? other.Cues[j] : null;
                if (a != null && b != null && a.End <= b.Start) b = null;
                else if (a != null && b != null && b.End <= a.Start) a = null;
                if (a != null) i++;
                if (b != null) j++;
                var row = Pair(Message(a == null ? "" : $"{a.Timestamp}\n{a.DisplayText}"),
                    Message(b == null ? "" : $"{b.Timestamp}\n{b.DisplayText}"));
                row.MaxWidth = Math.Clamp(Root.ActualWidth - 200, 320, 795);
                row.Width = row.MaxWidth;
                if (a?.DisplayText == b?.DisplayText) row.Opacity = .65;
                pairs.Add(row);
            }
            rows.ItemsSource = pairs;
        }
        picker.SelectionChanged += (_, _) => Update();
        Update();
        await Wide(U("CompareText"), Fields(Pair(Message($"{job.Engine} · {job.Name}"), picker), rows)).ShowAsync();
    }

    private void TintSpeaker(object sender, RoutedEventArgs args) => ColorSpeaker((TextBlock)sender);
    private void SpeakerChanged(FrameworkElement sender, DataContextChangedEventArgs args) => ColorSpeaker((TextBlock)sender);
    private void ColorSpeaker(TextBlock label)
    {
        if (label.DataContext is Cue { Speaker: string name } && Selected?.SpeakerColors.TryGetValue(name, out int color) == true)
        {
            var c = palette[Math.Clamp(color, 0, palette.Length - 1)];
            if (Root.ActualTheme == ElementTheme.Light) c = Windows.UI.Color.FromArgb(255, (byte)(c.R * .42), (byte)(c.G * .42), (byte)(c.B * .42));
            label.Foreground = new SolidColorBrush(c);
        }
        else label.Foreground = (Brush)Application.Current.Resources["AccentTextFillColorPrimaryBrush"];
    }

    private async void SpeakerEditor(object sender, RoutedEventArgs args)
    {
        if (Busy || Selected is not Job job) return;
        var groups = job.Cues.Where(c => c.HasSpeaker).GroupBy(c => c.Speaker!).ToArray();
        if (groups.Length == 0) { await FeatureDialog(U("Speakers"), Message(L.SpeakerTip.Replace("{0:0}", $"{selectedSpeaker.Bytes/1e6:0}"))).ShowAsync(); return; }
        double total = groups.Sum(g => g.Sum(c => (c.End - c.Start).TotalSeconds));
        var panel = Fields(Message(U("Speaking")));
        var edits = new Dictionary<string, (TextBox Name, ComboBox Color)>();
        foreach (var group in groups)
        {
            double seconds = group.Sum(c => (c.End - c.Start).TotalSeconds);
            var name = new TextBox { Text = group.Key, Header = $"{TimeSpan.FromSeconds(seconds):g} · {seconds / Math.Max(total, .001):P0}", MaxLength = 100 };
            var color = ColorPickerFor(job.SpeakerColors.GetValueOrDefault(group.Key, (edits.Count+1)%palette.Length));
            edits.Add(group.Key, (name, color));
            panel.Children.Add(Pair(name, color));
        }
        var dialog = FeatureDialog(U("Speakers"), Scroll(panel), L.Save);
        foreach (var edit in edits.Values)
            edit.Name.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = edits.Values.All(e => !string.IsNullOrWhiteSpace(e.Name.Text))
                && edits.Values.Select(e => e.Name.Text.Trim()).Distinct().Count() == edits.Count;
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        job.SpeakerColors = edits.Values.ToDictionary(e => e.Name.Text.Trim(), e => e.Color.SelectedIndex);
        for (int i = 0; i < job.Cues.Count; i++)
            if (job.Cues[i] is { Speaker: string old } cue) job.Cues[i] = cue with { Speaker = edits[old].Name.Text.Trim() };
        job.Deletions.Clear();
        SaveChanges(job);
    }

    private async void UncertainWords(object sender, RoutedEventArgs args)
    {
        if (Busy || Selected is not Job job) return;
        var words = job.Cues.SelectMany(c => (c.Words ?? []).Where(w => w.Confidence < .6f).Select(w => (Cue:c, Word:w))).ToArray();
        if (words.Length == 0) { await FeatureDialog(U("Uncertain"), Message(U("NoUncertain"))).ShowAsync(); return; }
        int index = 0;
        var label = Message("");
        var excerpt = Message("");
        var back = new Button { Content = "←" };
        var next = new Button { Content = "→" };
        var play = new Button { Content = L.Play };
        void Jump(int step)
        {
            index = (index + step + words.Length) % words.Length;
            var (cue, word) = words[index];
            label.Text = $"{index+1}/{words.Length}   ·   {word.Text}   ·   {word.Confidence:P0}   ·   {word.Start:g}";
            excerpt.Text = cue.Text;
            Lines.ScrollIntoView(cue);
            PlayAt(word.Start);
        }
        back.Click += (_, _) => Jump(-1);
        next.Click += (_, _) => Jump(1);
        play.Click += (_, _) => Jump(0);
        Jump(0);
        if (await FeatureDialog(U("Uncertain"), Fields(label, Scroll(excerpt, 200),
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { back, play, next } }), L.Edit).ShowAsync() == ContentDialogResult.Primary)
            EditCue(new Button { DataContext = words[index].Cue }, args);
    }
}
