using WhisperStudio.Speech;

var example = new Cue(TimeSpan.FromMilliseconds(1250), TimeSpan.FromSeconds(4), "Hello, 世界");
if (Transcript.Render([example]) != example.Text ||
    !Transcript.Render([example], ".srt").Contains("00:00:01,250 --> 00:00:04,000") ||
    !Transcript.Render([example], ".vtt").StartsWith($"WEBVTT{Environment.NewLine}{Environment.NewLine}00:00:01.250 --> 00:00:04.000"))
    throw new Exception("Transcript formatting failed.");
var folder = Directory.CreateTempSubdirectory("WhisperStudio-");
try
{
    await Transcript.SaveUniqueAsync(folder.FullName, "audio.wav", example.Text);
    await Transcript.SaveUniqueAsync(folder.FullName, "audio.mp4", "second");
    if (File.ReadAllText(Path.Combine(folder.FullName, "audio.txt")) != example.Text ||
        File.ReadAllText(Path.Combine(folder.FullName, "audio (2).txt")) != "second")
        throw new Exception("Batch export collision or encoding failure.");
}
finally
{
    foreach (var file in folder.GetFiles("*.txt")) file.Delete();
    folder.Delete();
}
Console.WriteLine("Export tests passed.");
if (Model.Catalog.Select(m => m.LocalPath).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Model.Catalog.Length ||
    Model.Catalog.Select(m => m.RemotePath).Distinct().Count() != Model.Catalog.Length ||
    Model.Catalog.Any(m => m.Bytes <= 0 || Convert.FromHexString(m.Hash).Length != 32) ||
    Model.All[0].RemotePath != "classic/ggml-base.bin" ||
    Model.All.Count(m => m.Family == ModelFamily.Whisper) != 72 ||
    Model.All.Count(m => m.Family == ModelFamily.Whisper && m.FixedLanguage == "en") != 24 ||
    Model.All.Any(m => m.Family == ModelFamily.Diarization) ||
    Model.All.Any(m => m.IsParakeet && m.CanSelectLanguage) ||
    Model.All.Any(m => m.FixedLanguage != null && m.CanSelectLanguage) ||
    Model.All.Single(m => m.RemotePath == "q5_0/ggml-large-v3-turbo.bin").LocalPath != Path.Combine(Model.Folder, "ggml-large-v3-turbo.bin"))
    throw new Exception("Invalid catalog, language mode or cache collision.");
Console.WriteLine($"Catalog passed: {Model.All.Length} transcription files and {Model.SpeakerModels.Length} speaker files.");
WhisperStudio.LocalizationTests.Check();
await WhisperStudio.ReleaseTests.CheckAsync();
await WhisperStudio.OllamaTests.CheckOfflineAsync();
if (args.Length == 0) return;
if (args[0] == "--releases")
{
    await WhisperStudio.ReleaseTests.ListLiveAsync();
    return;
}
if (args[0] == "--ollama")
{
    await WhisperStudio.OllamaTests.RunAsync(args[1], args.Contains("--translation"));
    return;
}
var device = Device.Available.First();
Console.WriteLine(device);
if (!device.IsGpu) throw new Exception("No Vulkan GPU available.");
if (args[0] == "--variant")
{
    var model = Model.All.Single(m => m.RemotePath == args[1]) with { CacheDirectory = args[2] };
    if (!model.Cached) throw new Exception("Expected a downloaded test model.");
    await model.EnsureAsync(Console.WriteLine, default);
    var speaker = args.Length > 4 ? Model.SpeakerModels.Single(m => m.RemotePath == args[4]) with { CacheDirectory = args[2] } : null;
    if (speaker != null)
    {
        if (!speaker.Cached) throw new Exception("Expected a downloaded speaker model.");
        await speaker.EnsureAsync(Console.WriteLine, default);
    }
    using var engine = new Transcriber(model, device, null, identifySpeakers: speaker != null, speakerModel: speaker);
    var cues = new List<Cue>();
    await engine.RunAsync(args[3], cues.Add, _ => { }, default);
    Console.WriteLine($"{model.Name}: {Transcript.Render(cues)}");
    if (cues.Count == 0 || cues.Any(c => c.Start >= c.End) || speaker != null && !cues.Any(c => c.HasSpeaker))
        throw new Exception("Invalid transcription.");
    return;
}
await Model.Speakers.EnsureAsync(Console.WriteLine, default);
foreach (var model in Model.All.GroupBy(m => m.Family).Select(g => g.First()))
{
    await model.EnsureAsync(Console.WriteLine, default);
    using var engine = new Transcriber(model, device, "en", identifySpeakers: true);
    Console.WriteLine($"{model.Name} · {device.Name}");
    foreach (var path in args)
    {
        var cues = new List<Cue>();
        await engine.RunAsync(path, cue => { cues.Add(cue); Console.WriteLine(cue); },
            position => Console.WriteLine($"Processed {position}"), default);
        if (cues.Count == 0 || cues.All(c => c.Speaker == null) || !cues.SequenceEqual(cues.OrderBy(c => c.Start)) || cues.Any(c => c.Start >= c.End))
            throw new Exception($"Invalid result on {path}");
    }
}
Console.WriteLine("GPU tests passed.");
