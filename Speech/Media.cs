using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace WhisperStudio.Speech;

public record AudioWindow(float[] Samples, bool Final);

public static class Media
{
    public static readonly string[] Extensions =
    [
        ".mp4", ".mp3", ".wav", ".m4a", ".m4v", ".mkv", ".mov", ".flac", ".aac", ".ogg",
        ".opus", ".webm", ".avi", ".wma", ".wmv", ".aiff", ".aif", ".mpg", ".mpeg", ".m4b", ".mp2", ".oga", ".amr", ".3gp", ".ts", ".mts"
    ];
    public const int Rate = 16000;
    private const int Window = 20 * Rate;

    private static Process StartDecoder(string path)
    {
        var local = Path.Combine(AppContext.BaseDirectory, "ffmpeg.exe");
        var info = new ProcessStartInfo(File.Exists(local) ? local : "ffmpeg.exe")
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
            ArgumentList = { "-nostdin", "-v", "error", "-xerror", "-protocol_whitelist", "file,pipe", "-i", Path.GetFullPath(path),
                "-map", "0:a:0", "-ac", "1", "-ar", "16000", "-f", "f32le", "pipe:1" }
        };
        try { return Process.Start(info)!; }
        catch (System.ComponentModel.Win32Exception ex)
        {
            throw new InvalidOperationException("Cannot start FFmpeg. Install it on PATH or place ffmpeg.exe next to WhisperStudio.exe.", ex);
        }
    }

    // Prefer a quiet boundary near the end of the window. Keep all unused samples for the next window.
    internal static int FindCut(ReadOnlySpan<float> samples)
    {
        const int frame = Rate / 10;
        var best = double.MaxValue;
        var cut = samples.Length;
        for (int end = samples.Length; end >= samples.Length - 5 * Rate; end -= frame / 2)
        {
            double energy = 0;
            foreach (float x in samples[(end - frame)..end]) energy += x * x;
            if (energy >= best) continue;
            best = energy;
            cut = end - frame / 2;
            if (energy < 0.0001) break;
        }
        return cut;
    }

    public static async IAsyncEnumerable<AudioWindow> DecodeAsync(string path, [EnumeratorCancellation] CancellationToken token)
    {
        using var decoder = StartDecoder(path);
        var errors = decoder.StandardError.ReadToEndAsync();
        try
        {
            var stream = decoder.StandardOutput.BaseStream;
            var bytes = new byte[(Window + Rate) * sizeof(float)];
            int buffered = 0;
            while (true)
            {
                var remaining = bytes.AsMemory(buffered);
                int read = await stream.ReadAtLeastAsync(remaining, remaining.Length, false, token);
                buffered += read;
                bool eof = buffered < bytes.Length;
                if (buffered == 0) break;
                int count = eof ? buffered / sizeof(float) : FindCut(MemoryMarshal.Cast<byte, float>(bytes)[..Window]);
                yield return new(MemoryMarshal.Cast<byte, float>(bytes)[..count].ToArray(), eof);
                if (eof) break;
                buffered -= count * sizeof(float);
                Buffer.BlockCopy(bytes, count * sizeof(float), bytes, 0, buffered);
            }
            await decoder.WaitForExitAsync(token);
            if (decoder.ExitCode != 0)
            {
                string detail = (await errors).Trim();
                throw new InvalidDataException("Cannot read the audio track. " + detail[..Math.Min(detail.Length, 400)]);
            }
        }
        finally
        {
            if (!decoder.HasExited) decoder.Kill(entireProcessTree: true);
        }
    }
}
