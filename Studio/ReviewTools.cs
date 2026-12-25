using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private ContentDialog FeatureDialog(string title, object content, string? action = null) => new()
    {
        XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme, FlowDirection = Sidebar.FlowDirection,
        Title = title, Content = content, PrimaryButtonText = action ?? "", CloseButtonText = action == null ? L.Close : L.Cancel
    };

    private static StackPanel Fields(params UIElement[] elements)
    {
        var panel = new StackPanel { Spacing = 8 };
        foreach (var element in elements) panel.Children.Add(element);
        return panel;
    }

    private static TextBlock Message(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };

    private void PlayAt(TimeSpan time)
    {
        if (player.Source == null) return;
        player.PlaybackSession.Position = time;
        player.Play();
    }

    private async void ReviewWords(object sender, RoutedEventArgs args)
    {
        if ((sender as FrameworkElement)?.DataContext is not Cue { Words.Length: > 0 } cue)
        {
            await FeatureDialog(L.FeatureWordreview, Message("Word timings and confidence scores are available on new Whisper transcripts.")).ShowAsync();
            return;
        }
        var grid = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, MaximumRowsOrColumns = 5 };
        var buttons = new List<(Button Button, TimedWord Word)>();
        foreach (var word in cue.Words)
        {
            string confidence = word.Confidence.ToString("P0", L.Culture);
            var button = new Button { Content = word.Confidence < .6f ? word.Text + " ⚠" : word.Text, Margin = new Thickness(2) };
            ToolTipService.SetToolTip(button, $"{word.Start:g} · {confidence}");
            button.Click += (_, _) => PlayAt(word.Start);
            grid.Children.Add(button);
            buttons.Add((button, word));
        }
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(80) };
        timer.Tick += (_, _) =>
        {
            var now = player.PlaybackSession.Position;
            foreach (var (button, word) in buttons)
            {
                bool active = now >= word.Start && now < word.End;
                button.FontWeight = active ? Microsoft.UI.Text.FontWeights.Bold : Microsoft.UI.Text.FontWeights.Normal;
                button.Opacity = active ? 1 : .75;
            }
        };
        timer.Start();
        try
        {
            await FeatureDialog(L.FeatureWordreview, Fields(
                Message("Select a word to play it. ⚠ marks confidence below 60%."),
                new ScrollViewer { MaxHeight = 340, Content = grid })).ShowAsync();
        }
        finally { timer.Stop(); }
    }

    private async void SubtitleEdit(object sender, RoutedEventArgs args)
    {
        if (Busy || Selected is not Job job || (sender as FrameworkElement)?.DataContext is not Cue cue) return;
        int index = job.Cues.IndexOf(cue);
        if (index < 0) return;
        var start = new TextBox { Header = "Start (hh:mm:ss.fff)", Text = cue.Start.ToString("c") };
        var end = new TextBox { Header = "End (hh:mm:ss.fff)", Text = cue.End.ToString("c") };
        var text = new TextBox { Header = L.Transcript, Text = cue.Text, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true };
        var split = new TextBox { Header = "Split time (hh:mm:ss.fff)", Text = (cue.Start + (cue.End - cue.Start) / 2).ToString("c") };
        var action = new ComboBox { Header = L.FeatureAction, ItemsSource = new[] { L.FeatureSavetimingandtext, L.FeatureSplitattextcursor, L.FeatureMergewithnext, L.FeatureRetranscribethistimerange }, SelectedIndex = 0 };
        var hint = Message("");
        var dialog = FeatureDialog(L.FeatureSubtitletiming, Fields(action, start, end, text, split, hint), L.Save);
        void Validate()
        {
            var lines = text.Text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            hint.Text = lines.Length > 2 || lines.Any(line => line.Length > 42)
                ? "This subtitle exceeds two lines or 42 characters per line."
                : "Place the cursor to split text. Retranscription uses the current model and spoken language.";
        }
        text.TextChanged += (_, _) => Validate();
        Validate();
        if (await dialog.ShowAsync() != ContentDialogResult.Primary) return;
        if (!TimeSpan.TryParseExact(start.Text.Trim(), "c", System.Globalization.CultureInfo.InvariantCulture, out var from) ||
            !TimeSpan.TryParseExact(end.Text.Trim(), "c", System.Globalization.CultureInfo.InvariantCulture, out var to) ||
            from < TimeSpan.Zero || to <= from)
        {
            await ShowError(new ArgumentException("Enter a valid start and end time."));
            return;
        }
        var next = index + 1 < job.Cues.Count ? job.Cues[index + 1] : null;
        if (action.SelectedIndex == 2 && next == null) return;
        if (index > 0 && from < job.Cues[index - 1].End ||
            action.SelectedIndex != 2 && next != null && to > next.Start)
        {
            await ShowError(new ArgumentException("Choose a time range that does not overlap adjacent subtitles."));
            return;
        }
        if (action.SelectedIndex == 3)
        {
            await RetranscribeRange(job, index, from, to);
            return;
        }
        if (string.IsNullOrWhiteSpace(text.Text)) return;
        var updated = cue with { Start = from, End = to, Text = text.Text.Trim(), Words = null };
        if (action.SelectedIndex == 1)
        {
            int cursor = text.SelectionStart;
            if (cursor <= 0 || cursor >= text.Text.Length ||
                !TimeSpan.TryParseExact(split.Text.Trim(), "c", System.Globalization.CultureInfo.InvariantCulture, out var at) ||
                at <= from || at >= to || string.IsNullOrWhiteSpace(text.Text[..cursor]) ||
                string.IsNullOrWhiteSpace(text.Text[cursor..]))
            {
                await ShowError(new ArgumentException("Place the cursor between words and choose a split time inside the subtitle."));
                return;
            }
            job.Cues[index] = updated with { End = at, Text = text.Text[..cursor].Trim() };
            job.Cues.Insert(index + 1, updated with { Start = at, Text = text.Text[cursor..].Trim() });
        }
        else if (action.SelectedIndex == 2 && next != null)
        {
            job.Cues[index] = updated with { End = next.End, Text = updated.Text + "\n" + next.Text };
            job.Cues.RemoveAt(index + 1);
        }
        else job.Cues[index] = updated;
        job.Deletions.Clear();
        SaveChanges(job, index);
    }

    private async Task RetranscribeRange(Job job, int index, TimeSpan from, TimeSpan to)
    {
        if (Busy || download != null || DevicePicker.SelectedItem is not Device device) return;
        using var source = new CancellationTokenSource();
        batch = source;
        Refresh();
        try
        {
            using var engine = await LoadEngineAsync(Model, device, SelectedLanguage.Code, false, source);
            var replacement = new List<Cue>();
            bool cleanup = CleanAudio.IsChecked == true;
            await Task.Run(() => engine.RunAsync(Media.DecodeAsync(job.Path, source.Token, from, to - from, cleanup),
                replacement.Add, _ => { }, source.Token), source.Token);
            if (replacement.Count == 0) throw new InvalidOperationException(L.NoSpeech);
            var previous = job.Cues[index];
            var cues = replacement.Where(c => c.Start + from < to).Select(c => c with
            {
                Start = c.Start + from, End = c.End + from > to ? to : c.End + from,
                Speaker = previous.Speaker, Words = c.Words?.Select(w => w with { Start = w.Start + from, End = w.End + from }).ToArray()
            }).ToArray();
            if (cues.Length == 0) throw new InvalidOperationException(L.NoSpeech);
            job.Cues.RemoveAt(index);
            foreach (var cue in cues) job.Cues.Insert(index++, cue);
            job.Deletions.Clear();
            SaveChanges(job);
        }
        catch (OperationCanceledException) when (source.IsCancellationRequested) { }
        catch (Exception ex) { await ShowError(ex); }
        finally { batch = null; if (!closing) { Refresh(); Summary(); } }
    }

    private async void EditBookmark(object sender, RoutedEventArgs args)
    {
        if (Selected is not Job job || (sender as FrameworkElement)?.DataContext is not Cue cue) return;
        var marker = job.Bookmarks.FirstOrDefault(b => b.At == cue.Start);
        var note = new TextBox { Header = L.FeatureNote, Text = marker?.Note ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
        var dialog = FeatureDialog($"Bookmark · {cue.Timestamp}", note, L.Save);
        if (marker != null) dialog.SecondaryButtonText = L.Delete;
        var result = await dialog.ShowAsync();
        if (result == ContentDialogResult.None) return;
        if (marker != null) job.Bookmarks.Remove(marker);
        if (result == ContentDialogResult.Primary) job.Bookmarks.Add(new(cue.Start, note.Text.Trim()));
        SaveHistory(job);
        SaveQueue();
    }

    private async void ShowBookmarks(object sender, RoutedEventArgs args)
    {
        if (Selected is not Job job) return;
        var list = new StackPanel { Spacing = 4 };
        foreach (var bookmark in job.Bookmarks.OrderBy(b => b.At))
        {
            var entry = new HyperlinkButton { Content = $"{bookmark.At:c}  {bookmark.Note}" };
            entry.Click += (_, _) => PlayAt(bookmark.At);
            list.Children.Add(entry);
        }
        if (list.Children.Count == 0) list.Children.Add(Message("Use the menu beside a subtitle to add a bookmark."));
        await FeatureDialog(L.FeatureBookmarks, new ScrollViewer { Content = list, MaxHeight = 350 }).ShowAsync();
    }
}
