using Phonexis.Services;

namespace Phonexis.Tests;

public class PlaylistUrlTests
{
    [Theory]
    [InlineData("https://www.youtube.com/playlist?list=PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx", "PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx")]
    [InlineData("https://youtube.com/playlist?list=PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx", "PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx")]
    [InlineData("https://m.youtube.com/playlist?list=PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx", "PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx")]
    [InlineData("https://music.youtube.com/playlist?list=PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx", "PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx")]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ&list=PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx", "PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx")]
    [InlineData("https://www.youtube.com/watch?list=PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx&v=dQw4w9WgXcQ", "PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx")]
    [InlineData("https://youtu.be/dQw4w9WgXcQ?list=OLAK5uy_kFtdKrKnhjyd6jT0ySJ67gT6Tr6TB2rZU", "OLAK5uy_kFtdKrKnhjyd6jT0ySJ67gT6Tr6TB2rZU")]
    [InlineData("PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx", "PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx")]
    [InlineData("  https://www.youtube.com/playlist?list=PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx  ", "PLrAXtmErZgOdP_8GztsuHi9nT2DP0fTvx")]
    public void TryGetPlaylistId_reads_playlist_shapes(string input, string expected) =>
        Assert.Equal(expected, PlaylistUrl.TryGetPlaylistId(input));

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=dQw4w9WgXcQ")]          // plain video, no list
    [InlineData("https://youtu.be/dQw4w9WgXcQ")]
    [InlineData("C:\\Users\\Vale\\Music\\song.mp3")]
    [InlineData("just some text")]
    [InlineData("PL123")]                                                // too short to be an id
    [InlineData("")]
    [InlineData(null)]
    public void TryGetPlaylistId_rejects_non_playlists(string? input) =>
        Assert.Null(PlaylistUrl.TryGetPlaylistId(input));

    /// <summary>Hits the real YouTube. Opt in with PHONEXIS_LIVE_TESTS=1 and set PHONEXIS_LIVE_PLAYLIST_URL.</summary>
    [Fact]
    public async Task Live_playlist_import_returns_videos_when_enabled()
    {
        if (Environment.GetEnvironmentVariable("PHONEXIS_LIVE_TESTS") != "1") return;
        var url = Environment.GetEnvironmentVariable("PHONEXIS_LIVE_PLAYLIST_URL");
        if (string.IsNullOrWhiteSpace(url)) return;

        var importer = new PlaylistImportService(new LogService());
        var playlist = await importer.LoadAsync(url, default);

        Assert.NotEmpty(playlist.Videos);
        Assert.All(playlist.Videos, v => Assert.Equal(11, v.VideoId.Length));
        Assert.All(playlist.Videos, v => Assert.False(string.IsNullOrWhiteSpace(v.Title)));
    }
}
