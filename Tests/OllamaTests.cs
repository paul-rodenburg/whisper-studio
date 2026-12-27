namespace WhisperStudio;

internal static class OllamaTests
{
    private sealed class ProgressRecorder : IProgress<OllamaProgress>
    {
        public OllamaProgress? Last { get; private set; }
        public void Report(OllamaProgress value) => Last = value;
    }

    internal static async Task CheckOfflineAsync()
    {
        if (OllamaClient.IsLocalTag("qwen3:cloud") || OllamaClient.IsLocalTag("some:4b-cloud") ||
            OllamaClient.IsLocalTag("http://server/model") || OllamaClient.IsLocalTag("../file") ||
            !OllamaClient.IsLocalTag("hf.co/user/model-GGUF:Q4_K_M") || !OllamaClient.IsLocalTag("org/model:2b"))
            throw new Exception("Tag validation failed.");
        const string cloud = """<a href="/library/demo:cloud">High usage</a>""";
        const string tags = """<a href="/library/demo:4b-q4_K_M">4b • 2.5GB • Text</a><a href="/library/demo:4b-q4_K_M">4b</a>""";
        if (OllamaCatalog.ParseTags("demo", "library/demo", cloud).Length != 0 ||
            OllamaCatalog.ParseTags("demo", "library/demo", tags + cloud).Single() != new OllamaTag("demo:4b-q4_K_M", "2.5 GB"))
            throw new Exception("Tag parsing failed.");
        if (new OllamaModel("demo", 1, ["completion"], "remote", null).Local ||
            new OllamaModel("demo", 1, ["embedding"], null, null).CanChat) throw new Exception("Remote or embedding model accepted.");
        var progress = new ProgressRecorder();
        async Task Read(string data, CancellationToken token = default)
        {
            using var reader = new StreamReader(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(data)));
            await OllamaClient.ReadPullAsync(reader, progress, token);
        }
        const string partial = """{"status":"pulling","total":55555555555,"completed":3000000000}""";
        await Read(partial + "\n" + """{"status":"success"}""");
        if (progress.Last?.Completed != 3000000000 || progress.Last.Total != 55555555555) throw new Exception("64-bit progress failed.");
        try { await Read(partial); throw new Exception("Incomplete pull accepted."); } catch (EndOfStreamException) { }
        try { await Read("""{"error":"missing"}"""); throw new Exception("Server error missed."); }
        catch (InvalidOperationException ex) when (ex.Message == "missing") { }
        try { await Read(partial, new CancellationToken(true)); throw new Exception("Cancellation missed."); } catch (OperationCanceledException) { }
        Console.WriteLine("Ollama catalog, model filtering and download progress tests passed.");
    }

    internal static async Task RunAsync(string folder, bool dedicated)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(25));
        var token = timeout.Token;
        string root = Path.GetFullPath(folder);
        using var runtime = new OllamaRuntime(Path.Combine(root, "local"));
        var client = runtime.Client;
        if (await client.VersionAsync(token) != null) throw new Exception("Test port already occupied.");
        var families = await OllamaCatalog.FamiliesAsync(token);
        Console.WriteLine($"Library: {families.Length}");
        foreach (var family in OllamaCatalog.OfflineFamilies.Keys)
        {
            var tags = await OllamaCatalog.TagsAsync(family, token);
            Console.WriteLine($"{family} · {tags.Length} · {tags[0]}");
            if (!families.Contains(family) || tags[0].Size.Length == 0 || OllamaCatalog.Fallback(family).Any(tag => !tags.Any(t => t.Name == tag.Name)))
                throw new Exception("Missing tag: " + family);
        }
        var zip = Path.Combine(root, "ollama-windows-amd64.zip");
        await runtime.InstallAsync(new Progress<long>(), token, File.Exists(zip) ? zip : null);
        Console.WriteLine("Runtime: " + await runtime.ConnectAsync(token));
        foreach (var name in dedicated ? new[] { "translategemma:4b" } : new[] { "gemma3:270m", "qwen3:0.6b" })
        {
            int last = -1;
            await client.PullAsync(name, new Progress<OllamaProgress>(p =>
            {
                if (p.Total <= 10000000) return;
                int step = (int)(p.Completed * 10 / p.Total);
                if (step > last)
                    Console.WriteLine($"{name} · {(last = step) * 10}%");
            }), token);
            if (!(await client.ListAsync(token)).Any(m => m.Name == name && m.CanChat) || !await client.IsLocalChatAsync(name, token))
                throw new Exception("Local chat detection failed.");
            if (dedicated)
            {
                var prompt = OllamaClient.TranslationPrompt("English", "en", "Dutch", "nl", "Good morning. The meeting starts tomorrow at ten.");
                var result = await client.ChatAsync(name, null, prompt, token);
                Console.WriteLine(result);
                if (!result.Contains("morgen", StringComparison.OrdinalIgnoreCase)) throw new Exception("Check Dutch translation.");
                await client.DeleteAsync(name, token);
                continue;
            }
            string summary = await client.ChatAsync(name, "Summarize in one short sentence.", "We agreed to launch on Tuesday. Paul will send the invitations.", token);
            Console.WriteLine(summary);
            var shape = new { type = "object", properties = new { translations = new { type = "array",
                items = new { type = "string" }, minItems = 1, maxItems = 1 } }, required = new[] { "translations" } };
            var translation = await client.ChatAsync(name, "Translate the subtitle into Dutch and return a translations array.", "Good morning.", token, shape);
            Console.WriteLine(translation);
            if (System.Text.Json.JsonDocument.Parse(translation).RootElement.GetProperty("translations").GetArrayLength() != 1)
                throw new Exception("Translation failed.");
            await client.DeleteAsync(name, token);
            if ((await client.ListAsync(token)).Any(m => m.Name == name)) throw new Exception("Delete failed.");
        }
    }
}
