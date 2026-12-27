using System.Collections.ObjectModel;
using System.ComponentModel;
using WhisperStudio.Speech;

namespace WhisperStudio;

public enum Stage { Waiting, Running, Complete, Stopped, Failed }

public record Bookmark(TimeSpan At, string Note);

// Null inherits the batch value. An empty language means explicit auto-detection.
public sealed record JobOptions(string? ModelPath = null, string? Language = null, bool? Speakers = null,
    bool? Cleanup = null, string? Terms = null, TimeSpan Start = default, TimeSpan? End = null,
    int? ExportFormat = null, string? ExportFolder = null);

public sealed class Job(string path) : INotifyPropertyChanged
{
    public string Path { get; } = path;
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Engine { get; set; } = "";
    public bool Recording { get; init; }
    public bool Archived { get; init; }
    public DateTime LastSaved { get; set; }
    public string Name => System.IO.Path.GetFileName(Path);
    public string Icon => System.IO.Path.GetExtension(Path).ToLowerInvariant() switch
    {
        ".mp4" or ".mov" or ".webm" or ".mkv" or ".avi" or ".wmv" or ".m4v" or ".mpg" or ".mpeg" or ".3gp" or ".ts" or ".mts" => "\uE714",
        _ => "\uE8D6"
    };
    public Stage Stage { get; private set; }
    public bool CanRemove => Stage != Stage.Running;
    private TimeSpan? elapsed;
    private JobOptions options = new();
    public JobOptions Options
    {
        get => options;
        set
        {
            options = value;
            Translate();
            PropertyChanged?.Invoke(this, new(nameof(OptionsIcon)));
        }
    }
    public bool Customized => options != new JobOptions();
    public string OptionsIcon => Customized ? "\uE713" : "\uE712";
    public string Status => StageText + (Customized ? $" · {L.FileOptions}" : "");
    private string StageText => Stage switch
    {
        Stage.Waiting => L.Queued,
        Stage.Failed => Recording ? L.RecordingFailed : L.Failed,
        Stage.Stopped => L.Stopped,
        Stage.Complete when Archived => Partial ? $"{L.Saved} · {L.Partial}" : L.Saved,
        Stage.Complete when Error != null => $"{L.Complete} · {L.Export} · {L.Failed}",
        Stage.Complete when Exported => $"{L.Complete} · {L.Exported}",
        Stage.Complete when Cues.Count == 0 && Deletions.Count > 0 => L.Empty,
        Stage.Complete => Cues.Count == 0 ? L.NoSpeech : L.Complete,
        _ => (Recording ? L.Recording : L.Transcribing) + (elapsed is { } time ? $" · {time:hh\\:mm\\:ss}" : "…")
    };
    public Dictionary<string, int> SpeakerColors { get; set; } = new();
    public string? Translation { get; set; }
    public string TranslationExtension { get; set; } = ".txt";
    public string? Summary { get; set; }
    public bool Exported { get; set; }
    internal HashSet<string> SavedResults { get; } = [];
    public bool Partial { get; init; }
    internal void Translate() => PropertyChanged?.Invoke(this, new(nameof(Status)));
    public string? Error { get; private set; }
    internal record Deletion(int Index, Cue Before, bool Whole);
    internal Stack<Deletion> Deletions { get; } = new();
    public TimeSpan ResumeAt { get; set; }
    public string? Profile { get; set; }
    public long SourceLength { get; set; }
    public DateTime SourceWriteTime { get; set; }
    public DateTime LastQueueSave { get; set; }
    public List<Bookmark> Bookmarks { get; } = [];
    public ObservableCollection<Cue> Cues { get; } = [];
    public event PropertyChangedEventHandler? PropertyChanged;

    public void Update(Stage stage, string? error = null, TimeSpan? elapsed = null)
    {
        Stage = stage;
        this.elapsed = elapsed;
        Error = error;
        PropertyChanged?.Invoke(this, new(nameof(Status)));
        PropertyChanged?.Invoke(this, new(nameof(CanRemove)));
    }
}
