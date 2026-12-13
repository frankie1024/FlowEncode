using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class AutoCompressionOutputFinalizerTests
{
    private string _testRoot = string.Empty;

    [TestInitialize]
    public void SetUp()
    {
        _testRoot = Path.Combine(
            Path.GetTempPath(),
            "FlowEncodeAutoCompressionOutputFinalizerTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_testRoot);
    }

    [TestCleanup]
    public void TearDown()
    {
        if (!string.IsNullOrWhiteSpace(_testRoot) && Directory.Exists(_testRoot))
        {
            Directory.Delete(_testRoot, recursive: true);
        }
    }

    [TestMethod]
    public void TryFinalizeOutput_EmptyStagedFileCannotReplaceExistingOutput()
    {
        var staged = Path.Combine(_testRoot, "empty.mkv");
        var final = Path.Combine(_testRoot, "existing.mkv");
        File.WriteAllText(staged, "");
        File.WriteAllText(final, "existing media");
        Assert.IsFalse(AutoCompressionOutputFinalizer.TryFinalizeOutput(Guid.NewGuid(), staged, final,
            AppLanguage.English, null, out var detail));
        StringAssert.Contains(detail, "empty output");
        Assert.AreEqual("existing media", File.ReadAllText(final));
    }

    [TestMethod]
    public void TryFinalizeOutput_WhenStagedFileExists_MovesFileToFinalPath()
    {
        var jobId = Guid.NewGuid();
        var stagedDirectory = Path.Combine(_testRoot, ".flowencode-temp", "av1an", jobId.ToString("N"));
        var finalOutputPath = Path.Combine(_testRoot, "final.mkv");
        var stagedOutputPath = Path.Combine(stagedDirectory, "final.mkv");
        Directory.CreateDirectory(stagedDirectory);
        File.WriteAllText(stagedOutputPath, "encoded-data");

        var success = AutoCompressionOutputFinalizer.TryFinalizeOutput(
            jobId,
            stagedOutputPath,
            finalOutputPath,
            AppLanguage.English,
            writeDiagnostic: null,
            out var failureSummary);

        Assert.IsTrue(success);
        Assert.AreEqual(string.Empty, failureSummary);
        Assert.AreEqual("encoded-data", File.ReadAllText(finalOutputPath));
        Assert.IsFalse(File.Exists(stagedOutputPath));
    }

    [TestMethod]
    public void TryFinalizeOutput_WhenStagedFileIsMissing_ReturnsFailureAndDoesNotCreateFinalOutput()
    {
        var jobId = Guid.NewGuid();
        var stagedDirectory = Path.Combine(_testRoot, ".flowencode-temp", "av1an", jobId.ToString("N"));
        var finalOutputPath = Path.Combine(_testRoot, "missing.mkv");
        var stagedOutputPath = Path.Combine(stagedDirectory, "missing.mkv");
        Directory.CreateDirectory(stagedDirectory);

        var success = AutoCompressionOutputFinalizer.TryFinalizeOutput(
            jobId,
            stagedOutputPath,
            finalOutputPath,
            AppLanguage.English,
            writeDiagnostic: null,
            out var failureSummary);

        Assert.IsFalse(success);
        StringAssert.Contains(failureSummary, "did not produce the output file");
        StringAssert.Contains(failureSummary, finalOutputPath);
        Assert.IsFalse(File.Exists(finalOutputPath));
    }

    [TestMethod]
    public async Task TryFinalizeOutput_WhenStagedFileAppearsLate_StillFinalizesSuccessfully()
    {
        var jobId = Guid.NewGuid();
        var stagedDirectory = Path.Combine(_testRoot, ".flowencode-temp", "av1an", jobId.ToString("N"));
        var finalOutputPath = Path.Combine(_testRoot, "late.mkv");
        var stagedOutputPath = Path.Combine(stagedDirectory, "late.mkv");

        var writerTask = Task.Run(async () =>
        {
            await Task.Delay(300);
            Directory.CreateDirectory(stagedDirectory);
            File.WriteAllText(stagedOutputPath, "encoded-data");
        });

        var success = AutoCompressionOutputFinalizer.TryFinalizeOutput(
            jobId,
            stagedOutputPath,
            finalOutputPath,
            AppLanguage.English,
            writeDiagnostic: null,
            out var failureSummary);

        await writerTask;

        Assert.IsTrue(success);
        Assert.AreEqual(string.Empty, failureSummary);
        Assert.AreEqual("encoded-data", File.ReadAllText(finalOutputPath));
        Assert.IsFalse(File.Exists(stagedOutputPath));
    }

    [TestMethod]
    public void TryFinalizeOutput_WhenCancelledWhileWaitingForStagedFile_ThrowsPromptly()
    {
        var jobId = Guid.NewGuid();
        var stagedOutputPath = Path.Combine(_testRoot, ".flowencode-temp", "av1an", jobId.ToString("N"), "missing.mkv");
        var finalOutputPath = Path.Combine(_testRoot, "missing.mkv");
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));
        var startedAt = System.Diagnostics.Stopwatch.StartNew();

        Assert.ThrowsExactly<OperationCanceledException>(() =>
            AutoCompressionOutputFinalizer.TryFinalizeOutput(
                jobId,
                stagedOutputPath,
                finalOutputPath,
                AppLanguage.English,
                writeDiagnostic: null,
                out _,
                overwrite: true,
                cancellationToken: cancellation.Token));

        Assert.IsTrue(startedAt.Elapsed < TimeSpan.FromSeconds(3), $"Wait took {startedAt.Elapsed}.");
    }

    [TestMethod]
    public void TryFinalizeOutput_WhenOverwriteDisabledAndDestinationExists_PreservesExistingAndRecoversStagedFile()
    {
        var jobId = Guid.NewGuid();
        var stagedDirectory = Path.Combine(_testRoot, ".flowencode-temp", "av1an", jobId.ToString("N"));
        var finalOutputPath = Path.Combine(_testRoot, "existing.mkv");
        var stagedOutputPath = Path.Combine(stagedDirectory, "existing.mkv");
        Directory.CreateDirectory(stagedDirectory);
        File.WriteAllText(stagedOutputPath, "new-encoded-data");
        File.WriteAllText(finalOutputPath, "original-user-data");

        var success = AutoCompressionOutputFinalizer.TryFinalizeOutput(
            jobId,
            stagedOutputPath,
            finalOutputPath,
            AppLanguage.English,
            writeDiagnostic: null,
            out var failureSummary,
            overwrite: false);

        Assert.IsFalse(success);
        Assert.AreEqual("original-user-data", File.ReadAllText(finalOutputPath));
        var recoveredPath = Path.Combine(_testRoot, $"existing.{jobId:N}.recovered.mkv");
        Assert.IsTrue(File.Exists(recoveredPath));
        Assert.AreEqual("new-encoded-data", File.ReadAllText(recoveredPath));
        StringAssert.Contains(failureSummary, recoveredPath);
    }
}
