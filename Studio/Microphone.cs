using NAudio.Wave;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using WhisperStudio.Speech;

namespace WhisperStudio;

// The audio callback never waits for the recognizer. Bound the backlog to about
// one minute and report an explicit failure if the device cannot keep up.
internal sealed class Microphone : IDisposable
{
    private readonly WaveInEvent input = new()
    {
        DeviceNumber = -1, WaveFormat = new WaveFormat(Media.Rate, 16, 1),
        BufferMilliseconds = 100, NumberOfBuffers = 4
    };
    private readonly Channel<byte[]> pcm = Channel.CreateBounded<byte[]>(600);
    private readonly WaveFileWriter writer;
    private bool stopped;
    private long bytes;
    public TimeSpan Elapsed => TimeSpan.FromSeconds((double)Interlocked.Read(ref bytes) / (Media.Rate * 2));

    public Microphone(string path)
    {
        writer = new WaveFileWriter(path, input.WaveFormat);
        input.DataAvailable += (_, e) =>
        {
            if (e.BytesRecorded == 0) return;
            try
            {
                writer.Write(e.Buffer, 0, e.BytesRecorded);
                Interlocked.Add(ref bytes, e.BytesRecorded);
                if (!pcm.Writer.TryWrite(e.Buffer[..e.BytesRecorded]))
                    throw new IOException("Transcription fell behind. Try a smaller model or use a faster device.");
            }
            catch (Exception ex) { pcm.Writer.TryComplete(ex); input.StopRecording(); }
        };
        input.RecordingStopped += (_, e) => pcm.Writer.TryComplete(e.Exception);
    }

    public void Start() => input.StartRecording();
    public void Stop()
    {
        if (stopped) return;
        stopped = true;
        input.StopRecording();
    }

    public IAsyncEnumerable<AudioWindow> Windows(CancellationToken token) =>
        Frame(pcm.Reader.ReadAllAsync(token), token);

    internal static async IAsyncEnumerable<AudioWindow> Frame(IAsyncEnumerable<byte[]> packets,
        [EnumeratorCancellation] CancellationToken token)
    {
        // Emit at a pause after two seconds, or after five seconds of continuous speech.
        var samples = new List<float>(6 * Media.Rate);
        int quiet = 0;
        await foreach (var packet in packets.WithCancellation(token))
        {
            for (int i = 0; i + 1 < packet.Length; i += 2)
            {
                var value = BitConverter.ToInt16(packet, i) / 32768f;
                samples.Add(value);
                quiet = Math.Abs(value) < 0.012f ? quiet + 1 : 0;
            }
            if (samples.Count >= Media.Rate * 5 || samples.Count >= Media.Rate * 2 && quiet >= Media.Rate / 4)
            {
                yield return new(samples.ToArray(), false);
                samples.Clear();
                quiet = 0;
            }
        }
        if (samples.Count > 0) yield return new(samples.ToArray(), true);
    }

    public void Dispose()
    {
        input.Dispose();
        writer.Dispose();
    }
}
