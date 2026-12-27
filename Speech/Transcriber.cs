using Whisper.net;
using Whisper.net.LibraryLoader;

namespace WhisperStudio.Speech;

public record Cue(TimeSpan Start, TimeSpan End, string Text, string? Speaker = null, TimedWord[]? Words = null)
{
    [System.Text.Json.Serialization.JsonIgnore] public string Timestamp => $"{(int)Start.TotalHours:00}:{Start.Minutes:00}:{Start.Seconds:00}";
    [System.Text.Json.Serialization.JsonIgnore] public string DisplayText => string.IsNullOrEmpty(Speaker) ? Text : $"{Speaker}: {Text}";
    [System.Text.Json.Serialization.JsonIgnore] public bool HasSpeaker => !string.IsNullOrEmpty(Speaker);
}

public sealed class Transcriber : IDisposable
{
    private readonly WhisperFactory? factory;
    private readonly NativeSpeechModel? nativeRecognizer;
    private readonly NativeSpeechModel? speakers;
    private readonly bool parakeet;
    private readonly string? language;
    private readonly string? vocabulary;

    public Transcriber(Model model, Device device, string? language, bool identifySpeakers = false, string? vocabulary = null, Model? speakerModel = null)
    {
        parakeet = model.IsParakeet;
        this.language = model.FixedLanguage ?? language;
        this.vocabulary = vocabulary;
        if (model.UsesSpeechCpp)
        {
            nativeRecognizer = new NativeSpeechModel(model.LocalPath, device);
            speakers = LoadSpeakers(identifySpeakers, device, speakerModel ?? Model.Speakers);
            return;
        }
        RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu];
        RuntimeOptions.ParakeetRuntimeLibraryOrder = [RuntimeLibrary.Vulkan, RuntimeLibrary.Cpu];
        factory = WhisperFactory.FromPath(model.LocalPath, new WhisperFactoryOptions
        {
            ModelFamily = parakeet ? WhisperModelFamily.Parakeet : WhisperModelFamily.Whisper,
            UseGpu = device.IsGpu,
            GpuDevice = device.Index ?? 0
        });
        if (device.IsGpu && (parakeet ? RuntimeOptions.LoadedParakeetLibrary : RuntimeOptions.LoadedLibrary) != RuntimeLibrary.Vulkan)
        {
            factory.Dispose();
            throw new SpeechException(SpeechError.Driver, device.Name);
        }
        speakers = LoadSpeakers(identifySpeakers, device, speakerModel ?? Model.Speakers);
    }

    private NativeSpeechModel? LoadSpeakers(bool enabled, Device device, Model speakerModel)
    {
        try { return enabled ? new NativeSpeechModel(speakerModel.LocalPath, device) : null; }
        catch { Dispose(); throw; }
    }

    public Task RunAsync(string path, Action<Cue> emit, Action<TimeSpan> progress, CancellationToken token) =>
        RunAsync(Media.DecodeAsync(path, token), emit, progress, token);

    public async Task RunAsync(IAsyncEnumerable<AudioWindow> audio, Action<Cue> emit, Action<TimeSpan> progress, CancellationToken token)
    {
        var builder = factory?.CreateBuilder();
        if (builder != null && !parakeet)
        {
            builder.WithNoContext().WithTokenTimestamps().WithProbabilities();
            if (!string.IsNullOrWhiteSpace(vocabulary)) builder.WithPrompt(vocabulary);
            if (language is null) builder.WithLanguageDetection();
            else builder.WithLanguage(language);
        }
        await using var processor = builder?.Build();
        using var diarizer = speakers?.StartDiarization();
        var offset = TimeSpan.Zero;
        await foreach (var window in audio.WithCancellation(token))
        foreach (var (samples, speaker) in diarizer?.Split(window, offset) ?? [(window.Samples, (string?)null)])
        {
            token.ThrowIfCancellationRequested();
            var length = TimeSpan.FromSeconds((double)samples.Length / Media.Rate);
            if (samples.Any(s => Math.Abs(s) > 0.0001f))
            {
                if (nativeRecognizer != null)
                {
                    foreach (var cue in nativeRecognizer.Transcribe(samples, language, offset, length, token)) emit(cue with { Speaker = speaker });
                }
                else await foreach (var segment in processor!.ProcessAsync(samples, token))
                {
                    var text = segment.Text.Trim();
                    if (text.Length == 0) continue;
                    var start = segment.Start >= TimeSpan.Zero && segment.Start < length ? segment.Start : TimeSpan.Zero;
                    var end = segment.End > start && segment.End < length ? segment.End : length;
                    var words = parakeet ? null : WordTiming.Read(segment.Tokens, offset, start, end);
                    emit(new Cue(offset + start, offset + end, text, speaker, words));
                }
            }
            offset += length;
            progress(offset);
        }
        if (offset == TimeSpan.Zero) throw new SpeechException(SpeechError.Silent);
    }

    public void Dispose()
    {
        nativeRecognizer?.Dispose();
        speakers?.Dispose();
        factory?.Dispose();
    }
}
