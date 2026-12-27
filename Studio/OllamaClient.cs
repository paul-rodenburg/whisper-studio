using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace WhisperStudio;

internal sealed record OllamaModel(string Name, long Size, string[]? Capabilities,
    [property: JsonPropertyName("remote_model")] string? RemoteModel,
    [property: JsonPropertyName("remote_host")] string? RemoteHost)
{
    internal bool Local => string.IsNullOrEmpty(RemoteModel) && string.IsNullOrEmpty(RemoteHost) && OllamaClient.IsLocalTag(Name);
    internal bool CanChat => Capabilities is not { Length: > 0 } || Capabilities.Contains("completion");
    internal static bool TranslationOnly(string tag) =>
        tag.Split(':')[0].Split('/').Last().StartsWith("translategemma", StringComparison.OrdinalIgnoreCase);
    public override string ToString() => $"{Name}  ·  {Size / 1e9:0.##} GB";
}

internal sealed record OllamaProgress(string? Status, long Total, long Completed, string? Error);

internal sealed class OllamaClient : IDisposable
{
    internal string Host { get; }
    private readonly HttpClient http;

    internal OllamaClient(int port)
    {
        Host = $"127.0.0.1:{port}";
        HttpMessageHandler handler = new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false };
#if SMOKE_TEST
        if (Environment.GetCommandLineArgs().Contains("--studio-ai-only")) handler = new TestChatHandler();
#endif
        http = new HttpClient(handler)
        {
            BaseAddress = new Uri($"http://{Host}/api/"), Timeout = TimeSpan.FromMinutes(10)
        };
    }

    // Only Ollama registry names, namespace/model, or the Hugging Face GGUF bridge.
    internal static bool IsLocalTag(string tag) => tag.Length is > 0 and <= 256 &&
        Regex.IsMatch(tag, @"\A(?:(?:hf\.co/)?[a-zA-Z0-9_][a-zA-Z0-9_-]*/)?[a-zA-Z0-9_][a-zA-Z0-9._-]*(?::[a-zA-Z0-9_][a-zA-Z0-9._-]*)?\z") &&
        !tag.EndsWith(":cloud", StringComparison.OrdinalIgnoreCase) && !tag.EndsWith("-cloud", StringComparison.OrdinalIgnoreCase);

    internal async Task<string?> VersionAsync(CancellationToken token)
    {
        using var probe = CancellationTokenSource.CreateLinkedTokenSource(token);
        probe.CancelAfter(TimeSpan.FromSeconds(12));
        try { return (await http.GetFromJsonAsync<JsonElement>("version", probe.Token)).GetProperty("version").GetString(); }
        catch (HttpRequestException ex) when (ex.StatusCode == null) { return null; }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return null; }
    }

    internal async Task<OllamaModel[]> ListAsync(CancellationToken token)
    {
        var result = await http.GetFromJsonAsync<JsonElement>("tags", token);
        return (result.GetProperty("models").Deserialize<OllamaModel[]>(JsonSerializerOptions.Web) ?? [])
            .Where(m => m.Local).OrderBy(m => m.Name).ToArray();
    }

    private static async Task CheckAsync(HttpResponseMessage response, CancellationToken token)
    {
        if (response.IsSuccessStatusCode) return;
        var body = await response.Content.ReadAsStringAsync(token);
        throw new InvalidOperationException($"Ollama ({(int)response.StatusCode}) · {body[..Math.Min(body.Length, 400)]}");
    }

    internal async Task PullAsync(string model, IProgress<OllamaProgress> progress, CancellationToken token)
    {
        if (!IsLocalTag(model)) throw new ArgumentException(nameof(model));
        using var request = new HttpRequestMessage(HttpMethod.Post, "pull") { Content = JsonContent.Create(new { model, stream = true }) };
        using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
        await CheckAsync(response, token);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(token));
        await ReadPullAsync(reader, progress, token);
    }

    internal static async Task ReadPullAsync(StreamReader reader, IProgress<OllamaProgress> progress, CancellationToken token)
    {
        while (await reader.ReadLineAsync(token) is string line)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            var update = JsonSerializer.Deserialize<OllamaProgress>(line, JsonSerializerOptions.Web) ?? throw new InvalidDataException();
            if (!string.IsNullOrEmpty(update.Error)) throw new InvalidOperationException(update.Error);
            if (update.Status == "success") return;
            progress.Report(update);
        }
        throw new EndOfStreamException("Ollama");
    }

    internal async Task DeleteAsync(string model, CancellationToken token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, "delete") { Content = JsonContent.Create(new { model }) };
        using var response = await http.SendAsync(request, token);
        await CheckAsync(response, token);
    }

    internal async Task<bool> IsLocalChatAsync(string model, CancellationToken token)
    {
        if (!IsLocalTag(model)) return false;
        using var response = await http.PostAsJsonAsync("show", new { model }, token);
        await CheckAsync(response, token);
        var info = await response.Content.ReadFromJsonAsync<JsonElement>(token);
        foreach (var key in new[] { "remote_host", "remote_model" })
            if (info.TryGetProperty(key, out var remote) && !string.IsNullOrEmpty(remote.GetString())) return false;
        return !info.TryGetProperty("capabilities", out var caps) ||
            caps.EnumerateArray().Any(c => c.GetString() == "completion");
    }

    internal async Task<string> ChatAsync(string model, string? instruction, string content,
        CancellationToken token, object? format = null)
    {
        var messages = new List<object>();
        if (instruction != null) messages.Add(new { role = "system", content = instruction });
        messages.Add(new { role = "user", content });
        using var response = await http.PostAsJsonAsync("chat", new
        {
            model, stream = false, format, think = false, messages
        }, token);
        await CheckAsync(response, token);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(token);
        var result = json.GetProperty("message").GetProperty("content").GetString();
        return string.IsNullOrWhiteSpace(result) ? throw new InvalidDataException("Ollama") : result.Trim();
    }

    internal static string TranslationPrompt(string from, string sourceCode, string to, string targetCode, string text) =>
        $"Translate professionally from {from} ({sourceCode}) to {to} ({targetCode}). " +
        $"Retain names, tone and meaning, using natural {to} grammar. " +
        $"Return only the {to} translation of this {from} passage.\n\n\n{text}";

    public void Dispose() => http.Dispose();
}
