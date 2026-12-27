using System.Text.RegularExpressions;

namespace WhisperStudio;

internal sealed record OllamaTag(string Name, string Size = "")
{
    public override string ToString() => Name[(Name.LastIndexOf(':') + 1)..] + (Size.Length == 0 ? "" : $"  ·  {Size}");
}

internal static class OllamaCatalog
{
    // Ollama's /api/tags lists installed files. The public library exposes its catalog on the web.
    private static readonly HttpClient Web = new() { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 12_000_000 };
    internal static readonly Dictionary<string, string> OfflineFamilies = new()
    {
        ["qwen3"] = "4b 0.6b 1.7b 8b 14b 30b 32b 235b",
        ["translategemma"] = "4b 12b 27b",
        ["gemma3"] = "4b 270m 1b 12b 27b",
        ["llama3.2"] = "3b 1b",
        ["aya-expanse"] = "8b 32b",
        ["mistral-small3.2"] = "24b"
    };

    internal static async Task<string[]> FamiliesAsync(CancellationToken token)
    {
        string html = await Web.GetStringAsync("https://ollama.com/library", token);
        var names = Regex.Matches(html, "href=\"/library/([a-zA-Z0-9._-]+)\"")
            .Select(m => m.Groups[1].Value).Where(OllamaClient.IsLocalTag).Distinct().Order().ToArray();
        if (names.Length == 0) throw new InvalidDataException("ollama.com/library");
        return OfflineFamilies.Keys.Union(names).ToArray();
    }

    internal static OllamaTag[] Fallback(string family) =>
        OfflineFamilies.GetValueOrDefault(family, "latest").Split(' ').Select(t => new OllamaTag($"{family}:{t}")).ToArray();

    internal static async Task<OllamaTag[]> TagsAsync(string family, CancellationToken token)
    {
        if (!OllamaClient.IsLocalTag(family) || family.Contains(':') || family.StartsWith("hf.co/"))
            throw new ArgumentException(nameof(family));
        string path = family.Contains('/') ? family : "library/" + family;
        string html = await Web.GetStringAsync($"https://ollama.com/{path}/tags", token);
        return ParseTags(family, path, html);
    }

    internal static OllamaTag[] ParseTags(string family, string path, string html)
    {
        var links = Regex.Matches(html, "href=\"/" + Regex.Escape(path) + ":([a-zA-Z0-9._-]+)\"");
        var result = new Dictionary<string, OllamaTag>();
        var units = new Regex(@"\b(\d+(?:\.\d+)?)\s*([KMGT]B)\b", RegexOptions.CultureInvariant);
        foreach (Match link in links)
        {
            string tag = family + ":" + link.Groups[1].Value;
            if (!OllamaClient.IsLocalTag(tag)) continue;
            int end = html.IndexOf("</a>", link.Index, StringComparison.Ordinal);
            if (end < 0 || end - link.Index > 8000) continue;
            var size = units.Match(html, link.Index, end - link.Index);
            if (size.Success || !result.ContainsKey(tag))
                result[tag] = new OllamaTag(tag, size.Success ? $"{size.Groups[1].Value} {size.Groups[2].Value}" : "");
        }
        if (links.Count == 0) throw new InvalidDataException(path); // A cloud-only family has links but no local files.
        string preferred = Fallback(family)[0].Name;
        return result.Values.OrderByDescending(t => t.Name == preferred).ToArray();
    }
}
