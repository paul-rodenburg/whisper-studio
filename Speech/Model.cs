using System.Security.Cryptography;

namespace WhisperStudio.Speech;

public enum ModelFamily { Whisper, Parakeet, Cohere, Diarization }

public sealed record Model(string Name, string RemotePath, long Bytes, string Hash, ModelFamily Family = ModelFamily.Whisper)
{
    public static readonly Model[] All =
    [
        new("Whisper Base", "classic/ggml-base.bin", 147951465, "60ed5bc3dd14eea856493d334349b405782ddcaf0028d4b5df4088345fba2efe"),
        new("Whisper Small", "classic/ggml-small.bin", 487601967, "1be3a9b2063867b937e64e2ec7483364a79917e157fa98c5d94b5c1fffea987b"),
        new("Whisper Large v3 Turbo", "q5_0/ggml-large-v3-turbo.bin", 574041195, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2"),
        new("NVIDIA Parakeet v3", "parakeet/ggml-parakeet-tdt-0.6b-v3-q8_0.bin", 668757119, "4d64e9e96c2792186d072fde0034df0ad670cf680a2f53069052ead827fd600e", ModelFamily.Parakeet),
        new("Cohere Transcribe 2", "cohere-transcribe-2.1B-v2.0-Q8_0.gguf", 2294619296, "1c4cd29d85424305b0f9b0b16b730a153e36fd0dd80f1e66a0f2f120c31caf7a", ModelFamily.Cohere)
    ];

    public static readonly Model Speakers = new("NVIDIA Nemotron 3 Diarization", "Nemotron-3-Diarization-99M-Q8_0.gguf",
        106179488, "336df6350dce2ea5ff06aa6e2b249d331a859ced13305fbb45c44bdb3c0abe20", ModelFamily.Diarization);

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Whisper Studio", "Models");
    public string CacheDirectory { get; init; } = Folder;
    public string LocalPath => Path.Combine(CacheDirectory, Path.GetFileName(RemotePath));
    public bool IsParakeet => Family == ModelFamily.Parakeet;
    private string DownloadUrl => (Family switch
    {
        ModelFamily.Cohere => "https://huggingface.co/sakasegawa/cohere-transcribe-2.0-GGUF/resolve/2216e3e003943341daeebb0bdcd82cf9f749c188/",
        ModelFamily.Diarization => "https://huggingface.co/sakasegawa/Nemotron-3-Diarization-GGUF/resolve/9096d41cb78bba7ac882b96d453e25239eac692b/",
        _ => "https://huggingface.co/sandrohanea/whisper.net/resolve/v5/"
    }) + RemotePath;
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
                    if (output.Length > Bytes) throw new InvalidDataException("Unexpected model size.");
                    var percent = (int)(100 * output.Length / Bytes);
                    if (percent == previous) continue;
                    status($"Downloading {Name} · {percent}%");
                    progress?.Invoke(percent);
                    previous = percent;
                }
            }
            if (!await IsValidAsync(temp, token))
                throw new InvalidDataException("The model failed verification. Please retry the download.");
            token.ThrowIfCancellationRequested();
            File.Move(temp, LocalPath, true);
        }
        finally { File.Delete(temp); }
    }
}
