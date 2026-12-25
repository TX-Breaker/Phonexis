using System.Diagnostics;
using System.IO.Pipes;
using Phonexis.Models;
using Phonexis.Services;
using Phonexis.Services.Downloads;

namespace Phonexis.Tests;

public class DownloadSafetyTests
{
    private sealed class Recorder : IDownloadReporter
    {
        public readonly List<(string Id, DownloadState State, string? Error)> Reports = new();
        public void Report(DownloadJob job, DownloadState state, double progress = 0, string? path = null, string? error = null)
        {
            lock (Reports) Reports.Add((job.VideoId, state, error));
        }
    }

    private static SongItem Picked(string title, string id, string? audio = null, int index = 0) =>
        new() { Index = index, OriginalTitle = title, Query = title, SelectedUrl = YouTubeUrl.Watch(id), SelectedVideoId = id, SourceAudioPath = audio };

    // ---- Names ----

    [Fact]
    public void Songs_with_the_same_file_name_get_their_own_video()
    {
        var options = new DownloadOptions { Destination = VideoDestination.CustomFolder, CustomFolder = @"C:\out" };
        var a = Picked("a", "aaaaaaaaaaa", @"C:\Album A\01 Intro.mp3");
        var b = Picked("b", "bbbbbbbbbbb", @"C:\Album B\01 INTRO.mp3");
        var c = Picked("c", "ccccccccccc", @"C:\Album C\01 Intro (2).mp3");
        var names = VideoNaming.BaseNames(new[] { a, b, c }, options);
        Assert.Equal("01 Intro", names[a]);
        Assert.Equal("01 INTRO (2)", names[b]);
        Assert.Equal(3, names.Values.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        names = VideoNaming.BaseNames(new[] { a, b }, new DownloadOptions { Destination = VideoDestination.SameFolder });
        Assert.Equal("01 INTRO", names[b]); // different folders, no clash
    }

    [Fact]
    public void A_new_pick_replaces_phonexis_own_file_and_never_someone_elses()
    {
        using var temp = new TempFolder();
        var old = temp.File("Song.mp4");
        var job = new DownloadJob(new SongItem(), "u", "bbbbbbbbbbb", temp.Path, "Song");
        Assert.Null(VideoNaming.ResolveTarget(job, ".mp4", ExistingFilePolicy.Skip));
        Assert.Equal(old, VideoNaming.ResolveTarget(job with { PickChanged = true, OwnOutdatedFile = old }, ".mp4", ExistingFilePolicy.Skip));
        Assert.Equal(Path.Combine(temp.Path, "Song (2).mp4"), VideoNaming.ResolveTarget(job with { PickChanged = true }, ".mp4", ExistingFilePolicy.Skip));

        using var elsewhere = new TempFolder();
        Assert.Equal(Path.Combine(temp.Path, "Song (2).mp4"),
            VideoNaming.ResolveTarget(job with { PickChanged = true, OwnOutdatedFile = elsewhere.File("Song.mp4") }, ".mp4", ExistingFilePolicy.Skip));
    }

    [Fact]
    public async Task One_unusable_folder_fails_that_song_only()
    {
        using var temp = new TempFolder();
        temp.File("Second.mp4");
        var blocked = Path.Combine(temp.File("a-file"), "video"); // a folder cannot live inside a file
        var jobs = new[]
        {
            new DownloadJob(new SongItem(), "u", "aaaaaaaaaaa", blocked, "First"),
            new DownloadJob(new SongItem(), "u", "bbbbbbbbbbb", temp.Path, "Second")
        };
        var recorder = new Recorder();
        await new BuiltinDownloader(new LogService()).RunAsync(jobs, new DownloadOptions(), recorder, default);
        Assert.Contains(recorder.Reports, r => r is { Id: "aaaaaaaaaaa", State: DownloadState.Failed, Error.Length: > 0 });
        Assert.Contains(recorder.Reports, r => r is { Id: "bbbbbbbbbbb", State: DownloadState.Skipped });
    }

    /// <summary>Downloads a real 19-second video over an outdated file. Opt in with PHONEXIS_LIVE_TESTS=1.</summary>
    [Fact]
    public async Task Live_a_new_pick_replaces_the_old_file_when_enabled()
    {
        if (Environment.GetEnvironmentVariable("PHONEXIS_LIVE_TESTS") != "1") return;
        using var temp = new TempFolder();
        var old = temp.File("Song.mp4", "OLD WRONG VIDEO");
        var job = new DownloadJob(new SongItem(), "u", "jNQXAC9IVRw", temp.Path, "Song") { PickChanged = true, OwnOutdatedFile = old };
        var recorder = new Recorder();
        await new BuiltinDownloader(new LogService()).RunAsync(new[] { job }, new DownloadOptions { MaxQuality = 360 }, recorder, default);
        Assert.Contains(recorder.Reports, r => r.State == DownloadState.Done);
        Assert.Equal(old, Assert.Single(Directory.GetFiles(temp.Path)));
        Assert.True(new FileInfo(old).Length > 100_000);
    }

    // ---- Rename & archive ----

    [Fact]
    public void Archiving_two_songs_with_one_name_keeps_both_files()
    {
        using var temp = new TempFolder();
        temp.File(@"dl\one [aaaaaaaaaaa].mp4", "FIRST");
        temp.File(@"dl\two [bbbbbbbbbbb].mp4", "SECOND");
        var options = new DownloadOptions { Destination = VideoDestination.CustomFolder, CustomFolder = Path.Combine(temp.Path, "out") };
        var plan = ArchiveService.Plan(Path.Combine(temp.Path, "dl"),
            new[] { Picked("a", "aaaaaaaaaaa", @"C:\A\01 Intro.mp3"), Picked("b", "bbbbbbbbbbb", @"C:\B\01 Intro.mp3", 1) }, options, false);
        Assert.Equal(2, ArchiveService.Execute(plan, Path.Combine(temp.Path, "log")).Count);
        Assert.Equal("FIRST", File.ReadAllText(Path.Combine(temp.Path, "out", "01 Intro.mp4")));
        Assert.Equal("SECOND", File.ReadAllText(Path.Combine(temp.Path, "out", "01 Intro (2).mp4")));
    }

    [Fact]
    public void A_file_that_appeared_after_the_plan_is_not_overwritten()
    {
        using var temp = new TempFolder();
        temp.File(@"dl\one [aaaaaaaaaaa].mp4", "NEW");
        var options = new DownloadOptions { Destination = VideoDestination.CustomFolder, CustomFolder = Path.Combine(temp.Path, "out") };
        var plan = ArchiveService.Plan(Path.Combine(temp.Path, "dl"), new[] { Picked("One", "aaaaaaaaaaa") }, options, false);
        var mine = temp.File(@"out\One.mp4", "MINE");
        var failures = new List<ArchiveFailure>();
        Assert.Empty(ArchiveService.Execute(plan, Path.Combine(temp.Path, "log"), failures: failures));
        Assert.Single(failures);
        Assert.Equal("MINE", File.ReadAllText(mine));
        Assert.Null(ArchiveService.LatestLog(Path.Combine(temp.Path, "log")));
    }

    [Fact]
    public void A_locked_file_is_reported_and_the_rest_can_be_undone()
    {
        using var temp = new TempFolder();
        var first = temp.File(@"dl\one [aaaaaaaaaaa].mp4");
        var locked = temp.File(@"dl\two [bbbbbbbbbbb].mp4");
        var last = temp.File(@"dl\three [ccccccccccc].mp4");
        var options = new DownloadOptions { Destination = VideoDestination.CustomFolder, CustomFolder = Path.Combine(temp.Path, "out") };
        var plan = ArchiveService.Plan(Path.Combine(temp.Path, "dl"),
            new[] { Picked("One", "aaaaaaaaaaa"), Picked("Two", "bbbbbbbbbbb", null, 1), Picked("Three", "ccccccccccc", null, 2) }, options, false);
        var log = Path.Combine(temp.Path, "log");
        var failures = new List<ArchiveFailure>();
        using (new FileStream(locked, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(2, ArchiveService.Execute(plan, log, failures: failures).Count);
        Assert.Equal(locked, Assert.Single(failures).File);

        // Undo while one file is in use: that one stays in the log for a second try.
        using (new FileStream(Path.Combine(temp.Path, "out", "Three.mp4"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(1, ArchiveService.UndoLatest(log));
        Assert.True(File.Exists(first));
        Assert.Equal(1, ArchiveService.UndoLatest(log));
        Assert.True(File.Exists(last));
        Assert.Null(ArchiveService.LatestLog(log));
    }

    [Fact]
    public void Undo_logs_from_older_versions_still_work()
    {
        using var temp = new TempFolder();
        var to = temp.File(@"out\Song.mp4");
        var from = Path.Combine(temp.Path, "dl", "x.mp4");
        temp.File(@"log\archive-20261112-120000.json", System.Text.Json.JsonSerializer.Serialize(new[] { new ArchiveMove(from, to) }));
        Assert.Equal(1, ArchiveService.UndoLatest(Path.Combine(temp.Path, "log")));
        Assert.True(File.Exists(from));
    }

    // ---- ffmpeg / ffprobe ----

    [Fact]
    public async Task A_tool_flooding_stderr_does_not_hang()
    {
        using var temp = new TempFolder();
        var tool = temp.File("flood.cmd", "@echo off\r\nfor /L %%i in (1,1,600) do echo decoding error %%i xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx 1>&2\r\necho done\r\n");
        var run = Task.Run(() => ToolProcess.Run(tool, Array.Empty<string>(), TimeSpan.FromSeconds(20)));
        Assert.Equal("done", (await run.WaitAsync(TimeSpan.FromSeconds(25)))?.Trim());
    }

    [Fact]
    public async Task A_tool_that_never_ends_is_stopped_by_the_limit_and_by_cancel()
    {
        using var temp = new TempFolder();
        var tool = temp.File("sleep.cmd", "@ping -n 60 127.0.0.1 >nul\r\n");
        var clock = Stopwatch.StartNew();
        Assert.Null(await Task.Run(() => ToolProcess.Run(tool, Array.Empty<string>(), TimeSpan.FromSeconds(1))));
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(1));
        Assert.Null(await Task.Run(() => ToolProcess.Run(tool, Array.Empty<string>(), TimeSpan.FromSeconds(50), cts.Token)));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(15), $"took {clock.Elapsed}");
    }

    // ---- Single instance ----

    [Fact]
    public async Task A_taken_pipe_name_is_retried_calmly_and_works_once_free()
    {
        using var temp = new TempFolder();
        using var first = new SingleInstance(temp.Path);
        var received = new TaskCompletionSource<string>();
        using (new NamedPipeServerStream(SingleInstance.PipeName(temp.Path), PipeDirection.In, 1))
        {
            first.Listen(m => received.TrySetResult(m));
            await Task.Delay(1800);
            Assert.InRange(first.FailedListens, 1, 4);
        }
        using var second = new SingleInstance(temp.Path);
        Assert.True(second.SendToFirst("x", 8000));
        Assert.Equal("x", await received.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }
}
