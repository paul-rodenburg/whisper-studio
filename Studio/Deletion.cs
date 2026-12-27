using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using WhisperStudio.Speech;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private TextBlock? selectedSegment;

    private void SegmentSelectionChanged(object sender, RoutedEventArgs args)
    {
        var text = (TextBlock)sender;
        if (text.SelectedText.Length != 0) selectedSegment = text;
        else if (ReferenceEquals(selectedSegment, text)) selectedSegment = null;
    }

    private void SegmentUnloaded(object sender, RoutedEventArgs args)
    {
        if (ReferenceEquals(selectedSegment, sender)) selectedSegment = null;
    }

    private void SegmentKeyDown(object sender, KeyRoutedEventArgs args)
    {
        if ((args.Key is VirtualKey.Delete or VirtualKey.Back) && sender is TextBlock text &&
            text.SelectedText.Length > 0)
        {
            args.Handled = true;
            DeleteText(text, selectionOnly: true);
        }
    }

    private void DeleteSegment(object sender, RoutedEventArgs args)
    {
        if (sender is Button { Tag: TextBlock text }) DeleteText(text, selectionOnly: false);
    }

    private void DeleteText(TextBlock text, bool selectionOnly)
    {
        if (Selected is not Job job || text.DataContext is not Cue cue || text.Text != cue.Text) return;
        // A virtualized row may have been recycled or replaced since the user selected it.
        int index = 0;
        while (index < job.Cues.Count && !ReferenceEquals(job.Cues[index], cue)) index++;
        if (index == job.Cues.Count) return;

        string selected = text.SelectedText;
        string remaining = "";
        if (selected.Length != 0 && selected != cue.Text)
        {
            // TextPointers count the opening Run boundary. Work in UTF-16 offsets
            // relative to the run, so selecting the second of two identical words works.
            int start = Math.Max(0, text.SelectionStart.Offset - text.Inlines[0].ContentStart.Offset);
            if (start + selected.Length > cue.Text.Length ||
                !cue.Text.AsSpan(start, selected.Length).SequenceEqual(selected)) return;
            remaining = cue.Text.Remove(start, selected.Length);
            if (start > 0 && start < remaining.Length && remaining[start - 1] == ' ' && remaining[start] == ' ')
                remaining = remaining.Remove(start, 1);
            remaining = remaining.Trim();
        }
        else if (selectionOnly && selected.Length == 0) return;

        bool whole = remaining.Length == 0;
        job.Deletions.Push(new(index, cue, whole));
        selectedSegment = null;
        if (whole) job.Cues.RemoveAt(index);
        else job.Cues[index] = cue with { Text = remaining, Words = null };
        SaveChanges(job, index);
    }

    private void UndoDeletion(object sender, RoutedEventArgs args)
    {
        if (Selected is not Job job || !job.Deletions.TryPop(out var deletion)) return;
        if (deletion.Whole) job.Cues.Insert(deletion.Index, deletion.Before);
        else job.Cues[deletion.Index] = deletion.Before;
        SaveChanges(job, deletion.Index);
        Lines.ScrollIntoView(deletion.Before);
    }

    private void SaveChanges(Job job, int row = 0, int offset = 0)
    {
        SaveVersion(job);
        job.Translation = job.Summary = null;
        job.Exported = false;
        job.SavedResults.Clear();
        job.Translate();
        SaveHistory(job);
        SaveQueue();
        if (Selected != job) return;
        ShowSelected();
        UpdateMatches(row, offset);
    }
}
