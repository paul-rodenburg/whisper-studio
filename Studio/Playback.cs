using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI;
using Windows.Media.Playback;
using Windows.Media.Core;
using Windows.Foundation;
using WhisperStudio.Speech;
using Path = System.IO.Path;

namespace WhisperStudio;

public sealed partial class MainWindow
{
    private readonly DispatcherTimer playbackTimer = new() { Interval = TimeSpan.FromMilliseconds(85) };
    private CancellationTokenSource? waveSource;
    private double waveDuration, waveStart, waveEnd;
    private float[] peaks = [];
    private bool dragging;
    private Cue? playingCue;
    private int playingIndex, playingLength;
    private Job? waveJob;

    private void InitializePlayback()
    {
        playbackTimer.Tick += (_, _) =>
        {
            if (closing || reviewing == null || player.Source == null || Workspace.Visibility != Visibility.Visible) return;
            var at = player.PlaybackSession.Position;
            if (waveDuration > 0) Canvas.SetLeft(PlayHead, WaveBar.ActualWidth * Math.Clamp(at.TotalSeconds / waveDuration, 0, 1));
            if (player.PlaybackSession.PlaybackState == MediaPlaybackState.Playing &&
                FindPanel.Visibility != Visibility.Visible && selectedSegment == null && ReviewTabs.SelectedItem == ReviewTabs.Items[0])
                HighlightPlaying(reviewing, at);
        };
        playbackTimer.Start();
    }

    private static int CueAt(IList<Cue> cues, TimeSpan at)
    {
        int left = 0, right = cues.Count;
        while (left < right)
        {
            int mid = (left + right) / 2;
            if (cues[mid].Start <= at) left = mid + 1;
            else right = mid;
        }
        return left > 0 && at < cues[left - 1].End ? left - 1 : -1;
    }

    // Word timings leave gaps. Hold the last spoken word so the highlight doesn't jump to the whole segment.
    private static (int Offset, int Length) SpokenRange(string text, TimedWord[]? words, TimeSpan at)
    {
        (int Offset, int Length)? spoken = null;
        int next = 0;
        foreach (var word in words ?? [])
        {
            int start = text.IndexOf(word.Text, next, StringComparison.OrdinalIgnoreCase);
            if (start < 0) continue;
            if (spoken != null && word.Start > at) break;
            spoken = (start, word.Text.Length);
            next = start + word.Text.Length;
        }
        return spoken ?? (0, text.Length);
    }

    private void HighlightPlaying(Job job, TimeSpan at)
    {
        int index = CueAt(job.Cues, at);
        if (index < 0) { ClearHighlight(); playingCue = null; return; }
        var cue = job.Cues[index];
        if (cue != playingCue)
        {
            playingCue = cue;
            Lines.ScrollIntoView(cue);
            ClearHighlight();
        }
        if (Lines.ContainerFromIndex(index) is not ListViewItem item ||
            item.ContentTemplateRoot is not FrameworkElement container ||
            container.FindName("SegmentText") is not TextBlock text) return;
        var (offset, length) = SpokenRange(text.Text, cue.Words, at);
        if (text == highlighted && offset == playingIndex && length == playingLength) return;
        playingLength = length;
        ClearHighlight();
        var mark = new TextHighlighter { Background = new SolidColorBrush(Colors.Gold), Foreground = new SolidColorBrush(Colors.Black) };
        mark.Ranges.Add(new TextRange { StartIndex = offset, Length = length });
        text.TextHighlighters.Add(mark);
        highlighted = text;
        playingIndex = offset;
    }

