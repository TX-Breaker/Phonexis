using System.Text;
using Phonexis.Models;
using Phonexis.Services;
using Phonexis.Services.Downloads;
using Phonexis.Services.Search;
using Phonexis.ViewModels;

namespace Phonexis.Tests;

/// <summary>The user's work and settings survive other lists, damaged files and changes of mind.</summary>
[Collection("data")]
public class DataSafetyTests
{
    private readonly LogService _log = new();
    private readonly Dialogs _dialogs = new();

    public DataSafetyTests() => TestData.Reset();

    private sealed class Dialogs : IUserDialogs
    {
        public bool Answer = true;
        public readonly List<string> Asked = new(), Warned = new();
        public bool Confirm(string message) { Asked.Add(message); return Answer; }
        public void Warn(string message) => Warned.Add(message);
    }

    private sealed class NoYouTube : IYouTubeService
    {
        public List<string> Keys = new();
        public IReadOnlyList<string> ApiKeys => Keys;
        public void SetApiKeys(IEnumerable<string> keys) => Keys = keys.ToList();
        public Task<SearchOutcome> SearchAsync(string q, int n, SearchEngineMode m, bool b = false, CancellationToken ct = default) => Task.FromResult(new SearchOutcome());
        public bool IsCoolingDown(SearchEngine engine) => false;
        public List<SearchResult> GenerateDummyResults(string query, int count) => new();
        public int EstimateSearchesLeftToday() => 0;
    }

    private sealed class NoTheme : IThemeService
    {
        public AppTheme Current => AppTheme.Dark;
        public bool IsDarkActive => true;
        public void Apply(AppTheme theme) { }
        public event EventHandler? ThemeChanged { add { } remove { } }
    }

    private MainViewModel App(IYouTubeService? youtube = null)
    {
        var cache = new CacheService(_log);
        cache.Initialize();
        return new MainViewModel(_log, youtube ?? new NoYouTube(), cache, new SessionService(_log), new SettingsService(_log), new NoTheme(),
            null!, new DownloaderRegistry(_log), _dialogs, new ApiKeyStore(_log));
    }

    private void SaveSession(int songs, int done) => new SessionService(_log).Save(new SessionState
    {
        Songs = Enumerable.Range(1, songs).Select(i => new SessionSong
        {
            OriginalTitle = "Song " + i, Query = "Song " + i, Status = i <= done ? SongStatus.Skipped : SongStatus.Pending
        }).ToList()
    });

    private int SavedSongs() => new SessionService(_log).Load()!.Songs.Count;
    private static string[] Backups() => Directory.Exists(SessionService.BackupFolder) ? Directory.GetFiles(SessionService.BackupFolder) : Array.Empty<string>();

    // ---- Another list over work in progress ----

    [Theory]
    [InlineData("other.txt", "One song")]
    [InlineData("other.phonexis", "{\"Songs\":[{\"OriginalTitle\":\"One song\"}]}")]
    public void Saying_no_keeps_the_work_in_progress(string file, string content)
    {
        using var temp = new TempFolder();
        SaveSession(419, 39);
        _dialogs.Answer = false;
        App().LoadFileFromPath(temp.File(file, content));
        Assert.Single(_dialogs.Asked);
        Assert.Contains("39", _dialogs.Asked[0]);
        Assert.Equal(419, SavedSongs());
    }

    [Theory]
    [InlineData("other.txt", "One song")]
    [InlineData("other.phonexis", "{\"Songs\":[{\"OriginalTitle\":\"One song\"}]}")]
    public void Saying_yes_replaces_it_and_leaves_a_copy_that_opens(string file, string content)
    {
        using var temp = new TempFolder();
        SaveSession(419, 39);
        App().LoadFileFromPath(temp.File(file, content));
        Assert.Equal(1, SavedSongs());
        var copy = ListFileService.Load(Assert.Single(Backups()));
        Assert.Equal(419, copy.Songs.Count);
        Assert.Equal(39, copy.Songs.Count(s => s.Status == SongStatus.Skipped));
    }

    [Fact]
    public void A_finished_list_is_copied_without_asking_and_an_untouched_one_is_just_replaced()
    {
        using var temp = new TempFolder();
        SaveSession(5, 5);
        App().LoadFileFromPath(temp.File("a.txt", "x"));
        Assert.Empty(_dialogs.Asked);
        Assert.Single(Backups());

        App().LoadFileFromPath(temp.File("b.txt", "y"));
        Assert.Empty(_dialogs.Asked);
        Assert.Single(Backups());
    }

    [Fact]
    public void Old_backups_are_pruned()
    {
        SaveSession(3, 1);
        var service = new SessionService(_log);
        Directory.CreateDirectory(SessionService.BackupFolder);
        for (var i = 0; i < 30; i++) File.WriteAllText(Path.Combine(SessionService.BackupFolder, $"session-2020{i:00}.phonexis"), "x");
        var newest = service.Backup();
        Assert.Equal(20, Backups().Length);
        Assert.Contains(newest, Backups());
    }

    [Fact]
    public void Network_paths_in_a_list_need_a_yes()
    {
        using var temp = new TempFolder();
        var list = temp.File("a.phonexis", "{\"Songs\":[{\"OriginalTitle\":\"x\",\"SourceAudioPath\":\"\\\\\\\\192.0.2.1\\\\s\\\\a.flac\"}]}");
        _dialogs.Answer = false;
        var app = App();
        app.LoadFileFromPath(list);
        Assert.Contains("192.0.2.1", Assert.Single(_dialogs.Asked));
        Assert.Null(app.Songs.Single().SourceAudioPath);
    }

