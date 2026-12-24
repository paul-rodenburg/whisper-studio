using System.Runtime.InteropServices;

namespace WhisperStudio.Speech;

// speech.cpp v0.20.1 C API. One loaded model per batch, one request per audio window.
internal sealed partial class NativeSpeechModel : IDisposable
{
    private nint model;

    public NativeSpeechModel(string path, Device device)
    {
        Check(speech_load_params_new(out var options));
        try
        {
            Check(speech_load_params_set_device(options, ResolveDevice(device)));
            Check(speech_model_load(path, options, out model));
        }
        finally { speech_load_params_free(options); }
    }

    private static string ResolveDevice(Device device)
    {
        if (!device.IsGpu) return "cpu";
        // The two ggml distributions can enumerate adapters in different orders.
        string? match = null;
        nuint count = speech_device_count();
        for (nuint i = 0; i < count; i++)
        {
            string name = Utf8(speech_device_name(i));
            if (!name.StartsWith("Vulkan", StringComparison.OrdinalIgnoreCase) ||
                !Utf8(speech_device_description(i)).Equals(device.Name, StringComparison.OrdinalIgnoreCase)) continue;
            if (name == $"Vulkan{device.Index}") return name;
            match ??= name;
        }
        return match ?? throw new InvalidOperationException($"Could not find {device.Name}. Update the Vulkan driver or select CPU.");
    }

    public List<Cue> Transcribe(float[] samples, string? language, TimeSpan offset, TimeSpan length, CancellationToken token)
    {
        const int languageOption = 1, timestampsOption = 8;
        Check(speech_request_new(model, out var request));
        try
        {
            Check(speech_request_set_string(request, languageOption, language ?? "auto"));
            Check(speech_request_set_bool(request, timestampsOption, 1));
            Check(speech_request_set_audio(request, samples, (nuint)samples.Length, Media.Rate));
            using var registration = token.Register(() => speech_request_cancel(request));
            token.ThrowIfCancellationRequested();
            int status = speech_transcribe(request);
            token.ThrowIfCancellationRequested();
            Check(status);
            var result = speech_request_result(request);
            if (result == 0) throw new InvalidDataException("Cohere did not return a transcription.");
            var cues = new List<Cue>();
            nuint count = speech_result_segment_count(result);
            for (nuint i = 0; i < count; i++)
            {
                Check(speech_result_segment(result, i, out double start, out double end, out var text));
                var line = Utf8(text).Trim();
                if (line.Length == 0) continue;
                start = Math.Clamp(start, 0, length.TotalSeconds);
                end = Math.Clamp(end, 0, length.TotalSeconds);
                if (!(end > start)) { cues.Clear(); break; }
                cues.Add(new Cue(offset + TimeSpan.FromSeconds(start), offset + TimeSpan.FromSeconds(end), line));
            }
            if (cues.Count == 0 && Utf8(speech_result_text(result)).Trim() is { Length: > 0 } fullText)
                cues.Add(new Cue(offset, offset + length, fullText));
            return cues;
        }
        finally { speech_request_free(request); }
    }

    public void Dispose()
    {
        if (model != 0) speech_model_free(model);
        model = 0;
    }

    private static string Utf8(nint ptr) => Marshal.PtrToStringUTF8(ptr) ?? "";
    private static void Check(int status)
    {
        if (status != 0) throw new InvalidOperationException($"Speech engine ({status}) · {Utf8(speech_last_error())}");
    }

    // The managed Speech.dll already occupies the upstream DLL's name on Windows.
    private const string Library = "cohere-speech.dll";
    [DllImport(Library)] private static extern nint speech_last_error();
    [DllImport(Library)] private static extern nuint speech_device_count();
    [DllImport(Library)] private static extern nint speech_device_name(nuint index);
    [DllImport(Library)] private static extern nint speech_device_description(nuint index);
    [DllImport(Library)] private static extern int speech_load_params_new(out nint options);
    [DllImport(Library)] private static extern void speech_load_params_free(nint options);
    [DllImport(Library)] private static extern int speech_load_params_set_device(nint options, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
    [DllImport(Library)] private static extern int speech_model_load([MarshalAs(UnmanagedType.LPUTF8Str)] string path, nint options, out nint model);
    [DllImport(Library)] private static extern void speech_model_free(nint model);
    [DllImport(Library)] private static extern int speech_request_new(nint model, out nint request);
    [DllImport(Library)] private static extern void speech_request_free(nint request);
    [DllImport(Library)] private static extern void speech_request_cancel(nint request);
    [DllImport(Library)] private static extern int speech_request_set_string(nint request, int option, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(Library)] private static extern int speech_request_set_bool(nint request, int option, int value);
    [DllImport(Library)] private static extern int speech_request_set_audio(nint request, [In] float[] samples, nuint count, int sampleRate);
    [DllImport(Library)] private static extern int speech_transcribe(nint request);
    [DllImport(Library)] private static extern nint speech_request_result(nint request);
    [DllImport(Library)] private static extern nint speech_result_text(nint result);
    [DllImport(Library)] private static extern nuint speech_result_segment_count(nint result);
    [DllImport(Library)] private static extern int speech_result_segment(nint result, nuint index, out double start, out double end, out nint text);
}
