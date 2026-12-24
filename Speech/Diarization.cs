using System.Runtime.InteropServices;

namespace WhisperStudio.Speech;

internal sealed partial class NativeSpeechModel
{
    internal Diarizer StartDiarization() => new(model);

    internal sealed class Diarizer : IDisposable
    {
        private readonly nint stream;
        private readonly nint request;
        private nuint read;
        private int? previous;

        internal Diarizer(nint model)
        {
            Check(speech_request_new(model, out request));
            try { Check(speech_diarization_start(request, Media.Rate, out stream)); }
            catch { speech_request_free(request); throw; }
        }

        // Keep one speaker cache per recording. Split the audio before recognition so
        // a single long ASR segment can still be attributed to different speakers.
        internal IEnumerable<(float[] Samples, string? Speaker)> Split(AudioWindow window, TimeSpan offset)
        {
            var samples = window.Samples;
            Check(speech_diarization_push(stream, samples, (nuint)samples.Length));
            if (window.Final) Check(speech_diarization_end(stream));
            var turns = new List<(double Start, double End, int Speaker)>();
            double from = offset.TotalSeconds;
            double until = from + (double)samples.Length / Media.Rate;
            var count = speech_diarization_segment_count(stream);
            for (; read < count; read++)
            {
                Check(speech_diarization_segment(stream, read, out var start, out var end, out var id));
                if (end > from) turns.Add((Math.Max(start, from), end, id));
            }
            if (!window.Final)
                for (int id = 0; id < 8; id++)
                    if (speech_diarization_speaking(stream, id, out var start) == 1)
                        turns.Add((Math.Max(start, from), until, id));

            int begin = 0;
            int? speaker = null;
            double lastEnd = from;
            foreach (var turn in turns.OrderBy(t => t.Start).ThenByDescending(t => t.End))
            {
                if (turn.End <= lastEnd) continue; // An overlapping voice inside the current turn.
                if (speaker != null && speaker != turn.Speaker)
                {
                    var boundary = (turn.Start + lastEnd) / 2;
                    var cut = (int)Math.Round((boundary - from) * Media.Rate);
                    if (cut - begin >= Media.Rate / 2 && samples.Length - cut >= Media.Rate / 2)
                    {
                        yield return (samples[begin..cut], $"Speaker {speaker + 1}");
                        begin = cut;
                    }
                    else if (turn.End - turn.Start < lastEnd - from - (double)begin / Media.Rate) continue;
                }
                speaker = turn.Speaker;
                lastEnd = turn.End;
            }
            previous = speaker ?? previous;
            yield return (begin == 0 ? samples : samples[begin..], previous is int id2 ? $"Speaker {id2 + 1}" : null);
        }

        public void Dispose()
        {
            speech_diarization_free(stream);
            speech_request_free(request);
        }
    }

    [DllImport(Library)] private static extern int speech_diarization_start(nint request, int sampleRate, out nint stream);
    [DllImport(Library)] private static extern int speech_diarization_push(nint stream, [In] float[] samples, nuint count);
    [DllImport(Library)] private static extern int speech_diarization_end(nint stream);
    [DllImport(Library)] private static extern nuint speech_diarization_segment_count(nint stream);
    [DllImport(Library)] private static extern int speech_diarization_segment(nint stream, nuint index, out double start, out double end, out int speaker);
    [DllImport(Library)] private static extern int speech_diarization_speaking(nint stream, int speaker, out double start);
    [DllImport(Library)] private static extern void speech_diarization_free(nint stream);
}
