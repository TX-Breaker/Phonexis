using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Phonexis.Core.Updates;

public sealed record ReleaseAsset(string Name, string DownloadUrl, long Size);

public sealed record ReleaseInfo(
    Version Version, string Tag, string Name, string PageUrl, DateTimeOffset PublishedAt,
    string Notes, bool Prerelease, IReadOnlyList<ReleaseAsset> Assets);

/// <summary>A newer release, plus the file that fits this machine (null when the release has none: use the page).</summary>
public sealed record UpdateInfo(ReleaseInfo Release, ReleaseAsset? Asset)
{
    public string DownloadUrl => Asset?.DownloadUrl ?? Release.PageUrl;
}

/// <summary>The machine an update is for. <see cref="Current"/> works on Windows, macOS and Linux.</summary>
public sealed record PlatformInfo(OSPlatform Os, Architecture Arch, bool Installed)
{
    public static PlatformInfo Current(bool installed) => new(
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? OSPlatform.Windows
        : RuntimeInformation.IsOSPlatform(OSPlatform.OSX) ? OSPlatform.OSX
        : OSPlatform.Linux,
        RuntimeInformation.OSArchitecture, installed);
}

/// <summary>
/// Asks GitHub Releases for the latest published version. Nothing is sent but the request itself
/// (no identifiers, no usage data). Release assets follow the naming in docs/RELEASING.md:
/// <c>Phonexis-Setup-&lt;ver&gt;.exe</c> and <c>Phonexis.exe</c> on Windows today, and
/// <c>Phonexis-&lt;ver&gt;-&lt;rid&gt;.&lt;ext&gt;</c> (osx-arm64.dmg, linux-x64.AppImage …) for other systems.
/// </summary>
public sealed class UpdateChecker
{
    private readonly HttpClient _http;
    private readonly string _latestUrl;

    public UpdateChecker(HttpClient http, string owner, string repo)
    {
        _http = http;
        _latestUrl = $"https://api.github.com/repos/{owner}/{repo}/releases/latest";
    }

    /// <returns>The update when the latest release is newer than <paramref name="current"/>; otherwise null.</returns>
    /// <exception cref="HttpRequestException">GitHub could not be reached or answered with an error.</exception>
    public async Task<UpdateInfo?> CheckAsync(Version current, PlatformInfo platform, CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, _latestUrl);
        request.Headers.UserAgent.Add(new ProductInfoHeaderValue("Phonexis", current.ToString(3)));
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        using var response = await _http.SendAsync(request, ct);
        if (response.StatusCode == HttpStatusCode.NotFound) return null;   // no published release yet
        response.EnsureSuccessStatusCode();

        var release = ReleaseParser.Parse(await response.Content.ReadAsStringAsync(ct));
        if (release == null || release.Prerelease || release.Version <= Normalize(current)) return null;
        return new UpdateInfo(release, AssetSelector.Pick(release.Assets, platform));
    }

    internal static Version Normalize(Version v) => new(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));
}

public static class ReleaseParser
{
    /// <summary>"v3.0.1", "3.0.1", "Phonexis 3.0.1" → 3.0.1; null when the tag holds no version.</summary>
    public static Version? ParseVersion(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var m = System.Text.RegularExpressions.Regex.Match(tag, @"(\d+)\.(\d+)(?:\.(\d+))?");
        if (!m.Success) return null;
        return new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value),
                           m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0);
    }

    public static ReleaseInfo? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        var tag = Str(root, "tag_name");
        var version = ParseVersion(tag) ?? ParseVersion(Str(root, "name"));
        if (version == null) return null;

        var assets = new List<ReleaseAsset>();
        if (root.TryGetProperty("assets", out var list) && list.ValueKind == JsonValueKind.Array)
            foreach (var a in list.EnumerateArray())
                assets.Add(new ReleaseAsset(Str(a, "name"), Str(a, "browser_download_url"),
                    a.TryGetProperty("size", out var s) && s.TryGetInt64(out var n) ? n : 0));

        return new ReleaseInfo(version, tag, Str(root, "name"), Str(root, "html_url"),
            DateTimeOffset.TryParse(Str(root, "published_at"), out var p) ? p : default,
            Str(root, "body"), root.TryGetProperty("prerelease", out var pre) && pre.ValueKind == JsonValueKind.True,
            assets);
    }

    private static string Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
}

/// <summary>Picks the release file for an OS and CPU from its name; null when none fits.</summary>
public static class AssetSelector
{
    private static readonly string[] WindowsHints = { "win", ".exe", ".msi", ".msix" };
    private static readonly string[] MacHints = { "osx", "macos", "mac-", "darwin", ".dmg", ".pkg" };
    private static readonly string[] LinuxHints = { "linux", ".appimage", ".deb", ".rpm", ".flatpak" };

    public static ReleaseAsset? Pick(IReadOnlyList<ReleaseAsset> assets, PlatformInfo platform)
    {
        var mine = assets.Where(a => Matches(a.Name, platform.Os)).ToList();
        if (mine.Count == 0) return null;

        // Right CPU first; a file that names no CPU is taken as x64 (today's Windows builds).
        var arch = mine.Where(a => ArchOf(a.Name) == platform.Arch).ToList();
        if (arch.Count == 0) arch = mine.Where(a => ArchOf(a.Name) == null && platform.Arch == Architecture.X64).ToList();
        if (arch.Count == 0) return null;

        // Installed copies take the installer, portable copies the single file.
        var installer = arch.FirstOrDefault(a => IsInstaller(a.Name));
        var portable = arch.FirstOrDefault(a => !IsInstaller(a.Name));
        return platform.Installed ? installer ?? portable : portable ?? installer;
    }

    private static bool Matches(string name, OSPlatform os)
    {
        var n = name.ToLowerInvariant();
        bool Has(string[] hints) => hints.Any(n.Contains);
        if (os == OSPlatform.Windows) return Has(WindowsHints) && !Has(MacHints) && !Has(LinuxHints);
        if (os == OSPlatform.OSX) return Has(MacHints);
        return Has(LinuxHints) && !n.EndsWith(".exe");
    }

    private static Architecture? ArchOf(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("arm64") || n.Contains("aarch64")) return Architecture.Arm64;
        if (n.Contains("x64") || n.Contains("amd64") || n.Contains("x86_64")) return Architecture.X64;
        if (n.Contains("x86") || n.Contains("win32")) return Architecture.X86;
        return null;
    }

    private static bool IsInstaller(string name)
    {
        var n = name.ToLowerInvariant();
        return n.Contains("setup") || n.Contains("install") || n.EndsWith(".msi") || n.EndsWith(".msix")
            || n.EndsWith(".pkg") || n.EndsWith(".dmg") || n.EndsWith(".deb") || n.EndsWith(".rpm");
    }
}
