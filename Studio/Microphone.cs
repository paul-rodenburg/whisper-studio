using NAudio.Wave;
using NAudio.CoreAudioApi;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using WhisperStudio.Speech;

namespace WhisperStudio;

// The audio callback never waits for the recognizer. Bound the backlog to about
// one minute and report an explicit failure if the device cannot keep up.
internal sealed class Microphone : IDisposable
{
    private readonly IWaveIn input;
    private readonly WaveInEvent? mixedMic;
    private readonly WasapiOut? silenceOutput;
    private readonly MMDevice? endpoint;
    private readonly BufferedWaveProvider? micBuffer;
    private readonly MediaFoundationResampler? resampler;
    private readonly WaveFormat format = new(Media.Rate, 16, 1);
    private static WaveInEvent OpenMicrophone() => new()
    {
        DeviceNumber = -1, WaveFormat = new WaveFormat(Media.Rate, 16, 1),
        BufferMilliseconds = 50, NumberOfBuffers = 4
    };
    private readonly Channel<byte[]> pcm = Channel.CreateBounded<byte[]>(600);
    private readonly WaveFileWriter writer;
    private bool stopped;
    private long bytes;
    public TimeSpan Elapsed => TimeSpan.FromSeconds((double)Interlocked.Read(ref bytes) / (Media.Rate * 2));

    public Microphone(string path, bool system = false, bool includeMicrophone = false)
    {
        BufferedWaveProvider? systemBuffer = null;
        if (system)
        {
            using var devices = new MMDeviceEnumerator();
            endpoint = devices.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            input = new WasapiLoopbackCapture(endpoint);
            // Keep the mixer running during silence so loopback keeps its timeline
            // and microphone speech still arrives when system playback is quiet.
            silenceOutput = new WasapiOut(endpoint, AudioClientShareMode.Shared, false, 100);
            silenceOutput.Init(new SilenceProvider(input.WaveFormat));
            systemBuffer = new BufferedWaveProvider(input.WaveFormat) { ReadFully = false };
            resampler = new MediaFoundationResampler(systemBuffer, format);
            if (includeMicrophone)
            {
                mixedMic = OpenMicrophone();
                micBuffer = new BufferedWaveProvider(format) { ReadFully = true, DiscardOnBufferOverflow = true,
                    BufferDuration = TimeSpan.FromMilliseconds(500) };
                mixedMic.DataAvailable += (_, e) => micBuffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
                mixedMic.RecordingStopped += (_, e) =>
                {
                    if (e.Exception != null) { pcm.Writer.TryComplete(e.Exception); input.StopRecording(); }
                };
            }
        }
        else input = OpenMicrophone();
        writer = new WaveFileWriter(path, format);
        input.DataAvailable += (_, e) =>
        {
            if (e.BytesRecorded == 0) return;
            try
            {
                if (systemBuffer == null) Push(e.Buffer[..e.BytesRecorded]);
                else
                {
                    systemBuffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
                    var output = new byte[3200];
                    int count;
                    while ((count = resampler!.Read(output, 0, output.Length)) > 0)
                    {
                        if (micBuffer != null) Mix(output, count);
                        Push(output[..count]);
                    }
                }
            }
            catch (Exception ex) { pcm.Writer.TryComplete(ex); input.StopRecording(); }
        };
        input.RecordingStopped += (_, e) => pcm.Writer.TryComplete(e.Exception);
    }

    private void Push(byte[] packet)
    {
        writer.Write(packet, 0, packet.Length);
        Interlocked.Add(ref bytes, packet.Length);
        if (!pcm.Writer.TryWrite(packet)) throw new IOException(L.Slow);
    }

    private void Mix(byte[] output, int length)
    {
        var mic = new byte[length];
        micBuffer!.Read(mic, 0, length);
        for (int i = 0; i + 1 < length; i += 2)
        {
            int value = BitConverter.ToInt16(output, i) + BitConverter.ToInt16(mic, i);
            short sample = (short)Math.Clamp(value, short.MinValue, short.MaxValue);
            System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(output.AsSpan(i, 2), sample);
        }
    }

    public void Start()
    {
        silenceOutput?.Play();
        try
        {
            mixedMic?.StartRecording();
            input.StartRecording();
        }
        catch
        {
            mixedMic?.StopRecording();
            silenceOutput?.Stop();
            throw;
        }
    }
    public void Stop()
    {
        if (stopped) return;
        stopped = true;
        mixedMic?.StopRecording();
        input.StopRecording();
        silenceOutput?.Stop();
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
        mixedMic?.Dispose();
        silenceOutput?.Dispose();
        endpoint?.Dispose();
        resampler?.Dispose();
        writer.Dispose();
    }
}
