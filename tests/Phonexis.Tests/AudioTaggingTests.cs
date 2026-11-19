using System.IO;
using System.Text.Json;
using Phonexis.Services;
using Phonexis.Services.Downloads;

namespace Phonexis.Tests;

public class AudioTaggingTests
{
    private static string? _ffmpeg;
    private static string? _ffprobe;

    private static bool ToolsAvailable()
    {
        if (_ffmpeg == null)
        {
            _ffmpeg = ToolLocator.FindExecutable("ffmpeg.exe", null);
            _ffprobe = _ffmpeg != null ? ToolLocator.FindFfprobe(_ffmpeg) : null;
        }
        return _ffmpeg != null && _ffprobe != null;
    }

    /// <summary>A 1 s MP3 with ID3 tags, optionally with an embedded cover, generated on the fly.</summary>
    private static string MakeAudio(string dir, string name, bool withTags, bool withCover)
    {
        var basePath = Path.Combine(dir, name + ".base.mp3");
        Run(_ffmpeg!, new[] { "-y", "-v", "error", "-f", "lavfi", "-i", "sine=frequency=440:duration=1",
            "-codec:a", "libmp3lame", basePath });
        Assert.True(File.Exists(basePath), "ffmpeg could not generate the fixture MP3");

        var final = Path.Combine(dir, name + ".mp3");
        if (!withTags && !withCover)
        {
            File.Move(basePath, final);
            return final;
        }

        var args = new List<string> { "-y", "-v", "error", "-i", basePath };
        if (withCover)
        {
            var cover = Path.Combine(dir, name + ".art.png");
            Run(_ffmpeg!, new[] { "-y", "-v", "error", "-f", "lavfi", "-i", "color=c=purple:s=32x32:d=1",
                "-frames:v", "1", cover });
            args.AddRange(new[] { "-i", cover });
        }
        args.AddRange(new[] { "-map", "0" });
        if (withCover) args.AddRange(new[] { "-map", "1", "-disposition:v:0", "attached_pic" });
        args.Add("-c");
        args.Add("copy");
        if (withTags) args.AddRange(new[] { "-metadata", "title=Test Song", "-metadata", "artist=Test Artist" });
        args.Add(final);
        Run(_ffmpeg!, args);
        return final;
    }

    /// <summary>A 2 s MP4 (colour bars + tone) to be tagged like a downloaded video.</summary>
    private static string MakeVideo(string dir, string name)
    {
        var path = Path.Combine(dir, name + ".mp4");
        Run(_ffmpeg!, new[] { "-y", "-v", "error",
            "-f", "lavfi", "-i", "testsrc=duration=2:s=64x64", "-f", "lavfi", "-i", "sine=frequency=440:duration=2",
            "-c:v", "libx264", "-preset", "ultrafast", "-c:a", "aac", "-shortest", path });
        Assert.True(File.Exists(path), "ffmpeg could not generate the fixture MP4");
        return path;
    }

