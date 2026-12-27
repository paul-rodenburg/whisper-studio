using System.Diagnostics;
using System.IO.Compression;
using System.Security.Cryptography;

namespace WhisperStudio;

// The optional standalone distribution is private to Studio. Never stop a user's Ollama.
internal sealed class OllamaRuntime : IDisposable
{
    internal const string Version = "0.40.26";
    internal const long ArchiveBytes = 1812044673;
    private const string Digest = "29af00634c3e9122d0c48bc4973b96b5a1fd62ce359b0a25043c36c522bfc891";
    private const string Url = $"https://github.com/ollama/ollama/releases/download/v{Version}/ollama-windows-amd64.zip";
    private static readonly HttpClient Downloads = new();
    private readonly string root;
    private readonly bool isolated;
    private readonly SemaphoreSlim startLock = new(1, 1);
    private Process? server;
    private bool disposed;
    private string DirectoryPath => Path.Combine(root, Version);
    private string Executable => Path.Combine(DirectoryPath, "ollama.exe");
    internal bool Installed => File.Exists(Executable);
    internal OllamaClient Client { get; }

    internal OllamaRuntime(string? testRoot = null)
    {
        isolated = testRoot != null;
        root = testRoot ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Whisper Studio", "Ollama");
        Client = new OllamaClient(isolated ? 21439 : 11434);
    }

    internal async Task InstallAsync(IProgress<long> progress, CancellationToken token, string? testArchive = null)
    {
        if (Installed) return;
        Directory.CreateDirectory(root);
        var stage = Directory.CreateDirectory(Path.Combine(root, $".install-{Guid.NewGuid():N}"));
        try
        {
            string zip = testArchive ?? Path.Combine(stage.FullName, "runtime.zip");
            if (testArchive == null)
            {
                using var response = await Downloads.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead, token);
                response.EnsureSuccessStatusCode();
                await using var input = await response.Content.ReadAsStreamAsync(token);
                await using var output = File.Create(zip);
                byte[] buffer = new byte[256 * 1024];
                long last = 0;
                int count;
                while ((count = await input.ReadAsync(buffer, token)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, count), token);
                    if (output.Length > ArchiveBytes) throw new InvalidDataException("Ollama ZIP");
                    if (output.Length - last >= 1_000_000) progress.Report(last = output.Length);
                }
            }
            progress.Report(ArchiveBytes);
            await using (var stream = File.OpenRead(zip))
            {
                if (stream.Length != ArchiveBytes ||
                    !Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, token)).Equals(Digest, StringComparison.Ordinal))
                    throw new InvalidDataException("Ollama SHA-256");
            }
            string destination = Path.Combine(stage.FullName, "app");
            await ZipFile.ExtractToDirectoryAsync(zip, destination, token);
            token.ThrowIfCancellationRequested();
            if (!File.Exists(Path.Combine(destination, "ollama.exe"))) throw new InvalidDataException("ollama.exe");
            Directory.Move(destination, DirectoryPath);
        }
        finally { stage.Delete(true); }
    }

    internal async Task<string?> ConnectAsync(CancellationToken token)
    {
        await startLock.WaitAsync(token);
        try
        {
            var version = await Client.VersionAsync(token);
            if (version != null || !Installed) return version;
            token.ThrowIfCancellationRequested();
            ObjectDisposedException.ThrowIf(disposed, this);
            if (server == null || server.HasExited)
            {
                server?.Dispose();
                var start = new ProcessStartInfo(Executable, "serve")
                {
                    CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = DirectoryPath
                };
                start.Environment["OLLAMA_HOST"] = Client.Host;
                start.Environment["OLLAMA_NO_CLOUD"] = "1";
                if (isolated)
                {
                    start.Environment["OLLAMA_MODELS"] = Path.Combine(root, "models");
                    start.Environment["USERPROFILE"] = root;
                    start.Environment["HOME"] = root;
                }
                server = Process.Start(start) ?? throw new InvalidOperationException("ollama serve");
            }
            var timeout = Stopwatch.StartNew();
            while (timeout.Elapsed < TimeSpan.FromSeconds(45))
            {
                await Task.Delay(250, token);
                if (await Client.VersionAsync(token) is string ready) return ready;
                if (server.HasExited) break;
            }
            throw new HttpRequestException("Ollama");
        }
        finally { startLock.Release(); }
    }

    public void Dispose()
    {
        disposed = true;
        Client.Dispose();
        try { if (server is { HasExited: false }) server.Kill(entireProcessTree: true); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        server?.Dispose();
    }
}
