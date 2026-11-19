using System.Text.RegularExpressions;
using Phonexis.Models;
using YoutubeExplode;
using YoutubeExplode.Common;
using YoutubeExplode.Playlists;
using PlaylistVideo = Phonexis.Models.PlaylistVideo;

namespace Phonexis.Services;

/// <summary>
/// Recognises a YouTube playlist in pasted text: a playlist link, a watch link that
/// carries a <c>list</c> parameter, or a bare playlist id. Returns null when the text
/// is not a playlist, so ordinary video links and file paths stay out of the way.
/// </summary>
public static class PlaylistUrl
{
    // Playlist ids: PL/UU/RD/FL/TL/OLAK5uy/LL/RDC… YoutubeExplode accepts any of these shapes.
    private static readonly Regex BareId = new(
        @"^(?:PL|UU|RD|FL|TL|LL|OLAK5uy_|RDC|RDMM|RDCLAK)[0-9A-Za-z_-]{10,}$",
        RegexOptions.Compiled);

    private static readonly Regex ListParam = new(
        @"[?&]list=([0-9A-Za-z_-]{10,})",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>The playlist id inside <paramref name="text"/>, or null.</summary>
    public static string? TryGetPlaylistId(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var s = text.Trim();

        var m = ListParam.Match(s);
        if (m.Success) return m.Groups[1].Value;

        return BareId.IsMatch(s) ? s : null;
    }
}

public interface IPlaylistImportService
{
    /// <summary>Loads a whole playlist through YouTube's public pages (no API key, no quota).</summary>
    /// <exception cref="PlaylistNotFoundException">The id is unknown, private or deleted.</exception>
    /// <exception cref="TimeoutException">YouTube gave no answer in time.</exception>
    Task<PlaylistImport> LoadAsync(string urlOrId, CancellationToken ct = default);
}

/// <summary>Thrown when a playlist id does not resolve to a loadable playlist.</summary>
public class PlaylistNotFoundException : Exception
{
    public PlaylistNotFoundException(string id) : base($"Playlist '{id}' not found.") { }
}

public class PlaylistImportService : IPlaylistImportService
{
    /// <summary>Very long playlists would drown a non-virtualised queue; 2000 is far beyond real use.</summary>
    private const int MaxVideos = 2000;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    private readonly ILogService _log;
    private readonly YoutubeClient _client = new();

    public PlaylistImportService(ILogService log) => _log = log;

    public async Task<PlaylistImport> LoadAsync(string urlOrId, CancellationToken ct = default)
    {
        var id = PlaylistUrl.TryGetPlaylistId(urlOrId)
                 ?? throw new PlaylistNotFoundException(urlOrId?.Trim() ?? "");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        var playlistId = PlaylistId.Parse(id);
        try
        {
            var playlist = await _client.Playlists.GetAsync(playlistId, timeout.Token);
            var import = new PlaylistImport { PlaylistTitle = playlist.Title, PlaylistId = id };

            await foreach (var video in _client.Playlists.GetVideosAsync(playlistId, timeout.Token))
            {
                import.Videos.Add(new PlaylistVideo
                {
                    VideoId = video.Id.Value,
                    Title = video.Title,
                    Author = video.Author.ChannelTitle,
                    DurationSeconds = video.Duration is { } d ? (int)d.TotalSeconds : null
                });
                if (import.Videos.Count >= MaxVideos) break;
            }

            _log.Info($"Imported playlist '{import.PlaylistTitle}' ({id}): {import.Videos.Count} videos");
            return import;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"Playlist import gave no answer within {Timeout.TotalSeconds:0} s.");
        }
        catch (YoutubeExplode.Exceptions.PlaylistUnavailableException)
        {
            throw new PlaylistNotFoundException(id);
        }
    }
}
