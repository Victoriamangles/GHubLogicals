using System.Diagnostics;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

namespace GHubLogicals;

sealed record Release(Version Version, string Url, string Sha256, long Size, string Notes);

/// <summary>Aktualisierung über die GitHub-Releases des Projekts. Der „Server“ ist das Repository.</summary>
static class Updater
{
    // Hier (und nur hier) steht, woher Updates kommen. Forks tragen ihr eigenes Repository ein.
    public const string Repo = "Victoriamangles/GHubLogicals";
    public const string AssetName = "GHubLogicals.exe";

    public static Version Current => Normalize(typeof(Updater).Assembly.GetName().Version);
    static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    static HttpClient Client()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("GHubLogicals-Updater");
        return c;
    }

    /// <summary>Neuestes Release; null = noch keines veröffentlicht.</summary>
    public static async Task<Release> Latest()
    {
        using var c = Client();
        using var r = await c.GetAsync($"https://api.github.com/repos/{Repo}/releases/latest");
        if (r.StatusCode == System.Net.HttpStatusCode.NotFound) return null;
        r.EnsureSuccessStatusCode();
        return Parse(await r.Content.ReadAsStringAsync());
    }

    public static Release Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (!Version.TryParse(root.GetProperty("tag_name").GetString().TrimStart('v', 'V'), out var v)) return null;
        foreach (var a in root.GetProperty("assets").EnumerateArray())
        {
            if (a.GetProperty("name").GetString() != AssetName) continue;
            var digest = a.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
            return new Release(Normalize(v), a.GetProperty("browser_download_url").GetString(),
                digest.StartsWith("sha256:") ? digest[7..] : "", a.GetProperty("size").GetInt64(),
                root.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "");
        }
        return null;
    }

    public static bool IsNewer(Release r) => r != null && r.Version > Current;

    /// <summary>Lädt die Datei in den (nur für Administratoren beschreibbaren) Programmordner, prüft sie und startet sie.</summary>
    public static async Task Install(Release r)
    {
        if (!r.Url.StartsWith($"https://github.com/{Repo}/releases/download/", StringComparison.OrdinalIgnoreCase))
            throw new Exception("Unerwartete Download-Adresse");
        if (r.Sha256.Length != 64) throw new Exception("Release ohne Prüfsumme – bitte von Hand laden");
        var dir = Path.Combine(Program.InstallDir, "update");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, AssetName);
        using (var c = Client())
        await using (var src = await c.GetStreamAsync(r.Url))
        await using (var dst = File.Create(file))
            await src.CopyToAsync(dst);
        bool ok;
        await using (var f = File.OpenRead(file))
            ok = new FileInfo(file).Length == r.Size && Convert.ToHexString(await SHA256.HashDataAsync(f)).Equals(r.Sha256, StringComparison.OrdinalIgnoreCase);
        if (!ok) { File.Delete(file); throw new Exception("Prüfsumme stimmt nicht – Update verworfen"); }
        Process.Start(new ProcessStartInfo(file, "--update") { UseShellExecute = false });
    }
}
