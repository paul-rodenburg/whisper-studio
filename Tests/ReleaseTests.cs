using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace WhisperStudio;

// Small packages and a local copy of the GitHub API exercise the real Velopack update code.
internal static class ReleaseTests
{
    internal static async Task CheckAsync()
    {
        var root = Directory.CreateTempSubdirectory("WhisperStudio-releases-");
        try
        {
            var github = new LocalGitHub(root.CreateSubdirectory("github").FullName);
            github.Add("v1.0", "1.0.0", prerelease: false);
            github.Add("v1.1", "1.1.0", prerelease: false);
            github.Add("v1.2", "1.2.0", prerelease: false);
            github.Add("v1.3-beta", "1.3.0-beta.1", prerelease: true);
            int managers = 0;
            IVelopackLocator Locator(string version)
            {
                var packages = root.CreateSubdirectory($"packages-{managers++}").FullName;
                return new TestVelopackLocator(ReleaseCatalog.PackageId, version, packages, root.FullName, root.FullName,
                    Path.Combine(root.FullName, "Update.exe"), "win");
            }
            async Task<string?> Latest(string from, bool prereleases) => (await new UpdateManager(new ReleaseSource(prereleases, github),
                locator: Locator(from)).CheckForUpdatesAsync())?.TargetFullRelease.Version.ToString();
            void Check(bool ok, string message) { if (!ok) throw new Exception("Releases: " + message); }

            Check(await Latest("1.1.0", false) == "1.2.0", "stable update not found.");
            Check(await Latest("1.2.0", false) == null, "stable channel offered a prerelease.");
            Check(await Latest("1.2.0", true) == "1.3.0-beta.1", "prerelease not offered.");
            Check(await Latest("1.3.0-beta.1", false) == null, "leaving the prerelease channel must not downgrade by itself.");

            var json = github.Releases(new { tag_name = "v0.1", draft = false, prerelease = false, published_at = "2025-12-01T00:00:00Z",
                    body = (string?)null, assets = new[] { new { name = "Setup.exe", browser_download_url = "" } } },
                new { tag_name = "v9.0", draft = true, prerelease = false, published_at = "2027-01-01T00:00:00Z", body = (string?)"", assets = new[] { new { name = "x", browser_download_url = "" } } });
            var versions = ReleaseCatalog.Parse(json).Versions;
            Check(versions.Length == 5 && versions.All(v => v.Tag != "v9.0"), "drafts or versions listed incorrectly.");
            Check(versions.Single(v => v.Tag == "v0.1") is { Installable: false, Notes: "" } old && old.Version.ToString() == "0.1.0", "release without a feed.");
            Check(versions.Single(v => v.Tag == "v1.3-beta") is { Installable: true, Prerelease: true }, "prerelease label.");
            Check(versions.Single(v => v.Tag == "v1.1").Version.ToString() == "1.1.0", "version read from the package name.");

            foreach (var tag in new[] { "v1.1", "v1.0" })
            {
                var target = versions.Single(v => v.Tag == tag);
                if (await ReleaseCatalog.FindAsync(target, default, github, Locator("1.2.0")) is not var (manager, update))
                    throw new Exception("Releases: rollback not found.");
                Check(update.IsDowngrade && update.TargetFullRelease.Version == target.Version, "wrong rollback target.");
                await manager.DownloadUpdatesAsync(update);
                github.Damage = true;
                if (await ReleaseCatalog.FindAsync(target, default, github, Locator("1.2.0")) is not var (second, broken)) throw new Exception("Releases: rollback not found.");
                bool rejected = false;
                try { await second.DownloadUpdatesAsync(broken); }
                catch (Exception) { rejected = true; }
                Check(rejected, "damaged package accepted.");
                github.Damage = false;
            }
            Console.WriteLine("Release tests passed: prereleases, version list and rollback.");
        }
        finally { root.Delete(true); }
    }

    internal static async Task ListLiveAsync()
    {
        foreach (var v in await ReleaseCatalog.ListAsync(default))
            Console.WriteLine($"{v.Version} · {v.Tag} · {v.Date:d} · prerelease={v.Prerelease} · installable={v.Installable}");
    }

    private sealed class LocalGitHub(string folder) : IFileDownloader
    {
        private readonly List<object> releases = [];
        internal bool Damage;
        private const string Prefix = ReleaseCatalog.Repository + "/releases/download/";

        internal void Add(string tag, string version, bool prerelease)
        {
            var path = Directory.CreateDirectory(Path.Combine(folder, tag)).FullName;
            var name = $"{ReleaseCatalog.PackageId}-{version}-full.nupkg";
            var file = Path.Combine(path, name);
            using (var zip = ZipFile.Open(file, ZipArchiveMode.Create))
            {
                using var writer = new StreamWriter(zip.CreateEntry("WhisperStudio.nuspec").Open());
                writer.Write($"<?xml version=\"1.0\"?><package xmlns=\"http://schemas.microsoft.com/packaging/2010/07/nuspec.xsd\"><metadata><id>{ReleaseCatalog.PackageId}</id>" +
                    $"<version>{version}</version><title>Test</title><description>Test</description><authors>Test</authors><channel>win</channel><mainExe>WhisperStudio.exe</mainExe></metadata></package>");
            }
            var bytes = File.ReadAllBytes(file);
            File.WriteAllText(Path.Combine(path, "releases.win.json"), JsonSerializer.Serialize(new { Assets = new[] { new
            {
                ReleaseCatalog.PackageId, Version = version, Type = "Full", FileName = name, Size = bytes.Length,
                SHA1 = Convert.ToHexString(SHA1.HashData(bytes)), SHA256 = Convert.ToHexString(SHA256.HashData(bytes))
            } } }));
            releases.Insert(0, new { name = tag, tag_name = tag, draft = false, prerelease, published_at = $"2026-01-0{releases.Count + 1}T00:00:00Z", body = (string?)"Notes",
                assets = new[] { "releases.win.json", name }.Select(n => new { name = n, url = Prefix + tag + "/" + n, browser_download_url = Prefix + tag + "/" + n }).ToArray() });
        }

        internal string Releases(params object[] extra) => JsonSerializer.Serialize(releases.Concat(extra));

        // Velopack may append query parameters to feed addresses.
        private string Local(string url) => Path.Combine(folder, url.Split('?')[0][Prefix.Length..].Replace('/', Path.DirectorySeparatorChar));

        public async Task<string> DownloadString(string url, IDictionary<string, string>? headers, double timeout) =>
            url.StartsWith("https://api.github.com/") ? Releases() : await File.ReadAllTextAsync(Local(url));

        public async Task<byte[]> DownloadBytes(string url, IDictionary<string, string>? headers, double timeout) =>
            Encoding.UTF8.GetBytes(await DownloadString(url, headers, timeout));

        public Task DownloadFile(string url, string targetFile, Action<int> progress, IDictionary<string, string>? headers, double timeout, CancellationToken token)
        {
            var bytes = File.ReadAllBytes(Local(url));
            if (Damage) bytes[^1] ^= 1;
            File.WriteAllBytes(targetFile, bytes);
            progress(100);
            return Task.CompletedTask;
        }
    }
}
