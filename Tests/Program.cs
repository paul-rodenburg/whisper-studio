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
if (args.Length == 0) return;
var device = Device.Available.First();
Console.WriteLine(device);
if (!device.IsGpu) throw new Exception("No Vulkan GPU available.");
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
