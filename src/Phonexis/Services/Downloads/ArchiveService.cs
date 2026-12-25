using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Phonexis.Models;

namespace Phonexis.Services.Downloads;

/// <summary>One downloaded file and where Rename &amp; archive proposes to put it.</summary>
public sealed class ArchiveMatch
{
    public required string SourceFile { get; init; }
    public SongItem? Song { get; init; }
    public string? TargetPath { get; set; }

    /// <summary>"id", "title" or "none".</summary>
    public required string MatchedBy { get; init; }
    public double Score { get; init; }
    public bool Include { get; set; }

    /// <summary>The target existed when the plan was made and the user's policy is to replace it.</summary>
    public bool ReplacesExisting { get; init; }

    public string SourceName => Path.GetFileName(SourceFile);
    public string TargetName => TargetPath == null ? string.Empty : Path.GetFileName(TargetPath);
    public string TargetFolder => TargetPath == null ? string.Empty : Path.GetDirectoryName(TargetPath) ?? string.Empty;
    public string SongLabel => Song == null ? string.Empty : $"{Song.DisplayNumber:000}  {Song.OriginalTitle}";
}

public sealed record ArchiveMove(string From, string To);

/// <summary>A file that stayed where it was, and why.</summary>
public sealed record ArchiveFailure(string File, string Reason);

/// <summary>
/// Matches files saved by any downloader to picked songs (by video ID in the file name, otherwise by
/// title similarity confirmed with duration), then moves and renames them after the track. Every run
/// writes a log so it can be undone.
/// </summary>
public static partial class ArchiveService
{
    private static readonly string[] VideoExtensions = { ".mp4", ".mkv", ".webm", ".mov", ".m4v", ".avi", ".flv", ".3gp" };

    public static string LogFolder => Path.Combine(AppPaths.Root, "archive-logs");

    [GeneratedRegex(@"[^\p{L}\p{Nd}]+")]
    private static partial Regex NonWord();

