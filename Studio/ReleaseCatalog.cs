using System.Text.Json;
using Velopack;
using Velopack.Locators;
using Velopack.Logging;
using Velopack.Sources;

namespace WhisperStudio;

// Installable means that the release carries a Velopack feed. Older ones only have separate installers.
internal sealed record PublishedVersion(SemanticVersion Version, string Tag, bool Prerelease, DateTimeOffset Date,
    string Notes, string Page, bool Installable);

// GitHub marks prereleases on the release. Also skip versions like 1.3.0-beta.1 published without that mark.
internal sealed class ReleaseSource(bool prereleases, IFileDownloader? downloader = null)
    : GithubSource(ReleaseCatalog.Repository, accessToken: null, prerelease: prereleases, downloader: downloader)
{
    private readonly bool includePrereleases = prereleases;

    public override async Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId,
        string channel, Guid? stagingId, VelopackAsset? latestLocalRelease)
    {
        var feed = await base.GetReleaseFeed(logger, appId, channel, stagingId, latestLocalRelease);
        feed.Assets = feed.Assets.Where(a => a.PackageId == ReleaseCatalog.PackageId &&
            (includePrereleases || !a.Version.IsPrerelease)).ToArray();
        return feed;
    }
}

internal static class ReleaseCatalog
{
    internal const string Repository = "https://github.com/paul-rodenburg/whisper-studio";
    internal const string PackageId = "WhisperStudio";
    private const string Api = "https://api.github.com/repos/paul-rodenburg/whisper-studio/releases?per_page=100";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };

    internal static async Task<PublishedVersion[]> ListAsync(CancellationToken token)
    {
        var all = new List<PublishedVersion>();
        for (int page = 1; ; page++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{Api}&page={page}");
            request.Headers.UserAgent.ParseAdd("WhisperStudio");
            using var response = await Http.SendAsync(request, token);
            response.EnsureSuccessStatusCode();
            var (versions, count) = Parse(await response.Content.ReadAsStringAsync(token));
            all.AddRange(versions);
            if (count < 100) return all.OrderByDescending(v => v.Version).ToArray();
        }
    }

    internal static (PublishedVersion[] Versions, int Count) Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var result = new List<PublishedVersion>();
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.GetProperty("draft").GetBoolean()) continue;
            var tag = release.GetProperty("tag_name").GetString()!;
            var files = release.GetProperty("assets").EnumerateArray().Select(a => a.GetProperty("name").GetString()!).ToArray();
            // Tags can be shorter than the packaged version, so v1.2 contains 1.2.0.
            const string start = PackageId + "-", end = "-full.nupkg";
            var package = files.FirstOrDefault(f => f.StartsWith(start, StringComparison.Ordinal) && f.EndsWith(end, StringComparison.Ordinal));
            bool installable = package != null && files.Contains("releases.win.json");
            if (!SemanticVersion.TryParse(package?[start.Length..^end.Length] ?? Normalize(tag), out var version)) continue;
            result.Add(new(version, tag, release.GetProperty("prerelease").GetBoolean() || version.IsPrerelease,
                release.GetProperty("published_at").GetDateTimeOffset(), release.GetProperty("body").GetString() ?? "",
                $"{Repository}/releases/tag/{Uri.EscapeDataString(tag)}", installable));
        }
        return (result.ToArray(), document.RootElement.GetArrayLength());
    }

    private static string Normalize(string tag)
    {
        var parts = tag.TrimStart('v', 'V').Split('-', 2);
        var numbers = parts[0].Split('.').ToList();
        while (numbers.Count < 3) numbers.Add("0");
        return string.Join('.', numbers) + (parts.Length > 1 ? "-" + parts[1] : "");
    }

    // Each release has its own feed, so point Velopack at just that one and let it verify the package.
    internal static async Task<(UpdateManager Manager, UpdateInfo Update)?> FindAsync(PublishedVersion release, CancellationToken token,
        IFileDownloader? downloader = null, IVelopackLocator? locator = null)
    {
        var manager = new UpdateManager(new SimpleWebSource($"{Repository}/releases/download/{Uri.EscapeDataString(release.Tag)}/", downloader),
            new UpdateOptions { AllowVersionDowngrade = true, ExplicitChannel = "win" }, locator);
        var update = await manager.CheckForUpdatesAsync().WaitAsync(token);
        return update != null && update.TargetFullRelease.PackageId == PackageId && update.TargetFullRelease.Version == release.Version
            ? (manager, update) : null;
    }
}
