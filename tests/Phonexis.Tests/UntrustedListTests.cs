using Phonexis.Models;
using Phonexis.Services;
using Phonexis.Services.Downloads;

namespace Phonexis.Tests;

/// <summary>.phonexis lists come from other people: nothing in them may reach a command line, a job file or a server unchecked.</summary>
public class UntrustedListTests
{
    private const string Id = "K0HSD_i2DvA";

    private static SessionState Load(SessionSong song)
    {
        using var temp = new TempFolder();
        var path = Path.Combine(temp.Path, "a.phonexis");
        ListFileService.Save(path, new SessionState { Songs = { song } });
        return ListFileService.Load(path);
    }

    [Theory]
    [InlineData(@"--config-locations=\\evil\share\x.conf")]
    [InlineData("--exec=calc")]
    [InlineData("https://evil.example/watch?v=K0HSD_i2DvA")]
    [InlineData("https://notyoutube.com/watch?v=K0HSD_i2DvA")]
    [InlineData("file:///C:/Windows/System32/calc.exe")]
    public void A_link_that_is_not_youtube_is_dropped_and_the_song_goes_back_in_the_queue(string link)
    {
        var s = Load(new SessionSong { OriginalTitle = "Song", Status = SongStatus.Done, SelectedUrl = link, SelectedTitle = "t", SelectedVideoId = "not an id" }).Songs.Single();
        Assert.Null(s.SelectedUrl);
        Assert.Null(s.SelectedVideoId);
        Assert.Equal(SongStatus.Pending, s.Status);
    }

    [Fact]
    public void The_link_is_rebuilt_from_the_video_id()
    {
        var s = Load(new SessionSong { OriginalTitle = "Song", Status = SongStatus.Done, SelectedUrl = "--exec=calc", SelectedVideoId = Id }).Songs.Single();
        Assert.Equal("https://www.youtube.com/watch?v=" + Id, s.SelectedUrl);
        s = Load(new SessionSong { OriginalTitle = "Song", Status = SongStatus.Done, SelectedUrl = $"https://youtu.be/{Id}?t=3", SelectedVideoId = "x\n" }).Songs.Single();
        Assert.Equal("https://www.youtube.com/watch?v=" + Id, s.SelectedUrl);
        Assert.Equal(Id, s.SelectedVideoId);
    }

    [Fact]
    public void Yt_dlp_can_only_read_the_link_as_a_link()
    {
        var job = new DownloadJob(new SongItem(), "--exec=calc", Id, @"C:\out", "100% Pure");
        var args = YtDlpDownloader.BuildArguments(job, @"C:\out\100% Pure.mp4", 1080, null);
        Assert.Equal(new[] { "--", "https://www.youtube.com/watch?v=" + Id }, args.TakeLast(2));
        Assert.DoesNotContain("--exec=calc", args);
        Assert.Contains(@"C:\out\100%% Pure.%(ext)s", args);
    }

    [Fact]
    public void A_line_break_cannot_add_keys_to_a_crawljob()
    {
        var job = new DownloadJob(new SongItem(), "u\r\nfilename=evil.exe", Id, "C:\\out\r\nfilename=evil.exe", "Song");
        var lines = JDownloaderDownloader.BuildCrawlJob(job, @"C:\out\Song.mp4", "p");
        Assert.All(lines, l => Assert.DoesNotContain('\n', l));
        Assert.Single(lines, l => l.StartsWith("filename="));
        Assert.Contains("filename=Song.mp4", lines);
    }

    [Theory]
    [InlineData(@"\\nas\music\a.flac", @"\\nas\music\a.flac")]
    [InlineData("//nas/music/a.flac", @"\\nas\music\a.flac")]
    [InlineData(@"C:\Music\a.flac", @"C:\Music\a.flac")]
    [InlineData(@"..\..\a.flac", null)]
    [InlineData(@"\\.\pipe\x", null)]
    [InlineData(@"\\?\UNC\evil\a.flac", null)]
    [InlineData("C:\\Music\\a\r\nfilename=evil.exe", null)]
    public void Only_plain_absolute_paths_survive(string stored, string? expected) =>
        Assert.Equal(expected, Load(new SessionSong { OriginalTitle = "Song", SourceAudioPath = stored }).Songs.Single().SourceAudioPath);

    [Fact]
    public void Network_servers_are_listed_and_can_be_dropped()
    {
        var state = new SessionState { Songs = {
            new SessionSong { OriginalTitle = "a", SourceAudioPath = @"\\nas\m\a.flac", DownloadedPath = @"\\EVIL\x\a.mp4" },
            new SessionSong { OriginalTitle = "b", SourceAudioPath = @"C:\m\b.flac" } } };
        Assert.Equal(new[] { "nas", "EVIL" }, SessionSanitizer.NetworkHosts(state));
        SessionSanitizer.DropNetworkPaths(state);
        Assert.Empty(SessionSanitizer.NetworkHosts(state));
        Assert.Equal(@"C:\m\b.flac", state.Songs[1].SourceAudioPath);
    }

    [Fact]
    public void A_list_cannot_claim_that_phonexis_owns_a_file() =>
        Assert.False(Load(new SessionSong { OriginalTitle = "a", DownloadedPath = @"C:\Videos\wedding.mp4", DownloadedByPhonexis = true }).Songs.Single().DownloadedByPhonexis);

    [Fact]
    public void Broken_lists_are_refused()
    {
        using var temp = new TempFolder();
        foreach (var json in new[] { "{\"Songs\":null}", "{\"Songs\":[null]}", "{}", "null", "not json" })
            Assert.Throws<InvalidDataException>(() => ListFileService.Load(temp.File("x.phonexis", json)));
    }
}
