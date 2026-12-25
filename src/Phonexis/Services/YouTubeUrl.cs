using System.Text.RegularExpressions;

namespace Phonexis.Services;

/// <summary>Video IDs from the YouTube link shapes people paste or Phonexis stores.</summary>
public static partial class YouTubeUrl
{
    [GeneratedRegex(@"^[A-Za-z0-9_-]{11}\z")]
    private static partial Regex IdShape();

    public static bool IsVideoId(string? id) => id != null && IdShape().IsMatch(id);

    /// <summary>The one link shape Phonexis stores, exports and passes to downloaders.</summary>
    public static string Watch(string videoId) => "https://www.youtube.com/watch?v=" + videoId;

    /// <summary>watch?v=…, youtu.be/…, /shorts/…, /embed/…, /live/… → the 11-character ID, or null.</summary>
    public static string? TryGetVideoId(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return null;
        var host = uri.Host.ToLowerInvariant();
        string? id = null;

        if (Is(host, "youtu.be"))
        {
            id = uri.AbsolutePath.Trim('/');
        }
        else if (Is(host, "youtube.com") || Is(host, "youtube-nocookie.com"))
        {
            id = System.Web.HttpUtility.ParseQueryString(uri.Query)["v"];
            if (id == null)
            {
                var segments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
                if (segments.Length >= 2 && segments[0] is "shorts" or "embed" or "live" or "v") id = segments[1];
            }
        }
        return id != null && IdShape().IsMatch(id) ? id : null;
    }

    /// <summary>The site itself or a subdomain; "notyoutube.com" is neither.</summary>
    private static bool Is(string host, string site) =>
        host == site || host.EndsWith("." + site, StringComparison.Ordinal);
}
