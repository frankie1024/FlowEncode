using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

public sealed partial class CliAudioProcessingRunner
{
    private readonly ConcurrentDictionary<Guid, byte> _abortedDeew = new();

    private async Task<AudioProcessingResult> RunDdpAsync(AudioProcessingRequest request,
        IProgress<AudioProcessingProgress>? progress, CancellationToken token)
    {
        var language = GetLanguage();
        var warnings = new List<string>();
        var options = DeewArguments.Normalize(request.Deew, warnings);
        AudioSourceSupport.ValidateDeewInput(request.SourcePath, options);
        var log = new StringBuilder();
        var pendingLog = new StringBuilder();
        var gate = new object();
        double? currentFraction = null;
        var currentStage = "starting";
        string? currentStatus = null;
        var hasStageEvent = false;
        double? currentDb = null;
        var currentDbSource = DeewDbSource.Unknown;
        DeewEventsReader? reader = null;
        AudioProcessingTelemetry? currentTelemetry = null;
        var progressPending = true;
        var logDirty = true;
        void Log(string line)
        {
            lock (gate)
            {
                log.AppendLine(line);
                pendingLog.AppendLine(line);
                logDirty = true;
                progressPending = true;
            }
        }
        void PublishProgress()
        {
            AudioProcessingProgress? update;
            lock (gate)
            {
                var remaining = reader?.Remaining;
                AudioProcessingTelemetry? telemetry = currentDb.HasValue || remaining.HasValue || reader?.LoudnessMetrics is not null
                    ? new(null, null, remaining, null, currentDb, currentDbSource, reader?.LoudnessMetrics)
                    : null;
                if (telemetry != currentTelemetry)
                {
                    currentTelemetry = telemetry;
                    progressPending = true;
                }
                if (!progressPending) return;
                progressPending = false;
                var detail = pendingLog.ToString().TrimEnd();
                pendingLog.Clear();
                var logSnapshot = logDirty ? log.ToString() : null;
                logDirty = false;
                update = new(request.JobId, EncodingJobState.Running, currentFraction,
                    currentStatus ?? ("deew: " + currentStage), detail, currentTelemetry, hasStageEvent ? currentStage : null, logSnapshot);
            }

            progress?.Report(update);
        }
        void ReportPreparation(string en, string zh)
        {
            var message = T(language, en, zh);
            lock (gate)
            {
                currentStatus = message;
                log.AppendLine(message);
                pendingLog.AppendLine(message);
                logDirty = true;
                progressPending = true;
            }
            PublishProgress();
        }

        ReportPreparation("Checking deew, FFmpeg and FFprobe...", "正在检查 deew、FFmpeg 与 FFprobe...");
        var deew = await ResolveToolPathAsync(RegisteredToolKind.Deew, token);
        var ffmpeg = await ResolveToolPathAsync(RegisteredToolKind.Ffmpeg, token);
        var ffprobe = await ResolveToolPathAsync(RegisteredToolKind.Ffprobe, token);
        // Version validation precedes config initialization: never ask legacy deew to generate a config.
        var version = await DeewToolchain.ProbeAsync(DeewToolchain.StartInfo(deew, ffmpeg, ffprobe), "--version", token);
        var deewLine = version.Split('\n').FirstOrDefault(l => l.TrimStart().StartsWith("deew ", StringComparison.OrdinalIgnoreCase)) ?? "";
        if (!DeewToolchain.IsSupportedVersion(deewLine)) throw new InvalidOperationException($"FlowEncode requires deew >={DeewArguments.MinimumVersion}. Upgrade the portable deew executable. " + deewLine);
        var usesVersion2Config = DeewToolchain.UsesVersion2Config(deewLine);
        var environment = DeewToolchain.StartInfo(deew, ffmpeg, ffprobe);
        ReportPreparation("Inspecting source audio track...", "正在探测源音频轨道...");
        var source = await DeewToolchain.ProbeSourceAsync(environment, request.SourcePath, options, token);
        var outputRoot = Path.GetFullPath(request.OutputPath);
        if (options.TempMode == DeewTempMode.Custom && string.IsNullOrWhiteSpace(options.CustomTempRoot))
            throw new InvalidOperationException("Select a writable custom temporary directory.");
        var tempRoot = options.TempMode == DeewTempMode.Custom ? Path.GetFullPath(options.CustomTempRoot!) : outputRoot;
        var jobRoot = Path.Combine(tempRoot, ".flowencode-temp", "deew", request.JobId.ToString("N"));
        var temp = Path.Combine(jobRoot, "temp");
        var eventsPath = Path.Combine(jobRoot, "events.jsonl");
        var staging = GetStagingDirectory(request);
        var diagnostics = new List<string>();
        var outputs = new List<string>();
        var state = EncodingJobState.Failed;
        var exit = -1;
        var summary = "deew failed";
        var preserveStaging = false;
        var mediaMigrationFailed = false;
        DeewConfigLease? lease = null;
        string? retainedTemp = null;
        string? externalTemp = null;
        string command = BuildDisplayCommand(request);
        try
        {
            ReportPreparation("Validating deew configuration and DEE components...", "正在校验 deew 配置与 DEE 组件...");
            Directory.CreateDirectory(jobRoot);
            // Create fresh files exclusively; stale events can never prove this task succeeded.
            using (new FileStream(eventsPath, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite)) { }
            Directory.CreateDirectory(temp);
            lease = await DeewConfigLease.AcquireAsync(deew, options.TempMode == DeewTempMode.DeewSettings ? null : temp,
                async ct => { await DeewToolchain.ProbeAsync(DeewToolchain.StartInfo(deew, ffmpeg, ffprobe), "-gc", ct); }, token,
                usesVersion2Config ? async ct =>
                {
                    var migration = await DeewToolchain.ProbeAsync(DeewToolchain.StartInfo(deew, ffmpeg, ffprobe), "--migrate-config", ct);
                    Log(migration.Trim());
                } : null);
            var profile = DeewBitrates.Apply(DeewArguments.Resolve(options, source, lease.Snapshot.DdpMode, lease.Snapshot.AtmosMode, warnings, lease.Snapshot.Ac4ImsMode), lease.Snapshot.Bitrates);
            _ = DeewOutputNaming.ResolveFileName(request.SourcePath, source, profile, lease.Snapshot.OutputTemplate);
            if (options.TempMode == DeewTempMode.DeewSettings)
            {
                externalTemp = string.IsNullOrWhiteSpace(lease.Snapshot.TempPath) ? Path.Combine(Path.GetDirectoryName(deew)!, "temp") : Path.GetFullPath(lease.Snapshot.TempPath, Path.GetDirectoryName(deew)!);
                Log("deew manages its own temp directory: " + externalTemp + ". Host cancellation may leave intermediates; this directory is never recursively cleaned by FlowEncode.");
            }
            var usePipe = options.PipeMode is not null ? options.PipeMode != "never" : lease.Snapshot.Pipe;
            var isPiped = usePipe && !profile.HasSpatialDecode && (options.MeasureOnly || options.Format is "dd" or "ddp" or "ac4" or "aac");
            var needsPcmTemp = !isPiped;
            if (needsPcmTemp
                && source.DurationSeconds is > 0 && source.SampleRate is > 0)
            {
                var estimatedBytes = source.DurationSeconds.Value * source.SampleRate.Value * Math.Min(source.DeewChannelCount, 8) * 3;
                try
                {
                    var drive = new DriveInfo(Path.GetPathRoot(externalTemp ?? temp)!);
                    if (drive.AvailableFreeSpace < estimatedBytes)
                        Log($"warning: Estimated PCM temporary space {estimatedBytes / (1024 * 1024 * 1024):0.0} GiB exceeds available space on {drive.Name}. Encoding may fail if the disk fills.");
                }
                catch (IOException) { }
            }
            options = profile.Options;
            if (lease.Snapshot.AttenuatesTrueHdSurround(profile))
                warnings.Add(DeewConfigEditor.TrueHdSurroundAttenuationWarning);
            foreach (var warning in warnings) Log("warning: " + warning);
            await DeewToolchain.ValidateAsync(deew, ffmpeg, ffprobe, profile, Log, token);
            var tempOverride = usesVersion2Config && options.TempMode != DeewTempMode.DeewSettings
                ? new[] { "--temp-path", temp } : Array.Empty<string>();
            command = $"{Quote(deew)} {string.Join(" ", DeewArguments.Build(request.SourcePath, request.OutputPath, options).Concat(tempOverride).Select(Quote))}";
            Log("Execution profile: " + profile);
            if (Directory.Exists(staging) && Directory.EnumerateFileSystemEntries(staging).Any())
                throw new InvalidOperationException("This job's staging directory is not empty: " + staging);
            Directory.CreateDirectory(staging);
            reader = new DeewEventsReader(profile, Log, (fraction, stage, db, origin) =>
            {
                lock (gate)
                {
                    if (fraction.HasValue) currentFraction = fraction;
                    currentStage = stage;
                    currentStatus = null;
                    hasStageEvent = true;
                    currentDb = db;
                    currentDbSource = origin;
                    progressPending = true;
                }
            }, piped: isPiped);
            var info = DeewToolchain.StartInfo(deew, ffmpeg, ffprobe);
            foreach (var arg in DeewArguments.Build(request.SourcePath, staging, options).Concat(tempOverride)) info.ArgumentList.Add(arg);
            info.Environment["DEEW_EVENTS_FILE"] = eventsPath;
            lock (gate)
            {
                currentStatus = null;
                progressPending = true;
            }
            Log(T(language, "Starting deew...", "正在启动 deew..."));
            PublishProgress();
            exit = await ExecuteDeewAsync(request.JobId, info, eventsPath, reader, Log, PublishProgress, token);
            if (token.IsCancellationRequested || _abortedDeew.ContainsKey(request.JobId) || exit == 130) state = EncodingJobState.Cancelled;
            else if (exit != 0 || reader.Error is not null) summary = reader.Error ?? $"deew exited {exit}.";
            else if (options.MeasureOnly)
            {
                if (reader.Db.HasValue) { state = EncodingJobState.Completed; summary = $"Measured loudness: {reader.Db:0.##} dB"; }
                else summary = "deew exited without a valid measured loudness result.";
            }
            else
            {
                var media = Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories)
                    .Where(p => Path.GetExtension(p).Equals(profile.Extension, StringComparison.OrdinalIgnoreCase) && new FileInfo(p).Length > 0).ToArray();
                if (media.Length == 0) summary = "deew exited without producing a non-empty media file for this job.";
                else
                {
                    // Validate the entire manifest before publishing any file. Never publish diagnostics as media.
                    mediaMigrationFailed = true;
                    var manifest = media.Select(file => (Source: file,
                        Target: Path.Combine(outputRoot, Path.GetRelativePath(staging, file)))).ToArray();
                    ExecutionOutputStaging.FinalizeFiles(manifest, request.OverwriteOutput);
                    outputs.AddRange(manifest.Select(file => file.Target));
                    mediaMigrationFailed = false;
                    state = EncodingJobState.Completed;
                    summary = "deew completed";
                }
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { state = EncodingJobState.Cancelled; }
        catch (Exception ex) { summary = ex.Message; Log("ERROR: " + ex.Message); }
        finally
        {
            reader?.Dispose();
            if (state == EncodingJobState.Cancelled) summary = "deew cancelled";
            try
            {
                if (options.KeepLog || state != EncodingJobState.Completed)
                {
                    var logRoot = Path.Combine(outputRoot, ".flowencode-artifacts", "deew", request.JobId.ToString("N"), "logs");
                    Directory.CreateDirectory(logRoot);
                    if (Directory.Exists(staging))
                        foreach (var file in Directory.EnumerateFiles(staging, "*", SearchOption.AllDirectories).Where(p => p.EndsWith(".deew-log.html", StringComparison.OrdinalIgnoreCase) || p.EndsWith(".thd.log.html", StringComparison.OrdinalIgnoreCase)))
                        {
                            var target = Path.Combine(logRoot, Path.GetRelativePath(staging, file));
                            preserveStaging = true;
                            ExecutionOutputStaging.FinalizeFile(file, target, request.JobId);
                            diagnostics.Add(target);
                            preserveStaging = false;
                        }
                    var textLog = Path.Combine(logRoot, "flowencode.log");
                    await File.WriteAllTextAsync(textLog, log.ToString(), Encoding.UTF8, CancellationToken.None);
                    diagnostics.Add(textLog);
                }
            }
            catch (Exception ex) { preserveStaging = true; Log("Diagnostic preservation failed: " + ex.Message); summary += " Diagnostic preservation failed; staging retained: " + staging; }
            if (options.KeepTemp && Directory.Exists(temp) && Directory.EnumerateFileSystemEntries(temp).Any()) retainedTemp = temp;
            else ExecutionOutputStaging.CleanupStagedDirectory(temp, Log);
            try { File.Delete(eventsPath); } catch (Exception ex) { Log("Events cleanup: " + ex.Message); }
            if (!preserveStaging && !mediaMigrationFailed) ExecutionOutputStaging.CleanupStagedDirectory(staging, Log, 2);
            else summary += " Recoverable output retained: " + staging;
            if (retainedTemp is null) ExecutionOutputStaging.CleanupStagedDirectory(jobRoot, Log, 2);
            if (externalTemp is not null && Directory.Exists(externalTemp) && (options.KeepTemp || state != EncodingJobState.Completed)) retainedTemp = externalTemp;
            lease?.Dispose();
            if (lease?.RestorationError is string restorationError) { Log(restorationError); summary += " Config restoration requires attention: " + restorationError; }
            _abortedDeew.TryRemove(request.JobId, out _);
        }
        progress?.Report(new(request.JobId, state, state == EncodingJobState.Completed ? 1 : null, summary, string.Empty,
            LogSnapshot: log.ToString()));
        return new(request.JobId, state, exit, summary, log.ToString(), command, outputs, diagnostics, retainedTemp,
            reader is not null && (options.MeasureOnly || options.Format == "ac4" && options.Dialnorm is not null and not 0) ? reader.Db : null,
            options.Dialnorm is not null and not 0 ? options.Dialnorm : null, reader?.LoudnessMetrics);
    }

    private async Task<int> ExecuteDeewAsync(Guid jobId, ProcessStartInfo info, string eventsPath,
        DeewEventsReader reader, Action<string> log, Action publishProgress, CancellationToken token)
    {
        using var process = new Process { StartInfo = info };
        token.ThrowIfCancellationRequested();
        process.Start();
        using var execution = new ManagedProcessExecution(process);
        _activeExecutions[jobId] = execution;
        using var cancellation = token.Register(execution.Terminate);
        using var stopPolling = new CancellationTokenSource();
        var stdout = PumpAsync(process.StandardOutput, log, CancellationToken.None);
        var stderr = PumpAsync(process.StandardError, log, CancellationToken.None);
        var polling = Task.Run(async () =>
        {
            try
            {
                while (!stopPolling.IsCancellationRequested)
                {
                    await reader.ReadAvailableAsync(eventsPath, false, stopPolling.Token);
                    publishProgress();
                    await Task.Delay(200, stopPolling.Token);
                }
            }
            catch (OperationCanceledException) when (stopPolling.IsCancellationRequested) { }
        });
        try
        {
            // Cancellation terminates the process tree, then we still drain streams and the event tail.
            await ProcessExecutionMonitor.WaitForExitAsync(process, CancellationToken.None, stdout, stderr, polling);
            execution.Terminate();
            await ProcessExecutionMonitor.DrainAsync(CancellationToken.None, stdout, stderr);
            return process.ExitCode;
        }
        finally
        {
            if (!process.HasExited) execution.Terminate();
            stopPolling.Cancel();
            try
            {
                await polling;
                using var tailDeadline = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                try { await reader.ReadAvailableAsync(eventsPath, true, tailDeadline.Token); }
                catch (OperationCanceledException) { log("deew event tail read timed out."); }
                publishProgress();
            }
            finally { _activeExecutions.TryRemove(jobId, out _); }
        }
    }
}
