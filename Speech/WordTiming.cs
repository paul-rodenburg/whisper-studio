using Whisper.net;

namespace WhisperStudio.Speech;

public record TimedWord(string Text, TimeSpan Start, TimeSpan End, float Confidence);

internal static class WordTiming
{
    internal static TimedWord[] Read(WhisperToken[] tokens, TimeSpan offset, TimeSpan start, TimeSpan end)
    {
        var words = new List<TimedWord>();
        foreach (var token in tokens)
        {
            if (string.IsNullOrWhiteSpace(token.Text) || token.Text.StartsWith("[_") || token.Start < 0 ||
                token.End <= token.Start || !float.IsFinite(token.Probability)) continue;
            // whisper.cpp expresses token positions in 10 ms units.
            var from = TimeSpan.FromTicks(Math.Clamp(token.Start, 0, end.Ticks / 100_000) * 100_000);
            var to = TimeSpan.FromTicks(Math.Clamp(token.End, 0, end.Ticks / 100_000) * 100_000);
            if (from < start) from = start;
            if (to <= from) continue;
            string text = token.Text.Trim();
            bool joins = words.Count > 0 && !char.IsWhiteSpace(token.Text[0]) &&
                from - (words[^1].End - offset) < TimeSpan.FromMilliseconds(100);
            if (joins)
            {
                var last = words[^1];
                words[^1] = last with { Text = last.Text + text, End = offset + to,
                    Confidence = Math.Min(last.Confidence, token.Probability) };
            }
            else words.Add(new(text, offset + from, offset + to, token.Probability));
        }
        return words.ToArray();
    }
}
