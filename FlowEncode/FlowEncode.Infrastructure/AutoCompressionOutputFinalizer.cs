using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

internal static class AutoCompressionOutputFinalizer
{
    private static readonly TimeSpan StagedOutputWaitTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StagedOutputPollInterval = TimeSpan.FromMilliseconds(250);

    public static bool TryFinalizeOutput(
        Guid jobId,
        string stagedOutputPath,
        string finalOutputPath,
        AppLanguage language,
        Action<string>? writeDiagnostic,
        out string failureSummary,
        bool overwrite = true,
        CancellationToken cancellationToken = default)
    {
        failureSummary = string.Empty;

        if (!WaitForStagedOutput(stagedOutputPath, cancellationToken))
        {
            failureSummary = BuildFailureSummary(language, finalOutputPath);
            writeDiagnostic?.Invoke(
                $"Auto compression finished without producing final output '{finalOutputPath}'. Staged path: '{stagedOutputPath}'.");
            return false;
        }

        cancellationToken.ThrowIfCancellationRequested();

        if (new FileInfo(stagedOutputPath).Length == 0)
        {
            failureSummary = $"Auto encode produced an empty output file / 自动压制生成了空文件：{finalOutputPath}";
            return false;
        }

        var failure = ExecutionOutputStaging.FinalizeFileOrPreserve(stagedOutputPath, finalOutputPath, jobId, overwrite, writeDiagnostic);
        if (failure is not null)
        {
            failureSummary = BuildFailureSummary(language, finalOutputPath, failure.Exception) + failure.DescribePreservedOutput(language);
            return false;
        }

        if (File.Exists(finalOutputPath))
        {
            return true;
        }

        failureSummary = BuildFailureSummary(language, finalOutputPath);
        writeDiagnostic?.Invoke(
            $"Auto compression finished without producing final output '{finalOutputPath}'. Staged path: '{stagedOutputPath}'.");
        return false;
    }

    private static bool WaitForStagedOutput(string stagedOutputPath, CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow + StagedOutputWaitTimeout;

        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (File.Exists(stagedOutputPath))
            {
                return true;
            }

            var remaining = deadline - DateTimeOffset.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                return File.Exists(stagedOutputPath);
            }

            var delay = remaining < StagedOutputPollInterval ? remaining : StagedOutputPollInterval;
            if (cancellationToken.WaitHandle.WaitOne(delay))
            {
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
    }

    private static string BuildFailureSummary(
        AppLanguage language,
        string finalOutputPath,
        Exception? exception = null)
    {
        var missingOutput = exception is FileNotFoundException
            || exception?.InnerException is FileNotFoundException
            || exception is null;
        var baseMessage = missingOutput
            ? T(
                language,
                $"Auto encode finished but did not produce the output file: {finalOutputPath}",
                $"自动压制已结束，但未生成输出文件：{finalOutputPath}")
            : T(
                language,
                $"Auto encode finished but could not finalize the output file: {finalOutputPath}",
                $"自动压制已结束，但无法完成输出文件落盘：{finalOutputPath}");

        return string.IsNullOrWhiteSpace(exception?.Message)
            ? baseMessage
            : $"{baseMessage} ({exception.Message})";
    }

    private static string T(AppLanguage language, string en, string zh) =>
        language == AppLanguage.English ? en : zh;
}
