using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using Phonexis.Core.Updates;

namespace Phonexis.Tests;

public class UpdateCheckerTests
{
    private const string Json = """
    {
      "tag_name": "v3.1.0", "name": "Phonexis 3.1.0", "prerelease": false,
      "html_url": "https://github.com/TX-Breaker/Phonexis/releases/tag/v3.1.0",
      "published_at": "2026-12-01T10:00:00Z", "body": "What's new",
      "assets": [
        { "name": "Phonexis-Setup-3.1.0.exe", "browser_download_url": "https://x/setup.exe", "size": 64000000 },
        { "name": "Phonexis.exe", "browser_download_url": "https://x/portable.exe", "size": 69000000 },
        { "name": "Phonexis-3.1.0-osx-arm64.dmg", "browser_download_url": "https://x/mac-arm.dmg", "size": 1 },
        { "name": "Phonexis-3.1.0-osx-x64.dmg", "browser_download_url": "https://x/mac-x64.dmg", "size": 1 },
        { "name": "Phonexis-3.1.0-linux-x64.AppImage", "browser_download_url": "https://x/linux.AppImage", "size": 1 }
      ]
    }
    """;

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly HttpStatusCode _status; private readonly string _body;
        public HttpRequestMessage? Last;
        public FakeHandler(HttpStatusCode status, string body) { _status = status; _body = body; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Last = r;
            return Task.FromResult(new HttpResponseMessage(_status) { Content = new StringContent(_body) });
        }
    }

    private static PlatformInfo Win(bool installed = true) => new(OSPlatform.Windows, Architecture.X64, installed);

    [Theory]
    [InlineData("v3.0.1", "3.0.1")]
    [InlineData("3.2", "3.2.0")]
    [InlineData("Phonexis 4.0.0", "4.0.0")]
    public void Versions_are_read_from_tags(string tag, string expected) =>
        Assert.Equal(Version.Parse(expected), ReleaseParser.ParseVersion(tag));

    [Fact]
    public void Release_json_is_parsed()
    {
        var r = ReleaseParser.Parse(Json)!;
        Assert.Equal(new Version(3, 1, 0), r.Version);
        Assert.Equal(5, r.Assets.Count);
        Assert.False(r.Prerelease);
        Assert.Contains("releases/tag/v3.1.0", r.PageUrl);
    }

    [Fact]
    public void Each_system_gets_its_own_file()
    {
        var a = ReleaseParser.Parse(Json)!.Assets;
        Assert.Equal("Phonexis-Setup-3.1.0.exe", AssetSelector.Pick(a, Win(installed: true))!.Name);
        Assert.Equal("Phonexis.exe", AssetSelector.Pick(a, Win(installed: false))!.Name);
        Assert.Equal("Phonexis-3.1.0-osx-arm64.dmg", AssetSelector.Pick(a, new(OSPlatform.OSX, Architecture.Arm64, true))!.Name);
        Assert.Equal("Phonexis-3.1.0-osx-x64.dmg", AssetSelector.Pick(a, new(OSPlatform.OSX, Architecture.X64, true))!.Name);
        Assert.Equal("Phonexis-3.1.0-linux-x64.AppImage", AssetSelector.Pick(a, new(OSPlatform.Linux, Architecture.X64, false))!.Name);
        Assert.Null(AssetSelector.Pick(a, new(OSPlatform.Linux, Architecture.Arm64, false)));   // → release page
    }

    [Fact]
    public async Task Newer_release_is_reported_with_the_right_download()
    {
        var handler = new FakeHandler(HttpStatusCode.OK, Json);
        var checker = new UpdateChecker(new HttpClient(handler), "TX-Breaker", "Phonexis");

        var update = await checker.CheckAsync(new Version(3, 0, 1), Win());

        Assert.NotNull(update);
        Assert.Equal("https://x/setup.exe", update!.DownloadUrl);
        Assert.Equal("https://api.github.com/repos/TX-Breaker/Phonexis/releases/latest", handler.Last!.RequestUri!.ToString());
        Assert.Contains("Phonexis", handler.Last.Headers.UserAgent.ToString());
    }

    [Fact]
    public async Task Same_or_older_release_is_no_update()
    {
        var checker = new UpdateChecker(new HttpClient(new FakeHandler(HttpStatusCode.OK, Json)), "o", "r");
        Assert.Null(await checker.CheckAsync(new Version(3, 1, 0), Win()));
        Assert.Null(await checker.CheckAsync(new Version(3, 2, 0), Win()));
    }

    [Fact]
    public async Task No_release_and_prereleases_are_no_update()
    {
        var none = new UpdateChecker(new HttpClient(new FakeHandler(HttpStatusCode.NotFound, "{}")), "o", "r");
        Assert.Null(await none.CheckAsync(new Version(3, 0, 1), Win()));

        var pre = new UpdateChecker(new HttpClient(new FakeHandler(HttpStatusCode.OK, Json.Replace("\"prerelease\": false", "\"prerelease\": true"))), "o", "r");
        Assert.Null(await pre.CheckAsync(new Version(3, 0, 1), Win()));
    }

    [Fact]
    public async Task Server_errors_surface_as_http_errors()
    {
        var checker = new UpdateChecker(new HttpClient(new FakeHandler(HttpStatusCode.Forbidden, "rate limited")), "o", "r");
        await Assert.ThrowsAsync<HttpRequestException>(() => checker.CheckAsync(new Version(3, 0, 1), Win()));
    }

    /// <summary>Hits the real GitHub API. Opt in with PHONEXIS_LIVE_TESTS=1.</summary>
    [Fact]
    public async Task Live_latest_release_is_readable_when_enabled()
    {
        if (Environment.GetEnvironmentVariable("PHONEXIS_LIVE_TESTS") != "1") return;
        var checker = new UpdateChecker(new HttpClient(), "TX-Breaker", "Phonexis");
        var update = await checker.CheckAsync(new Version(0, 0, 1), PlatformInfo.Current(installed: true));
        Assert.NotNull(update);
        Assert.StartsWith("https://", update!.DownloadUrl);
    }
}