    private async void LoadWave(Job? job)
    {
        if (job == waveJob) return;
        waveSource?.Cancel();
        waveJob = job;
        waveStart = waveEnd = 0;
        dragging = UseRange.IsEnabled = false;
        RangeFill.Width = waveDuration = 0;
        WaveArea.Visibility = Visibility.Collapsed;
        Peaks.Data = null;
        peaks = [];
        if (job == null || !File.Exists(job.Path)) return;
        using var source = new CancellationTokenSource();
        waveSource = source;
        var token = source.Token;
        try
        {
            await Task.Delay(350, token);
            var duration = await Media.DurationAsync(job.Path, token);
            if (duration == null || token.IsCancellationRequested) return;
            double seconds = duration.Value.TotalSeconds;
            var data = await Task.Run(async () =>
            {
                long n = 0;
                var bins = new float[1600];
                double scale = bins.Length / (seconds * Media.Rate);
                await foreach (var window in Media.DecodeAsync(job.Path, token))
                {
                    foreach (float sample in window.Samples)
                    {
                        int bin = (int)Math.Min(bins.Length - 1, n++ * scale);
                        bins[bin] = Math.Max(bins[bin], Math.Abs(sample));
                    }
                }
                return bins;
            }, token);
            if (token.IsCancellationRequested || closing) return;
            peaks = data;
            waveDuration = seconds;
            WaveArea.Visibility = Visibility.Visible;
            DrawPeaks();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { System.Diagnostics.Debug.WriteLine(ex.Message); }
        finally { if (waveSource == source) waveSource = null; }
    }

    private void WaveResized(object sender, SizeChangedEventArgs args) => DrawPeaks();
    private void DrawPeaks()
    {
        if (peaks.Length == 0 || WaveBar.ActualWidth < 2) return;
        var lines = new GeometryGroup();
        int width = (int)WaveBar.ActualWidth;
        var max = Math.Max(.001f, peaks.Max());
        for (int x = 0; x < width; x += 2)
        {
            float peak = 0;
            for (int i = x * peaks.Length / width; i < Math.Min(peaks.Length, (x + 2) * peaks.Length / width); i++)
                peak = Math.Max(peak, peaks[i]);
            double height = 1 + 19 * Math.Sqrt(peak / max);
            lines.Children.Add(new LineGeometry { StartPoint = new Point(x, 22 - height), EndPoint = new Point(x, 22 + height) });
        }
        Peaks.Data = lines;
        DrawRange();
    }

    private void DrawRange()
    {
        double width = WaveBar.ActualWidth;
        Canvas.SetLeft(RangeFill, Math.Min(waveStart, waveEnd) * width);
        RangeFill.Width = Math.Abs(waveEnd - waveStart) * width;
        UseRange.IsEnabled = RangeFill.Width > 4 && !Busy;
        if (UseRange.IsEnabled) ToolTipService.SetToolTip(UseRange, $"{L.FileOptions} · {TimeSpan.FromSeconds(waveStart * waveDuration):g} – {TimeSpan.FromSeconds(waveEnd * waveDuration):g}");
    }

    private double Fraction(PointerRoutedEventArgs args) => Math.Clamp(args.GetCurrentPoint(WaveBar).Position.X / Math.Max(1, WaveBar.ActualWidth), 0, 1);
    private void WaveDown(object sender, PointerRoutedEventArgs args)
    {
        dragging = WaveBar.CapturePointer(args.Pointer);
        waveStart = waveEnd = Fraction(args);
        DrawRange();
    }
    private void WaveMove(object sender, PointerRoutedEventArgs args)
    {
        if (!dragging) return;
        waveEnd = Fraction(args);
        DrawRange();
    }
    private void WaveCancel(object sender, PointerRoutedEventArgs args) => dragging = false;
    private void WaveUp(object sender, PointerRoutedEventArgs args)
    {
        if (!dragging) return;
        WaveMove(sender, args);
        dragging = false;
        WaveBar.ReleasePointerCapture(args.Pointer);
        PlayAt(TimeSpan.FromSeconds(Math.Min(waveStart, waveEnd) * waveDuration));
    }
    private async void UseWaveRange(object sender, RoutedEventArgs args)
    {
        if (Selected is not Job job || waveJob != job || Busy) return;
        try
        {
            await EditFileOptionsAsync(job, job.Options with
            {
                Start = TimeSpan.FromMilliseconds(Math.Floor(Math.Min(waveStart, waveEnd) * waveDuration * 1000)),
                End = TimeSpan.FromMilliseconds(Math.Floor(Math.Max(waveStart, waveEnd) * waveDuration * 1000))
            });
        }
        catch (Exception ex) { await ShowError(ex); }
    }

    private static readonly Windows.UI.Color[] palette = [Colors.White, Colors.Gold, Colors.Cyan, Colors.Lime, Colors.Pink, Colors.Orange];
    private async void SubtitlePreview(object sender, RoutedEventArgs args)
    {
        if (Selected is not Job job || player.Source == null) return;
        player.Pause();
        using var media = new MediaPlayer { AutoPlay = false };
        var video = new MediaPlayerElement { AreTransportControlsEnabled = true, TransportControls = new MediaTransportControls { IsCompact = true }, Height = Math.Clamp(Root.ActualHeight - 365, 160, 390) };
        video.SetMediaPlayer(media);
        var caption = new TextBlock { TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
        var overlay = new Border { Child = caption, Padding = new Thickness(9,3,9,3), Background = new SolidColorBrush(Windows.UI.Color.FromArgb(195,0,0,0)),
            IsHitTestVisible = false, Margin = new Thickness(16, 8, 16, 62), HorizontalAlignment = HorizontalAlignment.Center };
        var surface = new Grid { Background = new SolidColorBrush(Colors.Black), Children = { video, overlay } };
        string[] fonts = ["Segoe UI", "Arial", "Georgia", "Consolas", "Verdana"];
        var font = OptionPicker(U("Font"), fonts, Math.Max(0, Array.IndexOf(fonts, preferences.Font)));
        var size = new NumberBox { Header = U("Size"), Minimum = 12, Maximum = 54, Value = preferences.FontSize, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
        var color = ColorPickerFor(preferences.Color);
        var position = OptionPicker(U("Position"), ["↑", "↔", "↓"], Math.Clamp(preferences.Position, 0, 2));
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
        var start = player.PlaybackSession.Position;
        var dispatcher = DispatcherQueue;
        media.MediaOpened += (_, _) => dispatcher.TryEnqueue(() =>
        {
            if (timer.IsEnabled) { media.PlaybackSession.Position = start; media.Play(); }
        });
        timer.Tick += (_, _) =>
        {
            var i = CueAt(job.Cues, media.PlaybackSession.Position);
            var value = i >= 0 ? job.Cues[i].DisplayText : "";
            caption.Text = value;
            overlay.Visibility = ShowIf(value.Length > 0);
            caption.FontFamily = new FontFamily((string)font.SelectedItem);
            if (double.IsFinite(size.Value)) caption.FontSize = size.Value;
            caption.Foreground = ((Border)color.SelectedItem).Background;
            overlay.VerticalAlignment = (VerticalAlignment)position.SelectedIndex;
        };
        try
        {
            media.Source = MediaSource.CreateFromUri(new Uri(Path.GetFullPath(job.Path)));
            timer.Start();
            if (await Wide(U("Preview"), Fields(surface, Pair(Pair(font, size), Pair(color, position))), L.Save).ShowAsync() == ContentDialogResult.Primary)
                SavePreferences(preferences with { Font = (string)font.SelectedItem, FontSize = double.IsFinite(size.Value) ? (int)size.Value : 24, Color = color.SelectedIndex, Position = position.SelectedIndex });
        }
        catch (Exception ex) { await ShowError(ex); }
        finally { timer.Stop(); video.SetMediaPlayer(null); }
    }

    private static ComboBox ColorPickerFor(int selected) => OptionPicker(U("Color"), palette.Select(c =>
        new Border { Background = new SolidColorBrush(c), BorderBrush = new SolidColorBrush(Colors.Gray), BorderThickness = new Thickness(1), Width = 48, Height = 14,CornerRadius = new CornerRadius(3) }).ToArray(),
        Math.Clamp(selected, 0, palette.Length - 1));
}
