namespace Phonexis.Models;

/// <summary>Videos of a YouTube playlist imported without an API key.</summary>
public class PlaylistImport
{
    public string PlaylistTitle { get; set; } = string.Empty;
    public string PlaylistId { get; set; } = string.Empty;
    public List<PlaylistVideo> Videos { get; set; } = new();
}

public class PlaylistVideo
{
    public string VideoId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Author { get; set; } = string.Empty;
    public int? DurationSeconds { get; set; }
}
