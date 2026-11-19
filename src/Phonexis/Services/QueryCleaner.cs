using System.Text.RegularExpressions;

namespace Phonexis.Services;

/// <summary>
/// Strips file-name noise from a list line before it becomes a search query:
/// track numbers, bitrates, codec names, underscores, promo tags. <see cref="Clean"/>
/// never returns an empty string — a line that is all noise is handed back as it came in,
/// so the song stays searchable. The original title shown in the queue is never modified.
/// </summary>
public static class QueryCleaner
{
    // Left-over file extension at the end of a line ("song.mp3" inside a TXT list).
    private static readonly Regex Extension = new(
        @"\.(mp3|flac|wav|m4a|aac|ogg|opus|wma|aiff|alac|m4r|pcm|mp4|webm|mkv)$",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Leading track number: only when it has a leading zero ("01", "007") or a
    // separator right after it ("1.", "12 -", "7_"), so "99 Luftballons" survives.
    private static readonly Regex TrackNumber = new(
        @"^\s*(?:0\d{1,2}\s*[.\-_)\]]?|\d{1,3}\s*[.\-_)\]]+)\s*",
        RegexOptions.Compiled);

    // Bitrates, codec names and YouTube promo tags, as whole words anywhere in the line.
    private static readonly Regex NoiseWord = new(
        @"\b(?:\d{2,3}\s?kbps|kbits|mp3|flac|wav|m4a|aac|ogg|opus|wma|aiff|alac|pcm|mp4|webm|mkv" +
        @"|official\s+(?:music\s+)?(?:video|audio|visualizer|lyric\s+video)|lyric\s+video|lyrics" +
        @"|visualizer|video\s+oficial|hq|hd|4k|1080p|720p|480p|full\s+hd)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // Mix/version tags are optional: dropping them can lose the *right* video
    // (a remix is not the original), so they stay unless the user opts in.
    // Two-word phrases anywhere, single terms only inside a bracket.
    private static readonly Regex MixPhrase = new(
        @"\b(?:(?:original|extended|club|vocal|radio|dub|vip|album|bonus)\s+" +
        @"(?:mix|edit|version|remix|rework|cut)|remix|rework|bootleg|instrumental|acapella|a\s?cappella)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);
    private static readonly Regex MixBracket = new(
        @"\s*[\(\[][^\)\]]*\b(?:mix|edit|version|dub|vip|extended|remix|instrumental|acapella)\b[^\)\]]*[\)\]]",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    // What the stripping leaves behind: empty brackets, double dashes, extra spaces, dangling separators.
    private static readonly Regex EmptyBrackets = new(@"\([\s\-–.,]*\)|\[[\s\-–.,]*\]", RegexOptions.Compiled);
    private static readonly Regex DanglingSeparator = new(@"(?:\s*[-–—]\s*){2,}", RegexOptions.Compiled);
    private static readonly Regex Spaces = new(@"\s{2,}", RegexOptions.Compiled);
    private static readonly Regex EdgeJunk = new(@"^[\s\-–—|,]+|[\s\-–—|,]+$", RegexOptions.Compiled);

    public static string Clean(string title, bool removeMixTags = false)
    {
        if (string.IsNullOrWhiteSpace(title)) return title;

        var s = title.Trim().Replace('_', ' ');
        s = Extension.Replace(s, "");
        s = TrackNumber.Replace(s, "");
        s = NoiseWord.Replace(s, " ");
        if (removeMixTags)
        {
            s = MixBracket.Replace(s, " ");
            s = MixPhrase.Replace(s, " ");
        }
        s = EmptyBrackets.Replace(s, " ");
        s = DanglingSeparator.Replace(s, " - ");
        s = Spaces.Replace(s, " ").Trim();
        s = EdgeJunk.Replace(s, "");
        s = Spaces.Replace(s, " ").Trim();

        return s.Length == 0 ? title.Trim() : s;
    }
}
