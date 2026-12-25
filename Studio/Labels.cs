using System.ComponentModel;
using System.Text.Json;

namespace WhisperStudio;

// WinUI binds to these properties, including items in virtualized templates.
public sealed class Labels : INotifyPropertyChanged
{
    public static Labels Current { get; } = new();
    public event PropertyChangedEventHandler? PropertyChanged;
    private static Dictionary<string, string> Read(string code)
    {
        using var stream = typeof(Labels).Assembly.GetManifestResourceStream($"Strings/{code}.json")
            ?? throw new InvalidDataException(code);
        return JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }

    private Dictionary<string, string> strings = Read("en");
    internal string Code { get; private set; } = "en";
    internal void Switch(string code)
    {
        strings = Read(code);
        Code = code;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
    }

    internal string LanguageName(string code, string fallback) => strings.GetValueOrDefault("language." + code, fallback);

    private string this[string key] => strings[key];

    public string Settings => this[nameof(Settings)];
    public string Appearance => this[nameof(Appearance)];
    public string Theme => this[nameof(Theme)];
    public string System => this[nameof(System)];
    public string Light => this[nameof(Light)];
    public string Dark => this[nameof(Dark)];
    public string UiLanguage => this[nameof(UiLanguage)];
    public string Transcribe => this[nameof(Transcribe)];
    public string All => this[nameof(All)];
    public string History => this[nameof(History)];
    public string Identify => this[nameof(Identify)];
    public string SpeakerTip => this[nameof(SpeakerTip)];
    public string MicTip => this[nameof(MicTip)];
    public string Record => this[nameof(Record)];
    public string Add => this[nameof(Add)];
    public string Model => this[nameof(Model)];
    public string Spoken => this[nameof(Spoken)];
    public string SearchLanguages => this[nameof(SearchLanguages)];
    public string NoLanguages => this[nameof(NoLanguages)];
    public string Device => this[nameof(Device)];
    public string Auto => this[nameof(Auto)];
    public string Languages25 => this[nameof(Languages25)];
    public string FileQueue => this[nameof(FileQueue)];
    public string Clear => this[nameof(Clear)];
    public string Remove => this[nameof(Remove)];
    public string Drop => this[nameof(Drop)];
    public string More => this[nameof(More)];
    public string Browse => this[nameof(Browse)];
    public string Transcript => this[nameof(Transcript)];
    public string Copy => this[nameof(Copy)];
    public string Export => this[nameof(Export)];
    public string Text => this[nameof(Text)];
    public string Subtitles => this[nameof(Subtitles)];
    public string ExportAll => this[nameof(ExportAll)];
    public string Local => this[nameof(Local)];
    public string Find => this[nameof(Find)];
    public string Query => this[nameof(Query)];
    public string Prev => this[nameof(Prev)];
    public string Next => this[nameof(Next)];
    public string Close => this[nameof(Close)];
    public string With => this[nameof(With)];
    public string Replace => this[nameof(Replace)];
    public string ReplaceAll => this[nameof(ReplaceAll)];
    public string Play => this[nameof(Play)];
    public string Edit => this[nameof(Edit)];
    public string Speaker => this[nameof(Speaker)];
    public string NameHint => this[nameof(NameHint)];
    public string Rename => this[nameof(Rename)];
    public string Save => this[nameof(Save)];
    public string Saved => this[nameof(Saved)];
    public string Cancel => this[nameof(Cancel)];
    public string DeleteSegment => this[nameof(DeleteSegment)];
    public string UndoDelete => this[nameof(UndoDelete)];
    public string Delete => this[nameof(Delete)];
    public string HistorySearch => this[nameof(HistorySearch)];
    public string HistoryHint => this[nameof(HistoryHint)];
    public string EmptyHistory => this[nameof(EmptyHistory)];
    public string NoResults => this[nameof(NoResults)];
    public string RemoveHistory => this[nameof(RemoveHistory)];
    public string Transcripts => this[nameof(Transcripts)];
    public string AutoExport => this[nameof(AutoExport)];
    public string FolderHint => this[nameof(FolderHint)];
    public string Folder => this[nameof(Folder)];
    public string On => this[nameof(On)];
    public string Off => this[nameof(Off)];
    public string KeepHistory => this[nameof(KeepHistory)];
    public string Models => this[nameof(Models)];
    public string OpenModelsFolder => this[nameof(OpenModelsFolder)];
    public string ModelsFolderError => this[nameof(ModelsFolderError)];
    public string ModelsHint => this[nameof(ModelsHint)];
    public string Diarization => this[nameof(Diarization)];
    public string DiarizationHint => this[nameof(DiarizationHint)];
    public string Installed => this[nameof(Installed)];
    public string Selected => this[nameof(Selected)];
    public string Available => this[nameof(Available)];
    public string Download => this[nameof(Download)];
    public string Use => this[nameof(Use)];
    public string Preparing => this[nameof(Preparing)];
    public string Downloading => this[nameof(Downloading)];
    public string WhisperMode => this[nameof(WhisperMode)];
    public string ParakeetMode => this[nameof(ParakeetMode)];
    public string CohereMode => this[nameof(CohereMode)];
    public string Ready => this[nameof(Ready)];
    public string AllDone => this[nameof(AllDone)];
    public string Queued => this[nameof(Queued)];
    public string Stop => this[nameof(Stop)];
    public string Stopping => this[nameof(Stopping)];
    public string Stopped => this[nameof(Stopped)];
    public string NoSpeech => this[nameof(NoSpeech)];
    public string TryAnother => this[nameof(TryAnother)];
    public string Listening => this[nameof(Listening)];
    public string FirstSegment => this[nameof(FirstSegment)];
    public string Restart => this[nameof(Restart)];
    public string Waiting => this[nameof(Waiting)];
    public string Begin => this[nameof(Begin)];
    public string Empty => this[nameof(Empty)];
    public string EmptyHint => this[nameof(EmptyHint)];
    public string Transcribing => this[nameof(Transcribing)];
    public string Complete => this[nameof(Complete)];
    public string Failed => this[nameof(Failed)];
    public string Partial => this[nameof(Partial)];
    public string Copied => this[nameof(Copied)];
    public string Exported => this[nameof(Exported)];
    public string Loading => this[nameof(Loading)];
    public string Recording => this[nameof(Recording)];
    public string Finish => this[nameof(Finish)];
    public string StopRecording => this[nameof(StopRecording)];
    public string RecordingSaved => this[nameof(RecordingSaved)];
    public string RecordingFailed => this[nameof(RecordingFailed)];
    public string RecordingCanceled => this[nameof(RecordingCanceled)];
    public string RecordingLocal => this[nameof(RecordingLocal)];
    public string Replaced => this[nameof(Replaced)];
    public string Missing => this[nameof(Missing)];
    public string CantPlay => this[nameof(CantPlay)];
    public string File => this[nameof(File)];
    public string Skipped => this[nameof(Skipped)];
    public string Busy => this[nameof(Busy)];
    public string RemoveRecording => this[nameof(RemoveRecording)];
    public string RemoveSaved => this[nameof(RemoveSaved)];
    public string RemoveModel => this[nameof(RemoveModel)];
    public string FirstUse => this[nameof(FirstUse)];
    public string Verify => this[nameof(Verify)];
    public string Slow => this[nameof(Slow)];
    public string SubRip => this[nameof(SubRip)];
    public string WebVTT => this[nameof(WebVTT)];
    public string FindTip => this[nameof(FindTip)];
}
