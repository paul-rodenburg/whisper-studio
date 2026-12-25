using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

namespace WhisperStudio.Speech;

public static class DocumentExport
{
    public static string Markdown(IEnumerable<Cue> cues, bool timestamps, bool speakers) =>
        string.Join("\n\n", cues.Select(c => Line(c, timestamps, speakers, true)));

    public static byte[] Word(IEnumerable<Cue> cues, bool timestamps, bool speakers)
    {
        XNamespace w = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
        using var output = new MemoryStream();
        using (var zip = new ZipArchive(output, ZipArchiveMode.Create, true))
        {
            Write(zip, "[Content_Types].xml", XElement.Parse("""
                <Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">
                  <Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>
                  <Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/>
                </Types>
                """));
            Write(zip, "_rels/.rels", XElement.Parse("""
                <Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">
                  <Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/>
                </Relationships>
                """));
            Write(zip, "word/document.xml", new XElement(w + "document",
                new XElement(w + "body", cues.SelectMany(c => Line(c, timestamps, speakers, false)
                    .Replace("\r\n", "\n").Split('\n').Select(line =>
                        new XElement(w + "p", new XElement(w + "r",
                            new XElement(w + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), line))))))));
        }
        return output.ToArray();
    }

    private static void Write(ZipArchive zip, string name, XElement xml)
    {
        using var stream = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        xml.Save(stream);
    }

    private static string Line(Cue cue, bool timestamps, bool speakers, bool markdown)
    {
        string line = (timestamps ? cue.Timestamp + "  " : "") + (speakers ? cue.DisplayText : cue.Text);
        if (!markdown) return line;
        var escaped = new StringBuilder(line.Length);
        foreach (char ch in line)
        {
            if ("\\`*_{}[]<>#+-.!|~".Contains(ch)) escaped.Append('\\');
            escaped.Append(ch);
        }
        return escaped.ToString();
    }
}