    private static void Run(string exe, IReadOnlyList<string> args)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(exe)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        Assert.True(p.WaitForExit(30000) && p.ExitCode == 0, $"fixture step failed: {string.Join(' ', args.TakeLast(3))}");
    }

    // ===================== Parser =====================

    [Fact]
    public void ParseTagsJson_reads_artist_and_title()
    {
        var (artist, title) = AudioTagging.ParseTagsJson(
            """{"format":{"filename":"a.mp3","tags":{"artist":"Daft Punk","title":"One More Time","album":"Discovery"}}}""");
        Assert.Equal("Daft Punk", artist);
        Assert.Equal("One More Time", title);
    }

    [Fact]
    public void ParseTagsJson_falls_back_to_album_artist()
    {
        var (artist, _) = AudioTagging.ParseTagsJson(
            """{"format":{"tags":{"album_artist":"Various"}}}""");
        Assert.Equal("Various", artist);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"format":{}}""")]
    [InlineData("""{"format":{"tags":{}}}""")]
    [InlineData("not json at all")]
    public void ParseTagsJson_returns_nulls_without_tags(string json)
    {
        var (artist, title) = AudioTagging.ParseTagsJson(json);
        Assert.Null(artist);
        Assert.Null(title);
    }

    // ===================== Argument building =====================

    [Fact]
    public void BuildTagArgs_without_cover()
    {
        var args = AudioTagging.BuildTagArgs("in.mp4", new AudioTags("Artist", "Title"), null, "out.mp4");
        Assert.Equal(new[] { "-y", "-v", "error", "-i", "in.mp4", "-map", "0", "-c", "copy",
            "-metadata", "title=Title", "-metadata", "artist=Artist", "-f", "mp4", "out.mp4" }, args);
    }

    [Fact]
    public void BuildTagArgs_with_cover_attaches_picture()
    {
        var args = AudioTagging.BuildTagArgs("in.mp4", new AudioTags(null, "Title"), "cover.png", "out.mp4");
        Assert.Contains("cover.png", args);
        var dispositionIndex = args.ToList().IndexOf("-disposition:v:1");
        Assert.True(dispositionIndex >= 0, "attached_pic disposition missing");
        Assert.Equal("attached_pic", args[dispositionIndex + 1]);
        Assert.Contains("-metadata", args);
    }

    [Fact]
    public void BuildTagArgs_skips_absent_fields()
    {
        var args = AudioTagging.BuildTagArgs("in.mp4", new AudioTags(null, null), null, "out.mp4");
        Assert.DoesNotContain(args, a => a.StartsWith("title=", StringComparison.Ordinal));
        Assert.DoesNotContain(args, a => a.StartsWith("artist=", StringComparison.Ordinal));
    }

    // ===================== Round trips (real FFmpeg, skipped when absent) =====================

    [Fact]
    public void ReadMetadata_reads_generated_tags()
    {
        if (!ToolsAvailable()) return;
        using var dir = new TempFolder();
        var audio = MakeAudio(dir.Path, "tagged", withTags: true, withCover: false);

        var (artist, title) = AudioTagging.ReadMetadata(_ffprobe!, audio);
        Assert.Equal("Test Artist", artist);
        Assert.Equal("Test Song", title);
    }

    [Fact]
    public void ReadMetadata_returns_nulls_for_untagged_audio()
    {
        if (!ToolsAvailable()) return;
        using var dir = new TempFolder();
        var audio = MakeAudio(dir.Path, "plain", withTags: false, withCover: false);

        var (artist, title) = AudioTagging.ReadMetadata(_ffprobe!, audio);
        Assert.Null(artist);
        Assert.Null(title);
    }

    [Fact]
    public void TryExtractCover_pulls_embedded_art_and_refuses_coverless_audio()
    {
        if (!ToolsAvailable()) return;
        using var dir = new TempFolder();
        var withCover = MakeAudio(dir.Path, "cover", withTags: false, withCover: true);
        var plain = MakeAudio(dir.Path, "nocover", withTags: false, withCover: false);

        var coverPath = Path.Combine(dir.Path, "out.png");
        Assert.True(AudioTagging.TryExtractCover(_ffmpeg!, withCover, coverPath));
        Assert.True(new FileInfo(coverPath).Length > 100);
        // PNG magic: it is a real picture, not an empty placeholder.
        Assert.Equal(0x89, new FileStream(coverPath, FileMode.Open).ReadByte());

        Assert.False(AudioTagging.TryExtractCover(_ffmpeg!, plain, Path.Combine(dir.Path, "none.png")));
    }

    [Fact]
    public void TagVideo_writes_metadata_and_cover_into_video()
    {
        if (!ToolsAvailable()) return;
        using var dir = new TempFolder();
        var video = MakeVideo(dir.Path, "video");
        var audio = MakeAudio(dir.Path, "tagged", withTags: true, withCover: true);

        var (artist, title) = AudioTagging.ReadMetadata(_ffprobe!, audio);
        var cover = Path.Combine(dir.Path, "cover.png");
        Assert.True(AudioTagging.TryExtractCover(_ffmpeg!, audio, cover));

        var output = Path.Combine(dir.Path, "tagged.mp4");
        Assert.True(AudioTagging.TagVideo(_ffmpeg!, video, new AudioTags(artist, title), cover, output));

        // The tags survived the remux…
        var json = AudioTaggingProbe(_ffprobe!, output);
        using var doc = JsonDocument.Parse(json);
        var tags = doc.RootElement.GetProperty("format").GetProperty("tags");
        Assert.Equal("Test Artist", tags.GetProperty("artist").GetString());
        Assert.Equal("Test Song", tags.GetProperty("title").GetString());

        // …the picture is attached as a second video stream (fixture video + attached pic)…
        var streams = doc.RootElement.GetProperty("streams");
        var videoStreamCount = streams.EnumerateArray().Count(s => s.GetProperty("codec_type").GetString() == "video");
        Assert.Equal(2, videoStreamCount);

        // …and the container is still playable MP4 of the original length.
        var duration = ToolLocator.ProbeDurationSeconds(_ffprobe!, output);
        Assert.NotNull(duration);
        Assert.True(duration > 1.5, $"video too short after remux: {duration}");
    }

    private static string AudioTaggingProbe(string ffprobe, string file)
    {
        var psi = new System.Diagnostics.ProcessStartInfo(ffprobe)
        {
            UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true
        };
        foreach (var a in new[] { "-v", "error", "-show_entries", "format_tags:stream=codec_type", "-of", "json", file })
            psi.ArgumentList.Add(a);
        using var p = System.Diagnostics.Process.Start(psi)!;
        var json = p.StandardOutput.ReadToEnd();
        p.WaitForExit(10000);
        return json;
    }
}
