namespace WhisperStudio.Speech;

// The interface translates each code with its "StudioError…" string.
public enum SpeechError { Driver, NoResult, Engine, Ffmpeg, Audio, Silent, Model, Download }

public sealed class SpeechException(SpeechError code, string detail = "", Exception? inner = null)
    : Exception(detail.Length == 0 ? code.ToString() : $"{code} · {detail}", inner)
{
    public SpeechError Code { get; } = code;
    public string Detail { get; } = detail;
}
