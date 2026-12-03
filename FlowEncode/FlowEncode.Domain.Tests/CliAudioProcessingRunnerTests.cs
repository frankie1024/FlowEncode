using FlowEncode.Application;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class CliAudioProcessingRunnerTests
{
    [TestMethod]
    public void BuildDisplayCommand_WhenOpusUsesDefaultPipeline_UsesOpusencPipe()
    {
        var runner = CreateRunner();
        var request = CreateRequest(useOpusMappingFamily1: false);

        var command = runner.BuildDisplayCommand(request);

        StringAssert.Contains(command, "ffmpeg.exe");
        StringAssert.Contains(command, "opusenc.exe");
        StringAssert.Contains(command, "-f wav pipe:1 |");
        Assert.IsFalse(command.Contains("--quiet", StringComparison.Ordinal));
        Assert.IsFalse(command.Contains("-loglevel error", StringComparison.Ordinal));
        Assert.IsFalse(command.Contains("-mapping_family 1", StringComparison.Ordinal));
    }

    [TestMethod]
    public void BuildDisplayCommand_WhenOpusMappingFamilyIsEnabled_UsesFfmpegLibopus()
    {
        var runner = CreateRunner();
        var request = CreateRequest(useOpusMappingFamily1: true, channelLayout: "5.1", channelCount: 6);

        var command = runner.BuildDisplayCommand(request);

        StringAssert.Contains(command, "ffmpeg.exe");
        StringAssert.Contains(command, "-c:a libopus");
        StringAssert.Contains(command, "-mapping_family 1");
        Assert.IsFalse(command.Contains("-loglevel error", StringComparison.Ordinal));
        Assert.IsFalse(command.Contains("opusenc.exe", StringComparison.Ordinal));
    }

    [TestMethod]
    public void BuildDisplayCommand_WhenOpusMappingFamilyIsEnabledForSideSurround_NormalizesLayout()
    {
        var runner = CreateRunner();
        var request = CreateRequest(useOpusMappingFamily1: true, channelLayout: "5.1(side)", channelCount: 6);

        var command = runner.BuildDisplayCommand(request);

        StringAssert.Contains(command, "-filter:a");
        StringAssert.Contains(command, "channelmap=map=FL-FL|FR-FR|FC-FC|LFE-LFE|SL-BL|SR-BR:channel_layout=5.1");
        StringAssert.Contains(command, "-mapping_family 1");
        Assert.IsFalse(command.Contains("opusenc.exe", StringComparison.Ordinal));
    }

    [TestMethod]
    public void BuildDisplayCommand_WhenOpusMappingFamilyIsEnabledForUnsupportedLayout_FallsBackToOpusencPipe()
    {
        var runner = CreateRunner();
        var request = CreateRequest(useOpusMappingFamily1: true, channelLayout: "4.0", channelCount: 4);

        var command = runner.BuildDisplayCommand(request);

        StringAssert.Contains(command, "opusenc.exe");
        StringAssert.Contains(command, "-f wav pipe:1 |");
        Assert.IsFalse(command.Contains("-mapping_family 1", StringComparison.Ordinal));
    }

    [TestMethod]
    public void BuildDisplayCommand_WhenDdpRequested_IncludesNoPromptFlag()
    {
        var runner = CreateRunner();
        var request = CreateDdpRequest(
            sourcePath: @"D:\audio\input.wav",
            outputDirectory: @"D:\audio\ddp-out");

        var command = runner.BuildDisplayCommand(request);

        StringAssert.Contains(command, "deew.exe");
        StringAssert.Contains(command, "-np");
        StringAssert.Contains(command, "-o");
    }

    [TestMethod]
    public void CreateOpusPipelineStartInfos_WhenPathsContainChinese_UsesDirectProcessArguments()
    {
        var request = CreateRequest(
            useOpusMappingFamily1: false,
            sourcePath: @"Z:\cmct发布\audio\2-中影公映国配-zh.dts",
            outputPath: @"Z:\cmct发布\audio\2-中影公映国配-zh.opus");

        var startInfos = CliAudioProcessingRunner.CreateOpusPipelineStartInfos(
            request,
            @"C:\工具\ffmpeg.exe",
            @"C:\工具\opusenc.exe",
            @"C:\临时目录\progress.log");

        Assert.AreEqual(@"C:\工具\ffmpeg.exe", startInfos.FfmpegStartInfo.FileName);
        Assert.AreEqual(@"C:\工具\opusenc.exe", startInfos.OpusEncoderStartInfo.FileName);
        CollectionAssert.Contains(startInfos.FfmpegStartInfo.ArgumentList, request.SourcePath);
        CollectionAssert.Contains(startInfos.FfmpegStartInfo.ArgumentList, @"C:\临时目录\progress.log");
        CollectionAssert.Contains(startInfos.OpusEncoderStartInfo.ArgumentList, "--ignorelength");
        CollectionAssert.Contains(startInfos.OpusEncoderStartInfo.ArgumentList, request.OutputPath);
        Assert.AreEqual(string.Empty, startInfos.FfmpegStartInfo.Arguments);
        Assert.AreEqual(string.Empty, startInfos.OpusEncoderStartInfo.Arguments);
    }

    [TestMethod]
    public void CreateRunPlan_WhenOpusRequested_StagesOutputUntilSuccess()
    {
        var request = CreateRequest(
            useOpusMappingFamily1: false,
            outputPath: Path.Combine(TestOutputRoot, "输出 文件.opus"));

        var runPlan = CliAudioProcessingRunner.CreateRunPlan(request);

        Assert.AreEqual(request.OutputPath, runPlan.DisplayRequest.OutputPath);
        Assert.AreNotEqual(request.OutputPath, runPlan.ExecutionRequest.OutputPath);
        Assert.AreEqual(runPlan.ExecutionRequest.OutputPath, runPlan.StagedOutputPath);
        Assert.IsFalse(string.IsNullOrWhiteSpace(runPlan.StagingDirectory));
        StringAssert.Contains(runPlan.ExecutionRequest.OutputPath, ".staging.tmp.opus");
        StringAssert.Contains(runPlan.ExecutionRequest.OutputPath, ".flowencode-temp");
    }

    [TestMethod]
    public void CreateRunPlan_WhenEac3ToRequested_StagesOutputFile()
    {
        var request = new AudioProcessingRequest(
            Guid.NewGuid(),
            @"D:\audio\input.thd",
            Path.Combine(TestOutputRoot, "movie.flac"),
            AudioProcessingMode.Eac3To,
            AudioEac3ToOutputFormat.Flac,
            [],
            null,
            null,
            null,
            null,
            false);

        var runPlan = CliAudioProcessingRunner.CreateRunPlan(request);

        Assert.AreEqual(request.OutputPath, runPlan.DisplayRequest.OutputPath);
        Assert.AreNotEqual(request.OutputPath, runPlan.ExecutionRequest.OutputPath);
        Assert.AreEqual(runPlan.ExecutionRequest.OutputPath, runPlan.StagedOutputPath);
        Assert.IsFalse(string.IsNullOrWhiteSpace(runPlan.StagingDirectory));
        StringAssert.Contains(runPlan.ExecutionRequest.OutputPath, ".flowencode-temp");
        StringAssert.Contains(runPlan.ExecutionRequest.OutputPath, ".staging.tmp.flac");
    }

    [TestMethod]
    public void CreateRunPlan_WhenDdpRequested_StagesOutputDirectory()
    {
        var request = CreateDdpRequest(
            sourcePath: @"D:\audio\input.wav",
            outputDirectory: Path.Combine(TestOutputRoot, "ddp-out"));

        var runPlan = CliAudioProcessingRunner.CreateRunPlan(request);

        Assert.AreEqual(request.OutputPath, runPlan.DisplayRequest.OutputPath);
        Assert.AreNotEqual(request.OutputPath, runPlan.ExecutionRequest.OutputPath);
        Assert.IsNull(runPlan.StagedOutputPath);
        Assert.AreEqual(runPlan.ExecutionRequest.OutputPath, runPlan.StagingDirectory);
        StringAssert.Contains(runPlan.ExecutionRequest.OutputPath, ".flowencode-temp");
        Assert.IsFalse(
            runPlan.ExecutionRequest.OutputPath.StartsWith(
                request.OutputPath + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase),
            "DDP staging should not be created inside the final output directory.");
    }

    [TestMethod]
    public void TryBuildDdpSemanticFailureDetailForTesting_WithPcmChannelFailure_ReturnsDetail()
    {
        const string log = """
pcm_to_ddp: Check input and downmix config. Resulting output channels: 8 is not
allowed. Valid value(s): 1,2,6.
pcm_to_ddp: Check input and downmix config. Resulting output channels: 8 is not
allowed. Valid value(s): 1,2,6.
""";

        var detail = CliAudioProcessingRunner.TryBuildDdpSemanticFailureDetailForTesting(log);

        Assert.IsFalse(string.IsNullOrWhiteSpace(detail));
        StringAssert.Contains(detail!, "pcm_to_ddp:");
        StringAssert.Contains(detail, "Resulting output channels: 8 is not allowed");
        Assert.AreEqual(1, CountOccurrences(detail, "pcm_to_ddp:"));
    }

    [TestMethod]
    public void TryBuildDdpSemanticFailureDetailForTesting_WithNeutralWarning_ReturnsNull()
    {
        const string log = "Dolby Encoding Engine Wrapper started.";

        var detail = CliAudioProcessingRunner.TryBuildDdpSemanticFailureDetailForTesting(log);

        Assert.IsNull(detail);
    }

    [TestMethod]
    public void DescribeDdpInputChannelFailure_WithBackendRejection_ExplainsEightChannelRequirement()
    {
        var request = CreateDdpRequest(@"D:\audio\track 7.1.dts", @"D:\audio\out") with
        {
            SourceChannelCount = 7,
            SourceChannelLayout = "6.1"
        };

        var detail = CliAudioProcessingRunner.DescribeDdpInputChannelFailure(request,
            "ERROR: number of input channels can only be 1, 2, 6 or 8.", AppLanguage.Chinese);

        Assert.IsNotNull(detail);
        StringAssert.Contains(detail, "7 声道");
        StringAssert.Contains(detail, "6.1");
        StringAssert.Contains(detail, "7.1 应为 8 声道");
    }

    [TestMethod]
    public void DescribeDdpInputChannelFailure_WithDifferentProbeResult_IdentifiesBackendProbeRejection()
    {
        var request = CreateDdpRequest(@"D:\audio\track.dts", @"D:\audio\out") with
        {
            SourceChannelCount = 8,
            SourceChannelLayout = "7.1"
        };
        var detail = CliAudioProcessingRunner.DescribeDdpInputChannelFailure(request,
            "ERROR: number of input channels can only be 1, 2, 6 or 8.", AppLanguage.English);

        Assert.IsNotNull(detail);
        StringAssert.Contains(detail, "8 channels");
        StringAssert.Contains(detail, "ffprobe configured in deew");
    }

    [TestMethod]
    public void DescribeDdpInputChannelFailure_WithUnrelatedError_DoesNotMisdiagnose()
    {
        var request = CreateDdpRequest(@"D:\audio\track.dts", @"D:\audio\out");
        Assert.IsNull(CliAudioProcessingRunner.DescribeDdpInputChannelFailure(request,
            "ERROR: file not found", AppLanguage.English));
        Assert.IsNull(CliAudioProcessingRunner.DescribeDdpInputChannelFailure(
            request with { Mode = AudioProcessingMode.Opus },
            "number of input channels can only be 1, 2, 6 or 8", AppLanguage.English));
    }

    [TestMethod]
    public void ParseOpusProgressForTesting_WithOutTimeAndDuration_ParsesPercent()
    {
        var parsed = CliAudioProcessingRunner.ParseOpusProgressForTesting("out_time=00:01:00.000000", 120d);

        Assert.IsNotNull(parsed);
        Assert.AreEqual(0.5, parsed.Value, 0.000001);
    }

    [TestMethod]
    public void ParseOpusProgressForTesting_WithOutTimeUsAndDuration_ParsesPercent()
    {
        var parsed = CliAudioProcessingRunner.ParseOpusProgressForTesting("out_time_us=30000000", 120d);

        Assert.IsNotNull(parsed);
        Assert.AreEqual(0.25, parsed.Value, 0.000001);
    }

    [TestMethod]
    public void ParseOpusProgressForTesting_WithoutDuration_ReturnsNull()
    {
        var parsed = CliAudioProcessingRunner.ParseOpusProgressForTesting("out_time=00:01:00.000000", null);

        Assert.IsNull(parsed);
    }

    [TestMethod]
    public async Task RunProcessWithProgressForTestingAsync_OpusWithoutDuration_ReportsStartingDetailAndElapsedTimeAndSpeed()
    {
        var runner = CreateRunner(AppLanguage.Chinese);
        var request = CreateRequest(
            useOpusMappingFamily1: true,
            channelCount: 8,
            channelLayout: "7.1",
            sourceDurationSeconds: null);
        var updates = new List<AudioProcessingProgress>();
        var progress = new InlineProgress(updates.Add);

        var result = await runner.RunProcessWithProgressForTestingAsync(
            request,
            progress,
            async (handleLine, _) =>
            {
                handleLine("Input #0, truehd, from 'movie.thd':");
                await Task.Delay(800);
                handleLine("out_time=00:01:23.000000");
                await Task.Delay(800);
                handleLine("speed=42.5x");
                return 0;
            });

        Assert.AreEqual(EncodingJobState.Completed, result.State);
        Assert.IsTrue(updates.Count >= 4, $"Expected at least 4 updates, got {updates.Count}.");
        Assert.AreEqual("Opus 转换已启动", updates[0].Summary);
        Assert.AreEqual("正在启动 Opus 编码...", updates[0].DetailLine);

        var elapsedUpdate = updates.FirstOrDefault(u => u.DetailLine == "process: 00:01:23");
        Assert.IsNotNull(elapsedUpdate, "Expected elapsed time update when duration is unavailable.");
        Assert.IsNull(elapsedUpdate.ProgressFraction);
        Assert.AreEqual("Opus 转换中 00:01:23", elapsedUpdate.Summary);

        var speedUpdate = updates.FirstOrDefault(u => u.Telemetry?.SpeedMultiplier is > 40 && u.DetailLine == "process: 00:01:23 (42.5x)");
        Assert.IsNotNull(speedUpdate, "Expected speed telemetry update not to be dropped when normalized line is empty.");
        Assert.AreEqual("Opus 转换中 00:01:23 (42.5x)", speedUpdate.Summary);

        StringAssert.Contains(result.Log, "Input #0, truehd, from 'movie.thd':");
        Assert.IsFalse(result.Log.Contains("process: 00:01:23", StringComparison.Ordinal));
    }

    [TestMethod]
    public async Task RunProcessWithProgressForTestingAsync_OpusWithDuration_ReportsPercentProgress()
    {
        var runner = CreateRunner(AppLanguage.English);
        var request = CreateRequest(
            useOpusMappingFamily1: true,
            channelCount: 8,
            channelLayout: "7.1",
            sourceDurationSeconds: 120d);
        var updates = new List<AudioProcessingProgress>();
        var progress = new InlineProgress(updates.Add);

        var result = await runner.RunProcessWithProgressForTestingAsync(
            request,
            progress,
            (handleLine, _) =>
            {
                handleLine("out_time=00:01:00.000000");
                return Task.FromResult(0);
            });

        Assert.AreEqual(EncodingJobState.Completed, result.State);
        Assert.AreEqual("Starting Opus encoding...", updates[0].DetailLine);
        var percentUpdate = updates.FirstOrDefault(u => u.ProgressFraction is >= 0.49 and <= 0.51);
        Assert.IsNotNull(percentUpdate);
        Assert.AreEqual("process: 50%", percentUpdate.DetailLine);
        Assert.AreEqual("Opus 50%", percentUpdate.Summary);
    }

    [TestMethod]
    public async Task EstimateDurationFromPacketsCoreAsync_WhenFirstPacketDurationMissing_SkipsFullPacketCount()
    {
        var packetCountCalled = false;

        var duration = await FfprobeAudioSourceInfoService.EstimateDurationFromPacketsCoreAsync(
            _ => Task.FromResult<double?>(null),
            _ =>
            {
                packetCountCalled = true;
                return Task.FromResult<long?>(1000);
            },
            CancellationToken.None);

        Assert.IsNull(duration);
        Assert.IsFalse(packetCountCalled);
    }

    [TestMethod]
    public async Task RunDeduplicatedProbeAsync_SharesInFlightProbeAndSurvivesSingleWaiterCancellation()
    {
        FfprobeAudioSourceInfoService.InvalidateCache();
        var cacheKey = $"test-single-flight-{Guid.NewGuid():N}";
        var invocations = 0;
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<AudioSourceInfo?>(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<AudioSourceInfo?> ProbeFactory(CancellationToken ct)
        {
            Interlocked.Increment(ref invocations);
            started.TrySetResult();
            using var _ = ct.Register(() => release.TrySetCanceled(ct));
            return await release.Task;
        }

        using var firstCts = new CancellationTokenSource();
        var firstTask = FfprobeAudioSourceInfoService.RunDeduplicatedProbeAsync(cacheKey, ProbeFactory, firstCts.Token);
        await started.Task;

        var secondTask = FfprobeAudioSourceInfoService.RunDeduplicatedProbeAsync(cacheKey, ProbeFactory, CancellationToken.None);
        firstCts.Cancel();
        await Assert.ThrowsAsync<OperationCanceledException>(() => firstTask);

        var expected = new AudioSourceInfo("truehd", string.Empty, 8, "7.1", 48000, 24, 3600d);
        release.TrySetResult(expected);

        var secondResult = await secondTask;
        Assert.AreEqual(1, invocations);
        Assert.AreEqual(expected, secondResult);

        var cachedResult = await FfprobeAudioSourceInfoService.RunDeduplicatedProbeAsync(
            cacheKey,
            _ =>
            {
                Interlocked.Increment(ref invocations);
                return Task.FromResult<AudioSourceInfo?>(null);
            },
            CancellationToken.None);
        Assert.AreEqual(1, invocations);
        Assert.AreEqual(expected, cachedResult);
    }

    [TestMethod]
    public async Task RunDeduplicatedProbeAsync_WhenAllWaitersCancel_CancelsFactoryAndDoesNotCache()
    {
        FfprobeAudioSourceInfoService.InvalidateCache();
        var cacheKey = $"test-cancel-all-{Guid.NewGuid():N}";
        var invocations = 0;
        var factoryCancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        using var cts = new CancellationTokenSource();
        var firstTask = FfprobeAudioSourceInfoService.RunDeduplicatedProbeAsync(
            cacheKey,
            async ct =>
            {
                Interlocked.Increment(ref invocations);
                started.TrySetResult();
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                }
                catch (OperationCanceledException)
                {
                    factoryCancelled.TrySetResult();
                    throw;
                }

                return null;
            },
            cts.Token);

        await started.Task;
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => firstTask);
        await factoryCancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var expected = new AudioSourceInfo("truehd", string.Empty, 8, "7.1", 48000, 24, 1800d);
        var retryResult = await FfprobeAudioSourceInfoService.RunDeduplicatedProbeAsync(
            cacheKey,
            _ =>
            {
                Interlocked.Increment(ref invocations);
                return Task.FromResult<AudioSourceInfo?>(expected);
            },
            CancellationToken.None);

        Assert.AreEqual(2, invocations);
        Assert.AreEqual(expected, retryResult);
    }

    [TestMethod]
    public async Task RunOpusAsync_LibOpusWithoutDuration_ReportsPreparationStagesAndLiveProgress()
    {
        FfprobeAudioSourceInfoService.InvalidateCache();
        using var fixture = new BusinessExecutionSafetyTests.Fixture("opus-libopus-noduration");
        File.Copy(Path.Combine(fixture.Root, "FlowEncode.ToolStub.exe"), Path.Combine(fixture.Root, "ffmpeg.exe"));
        var source = Path.Combine(fixture.Root, "movie.thd");
        await File.WriteAllTextAsync(source, "truehd");
        var output = Path.Combine(fixture.Root, "out", "movie.opus");
        var request = new AudioProcessingRequest(
            Guid.NewGuid(),
            source,
            output,
            AudioProcessingMode.Opus,
            null,
            [],
            null,
            8,
            "7.1",
            510,
            true);
        var updates = new List<AudioProcessingProgress>();
        var runner = new CliAudioProcessingRunner(fixture.Probes, new StubSettingsService(AppLanguage.Chinese));

        var result = await runner.RunAsync(request, new InlineProgress(updates.Add));

        Assert.AreEqual(EncodingJobState.Completed, result.State, result.Log);
        Assert.IsTrue(File.Exists(output));

        var summaries = updates.Select(u => u.Summary).ToList();
        var details = updates.Select(u => u.DetailLine).ToList();
        Assert.IsTrue(summaries.Contains("正在检查 FFmpeg 与 FFprobe..."), string.Join(" | ", summaries));
        Assert.IsTrue(summaries.Contains("正在估算音频时长以显示进度..."), string.Join(" | ", summaries));
        Assert.IsTrue(details.Contains("未获取到源音频时长，将继续编码并显示已处理时长与速度。"), string.Join(" | ", details));
        Assert.IsTrue(details.Contains("正在启动 Opus 编码..."), string.Join(" | ", details));
        Assert.IsTrue(details.Any(d => d.StartsWith("process: 00:00:", StringComparison.Ordinal)), string.Join(" | ", details));

        var ffprobeCalls = await File.ReadAllTextAsync(Path.Combine(fixture.Root, "ffprobe-calls.log"));
        Assert.IsFalse(ffprobeCalls.Contains("-count_packets", StringComparison.Ordinal),
            "Should skip -count_packets full scan when first packet has no duration_time.");
    }

    [TestMethod]
    public async Task RunProcessWithProgressForTestingAsync_Eac3ToAnalyzeAndProcess_ReportsStartingDetailAndAnalyzeSummary()
    {
        var runner = CreateRunner(AppLanguage.Chinese);
        var request = new AudioProcessingRequest(
            Guid.NewGuid(),
            @"D:\audio\input.thd",
            Path.Combine(TestOutputRoot, "eac3to_out.flac"),
            AudioProcessingMode.Eac3To,
            AudioEac3ToOutputFormat.Flac,
            [],
            null,
            null,
            null,
            null,
            false);
        var updates = new List<AudioProcessingProgress>();
        var progress = new InlineProgress(updates.Add);

        var result = await runner.RunProcessWithProgressForTestingAsync(
            request,
            progress,
            (handleLine, _) =>
            {
                handleLine("TrueHD, 7.1 channels, 48kHz");
                handleLine("analyze: 25%");
                handleLine("process: 50%");
                handleLine("Done.");
                return Task.FromResult(0);
            });

        Assert.AreEqual(EncodingJobState.Completed, result.State);
        Assert.AreEqual("eac3to 转换已启动", updates[0].Summary);
        Assert.AreEqual("正在启动 eac3to 处理...", updates[0].DetailLine);

        var analyzeUpdate = updates.FirstOrDefault(u => u.DetailLine == "analyze: 25%");
        Assert.IsNotNull(analyzeUpdate, "Expected analyze progress line to be reported immediately.");
        Assert.IsNull(analyzeUpdate.ProgressFraction);
        Assert.AreEqual("eac3to 分析中 25%", analyzeUpdate.Summary);

        var processUpdate = updates.FirstOrDefault(u => u.ProgressFraction is >= 0.49 and <= 0.51);
        Assert.IsNotNull(processUpdate);
        Assert.AreEqual("eac3to 转换中 50%", processUpdate.Summary);

        Assert.IsFalse(result.Log.Contains("analyze: 25%", StringComparison.Ordinal));
        Assert.IsFalse(result.Log.Contains("process: 50%", StringComparison.Ordinal));
        StringAssert.Contains(result.Log, "Done.");
    }

    [TestMethod]
    public async Task RunDdpAsync_ReportsPreparationStagesAndLogSnapshotBeforeProcessLaunch()
    {
        using var fixture = new Deew5ExecutionTests.Fixture(["dee_ddp_encoder"]);
        var updates = new List<AudioProcessingProgress>();
        var request = fixture.Request(new(PipeMode: "always"), scenario: "piped-progress", channels: 6);
        var runner = new CliAudioProcessingRunner(fixture.Probes, new StubSettingsService(AppLanguage.Chinese));

        var result = await runner.RunAsync(request, new InlineProgress(updates.Add));

        Assert.AreEqual(EncodingJobState.Completed, result.State, result.Log);
        var summaries = updates.Select(u => u.Summary).ToList();
        Assert.IsTrue(summaries.Contains("正在检查 deew、FFmpeg 与 FFprobe..."), string.Join(" | ", summaries));
        Assert.IsTrue(summaries.Contains("正在探测源音频轨道..."), string.Join(" | ", summaries));
        Assert.IsTrue(summaries.Contains("正在校验 deew 配置与 DEE 组件..."), string.Join(" | ", summaries));
        Assert.IsTrue(updates[0].LogSnapshot?.Contains("正在检查 deew、FFmpeg 与 FFprobe...", StringComparison.Ordinal) == true);
        Assert.IsTrue(summaries.Any(s => s.StartsWith("deew:", StringComparison.Ordinal)), string.Join(" | ", summaries));
    }

    private static readonly string TestOutputRoot = Path.Combine(
        Path.GetTempPath(),
        "FlowEncodeAudioTests");

    private static CliAudioProcessingRunner CreateRunner(AppLanguage language = AppLanguage.English) =>
        new(new StubToolProbeService(), new StubSettingsService(language));

    private static AudioProcessingRequest CreateRequest(
        bool useOpusMappingFamily1,
        string sourcePath = @"D:\audio\input.thd",
        string outputPath = @"D:\audio\output.opus",
        int? channelCount = 6,
        string? channelLayout = "5.1",
        double? sourceDurationSeconds = 120d)
    {
        return new AudioProcessingRequest(
            Guid.NewGuid(),
            sourcePath,
            outputPath,
            AudioProcessingMode.Opus,
            null,
            [],
            sourceDurationSeconds,
            channelCount,
            channelLayout,
            384,
            useOpusMappingFamily1);
    }

    private static AudioProcessingRequest CreateDdpRequest(
        string sourcePath,
        string outputDirectory)
    {
        return new AudioProcessingRequest(
            Guid.NewGuid(),
            sourcePath,
            outputDirectory,
            AudioProcessingMode.Ddp,
            null,
            [],
            1d,
            2,
            "stereo",
            null,
            false);
    }

    private static int CountOccurrences(string text, string value)
    {
        var count = 0;
        var startIndex = 0;

        while ((startIndex = text.IndexOf(value, startIndex, StringComparison.OrdinalIgnoreCase)) >= 0)
        {
            count++;
            startIndex += value.Length;
        }

        return count;
    }

    private sealed class StubToolProbeService : IToolProbeService
    {
        public Task<IReadOnlyList<ToolProbeResult>> ProbeAllAsync(CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public Task<ToolProbeResult> ProbeAsync(RegisteredToolKind kind, CancellationToken cancellationToken = default)
        {
            throw new NotSupportedException();
        }

        public void InvalidateCache()
        {
        }
    }

    private sealed class StubSettingsService(AppLanguage language = AppLanguage.English) : IAppSettingsService
    {
        public AppSettings Load() => AppSettings.Default with { Language = language };

        public void Save(AppSettings settings)
        {
        }
    }

    private sealed class InlineProgress(Action<AudioProcessingProgress> report) : IProgress<AudioProcessingProgress>
    {
        public void Report(AudioProcessingProgress value) => report(value);
    }
}
