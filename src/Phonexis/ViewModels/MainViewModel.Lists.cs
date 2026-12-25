using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Phonexis.Models;
using Phonexis.Services;

namespace Phonexis.ViewModels;

/// <summary>.phonexis list files: open, save as, and the state snapshot shared with the autosave.</summary>
public partial class MainViewModel
{
    /// <summary>The queue as it stands; used by the autosave and by "Save list".</summary>
    private SessionState BuildState() => new()
    {
        SourceFilePath = _sourceFilePath,
        CurrentIndex = Math.Max(0, CurrentIndex),
        Songs = Songs.Select(s => new SessionSong
        {
            OriginalTitle = s.OriginalTitle,
            Query = s.Query,
            Status = s.Status,
            SelectedUrl = s.SelectedUrl,
            SelectedTitle = s.SelectedTitle,
            SourceAudioPath = s.SourceAudioPath,
            SelectedVideoId = s.SelectedVideoId,
            SelectedDurationSeconds = s.SelectedDurationSeconds,
            DownloadedPath = s.DownloadedPath,
            DownloadedVideoId = s.DownloadedVideoId,
            DownloadedByPhonexis = s.DownloadedByPhonexis
        }).ToList()
    };

    private void LoadListFile(string path)
    {
        try
        {
            var state = ListFileService.Load(path);
            AskAboutNetworkPaths(state, path);
            if (!MayReplaceQueue()) return;
            ApplyState(state, path);
            MarkDirty();
            SaveSessionInternal(path);
            StatusMessage = L.Format("StatusFileLoadedFormat", SourceFileName);
            _log.Info($"Loaded list {path}: {Songs.Count} songs");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            _log.Error($"Failed to load list '{path}'", ex);
            MessageBox.Show(L.Format("FileLoadErrorFormat", ex.Message), L["Error"], MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Looking up a file on a server hands Windows sign-in data to that server, so a list that names one needs a yes.
    /// Not asked for the server the list itself was opened from, nor for Phonexis' own backups.
    /// </summary>
    private void AskAboutNetworkPaths(SessionState state, string listPath)
    {
        if (Path.GetFullPath(listPath).StartsWith(SessionService.BackupFolder, StringComparison.OrdinalIgnoreCase)) return;
        var hosts = SessionSanitizer.NetworkHosts(state)
            .Where(h => !listPath.StartsWith($@"\\{h}\", StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (hosts.Count > 0 && !_dialogs.Confirm(L.Format("NetworkPathsConfirmFormat", string.Join(", ", hosts))))
            SessionSanitizer.DropNetworkPaths(state);
    }

    // ===================== YouTube playlist import =====================

    /// <summary>
    /// Builds a queue from a playlist: plain songs to search, or the playlist videos
    /// themselves as ready-made picks (no search, no quota).
    /// </summary>
    private SessionState StateFromPlaylist(PlaylistImport playlist, bool preselect)
    {
        var clean = _settings.Settings.CleanFileNames;
        var stripMix = _settings.Settings.CleanFileNamesRemoveMixTags;
        return new SessionState
        {
            CurrentIndex = 0,
            Songs = playlist.Videos.Select(v =>
            {
                var title = v.Author.Length > 0 ? $"{v.Author} - {v.Title}" : v.Title;
                return new SessionSong
                {
                    OriginalTitle = title,
                    Query = clean ? QueryCleaner.Clean(title, stripMix) : title,
                    Status = preselect ? SongStatus.Done : SongStatus.Pending,
                    SelectedUrl = preselect ? $"https://www.youtube.com/watch?v={v.VideoId}" : null,
                    SelectedTitle = preselect ? v.Title : null,
                    SelectedVideoId = preselect ? v.VideoId : null,
                    SelectedDurationSeconds = preselect ? v.DurationSeconds : null
                };
            }).ToList()
        };
    }

    /// <summary>Rail button (OpenPlaylistImportCommand, no parameter) and dropped playlist links (with the URL).</summary>
    [RelayCommand]
    public void OpenPlaylistImport(string? initialUrl = null)
    {
        var dialog = new Views.PlaylistImportDialog(_playlistImporter, initialUrl) { Owner = Application.Current.MainWindow };
        if (dialog.ShowDialog() != true || dialog.Result is not { } import) return;

        if (import.Videos.Count == 0)
        {
            MessageBox.Show(I18n.Instance["PlaylistEmpty"], I18n.Instance["Warning"],
                            MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!MayReplaceQueue()) return;
        ApplyState(StateFromPlaylist(import, dialog.PreselectVideos), null);
        _sourceFilePath = null;
        SourceFileName = import.PlaylistTitle;
        MarkDirty();
        SaveSessionInternal(null);
        StatusMessage = I18n.Instance.Format("PlaylistLoadedFormat", import.Videos.Count);
        _log.Info($"Playlist queue '{import.PlaylistTitle}': {import.Videos.Count} songs, preselect={dialog.PreselectVideos}");
    }

    private bool CanSaveList() => HasSongs;

    [RelayCommand(CanExecute = nameof(CanSaveList))]
    private void SaveListAs()
    {
        var suggested = string.IsNullOrEmpty(SourceFileName) ? "phonexis" : Path.GetFileNameWithoutExtension(SourceFileName);
        var dialog = new SaveFileDialog
        {
            Title = L["SaveList"],
            FileName = suggested + ListFileService.Extension,
            Filter = $"{L["ListFilterPhonexis"]}|*.phonexis",
            InitialDirectory = _sourceFilePath != null && Path.GetDirectoryName(_sourceFilePath) is { } dir && Directory.Exists(dir) ? dir : null
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            ListFileService.Save(dialog.FileName, BuildState());
            _sourceFilePath = dialog.FileName;
            SourceFileName = Path.GetFileName(dialog.FileName);
            SaveSessionInternal(dialog.FileName);
            StatusMessage = L.Format("ListSavedFormat", SourceFileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("Saving list failed", ex);
            MessageBox.Show(ex.Message, L["Error"], MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
