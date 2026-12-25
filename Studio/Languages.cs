using System.Globalization;

namespace WhisperStudio;

public sealed record Language(string English, string? Code, bool AutomaticOnly = false)
{
    public string Name => Code != null ? L.LanguageName(Code, English) :
        AutomaticOnly ? L.Languages25 : L.Auto;
    public override string ToString() => Name;
    private const string Codes = "en zh de es ru ko fr ja pt tr pl ca nl ar sv it id hi fi vi he uk el ms cs ro da hu ta no th ur hr bg lt la mi ml cy sk te fa lv bn sr az sl kn et mk br eu is hy ne mn bs kk sq sw gl mr pa si km sn yo so af oc ka be tg sd gu am yi lo uz fo ht ps tk nn mt sa lb my bo tl mg as tt haw ln ha ba jw su";
    public static readonly Language[] Whisper = [new("Auto-detect", null),
        .. Codes.Split(' ').Select(code => new Language(DisplayName(code), code))];
    public static readonly Language[] Parakeet = [new("Auto · 25 languages", null, AutomaticOnly: true)];
    public static readonly Language[] Cohere = Whisper.Where(l => l.Code is null or
        "ar" or "de" or "el" or "en" or "es" or "fr" or "it" or "ja" or "ko" or "nl" or "pl" or "pt" or "vi" or "zh").ToArray();

    public static Language[] Search(string input, Language[] available)
    {
        string query = input.Trim();
        if (query.Length == 0)
            return available.OrderBy(l => l.Code != null)
                .ThenBy(l => l.Name, StringComparer.Create(CultureInfo.GetCultureInfo(L.Code), true)).ToArray();
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        return available.Where(l => l.Name.Contains(query, comparison) || l.English.Contains(query, comparison) || string.Equals(l.Code, query, comparison))
            .OrderByDescending(l => string.Equals(l.Code, query, comparison))
            .ThenByDescending(l => l.Name.StartsWith(query, comparison))
            .ToArray();
    }

    private static string DisplayName(string code)
    {
        if (code == "jw") return "Javanese";
        if (code == "tl") return "Tagalog";
        try { return CultureInfo.GetCultureInfo(code).EnglishName; }
        catch (CultureNotFoundException) { return code; }
    }
}