    // ---- Damaged files ----

    [Fact]
    public void A_damaged_cache_is_replaced_and_kept_aside()
    {
        File.WriteAllText(AppPaths.DatabaseFile, string.Concat(Enumerable.Repeat("garbage ", 500)));
        var cache = new CacheService(_log);
        cache.Initialize();
        cache.StoreResults("q", new List<SearchResult> { new() { VideoId = "v" } });
        Assert.Single(cache.GetCachedResults("q")!);
        Assert.Single(Directory.GetFiles(AppPaths.Root, "cache.db.damaged-*"));
    }

    [Theory]
    [InlineData("{\"Version\":2,\"Songs\":null}", false)]
    [InlineData("{\"Version\":2,\"Songs\":[null,{\"OriginalTitle\":\"", true)]
    public void A_damaged_session_does_not_stop_the_app(string json, bool putAside)
    {
        File.WriteAllText(AppPaths.SessionFile, json);
        var app = App();
        app.ShowStartupNotices();
        Assert.False(app.ShowResumeBanner);
        Assert.Equal(putAside ? 1 : 0, Directory.GetFiles(AppPaths.Root, "session.json.damaged-*").Length);
        Assert.Equal(putAside ? 1 : 0, _dialogs.Warned.Count);
    }

    [Fact]
    public void One_unknown_value_does_not_reset_the_other_settings()
    {
        File.WriteAllText(AppPaths.SettingsFile, """
            {"Language":"it","MaxResults":15,"SearchMode":"FromTheFuture","WindowLeft":"NaN",
             "Download":{"SubfolderName":"clip","ExistingFiles":"FromTheFuture","MaxQuality":720}}
            """);
        var s = new SettingsService(_log).Settings;
        Assert.Equal(("it", 15, SearchEngineMode.FreeThenApi), (s.Language, s.MaxResults, s.SearchMode));
        Assert.Equal(("clip", 720, ExistingFilePolicy.Skip), (s.Download.SubfolderName, s.Download.MaxQuality, s.Download.ExistingFiles));
        Assert.True(File.Exists(AppPaths.SettingsFile + ".damaged"));
    }

    [Fact]
    public void Missing_sections_and_plain_garbage_give_usable_settings()
    {
        File.WriteAllText(AppPaths.SettingsFile, "{\"Download\":null,\"Language\":null}");
        var s = new SettingsService(_log).Settings;
        Assert.NotNull(s.Download);
        Assert.Equal("en", s.Language);
        Assert.NotNull(SettingsService.Recover("garbage").Download);
    }

    // ---- API keys ----

    [Fact]
    public void Unreadable_keys_are_reported_and_not_overwritten()
    {
        File.WriteAllBytes(AppPaths.ApiKeysFile, new byte[] { 1, 2, 3 });
        var store = new ApiKeyStore(_log);
        Assert.Empty(store.Load());
        Assert.True(store.KeysUnreadable);
        Assert.True(store.Save(new List<string> { "NEW" }));
        Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Assert.Single(Directory.GetFiles(AppPaths.Root, "keys.bin.damaged-*"))));
        Assert.Equal(new[] { "NEW" }, new ApiKeyStore(_log).Load());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_readable_v1_key_file_is_deleted_only_on_a_yes_and_asked_once(bool yes)
    {
        File.WriteAllText(AppPaths.LegacyApiKeysFile, "KEY1,KEY2");
        var youtube = new NoYouTube { Keys = new ApiKeyStore(_log).Load() };
        Assert.Equal(new[] { "KEY1", "KEY2" }, youtube.Keys);
        _dialogs.Answer = yes;
        App(youtube).ShowStartupNotices();
        Assert.Equal(!yes, File.Exists(AppPaths.LegacyApiKeysFile));
        App(youtube).ShowStartupNotices();
        Assert.Single(_dialogs.Asked);
    }

    [Fact]
    public void The_v1_file_is_left_alone_while_it_holds_a_key_the_store_lacks()
    {
        File.WriteAllText(AppPaths.LegacyApiKeysFile, "KEY1,KEY2");
        App(new NoYouTube { Keys = { "KEY1" } }).ShowStartupNotices();
        Assert.Empty(_dialogs.Asked);
        Assert.True(File.Exists(AppPaths.LegacyApiKeysFile));
    }

    // ---- Changing a pick after the download ----

    [Fact]
    public async Task Picking_another_video_marks_the_file_on_disk_as_outdated()
    {
        using var temp = new TempFolder();
        var file = temp.File("Song.mp4");
        new SessionService(_log).Save(new SessionState { Songs = {
            new SessionSong { OriginalTitle = "Song", Status = SongStatus.Pending, SelectedVideoId = "aaaaaaaaaaa", DownloadedPath = file, DownloadedByPhonexis = true },
            new SessionSong { OriginalTitle = "Next" } } });
        var app = App();
        app.ResumeCommand.Execute(null);
        var song = app.Songs[0];
        Assert.False(song.HasOutdatedFile);

        await app.SelectVideoCommand.ExecuteAsync(new SearchResult { VideoId = "bbbbbbbbbbb", Title = "other" });

        Assert.Equal("bbbbbbbbbbb", song.SelectedVideoId);
        Assert.True(song.HasOutdatedFile);
        Assert.Equal(DownloadState.None, song.DownloadState);
        app.SaveSessionNowCommand.Execute(null);
        var saved = new SessionService(_log).Load()!.Songs[0];
        Assert.Equal(("aaaaaaaaaaa", true), (saved.DownloadedVideoId, saved.DownloadedByPhonexis));
    }
}