    public static List<ArchiveMatch> Plan(string folder, IEnumerable<SongItem> songs, DownloadOptions options, bool includeSubfolders)
    {
        var picked = songs.Where(s => s.SelectedUrl != null).ToList();
        var names = VideoNaming.BaseNames(picked, options);
        var files = Directory.EnumerateFiles(folder, "*.*",
                includeSubfolders ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
            .Where(f => VideoExtensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Where(f => !f.EndsWith(".part", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var ffprobe = ToolLocator.FindFfprobe(ToolLocator.FindFfmpeg(options.FfmpegPath));
        var claimed = new HashSet<SongItem>();
        var results = new List<ArchiveMatch>();

        // Pass 1: video ID in the file name is unambiguous.
        var remaining = new List<string>();
        foreach (var file in files)
        {
            var name = Path.GetFileNameWithoutExtension(file);
            var song = picked.FirstOrDefault(s => !claimed.Contains(s) && s.SelectedVideoId is { Length: 11 } id &&
                                                  name.Contains(id, StringComparison.Ordinal));
            if (song == null) { remaining.Add(file); continue; }
            claimed.Add(song);
            results.Add(Build(file, song, names[song], "id", 1, options));
        }

        // Pass 2: best title match, highest score first, duration as a veto when ffprobe is available.
        var candidates = new List<(string File, SongItem Song, double Score)>();
        foreach (var file in remaining)
        {
            var fileTokens = Tokens(Path.GetFileNameWithoutExtension(file));
            foreach (var song in picked.Where(s => !claimed.Contains(s)))
            {
                var score = Math.Max(Similarity(fileTokens, Tokens(song.SelectedTitle ?? "")),
                                     Similarity(fileTokens, Tokens(song.OriginalTitle)) * 0.9);
                if (score >= 0.5) candidates.Add((file, song, score));
            }
        }

        var usedFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var durations = new Dictionary<string, double?>(StringComparer.OrdinalIgnoreCase);
        foreach (var (file, song, score) in candidates.OrderByDescending(c => c.Score))
        {
            if (usedFiles.Contains(file) || claimed.Contains(song)) continue;
            if (ffprobe != null && song.SelectedDurationSeconds is int expected && score < 0.95)
            {
                if (!durations.TryGetValue(file, out var actual))
                    durations[file] = actual = ToolLocator.ProbeDurationSeconds(ffprobe, file);
                if (actual is double seconds && Math.Abs(seconds - expected) > 5) continue;
            }
            usedFiles.Add(file);
            claimed.Add(song);
            results.Add(Build(file, song, names[song], "title", score, options));
        }

        foreach (var file in remaining.Where(f => !usedFiles.Contains(f)))
            results.Add(new ArchiveMatch { SourceFile = file, MatchedBy = "none", Include = false });

        return results.OrderBy(r => r.Song?.Index ?? int.MaxValue).ThenBy(r => r.SourceName).ToList();
    }

    private static ArchiveMatch Build(string file, SongItem song, string name, string by, double score, DownloadOptions options)
    {
        var folder = VideoNaming.TargetFolder(song, options);
        var ext = Path.GetExtension(file).ToLowerInvariant();
        var desired = Path.Combine(folder, name + ext);
        var target = string.Equals(desired, file, StringComparison.OrdinalIgnoreCase)
            ? desired
            : VideoNaming.ResolveTarget(folder, name, ext, options.ExistingFiles);
        return new ArchiveMatch
        {
            SourceFile = file,
            Song = song,
            TargetPath = target,
            MatchedBy = by,
            Score = score,
            Include = target != null,
            ReplacesExisting = options.ExistingFiles == ExistingFilePolicy.Overwrite
        };
    }

    /// <summary>
    /// Moves the included files and returns the moves done. Each move is written to the undo log before it happens,
    /// so an interrupted run can still be undone; a file that cannot be moved is reported and the others go on.
    /// </summary>
    public static List<ArchiveMove> Execute(IEnumerable<ArchiveMatch> plan, string? logFolder = null, bool matchAudioDates = false,
                                            ICollection<ArchiveFailure>? failures = null)
    {
        var moves = new List<ArchiveMove>();
        Directory.CreateDirectory(logFolder ?? LogFolder);
        var log = Path.Combine(logFolder ?? LogFolder, $"archive-{DateTime.Now:yyyyMMdd-HHmmssfff}.json");

        foreach (var m in plan.Where(m => m.Include && m.TargetPath != null && m.Song != null))
        {
            try
            {
                if (!string.Equals(m.SourceFile, m.TargetPath, StringComparison.OrdinalIgnoreCase))
                {
                    if (File.Exists(m.TargetPath) && !m.ReplacesExisting)
                        throw new IOException(I18n.Instance["ArchTargetExists"]);
                    var move = new ArchiveMove(m.SourceFile, m.TargetPath!);
                    Directory.CreateDirectory(Path.GetDirectoryName(m.TargetPath!)!);
                    File.AppendAllText(log, JsonSerializer.Serialize(move) + Environment.NewLine);
                    File.Move(m.SourceFile, m.TargetPath!, overwrite: m.ReplacesExisting);
                    moves.Add(move);
                }
                if (matchAudioDates) FileDates.CopyFromAudio(m.Song!.SourceAudioPath, m.TargetPath!);
                m.Song!.DownloadedPath = m.TargetPath;
                m.Song.DownloadedVideoId = m.Song.SelectedVideoId;
                m.Song.DownloadedByPhonexis = true;
                m.Song.DownloadState = DownloadState.Done;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                failures?.Add(new ArchiveFailure(m.SourceFile, ex.Message));
            }
        }
        if (moves.Count == 0 && File.Exists(log)) File.Delete(log);
        return moves;
    }

    public static string? LatestLog(string? logFolder = null)
    {
        var folder = logFolder ?? LogFolder;
        return Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder, "archive-*.json").OrderByDescending(f => f).FirstOrDefault()
            : null;
    }

    /// <summary>
    /// Moves files of the latest run back; returns how many were restored. Moves that cannot be undone right now
    /// (file in use, drive missing) stay in the log for another try.
    /// </summary>
    public static int UndoLatest(string? logFolder = null)
    {
        var log = LatestLog(logFolder);
        if (log == null) return 0;
        var restored = 0;
        var left = new List<ArchiveMove>();
        foreach (var move in ReadLog(log).AsEnumerable().Reverse())
        {
            if (!File.Exists(move.To) || File.Exists(move.From)) continue;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(move.From)!);
                File.Move(move.To, move.From);
                restored++;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                left.Insert(0, move);
            }
        }
        if (left.Count > 0) SafeFile.WriteAllText(log, string.Concat(left.Select(m => JsonSerializer.Serialize(m) + Environment.NewLine)));
        else File.Move(log, log + ".undone", overwrite: true);
        return restored;
    }

    /// <summary>One move per line; logs written before 3.0.2 are a single JSON array.</summary>
    private static List<ArchiveMove> ReadLog(string log)
    {
        var text = File.ReadAllText(log);
        if (text.TrimStart().StartsWith('[')) return JsonSerializer.Deserialize<List<ArchiveMove>>(text) ?? new();
        var moves = new List<ArchiveMove>();
        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            try { if (JsonSerializer.Deserialize<ArchiveMove>(line) is { } move) moves.Add(move); }
            catch (JsonException) { /* a line cut short by a crash: that move never started */ }
        }
        return moves;
    }

    private static HashSet<string> Tokens(string text)
    {
        var normalized = new string(text.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        return NonWord().Split(normalized.ToLowerInvariant())
            .Where(t => t.Length > 1 && t is not ("official" or "video" or "audio" or "hd" or "hq" or "lyrics" or "mp4"))
            .ToHashSet();
    }

    private static double Similarity(HashSet<string> a, HashSet<string> b)
    {
        if (a.Count == 0 || b.Count == 0) return 0;
        var common = a.Count(b.Contains);
        return (double)common / Math.Min(a.Count, b.Count) * 0.7 + (double)common / a.Union(b).Count() * 0.3;
    }
}
