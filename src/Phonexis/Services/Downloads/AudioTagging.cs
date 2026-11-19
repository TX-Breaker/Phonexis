using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Phonexis.Services.Downloads;

/// <summary>Artist and title read from a song's audio file, ready to be written into its video.</summary>
public sealed record AudioTags(string? Artist, string? Title);

/// <summary>
/// Reads the audio file's metadata with ffprobe and extracts the embedded cover with FFmpeg;
/// writes both into the downloaded video with a stream-copy remux (no re-encode, ~seconds).
/// Best effort by contract: callers must treat every failure as "leave the video untagged".
/// </summary>
public static class AudioTagging
{
    // ===================== Reading (ffprobe) =====================

    /// <summary>Artist and title from the audio file's format tags, or nulls when absent.</summary>
    public static (string? Artist, string? Title) ReadMetadata(string ffprobe, string audioPath, CancellationToken ct = default)
    {
        var output = Run(ffprobe,
            new[] { "-v", "error", "-show_entries", "format_tags", "-of", "json", audioPath }, ct);
        return output == null ? (null, null) : ParseTagsJson(output);
    }

    /// <summary>ffprobe JSON → (artist, title). Understands the spellings ID3 and Vorbis use.</summary>
    public static (string? Artist, string? Title) ParseTagsJson(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("format", out var format) ||
                !format.TryGetProperty("tags", out var tags) || tags.ValueKind != JsonValueKind.Object)
                return (null, null);

            return (FirstTag(tags, "artist", "album_artist", "albumartist", "performer"),
                    FirstTag(tags, "title"));
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static string? FirstTag(JsonElement tags, params string[] keys)
    {
        foreach (var key in keys)
        {
            foreach (var prop in tags.EnumerateObject())
            {
                // ffprobe lowercases tag names; guard against the odd uppercase anyway.
                if (string.Equals(prop.Name, key, StringComparison.OrdinalIgnoreCase) &&
                    prop.Value.ValueKind == JsonValueKind.String)
                {
                    var value = prop.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(value)) return value.Trim();
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Extracts the audio file's embedded cover art as PNG into <paramref name="coverPath"/>;
    /// false when the file carries no picture. Reads only, never writes the audio.
    /// </summary>
    public static bool TryExtractCover(string ffmpeg, string audioPath, string coverPath, CancellationToken ct = default)
    {
        try
        {
            // The picture is the audio's first video stream; a coverless file errors out on the map.
            var ok = RunToFile(ffmpeg,
                new[] { "-y", "-v", "error", "-i", audioPath, "-map", "0:v:0", "-frames:v", "1", coverPath }, ct);
            if (!ok) return false;
            var info = new FileInfo(coverPath);
            return info.Exists && info.Length > 0;
        }
        catch
        {
            TryDelete(coverPath);
            return false;
        }
    }

    // ===================== Writing (ffmpeg remux) =====================

    /// <summary>
    /// The ffmpeg argument list that copies <paramref name="videoPath"/> into <paramref name="outputPath"/>
    /// with artist/title metadata and, when <paramref name="coverPath"/> is set, the cover as attached art.
    /// </summary>
    public static IReadOnlyList<string> BuildTagArgs(string videoPath, AudioTags tags, string? coverPath, string outputPath)
    {
        var args = new List<string> { "-y", "-v", "error", "-i", videoPath };
        if (coverPath != null) args.AddRange(new[] { "-i", coverPath });
        args.AddRange(new[] { "-map", "0" });
        if (coverPath != null) args.AddRange(new[] { "-map", "1", "-disposition:v:1", "attached_pic" });
        args.Add("-c");
        args.Add("copy");
        if (tags.Title != null) args.AddRange(new[] { "-metadata", $"title={tags.Title}" });
        if (tags.Artist != null) args.AddRange(new[] { "-metadata", $"artist={tags.Artist}" });
        args.AddRange(new[] { "-f", "mp4", outputPath });
        return args;
    }

    /// <summary>Remuxes <paramref name="videoPath"/> with the tags into <paramref name="outputPath"/>; false on any failure.</summary>
    public static bool TagVideo(string ffmpeg, string videoPath, AudioTags tags, string? coverPath, string outputPath,
                                CancellationToken ct = default)
    {
        try
        {
            return RunToFile(ffmpeg, BuildTagArgs(videoPath, tags, coverPath, outputPath), ct);
        }
        catch
        {
            TryDelete(outputPath);
            return false;
        }
    }

    // ===================== Process plumbing =====================

    private static string? Run(string exe, IReadOnlyList<string> args, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            var output = p.StandardOutput.ReadToEnd();
            if (!p.WaitForExit(10000)) return null;
            return p.ExitCode == 0 ? output : null;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or SystemException)
        {
            return null;
        }
    }

    private static bool RunToFile(string exe, IReadOnlyList<string> args, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true
            };
            foreach (var a in args) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi)!;
            // Streams are drained so a full pipe buffer can never deadlock the child.
            p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            return p.WaitForExit(30000) && p.ExitCode == 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or SystemException)
        {
            return false;
        }
    }

    private static void TryDelete(string? path)
    {
        try
        {
            if (path != null && File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
            // Left behind; harmless temp file.
        }
    }
}

/// <summary>
/// Reads the audio's tags and writes them (with the cover) into the downloaded video.
/// Called after the download lands and before the audio dates are copied, so a retag
/// never disturbs the timestamps. Returns false when nothing could be applied.
/// </summary>
public static class VideoTagger
{
    public static bool TryTagFromAudio(string ffmpeg, string? ffprobe, DownloadJob job, string videoPath, ILogService log)
    {
        var audioPath = job.Song.SourceAudioPath;
        if (ffprobe == null || string.IsNullOrEmpty(audioPath) || !File.Exists(audioPath)) return false;

        string? cover = null;
        try
        {
            var (artist, title) = AudioTagging.ReadMetadata(ffprobe, audioPath);
            cover = Path.Combine(Path.GetTempPath(), $"phonexis-cover-{Guid.NewGuid():N}.png");
            if (!AudioTagging.TryExtractCover(ffmpeg, audioPath, cover)) cover = null;
            if (artist == null && title == null && cover == null) return false; // the audio carries nothing worth copying

            var output = videoPath + ".tag.mp4";
            if (!AudioTagging.TagVideo(ffmpeg, videoPath, new AudioTags(artist, title), cover, output))
            {
                log.Info($"Tagging skipped for {job.VideoId}: ffmpeg remux failed");
                return false;
            }

            File.Move(output, videoPath, overwrite: true);
            log.Info($"Tagged {Path.GetFileName(videoPath)} from audio: artist={artist ?? "-"}, title={title ?? "-"}, cover={(cover != null ? "yes" : "no")}");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Info($"Tagging skipped for {job.VideoId}: {ex.Message}");
            return false;
        }
        finally
        {
            try { if (cover != null && File.Exists(cover)) File.Delete(cover); } catch (IOException) { }
        }
    }
}
