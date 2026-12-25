using System.IO;
using Phonexis.Models;

namespace Phonexis.Services;

/// <summary>
/// Makes a session or .phonexis list safe to use. Lists travel between people, so nothing in them is trusted:
/// picks are reduced to a real YouTube video ID and the link is rebuilt from it (a stored link could otherwise
/// reach a downloader's command line), and paths must be plain absolute paths.
/// </summary>
public static class SessionSanitizer
{
    /// <summary>Cleans the state in place. Returns false when it holds no usable song.</summary>
    public static bool Clean(SessionState? state)
    {
        if (state == null) return false;
        state.Songs = (state.Songs ?? new List<SessionSong>())
            .Where(s => s != null && !string.IsNullOrWhiteSpace(s.OriginalTitle))
            .ToList();

        foreach (var s in state.Songs)
        {
            if (string.IsNullOrWhiteSpace(s.Query)) s.Query = s.OriginalTitle;
            s.SourceAudioPath = PlainPath(s.SourceAudioPath);
            s.DownloadedPath = PlainPath(s.DownloadedPath);

            if (s.SelectedUrl == null && s.SelectedVideoId == null) continue;
            var id = YouTubeUrl.TryGetVideoId(s.SelectedUrl) ?? (YouTubeUrl.IsVideoId(s.SelectedVideoId) ? s.SelectedVideoId : null);
            if (id != null)
            {
                s.SelectedVideoId = id;
                s.SelectedUrl = YouTubeUrl.Watch(id);
                continue;
            }
            // Not a YouTube video: drop the pick, the song goes back in the queue.
            s.SelectedVideoId = null;
            s.SelectedUrl = null;
            s.SelectedTitle = null;
            s.SelectedDurationSeconds = null;
            if (s.Status == SongStatus.Done) s.Status = SongStatus.Pending;
        }
        return state.Songs.Count > 0;
    }

    /// <summary>
    /// A list from a file also loses the claim that Phonexis made the files it mentions: only this copy's
    /// own session may say so, because it allows replacing them.
    /// </summary>
    public static void ForgetOwnership(SessionState state)
    {
        foreach (var s in state.Songs) s.DownloadedByPhonexis = false;
    }

    /// <summary>
    /// Servers named by the list's paths. Merely checking whether such a file exists makes Windows contact the
    /// server and offer the user's credentials, so callers ask first.
    /// </summary>
    public static IReadOnlyList<string> NetworkHosts(SessionState state) =>
        state.Songs.SelectMany(s => new[] { s.SourceAudioPath, s.DownloadedPath })
            .Where(IsNetworkPath)
            .Select(p => p!.TrimStart('\\').Split('\\')[0])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

    public static void DropNetworkPaths(SessionState state)
    {
        foreach (var s in state.Songs)
        {
            if (IsNetworkPath(s.SourceAudioPath)) s.SourceAudioPath = null;
            if (IsNetworkPath(s.DownloadedPath)) s.DownloadedPath = null;
        }
    }

    public static bool IsNetworkPath(string? path) => path != null && path.StartsWith(@"\\", StringComparison.Ordinal);

    /// <summary>The path with backslashes, or null when it is relative, a device path or holds control characters.</summary>
    private static string? PlainPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Any(char.IsControl)) return null;
        var p = path.Replace('/', '\\');
        if (p.StartsWith(@"\\?\", StringComparison.Ordinal) || p.StartsWith(@"\\.\", StringComparison.Ordinal)) return null;
        return Path.IsPathFullyQualified(p) ? p : null;
    }
}
