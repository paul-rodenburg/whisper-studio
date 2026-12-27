using System.Security.Cryptography;

namespace WhisperStudio.Speech;

public enum ModelFamily { Whisper, Parakeet, Cohere, Diarization }

public sealed record Model(string GroupName, string Precision, string RemotePath, long Bytes, string Hash,
    ModelFamily Family, string Source, string? FixedLanguage)
{
    public static readonly Model[] Catalog = ModelCatalog.Build();
    public static readonly Model[] All = Catalog.Where(m => m.Family != ModelFamily.Diarization).ToArray();
    public static readonly Model[] SpeakerModels = Catalog.Where(m => m.Family == ModelFamily.Diarization).ToArray();
    public static Model Speakers => SpeakerModels[0];

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Whisper Studio", "Models");
    public string CacheDirectory { get; init; } = Folder;
    public string Name => $"{GroupName} · {Precision}";
    // The original Turbo Q5_0 download owns the unqualified filename, even alongside F16.
    private string FileName => Family != ModelFamily.Whisper ||
        RemotePath == "q5_0/ggml-large-v3-turbo.bin" ||
        (Precision == "F16" && RemotePath != "classic/ggml-large-v3-turbo.bin")
            ? Path.GetFileName(RemotePath) : RemotePath.Replace('/', '-');
    public string LocalPath => Path.Combine(CacheDirectory, FileName);
    public bool IsParakeet => Family == ModelFamily.Parakeet;
    public bool CanSelectLanguage => Family is ModelFamily.Whisper or ModelFamily.Cohere && FixedLanguage == null;
    public bool UsesSpeechCpp => RemotePath.EndsWith(".gguf", StringComparison.OrdinalIgnoreCase);
    private string DownloadUrl => "https://huggingface.co/" + Source + RemotePath;
    public bool Cached => new FileInfo(LocalPath) is { Exists: true } file && file.Length == Bytes;
    public override string ToString() => Name;

    private static readonly HttpClient Client = new();

    private async Task<bool> IsValidAsync(string path, CancellationToken token)
    {
        await using var stream = File.OpenRead(path);
        return (await SHA256.HashDataAsync(stream, token)).AsSpan().SequenceEqual(Convert.FromHexString(Hash));
    }

    public async Task EnsureAsync(Action<string> status, CancellationToken token, Action<int>? progress = null)
    {
        if (Cached)
        {
            status("Verifying " + Name);
            if (await IsValidAsync(LocalPath, token)) return;
        }
        Directory.CreateDirectory(CacheDirectory);
        var temp = LocalPath + "." + Guid.NewGuid() + ".partial";
        try
        {
            status("Connecting to Hugging Face…");
            using var response = await Client.GetAsync(DownloadUrl,
                HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(token);
            await using (var output = File.Create(temp))
            {
                var buffer = new byte[128 * 1024];
                var previous = -1;
                int count;
                while ((count = await source.ReadAsync(buffer, token)) > 0)
                {
                    await output.WriteAsync(buffer.AsMemory(0, count), token);
                    if (output.Length > Bytes) throw new SpeechException(SpeechError.Model);
                    var percent = (int)(100 * output.Length / Bytes);
                    if (percent == previous) continue;
                    status($"Downloading {Name} · {percent}%");
                    progress?.Invoke(percent);
                    previous = percent;
                }
            }
            if (!await IsValidAsync(temp, token))
                throw new SpeechException(SpeechError.Model);
            token.ThrowIfCancellationRequested();
            File.Move(temp, LocalPath, true);
        }
        catch (HttpRequestException ex) { throw new SpeechException(SpeechError.Download, ex.Message, ex); }
        finally { File.Delete(temp); }
    }
}
