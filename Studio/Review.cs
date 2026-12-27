using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.System;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private readonly MediaPlayer player = new() { AutoPlay = false };
    private Job? reviewing;
    private readonly List<(int Row, int Offset)> matches = [];
    private int match = -1;
    private TextBlock? highlighted;

    private void InitializeReview()
    {
        PlayerView.SetMediaPlayer(player);
        var dispatcher = DispatcherQueue;
        player.MediaFailed += (_, _) => dispatcher.TryEnqueue(() =>
        {
            if (!closing) PlayerError.Text = L.CantPlay;
        });
    }

    private void ReviewJob(Job? job)
    {
        bool capturing = job is { Recording: true, Stage: Stage.Running };
        if (capturing) job = null;
        if (reviewing != job)
        {
            reviewing = job;
            player.Pause();
            player.Source = null;
            PlayerError.Text = "";
            PlayerArea.Visibility = job == null ? Visibility.Collapsed : Visibility.Visible;
            FindPanel.Visibility = Visibility.Collapsed;
            ClearHighlight();
            Query.Text = Replacement.Text = "";
            if (job != null)
            {
                try
                {
                    if (File.Exists(job.Path)) player.Source = MediaSource.CreateFromUri(new Uri(Path.GetFullPath(job.Path)));
                    else PlayerError.Text = L.Missing;
                }
                catch (Exception ex) { PlayerError.Text = ex.Message; }
            }
        }
        FindButton.IsEnabled = job is { Cues.Count: > 0 } && job.Stage != Stage.Running;
        if (!FindButton.IsEnabled) FindPanel.Visibility = Visibility.Collapsed;
    }

    private void SeekCue(object sender, RoutedEventArgs args)
    {
        if (((FrameworkElement)sender).DataContext is not Cue cue || player.Source == null) return;
        try
        {
            player.PlaybackSession.Position = cue.Start;
            player.Play();
        }
        catch (Exception ex) { PlayerError.Text = ex.Message; }
    }

    private async void EditCue(object sender, RoutedEventArgs args)
    {
        if (Selected is not Job job || ((FrameworkElement)sender).DataContext is not Cue cue) return;
        if (job.Stage == Stage.Running) { StatusLabel.Text = L.Busy; return; }
        var text = new TextBox { Header = L.Transcript, Text = cue.Text, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 96, MaxHeight = 280 };
        var speaker = new TextBox { Header = L.Speaker, Text = cue.Speaker ?? "", PlaceholderText = L.NameHint, MaxLength = 100 };
        var rename = new CheckBox { Content = string.Format(L.Rename, cue.Speaker), IsChecked = true,
            Visibility = cue.HasSpeaker ? Visibility.Visible : Visibility.Collapsed };
        var fields = new StackPanel { Spacing = 12, MinWidth = 340 };
        fields.Children.Add(text);
        fields.Children.Add(speaker);
        fields.Children.Add(rename);
        var dialog = new ContentDialog
        {
            XamlRoot = Root.XamlRoot, RequestedTheme = Root.RequestedTheme, FlowDirection = Sidebar.FlowDirection,
            Title = L.Edit + " · " + cue.Timestamp, Content = fields,
            PrimaryButtonText = L.Save, CloseButtonText = L.Cancel
        };
        text.TextChanged += (_, _) => dialog.IsPrimaryButtonEnabled = !string.IsNullOrWhiteSpace(text.Text);
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            ApplyEdit(job, cue, text.Text.Trim(), speaker.Text.Trim(), rename.IsChecked == true);
    }

    private void ApplyEdit(Job job, Cue cue, string text, string speaker, bool rename)
    {
        int index = job.Cues.IndexOf(cue);
        if (index < 0) return;
        job.Deletions.Clear();
        string? name = speaker.Length == 0 ? null : speaker;
        job.Cues[index] = cue with { Text = text, Words = cue.Text == text ? cue.Words : null, Speaker = name };
        if (rename && cue.HasSpeaker && name != cue.Speaker)
        {
            for (int i = 0; i < job.Cues.Count; i++)
                if (job.Cues[i].Speaker == cue.Speaker) job.Cues[i] = job.Cues[i] with { Speaker = name };
        }
        SaveChanges(job);
    }

    private void ToggleFind(object sender, RoutedEventArgs args)
    {
        if (FindPanel.Visibility == Visibility.Visible)
        {
            FindPanel.Visibility = Visibility.Collapsed;
            Lines.SelectedIndex = -1;
            ClearHighlight();
        }
        else
        {
            FindPanel.Visibility = Visibility.Visible;
            UpdateMatches();
            Query.Focus(FocusState.Programmatic);
            Query.SelectAll();
        }
    }

    private void FindKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if (args.Key == VirtualKey.Enter) MoveMatch(1);
        else if (args.Key == VirtualKey.Escape) ToggleFind(sender, args);
        else return;
        args.Handled = true;
    }

    private void QueryChanged(object sender, TextChangedEventArgs args) => UpdateMatches();
    private void PreviousMatch(object sender, RoutedEventArgs args) => MoveMatch(-1);
    private void NextMatch(object sender, RoutedEventArgs args) => MoveMatch(1);

    private void UpdateMatches(int row = 0, int offset = 0)
    {
        ClearHighlight();
        matches.Clear();
        match = -1;
        Lines.SelectedIndex = -1;
        if (Selected is Job job && Query.Text.Length > 0)
        {
            for (int i = 0; i < job.Cues.Count; i++)
            {
                string text = job.Cues[i].Text;
                int at = 0;
                while ((at = text.IndexOf(Query.Text, at, StringComparison.OrdinalIgnoreCase)) >= 0)
                {
                    matches.Add((i, at));
                    at += Query.Text.Length;
                }
            }
        }
        MatchCount.Text = Query.Text.Length == 0 ? "" : "0 / 0";
        int start = matches.FindIndex(m => m.Row > row || m.Row == row && m.Offset >= offset);
        if (start >= 0) match = start - 1;
        MoveMatch(1);
    }

    private void MoveMatch(int step)
    {
        if (matches.Count == 0) return;
        match = (match + step + matches.Count) % matches.Count;
        Lines.SelectedIndex = matches[match].Row;
        Lines.ScrollIntoView(Lines.SelectedItem);
        MatchCount.Text = $"{match + 1} / {matches.Count}";
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, HighlightMatch);
    }

    private void ClearHighlight()
    {
        highlighted?.TextHighlighters.Clear();
        highlighted = null;
    }

    private void HighlightMatch()
    {
        ClearHighlight();
        if (match < 0 || FindPanel.Visibility != Visibility.Visible) return;
        var (row, start) = matches[match];
        if (Lines.ContainerFromIndex(row) is not ListViewItem item ||
            item.ContentTemplateRoot is not FrameworkElement root ||
            root.FindName("SegmentText") is not TextBlock text || start + Query.Text.Length > text.Text.Length) return;
        var marker = new TextHighlighter
        {
            Background = new SolidColorBrush(Microsoft.UI.Colors.Gold),
            Foreground = new SolidColorBrush(Microsoft.UI.Colors.Black)
        };
        marker.Ranges.Add(new TextRange { StartIndex = start, Length = Query.Text.Length });
        text.TextHighlighters.Add(marker);
        highlighted = text;
    }

    private void ReplaceOne(object sender, RoutedEventArgs args)
    {
        if (Selected is not Job job || match < 0 || job.Stage == Stage.Running) return;
        var (index, offset) = matches[match];
        var cue = job.Cues[index];
        job.Deletions.Clear();
        var result = cue.Text.Remove(offset, Query.Text.Length).Insert(offset, Replacement.Text);
        if (string.IsNullOrWhiteSpace(result)) job.Cues.RemoveAt(index);
        else job.Cues[index] = cue with { Text = result, Words = null };
        SaveChanges(job, index, offset + Replacement.Text.Length);
    }

    private void ReplaceAll(object sender, RoutedEventArgs args)
    {
        if (Selected is not Job job || Query.Text.Length == 0 || job.Stage == Stage.Running) return;
        int count = matches.Count;
        if (count == 0) return;
        job.Deletions.Clear();
        foreach (int i in matches.Select(m => m.Row).Distinct().OrderDescending())
        {
            var cue = job.Cues[i];
            var result = cue.Text.Replace(Query.Text, Replacement.Text, StringComparison.OrdinalIgnoreCase);
            if (string.IsNullOrWhiteSpace(result)) job.Cues.RemoveAt(i);
            else job.Cues[i] = cue with { Text = result, Words = null };
        }
        SaveChanges(job);
        if (!Busy && saveWarning == null) StatusLabel.Text = $"{L.Replaced} · {count}";
    }
}
