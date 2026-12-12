using FlowEncode.Domain;
using FlowEncode.Application;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class Eac3ToMkvDemuxTests
{
    [TestMethod]
    public void ParseTracks_MkvOutput_ParsesChaptersVideoAudioSubtitlesLanguagesAndTitles()
    {
        var lines = new[]
        {
            "Fast mode enabled",
            "Keeping dialnorm",
            "analyze: 100%",
            "MKV, 1 video track, 2 audio tracks, 2 subtitle tracks, 0:00:02, 48i",
            "1: Chapters, 12 chapters",
            "2: h264/AVC, 320x240i",
            "3: AC3, [eng], 1.0 channels, 96kbps, 44.1kHz, dialnorm: -31dB",
            "4: FLAC, [jpn], 1.0 channels, 0:00:02, 16 bits, 44.1kHz, dialnorm: 0dB",
            "\"Japanese FLAC\"",
            "5: Subtitle (SRT), [chi]",
            "6: Subtitle (ASS), [eng]"
        };

        var tracks = Eac3ToBackendAdapter.ParseTracks(lines);

        Assert.AreEqual(6, tracks.Count);
        Assert.AreEqual(BluRayTrackKind.Chapters, tracks[0].Kind);
        Assert.AreEqual(string.Empty, tracks[0].Language);

        Assert.AreEqual(BluRayTrackKind.Video, tracks[1].Kind);
        Assert.AreEqual(string.Empty, tracks[1].Language);

        Assert.AreEqual(BluRayTrackKind.Audio, tracks[2].Kind);
        Assert.AreEqual("eng", tracks[2].Language);

        Assert.AreEqual(BluRayTrackKind.Audio, tracks[3].Kind);
        Assert.AreEqual("jpn", tracks[3].Language);
        StringAssert.Contains(tracks[3].Detail, "\"Japanese FLAC\"");

        Assert.AreEqual(BluRayTrackKind.Subtitle, tracks[4].Kind);
        Assert.AreEqual("chi", tracks[4].Language);

        Assert.AreEqual(BluRayTrackKind.Subtitle, tracks[5].Kind);
        Assert.AreEqual("eng", tracks[5].Language);
    }

    [TestMethod]
    public void WindowsConsoleTextDecoder_DecodesGbkChineseTrackTitles()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        // Exact GBK bytes for "英文", "简体中文", "繁体中文"
        Assert.AreEqual("英文", WindowsConsoleTextDecoder.Decode([0xD3, 0xA2, 0xCE, 0xC4], 936));
        Assert.AreEqual("简体中文", WindowsConsoleTextDecoder.Decode([0xBC, 0xF2, 0xCC, 0xE5, 0xD6, 0xD0, 0xCE, 0xC4], 936));
        Assert.AreEqual("繁体中文", WindowsConsoleTextDecoder.Decode([0xB7, 0xB1, 0xCC, 0xE5, 0xD6, 0xD0, 0xCE, 0xC4], 936));

        var subtitleLine = $"6: Subtitle (PGS), [eng], \"{WindowsConsoleTextDecoder.Decode([0xD3, 0xA2, 0xCE, 0xC4], 936)}\"";
        var tracks = Eac3ToBackendAdapter.ParseTracks([subtitleLine]);
        Assert.AreEqual(1, tracks.Count);
        Assert.AreEqual("eng", tracks[0].Language);
        StringAssert.Contains(tracks[0].Detail, "\"英文\"");
    }

    [TestMethod]
    public void ParsePlaylists_HandlesBackspacesCarriageReturnsSeamlessBranchingAndAngleFormats()
    {
        var rawOutput =
            "Fast mode enabled\r\n" +
            "Keeping dialnorm\r\n" +
            "----------\b\b\b\b\b\b\b\b\b\b1) 00001.mpls, 00001.m2ts, 2:19:03\r\n" +
            "   - Chapters, 12 chapters\r\n" +
            "analyze: 100%\r2) 00041.mpls (angle 1), 2:00:22, [112+127+115].m2ts\r\n" +
            "   [112+127+115].m2ts\r\n" +
            "   - Chapters, 16 chapters\r\n";

        var lines = Eac3ToBackendAdapter.NormalizeEac3ToOutputLines(rawOutput);
        var playlists = Eac3ToBackendAdapter.ParsePlaylists(@"E:\BD\Movie", lines);

        Assert.AreEqual(2, playlists.Count);
        Assert.AreEqual("00001", playlists[0].Id);
        Assert.AreEqual("1)", playlists[0].SelectionToken);
        Assert.AreEqual("2:19:03", playlists[0].DurationText);
        Assert.AreEqual(12, playlists[0].ChapterCount);

        Assert.AreEqual("00041", playlists[1].Id);
        Assert.AreEqual("2)", playlists[1].SelectionToken);
        Assert.AreEqual("2:00:22", playlists[1].DurationText);
        Assert.AreEqual(16, playlists[1].ChapterCount);
    }

    [TestMethod]
    public void ResolveTrackOutputPath_Eac3ToSubtitlesAndChapters_UsesExplicitExtensions()
    {
        var playlist = new BluRayPlaylistItem("Movie", "Movie.mkv", "MKV", @"D:\Movie.mkv", string.Empty, "0:00:02", TimeSpan.FromSeconds(2), 12);
        var chapters = new BluRayTrackItem("1", 1, "1", BluRayTrackKind.Chapters, "#01 · Chapters", "Chapters, 12 chapters", string.Empty);
        var video = new BluRayTrackItem("2", 2, "2", BluRayTrackKind.Video, "#02 · h265/HEVC", "h265/HEVC, 1920x1080p24", string.Empty);
        var audio = new BluRayTrackItem("3", 3, "3", BluRayTrackKind.Audio, "#03 · FLAC · jpn", "FLAC, [jpn], 2.0 channels", "jpn");
        var srt = new BluRayTrackItem("4", 4, "4", BluRayTrackKind.Subtitle, "#04 · Subtitle (SRT) · chi", "Subtitle (SRT), [chi]", "chi");
        var ass = new BluRayTrackItem("5", 5, "5", BluRayTrackKind.Subtitle, "#05 · Subtitle (ASS) · eng", "Subtitle (ASS), [eng]", "eng");
        var pgs = new BluRayTrackItem("6", 6, "6", BluRayTrackKind.Subtitle, "#06 · Subtitle (PGS) · eng", "Subtitle (PGS), [eng]", "eng");

        Assert.AreEqual(@"D:\out\Movie_T01_chapters.txt", BluRayDemuxSourceSupport.ResolveTrackOutputPath(BluRayDemuxBackend.Eac3To, @"D:\out", playlist, chapters));
        Assert.AreEqual(@"D:\out\Movie_T02_video.*", BluRayDemuxSourceSupport.ResolveTrackOutputPath(BluRayDemuxBackend.Eac3To, @"D:\out", playlist, video));
        Assert.AreEqual(@"D:\out\Movie_T03_audio_jpn.*", BluRayDemuxSourceSupport.ResolveTrackOutputPath(BluRayDemuxBackend.Eac3To, @"D:\out", playlist, audio));
        Assert.AreEqual(@"D:\out\Movie_T04_subtitle_chi.srt", BluRayDemuxSourceSupport.ResolveTrackOutputPath(BluRayDemuxBackend.Eac3To, @"D:\out", playlist, srt));
        Assert.AreEqual(@"D:\out\Movie_T05_subtitle_eng.ass", BluRayDemuxSourceSupport.ResolveTrackOutputPath(BluRayDemuxBackend.Eac3To, @"D:\out", playlist, ass));
        Assert.AreEqual(@"D:\out\Movie_T06_subtitle_eng.sup", BluRayDemuxSourceSupport.ResolveTrackOutputPath(BluRayDemuxBackend.Eac3To, @"D:\out", playlist, pgs));
    }

    [TestMethod]
    public void TryResolveBluRayDiscRootFromEntryFile_ResolvesIndexBdmvAndMpls()
    {
        Assert.AreEqual(@"D:\Movies\SampleBD", BluRayDemuxSourceSupport.TryResolveBluRayDiscRootFromEntryFile(@"D:\Movies\SampleBD\BDMV\index.bdmv"));
        Assert.AreEqual(@"D:\Movies\SampleBD", BluRayDemuxSourceSupport.TryResolveBluRayDiscRootFromEntryFile(@"D:\Movies\SampleBD\BDMV\PLAYLIST\00001.mpls"));
        Assert.IsNull(BluRayDemuxSourceSupport.TryResolveBluRayDiscRootFromEntryFile(@"D:\Movies\Sample.mkv"));
    }

    [TestMethod]
    public void ScanCache_EvictsLeastRecentlyUsedOf64Entries()
    {
        var cache = new Eac3ToBackendAdapter.ScanCache<int>(64);
        for (int i = 0; i < 64; i++) cache.Store($"file{i}", i);
        Assert.IsTrue(cache.TryGet("FILE0", out _));
        cache.Store("file64", 64);
        Assert.IsTrue(cache.TryGet("file0", out _));
        Assert.IsFalse(cache.TryGet("file1", out _));
        Assert.IsTrue(cache.TryGet("file64", out var latest));
        Assert.AreEqual(64, latest);
    }

    [TestMethod]
    public async Task MkvCache_ReusesMultipleFilesAndInvalidatesOnLengthTimestampOrToolChange()
    {
        using var fixture = new BusinessExecutionSafetyTests.Fixture("mkv-demux");
        var first = Path.Combine(fixture.Root, "first.mkv");
        var second = Path.Combine(fixture.Root, "second.mkv");
        File.WriteAllText(first, "first");
        File.WriteAllText(second, "second");
        var adapter = new Eac3ToBackendAdapter(fixture.Probes, fixture.Paths);
        int Calls() => File.ReadAllLines(Path.Combine(fixture.Root, "eac3to-calls.log")).Length;
        var playlist = (await adapter.ScanDiscAsync(first)).Single();
        await adapter.ScanDiscAsync(second);
        await adapter.ScanPlaylistAsync(first, playlist);
        await adapter.ScanDiscAsync(first);
        Assert.AreEqual(2, Calls());

        var stamp = File.GetLastWriteTimeUtc(first);
        File.AppendAllText(first, "x");
        File.SetLastWriteTimeUtc(first, stamp);
        await adapter.ScanPlaylistAsync(first, playlist);
        Assert.AreEqual(3, Calls());
        File.SetLastWriteTimeUtc(first, stamp.AddMinutes(1));
        await adapter.ScanDiscAsync(first);
        Assert.AreEqual(4, Calls());
        File.SetLastWriteTimeUtc(Path.Combine(fixture.Root, "eac3to.exe"), stamp.AddMinutes(2));
        await adapter.ScanDiscAsync(first);
        Assert.AreEqual(5, Calls());
    }

    [TestMethod]
    [DataRow("disc-scan", 1)]
    [DataRow("disc-scan-legacy", 2)]
    public async Task DiscAndPlaylistCache_ExpireAndRecheckOptionsWhenToolChanges(string scenario, int initialCalls)
    {
        using var fixture = new BusinessExecutionSafetyTests.Fixture(scenario);
        var request = fixture.DemuxRequest(BluRayDemuxBackend.Eac3To);
        var clock = new ScanClock();
        var adapter = new Eac3ToBackendAdapter(fixture.Probes, fixture.Paths, clock);
        string[] Calls() => File.ReadAllLines(Path.Combine(fixture.Root, "eac3to-calls.log"));
        var item = (await adapter.ScanDiscAsync(request.DiscPath)).Single();
        await adapter.ScanDiscAsync(request.DiscPath);
        Assert.HasCount(initialCalls, Calls());
        var tracks = await adapter.ScanPlaylistAsync(request.DiscPath, item);
        Assert.HasCount(1, tracks.Tracks);
        await adapter.ScanPlaylistAsync(request.DiscPath, item);
        Assert.HasCount(initialCalls + 1, Calls());

        clock.Advance(TimeSpan.FromSeconds(31));
        await adapter.ScanDiscAsync(request.DiscPath);
        await adapter.ScanPlaylistAsync(request.DiscPath, item);
        Assert.HasCount(initialCalls + 3, Calls());
        Assert.AreEqual(initialCalls == 1, Calls()[initialCalls + 1].Contains("-minDuration=0"));

        File.AppendAllText(item.SourcePath, "changed");
        await adapter.ScanPlaylistAsync(request.DiscPath, item);
        await adapter.ScanDiscAsync(request.DiscPath);
        Assert.HasCount(initialCalls + 5, Calls());
        var tool = Path.Combine(fixture.Root, "eac3to.exe");
        File.SetLastWriteTimeUtc(tool, File.GetLastWriteTimeUtc(tool).AddMinutes(1));
        await adapter.ScanDiscAsync(request.DiscPath);
        Assert.HasCount(2 * initialCalls + 5, Calls());
        StringAssert.Contains(Calls()[initialCalls + 5], "-minDuration=0");
    }

    private sealed class ScanClock : TimeProvider
    {
        private long _ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => _ticks;
        public void Advance(TimeSpan duration) => _ticks += duration.Ticks;
    }

    [TestMethod]
    public async Task MkvCache_RetriesMissingChapterProbeAndTracksToolChangesWithoutRescanningMedia()
    {
        using var fixture = new BusinessExecutionSafetyTests.Fixture("mkv-demux-no-chapters");
        var path = Path.Combine(fixture.Root, "movie.mkv");
        File.WriteAllText(path, "video");
        var adapter = new Eac3ToBackendAdapter(fixture.Probes, fixture.Paths);
        var probe = Path.Combine(fixture.Root, "ffprobe.exe");
        File.Move(probe, probe + ".off");
        var first = (await adapter.ScanDiscAsync(path)).Single();
        Assert.IsNull(first.ChapterCount);

        File.Move(probe + ".off", probe);
        var recovered = await adapter.ScanPlaylistAsync(path, first);
        Assert.AreEqual(2, recovered.Playlist.ChapterCount);
        Assert.AreEqual(2, (await adapter.ScanDiscAsync(path)).Single().ChapterCount);
        Assert.HasCount(1, File.ReadAllLines(Path.Combine(fixture.Root, "ffprobe-calls.log")));

        File.SetLastWriteTimeUtc(probe, File.GetLastWriteTimeUtc(probe).AddMinutes(2));
        Assert.AreEqual(2, (await adapter.ScanDiscAsync(path)).Single().ChapterCount);
        Assert.HasCount(2, File.ReadAllLines(Path.Combine(fixture.Root, "ffprobe-calls.log")));
        Assert.HasCount(1, File.ReadAllLines(Path.Combine(fixture.Root, "eac3to-calls.log")));
    }

    [TestMethod]
    public async Task MkvCache_ProbeFailureIsRetriedButSuccessfulEmptyChaptersAreCached()
    {
        using var fixture = new BusinessExecutionSafetyTests.Fixture("mkv-demux-no-chapters");
        var path = Path.Combine(fixture.Root, "movie.mkv");
        File.WriteAllText(path, "video");
        var adapter = new Eac3ToBackendAdapter(fixture.Probes, fixture.Paths);
        var mode = Path.Combine(fixture.Root, "chapter-probe.txt");
        File.WriteAllText(mode, "fail");
        Assert.IsNull((await adapter.ScanDiscAsync(path)).Single().ChapterCount);
        File.WriteAllText(mode, "empty");
        Assert.IsNull((await adapter.ScanDiscAsync(path)).Single().ChapterCount);
        Assert.IsNull((await adapter.ScanDiscAsync(path)).Single().ChapterCount);
        Assert.HasCount(2, File.ReadAllLines(Path.Combine(fixture.Root, "ffprobe-calls.log")));
        Assert.HasCount(1, File.ReadAllLines(Path.Combine(fixture.Root, "eac3to-calls.log")));
    }

    [TestMethod]
    public async Task Eac3To_ScanAndDemuxMkv_ReusesScanCacheOmitsSelectionTokenAndPublishesOutputs()
    {
        using var fixture = new BusinessExecutionSafetyTests.Fixture("mkv-demux");
        var mkvPath = Path.Combine(fixture.Root, "sample_movie.mkv");
        await File.WriteAllTextAsync(mkvPath, "fake mkv content");
        var outputDirectory = Path.Combine(fixture.Root, "sample_movie_demux");
        Directory.CreateDirectory(outputDirectory);
        var unrelatedFile = Path.Combine(outputDirectory, "keep.txt");
        await File.WriteAllTextAsync(unrelatedFile, "existing file");
        var adapter = new Eac3ToBackendAdapter(fixture.Probes, fixture.Paths);

        var playlists = await adapter.ScanDiscAsync(mkvPath);
        Assert.AreEqual(1, playlists.Count);
        var item = playlists[0];
        Assert.AreEqual("sample_movie", item.Id);
        Assert.AreEqual("sample_movie.mkv", item.DisplayName);
        Assert.AreEqual(mkvPath, item.SourcePath);
        Assert.AreEqual(string.Empty, item.SelectionToken);
        Assert.AreEqual("0:00:02", item.DurationText);
        Assert.AreEqual(12, item.ChapterCount);

        var scanResult = await adapter.ScanPlaylistAsync(mkvPath, item);
        Assert.AreEqual(5, scanResult.Tracks.Count);

        var callsLogPath = Path.Combine(fixture.Root, "eac3to-calls.log");
        var scanCalls = await File.ReadAllLinesAsync(callsLogPath);
        Assert.AreEqual(1, scanCalls.Length, "Second MKV scan for unchanged file should reuse cached probe result.");
        Assert.AreEqual(mkvPath, scanCalls[0].Trim());

        var selections = scanResult.Tracks
            .Select(track => new BluRayTrackSelection(
                track,
                BluRayDemuxSourceSupport.ResolveTrackOutputPath(BluRayDemuxBackend.Eac3To, outputDirectory, item, track)))
            .ToList();
        var request = new BluRayDemuxRequest(
            Guid.NewGuid(),
            BluRayDemuxBackend.Eac3To,
            mkvPath,
            outputDirectory,
            Path.Combine(outputDirectory, item.Id),
            item,
            selections,
            OverwriteOutput: false);

        var displayCommand = adapter.BuildDisplayCommand(request);
        StringAssert.StartsWith(displayCommand, $"eac3to.exe \"{mkvPath}\" 1: ");
        Assert.IsFalse(displayCommand.Contains("1) ", StringComparison.Ordinal), "MKV command must not contain a Blu-ray playlist selection token.");

        var tasks = new TaskCoordinator(fixture.Settings);
        var runner = new CoordinatedBluRayRunner(new CliBluRayDemuxRunner([adapter]), tasks);
        var result = await runner.RunAsync(request);
        Assert.AreEqual(EncodingJobState.Completed, result.State, result.Log);
        Assert.AreEqual(EncodingJobState.Completed, tasks.Get(request.JobId).State);
        Assert.AreEqual("existing file", await File.ReadAllTextAsync(unrelatedFile));
        Assert.AreEqual(5, result.OutputPaths.Count);
        Assert.IsTrue(result.OutputPaths.All(File.Exists));
        Assert.IsTrue(File.Exists(Path.Combine(outputDirectory, "sample_movie_T01_chapters.txt")));
        Assert.IsTrue(File.Exists(Path.Combine(outputDirectory, "sample_movie_T02_video.h265")));
        Assert.IsTrue(File.Exists(Path.Combine(outputDirectory, "sample_movie_T03_audio_jpn.flac")));
        Assert.IsTrue(File.Exists(Path.Combine(outputDirectory, "sample_movie_T04_subtitle_chi.srt")));
        Assert.IsTrue(File.Exists(Path.Combine(outputDirectory, "sample_movie_T05_subtitle_eng.ass")));
    }

    [TestMethod]
    public async Task DgDemux_RejectsMkvSourceBeforeToolLaunch()
    {
        using var fixture = new BusinessExecutionSafetyTests.Fixture("mkv-demux");
        var mkvPath = Path.Combine(fixture.Root, "sample_movie.mkv");
        await File.WriteAllTextAsync(mkvPath, "fake mkv content");
        var adapter = new DgDemuxBackendAdapter(fixture.Probes);

        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => adapter.ScanDiscAsync(mkvPath));
        Assert.IsFalse(File.Exists(Path.Combine(fixture.Root, "dgdemux-calls.log")));
    }

    [TestMethod]
    public async Task Eac3To_MissingMkvFile_IsRejectedBeforeToolLaunch()
    {
        using var fixture = new BusinessExecutionSafetyTests.Fixture("mkv-demux");
        var missingMkv = Path.Combine(fixture.Root, "missing.mkv");
        var adapter = new Eac3ToBackendAdapter(fixture.Probes, fixture.Paths);

        await Assert.ThrowsExactlyAsync<FileNotFoundException>(() => adapter.ScanDiscAsync(missingMkv));
        Assert.IsFalse(File.Exists(Path.Combine(fixture.Root, "eac3to-calls.log")));
    }

    [TestMethod]
    public async Task Eac3To_FolderWithMultipleMkvs_ListsInNaturalOrderAndDemuxesSelectedMkv()
    {
        using var fixture = new BusinessExecutionSafetyTests.Fixture("mkv-demux");
        var folder = Path.Combine(fixture.Root, "season");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "EP10.mkv"), "ep10");
        await File.WriteAllTextAsync(Path.Combine(folder, "EP2.mkv"), "ep2");
        await File.WriteAllTextAsync(Path.Combine(folder, "EP1.mkv"), "ep1");

        var dgDemux = new DgDemuxBackendAdapter(fixture.Probes);
        await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => dgDemux.ScanDiscAsync(folder));
        Assert.IsFalse(File.Exists(Path.Combine(fixture.Root, "dgdemux-calls.log")));

        var adapter = new Eac3ToBackendAdapter(fixture.Probes, fixture.Paths);
        var items = await adapter.ScanDiscAsync(folder);
        CollectionAssert.AreEqual(
            new[] { "EP1.mkv", "EP2.mkv", "EP10.mkv" },
            items.Select(static item => item.DisplayName).ToArray());
        Assert.IsFalse(File.Exists(Path.Combine(fixture.Root, "eac3to-calls.log")), "Listing MKVs in a folder should not launch eac3to until an item is selected.");

        var selected = items[1];
        var scanResult = await adapter.ScanPlaylistAsync(folder, selected);
        Assert.AreEqual(5, scanResult.Tracks.Count);
        Assert.AreEqual(selected.Id, scanResult.Playlist.Id);
        Assert.AreEqual("0:00:02", scanResult.Playlist.DurationText);
        Assert.AreEqual(12, scanResult.Playlist.ChapterCount);

        var outputDirectory = Path.Combine(fixture.Root, "season_demux");
        var selections = scanResult.Tracks
            .Select(track => new BluRayTrackSelection(
                track,
                BluRayDemuxSourceSupport.ResolveTrackOutputPath(BluRayDemuxBackend.Eac3To, outputDirectory, selected, track)))
            .ToList();
        var request = new BluRayDemuxRequest(
            Guid.NewGuid(),
            BluRayDemuxBackend.Eac3To,
            folder,
            outputDirectory,
            Path.Combine(outputDirectory, selected.Id),
            selected,
            selections);

        var displayCommand = adapter.BuildDisplayCommand(request);
        StringAssert.StartsWith(displayCommand, $"eac3to.exe \"{selected.SourcePath}\" 1: ");

        var result = await adapter.RunAsync(request);
        Assert.AreEqual(EncodingJobState.Completed, result.State, result.Log);
        Assert.IsTrue(File.Exists(Path.Combine(outputDirectory, "EP2_T02_video.h265")));
        Assert.IsTrue(File.Exists(Path.Combine(outputDirectory, "EP2_T04_subtitle_chi.srt")));
    }

    [TestMethod]
    public async Task Eac3To_MkvWithoutEac3ToChapters_ProbesAndExportsChaptersViaFfprobe()
    {
        using var fixture = new BusinessExecutionSafetyTests.Fixture("mkv-demux-no-chapters");
        var mkvPath = Path.Combine(fixture.Root, "movie_with_chapters.mkv");
        await File.WriteAllTextAsync(mkvPath, "fake mkv");
        var outputDirectory = Path.Combine(fixture.Root, "movie_demux");
        var adapter = new Eac3ToBackendAdapter(fixture.Probes, fixture.Paths);

        var items = await adapter.ScanDiscAsync(mkvPath);
        Assert.AreEqual(1, items.Count);
        Assert.AreEqual(2, items[0].ChapterCount);

        var scanResult = await adapter.ScanPlaylistAsync(mkvPath, items[0]);
        Assert.AreEqual(4, scanResult.Tracks.Count);
        var chapterTrack = scanResult.Tracks.Single(static track => track.Kind == BluRayTrackKind.Chapters);
        Assert.AreEqual(BluRayDemuxSourceSupport.MkvChaptersDemuxToken, chapterTrack.DemuxToken);
        Assert.AreEqual("Chapters, 2 chapters", chapterTrack.Detail);

        var selections = scanResult.Tracks
            .Select(track => new BluRayTrackSelection(
                track,
                BluRayDemuxSourceSupport.ResolveTrackOutputPath(BluRayDemuxBackend.Eac3To, outputDirectory, items[0], track)))
            .ToList();
        var request = new BluRayDemuxRequest(
            Guid.NewGuid(),
            BluRayDemuxBackend.Eac3To,
            mkvPath,
            outputDirectory,
            Path.Combine(outputDirectory, items[0].Id),
            items[0],
            selections);

        var displayCommand = adapter.BuildDisplayCommand(request);
        StringAssert.Contains(displayCommand, "eac3to.exe");
        StringAssert.Contains(displayCommand, "ffprobe.exe -v error -show_chapters -of json");
        Assert.IsFalse(displayCommand.Contains("mkv-chapters:", StringComparison.Ordinal));

        var result = await adapter.RunAsync(request);
        Assert.AreEqual(EncodingJobState.Completed, result.State, result.Log);

        var chapterFile = Path.Combine(outputDirectory, "movie_with_chapters_T04_chapters.txt");
        Assert.IsTrue(File.Exists(chapterFile));
        var chapterText = await File.ReadAllTextAsync(chapterFile);
        StringAssert.Contains(chapterText, "CHAPTER01=00:00:00.000");
        StringAssert.Contains(chapterText, "CHAPTER01NAME=序幕");
        StringAssert.Contains(chapterText, "CHAPTER02=00:05:12.345");
        StringAssert.Contains(chapterText, "CHAPTER02NAME=第一章");
    }

    [TestMethod]
    public void Eac3ToDemuxPassState_NormalizesMultiPassProgressAndFormatsSummary()
    {
        var state = new Eac3ToBackendAdapter.Eac3ToDemuxPassState();

        Assert.AreEqual(0.5, state.ParseProgress("process: 50%")!.Value, 0.0001);
        Assert.AreEqual("eac3to 解复用中 50%", state.FormatSummary("eac3to 解复用中", 0.5, true));

        Assert.IsNull(state.ParseProgress("A 2nd pass will be necessary."));
        Assert.AreEqual(2, state.TotalPasses);
        Assert.AreEqual("Pass 1/2", state.PhaseLabel);

        Assert.IsNull(state.ParseProgress("Starting 2nd pass..."));
        Assert.AreEqual(2, state.CurrentPass);
        Assert.AreEqual(0.75, state.ParseProgress("process: 50%")!.Value, 0.0001);
        Assert.AreEqual("eac3to 解复用中 Pass 2/2 · 75%", state.FormatSummary("eac3to 解复用中", 0.75, true));
    }

    [TestMethod]
    public async Task Eac3To_DemuxRun_ReportsNonEmptyStartDetailAndCapsRunningProgressBeforeCompletion()
    {
        using var fixture = new BusinessExecutionSafetyTests.Fixture("mkv-demux-no-chapters");
        var mkvPath = Path.Combine(fixture.Root, "movie.mkv");
        await File.WriteAllTextAsync(mkvPath, "fake mkv");
        var outputDirectory = Path.Combine(fixture.Root, "movie_demux");
        var adapter = new Eac3ToBackendAdapter(fixture.Probes, fixture.Paths);

        var items = await adapter.ScanDiscAsync(mkvPath);
        var scanResult = await adapter.ScanPlaylistAsync(mkvPath, items[0]);
        var selections = scanResult.Tracks
            .Select(track => new BluRayTrackSelection(
                track,
                BluRayDemuxSourceSupport.ResolveTrackOutputPath(BluRayDemuxBackend.Eac3To, outputDirectory, items[0], track)))
            .ToList();
        var request = new BluRayDemuxRequest(
            Guid.NewGuid(),
            BluRayDemuxBackend.Eac3To,
            mkvPath,
            outputDirectory,
            Path.Combine(outputDirectory, items[0].Id),
            items[0],
            selections);
        var updates = new List<BluRayDemuxProgress>();

        var result = await adapter.RunAsync(request, new ProgressSink(updates.Add));

        Assert.AreEqual(EncodingJobState.Completed, result.State, result.Log);
        Assert.IsTrue(updates.Count >= 2);
        Assert.AreEqual("正在启动 eac3to 解复用...", updates[0].DetailLine);
        Assert.IsTrue(updates.Where(u => u.State == EncodingJobState.Running && u.ProgressFraction.HasValue)
            .All(u => u.ProgressFraction!.Value < 1.0), "Running demux progress should stay below 100% until finalization.");
        Assert.IsTrue(updates.Any(u => u.DetailLine == "正在提取 MKV 章节..."));
        Assert.AreEqual(1.0, updates[^1].ProgressFraction);
    }

    private sealed class ProgressSink(Action<BluRayDemuxProgress> report) : IProgress<BluRayDemuxProgress>
    {
        public void Report(BluRayDemuxProgress value) => report(value);
    }
}
