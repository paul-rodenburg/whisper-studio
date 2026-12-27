using System.Text;

namespace WhisperStudio.Speech;

public static class Transcript
{
    private static string Time(TimeSpan value, char separator) =>
        $"{(int)value.TotalHours:00}:{value.Minutes:00}:{value.Seconds:00}{separator}{value.Milliseconds:000}";

    public static string Render(IEnumerable<Cue> cues, string extension = ".txt")
    {
        if (extension.Equals(".txt", StringComparison.OrdinalIgnoreCase))
            return string.Join(Environment.NewLine, cues.Select(c => c.DisplayText));
        bool web = extension.Equals(".vtt", StringComparison.OrdinalIgnoreCase);
        char separator = web ? '.' : ',';
        var buffer = new StringBuilder();
        if (web) buffer.AppendLine("WEBVTT").AppendLine();
        int i = 0;
        foreach (var cue in cues)
        {
            if (!web) buffer.AppendLine((++i).ToString());
            buffer.AppendLine($"{Time(cue.Start, separator)} --> {Time(cue.End, separator)}");
            buffer.AppendLine(cue.DisplayText).AppendLine();
        }
        return buffer.ToString();
    }

    public static async Task SaveUniqueAsync(string folder, string source, string text, string extension = ".txt")
    {
        if (extension is not (".txt" or ".srt" or ".vtt" or ".md")) throw new ArgumentException("Unsupported export format.");
        string stem = Path.GetFileNameWithoutExtension(source);
        for (int i = 1; ; i++)
        {
            string file = Path.Combine(folder, stem + (i == 1 ? "" : $" ({i})") + extension);
            FileStream stream;
            try { stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write); }
            catch (IOException) when (File.Exists(file)) { continue; }
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(text);
            return;
        }
    }
}
