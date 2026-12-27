using WhisperStudio.Speech;

namespace WhisperStudio;

internal enum ModelLabel { Recommended, Fastest, MostAccurate }

// One recommendation per task. Speech picks refer to checkpoints, Ollama picks to exact tags.
internal sealed record ModelPicks(string Recommended, string? Fastest = null, string? MostAccurate = null)
{
    internal static readonly ModelPicks Transcription = new("Whisper Large v3 Turbo", "Cohere Transcribe 2 Nano", "Cohere Transcribe 2");
    internal static readonly ModelPicks Speakers = new("NVIDIA Nemotron 3 Diarization");
    internal static readonly ModelPicks Translation = new("translategemma:12b", "translategemma:4b", "translategemma:27b");
    internal static readonly ModelPicks Summary = new("qwen3:4b", "qwen3:0.6b", "qwen3:32b");

    internal string? this[ModelLabel label] => label switch
    {
        ModelLabel.Recommended => Recommended,
        ModelLabel.Fastest => Fastest,
        ModelLabel.MostAccurate => MostAccurate,
        _ => null
    };

    internal ModelLabel? Find(string name)
    {
        foreach (var label in Enum.GetValues<ModelLabel>())
            if (string.Equals(name, this[label], StringComparison.OrdinalIgnoreCase)) return label;
        return null;
    }

    internal static (ModelLabel Label, string? Task)? For(object? item)
    {
        if (item is Model model)
        {
            // Several precisions can coexist in a picker. Label only the default entry.
            var group = model.Family == ModelFamily.Diarization ? Speakers : Transcription;
            if (group.Find(model.GroupName) is { } label &&
                Model.Catalog.First(m => m.GroupName == model.GroupName) == model)
                return (label, null);
        }
        var tag = item switch
        {
            OllamaTag variant => variant.Name,
            OllamaModel { CanChat: true } installed => installed.Name,
            _ => null
        };
        if (tag != null)
        {
            if (Translation.Find(tag) is { } translation) return (translation, L.Translation);
            if (Summary.Find(tag) is { } summary) return (summary, L.TextSummary);
        }
        return null;
    }

    internal static string Title(ModelLabel label) => label switch
    {
        ModelLabel.Recommended => L.Recommended,
        ModelLabel.Fastest => L.Fastest,
        ModelLabel.MostAccurate => L.MostAccurate,
        _ => throw new ArgumentOutOfRangeException(nameof(label))
    };

    internal static string Glyph(ModelLabel label) => label switch
    {
        ModelLabel.Recommended => "\uE735",
        ModelLabel.Fastest => "\uE945",
        ModelLabel.MostAccurate => "\uE73E",
        _ => throw new ArgumentOutOfRangeException(nameof(label))
    };
}
