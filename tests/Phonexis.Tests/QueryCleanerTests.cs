using Phonexis.Services;

namespace Phonexis.Tests;

public class QueryCleanerTests
{
    [Theory]
    [InlineData("01 - Rick Astley - Never Gonna Give You Up.mp3", "Rick Astley - Never Gonna Give You Up")]
    [InlineData("Rick_Astley_-_Never_Gonna_Give_You_Up_320kbps", "Rick Astley - Never Gonna Give You Up")]
    [InlineData("042 Nena - 99 Luftballons (Official Video)", "Nena - 99 Luftballons")]
    [InlineData("Nena - 99 Luftballons", "Nena - 99 Luftballons")]            // plain number is part of the title
    [InlineData("12. Daft Punk - One More Time", "Daft Punk - One More Time")]
    [InlineData("Artist - Title [MP3]", "Artist - Title")]
    [InlineData("Artist - Title (HQ)", "Artist - Title")]
    [InlineData("Artist -- Title   extra   spaces", "Artist - Title extra spaces")]
    [InlineData("Artist - Title (feat. Someone)", "Artist - Title (feat. Someone)")] // feat helps the search
    [InlineData("The White Stripes - Seven Nation Army", "The White Stripes - Seven Nation Army")]
    [InlineData("2009 - Year Starter", "2009 - Year Starter")]                 // 4 digits: a year, not a track number
    public void Clean_strips_noise_but_keeps_meaning(string input, string expected) =>
        Assert.Equal(expected, QueryCleaner.Clean(input));

    [Theory]
    [InlineData("Daft Punk - One More Time (Original Mix)", false, "Daft Punk - One More Time (Original Mix)")]
    [InlineData("Daft Punk - One More Time (Original Mix)", true, "Daft Punk - One More Time")]
    [InlineData("Song - Name [Club Mix 320kbps]", true, "Song - Name")]
    [InlineData("Song - Name (2011 Remaster)", true, "Song - Name (2011 Remaster)")] // remaster is not a mix tag
    [InlineData("01. Track (Remix) [HD]", true, "Track")]
    public void Clean_mixTags_only_when_asked(string input, bool removeMixTags, string expected) =>
        Assert.Equal(expected, QueryCleaner.Clean(input, removeMixTags));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Clean_keeps_blank_lines_as_they_are(string? input) =>
        Assert.Equal(input, QueryCleaner.Clean(input!));

    [Fact]
    public void Clean_returns_the_original_when_there_is_only_noise()
    {
        // All-noise lines stay searchable instead of becoming an empty query.
        Assert.Equal("320kbps.mp3", QueryCleaner.Clean("320kbps.mp3"));
    }
}
