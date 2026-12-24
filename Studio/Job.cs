using System.Collections.ObjectModel;
using System.ComponentModel;
using WhisperStudio.Speech;

namespace WhisperStudio;

public enum Stage { Waiting, Running, Complete, Stopped, Failed }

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
    public string Status { get; private set; } = "Queued";
    public string? Error { get; private set; }
    public ObservableCollection<Cue> Cues { get; } = [];
    public event PropertyChangedEventHandler? PropertyChanged;

    public void Update(Stage stage, string status, string? error = null)
    {
        Stage = stage;
        Status = status;
        Error = error;
        PropertyChanged?.Invoke(this, new(nameof(Status)));
        PropertyChanged?.Invoke(this, new(nameof(CanRemove)));
    }
}
