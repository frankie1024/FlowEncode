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

    private static readonly string TestOutputRoot = Path.Combine(
        Path.GetTempPath(),
        "FlowEncodeAudioTests");

    private static CliAudioProcessingRunner CreateRunner() =>
        new(new StubToolProbeService(), new StubSettingsService());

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

    private sealed class StubSettingsService : IAppSettingsService
    {
        public AppSettings Load() => AppSettings.Default with { Language = AppLanguage.English };

        public void Save(AppSettings settings)
        {
        }
    }
}
