using System.IO;
using Phonexis.Models;
using Phonexis.Services.Downloads;

namespace Phonexis.ViewModels;

/// <summary>Preselection support: the audio file's duration feeds ResultRanker; Enter picks the recommendation.</summary>
public partial class MainViewModel
{
    private readonly Dictionary<string, double?> _audioDurations = new(StringComparer.OrdinalIgnoreCase);

    public SearchResult? RecommendedResult => Results.FirstOrDefault(r => r.IsRecommended);

    private async Task<double?> GetAudioSecondsAsync(SongItem song)
    {
        if (song.SourceAudioPath is not { } path) return null;
        if (_audioDurations.TryGetValue(path, out var known)) return known;

        var ffmpegPath = _settings.Settings.Download.FfmpegPath;
        var seconds = await Task.Run(() =>
            File.Exists(path) && ToolLocator.FindFfprobe(ToolLocator.FindFfmpeg(ffmpegPath)) is { } ffprobe
                ? ToolLocator.ProbeDurationSeconds(ffprobe, path)
                : null);
        _audioDurations[path] = seconds;
        return seconds;
    }

    public bool PickRecommended() =>
        IsResultsVisible && !IsSearching && RecommendedResult is { } r && Execute(SelectVideoCommand, r);
}
