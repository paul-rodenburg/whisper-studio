using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.RegularExpressions;
using WhisperStudio.Speech;

namespace WhisperStudio;

// Checks the language files and looks for interface text that bypasses them.
internal static class LocalizationTests
{
    // Instructions for the language model are deliberately English.
    private static readonly string[] Prompts =
    [
        "Correct only", "Divide this", "Answer the", "Treat the", "Translate every",
        "Summarize this", "Translate professionally", "Retain names", "Return only"
    ];
    // Product names, units and file details that stay the same in every language.
    private const string Neutral = @"Whisper Studio|WhisperStudio|GitHub|Ollama|OpenAI|Whisper|NVIDIA|Parakeet|Cohere|Transcribe|Hugging Face|hh:mm:ss(\.fff)?|RAM|VRAM|SHA-256|TXT|SRT|VTT|ZIP|qwen3|\bmin\b|WER|\bollama serve\b|ollama\.(exe|com/library)";

    internal static void Check([CallerFilePath] string here = "")
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, ".."));
        var studio = Path.Combine(root, "Studio");
        var problems = new List<string>();
        var languages = Directory.GetFiles(Path.Combine(studio, "Strings"), "*.json").ToDictionary(
            f => Path.GetFileNameWithoutExtension(f), f => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(f))!);
        var english = languages["en"];
        var expected = languages["nl"].Keys.ToHashSet(); // Includes the localized language names.
        static string Slots(string text) => string.Join(",", Regex.Matches(text, @"\{\d[^}]*\}").Select(m => m.Value).Order());
        foreach (var (code, strings) in languages)
        {
            foreach (var key in english.Keys.Where(k => !strings.ContainsKey(k))) problems.Add($"{code}: missing {key}");
            if (code == "en") continue;
            foreach (var key in expected.Except(strings.Keys)) problems.Add($"{code}: missing {key}");
            foreach (var (key, value) in strings)
            {
                if (string.IsNullOrWhiteSpace(value)) problems.Add($"{code}: empty {key}");
                if (!english.TryGetValue(key, out var source)) continue;
                if (Slots(source) != Slots(value)) problems.Add($"{code}: placeholders differ in {key}");
                // Single words can be cognates. A whole sentence can't.
                if (value == source && source.Split(' ').Length > 2) problems.Add($"{code}: untranslated {key}");
            }
        }
        foreach (var error in Enum.GetNames<SpeechError>())
            if (!english.ContainsKey("StudioError" + error)) problems.Add($"No text for speech error {error}");

        foreach (var file in Directory.GetFiles(studio, "*.cs").Where(f => !f.EndsWith("Smoke.cs") && !f.EndsWith("SmokeTest.cs")))
        {
            int number = 0;
            foreach (var line in File.ReadLines(file))
            {
                number++;
                foreach (Match use in Regex.Matches(line, @"\bU\(""(\w+)""\)"))
                    if (!english.ContainsKey("Studio" + use.Groups[1].Value)) problems.Add($"{Path.GetFileName(file)}:{number}: unknown string {use.Value}");
                if (line.TrimStart().StartsWith("//") || line.Contains("const string Codes")) continue;
                foreach (Match literal in Regex.Matches(Regex.Replace(line, @"\bU\(""\w+""\)", "U()"), @"(?<sink>\b(Message|\w*Exception|SetToolTip|SetName|Notify)\([^""]*|(Header|Text|Content|PlaceholderText|Title|OnContent|OffContent|ButtonText)\s*=\s*)?\$?""(?<text>(?:[^""\\]|\\.)*)"""))
                {
                    var text = Regex.Replace(literal.Groups["text"].Value, @"\{[^}]*\}?|\\.", " ").Trim();
                    if (Prompts.Any(text.StartsWith)) continue;
                    text = Regex.Replace(text, Neutral, " ");
                    bool sentence = Regex.IsMatch(text, @"[A-Za-z]{2,} [a-z]{2,} [a-z]{2,}");
                    if (sentence || literal.Groups["sink"].Success && Regex.IsMatch(text, @"[A-Za-z]{3,}"))
                        problems.Add($"{Path.GetFileName(file)}:{number}: hardcoded \"{literal.Groups["text"].Value}\"");
                }
            }
        }
        foreach (var file in Directory.GetFiles(studio, "*.xaml"))
            foreach (Match match in Regex.Matches(File.ReadAllText(file), @"\s(Text|Content|Header|PlaceholderText|OnContent|OffContent|Title|Message|ToolTipService\.ToolTip|AutomationProperties\.Name)=""([^""{]*)"""))
                if (Regex.IsMatch(Regex.Replace(match.Groups[2].Value, Neutral + "|&#x[0-9A-Fa-f]+;", " "), "[A-Za-z]{2,}"))
                    problems.Add($"{Path.GetFileName(file)}: hardcoded {match.Value.Trim()}");
        foreach (var file in Directory.GetFiles(Path.Combine(root, "Speech"), "*.cs"))
            foreach (Match match in Regex.Matches(File.ReadAllText(file), @"\w*Exception\(\$?""[^""]+ [^""]+"""))
                if (!match.Value.Contains("Unsupported export format")) // A caller mistake that never reaches the interface.
                    problems.Add($"{Path.GetFileName(file)}: untranslatable {match.Value}");
        if (problems.Count > 0) throw new Exception("Localization failed.\n" + string.Join("\n", problems));
        Console.WriteLine($"Localization passed: {languages.Count} languages, {english.Count} strings each.");
    }
}
