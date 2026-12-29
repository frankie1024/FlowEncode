using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using FlowEncode.Application;
using FlowEncode.Domain;
using Microsoft.Win32;

namespace FlowEncode.Infrastructure;

public sealed class VsScopeBridgeService : IVsScopeBridgeService
{
    private static readonly string[] EnvironmentVariableNames =
    [
        "FLOWENCODE_VSSCOPE",
        "VSSCOPE_EXE",
        "VSSCOPE_PATH"
    ];

    private static readonly string[] ExecutableNames =
    [
        "VSScope.exe",
        "vsscope.exe"
    ];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly LocalAppPaths _paths;
    private readonly IAppSettingsService _settingsService;
    private readonly IAppDiagnostics _diagnostics;
    private readonly string _feBridgePipeName;
    private readonly string _vsScopeInstancePipeName;
    private readonly object _serverLifecycleGate = new();
    private CancellationTokenSource? _serverCts;
    private Task? _serverLoopTask;
    private bool _disposed;

    public event Func<VsScopeEncodeScriptRequest, Task<string?>>? EncodeScriptReceived;

    public string BridgePipeName => _feBridgePipeName;

    public VsScopeBridgeService(
        LocalAppPaths paths,
        IAppSettingsService settingsService,
        IAppDiagnostics diagnostics)
        : this(
            paths,
            settingsService,
            diagnostics,
            IVsScopeBridgeService.DefaultFeBridgePipeName,
            IVsScopeBridgeService.DefaultVsScopeInstancePipeName)
    {
    }

    internal VsScopeBridgeService(
        LocalAppPaths paths,
        IAppSettingsService settingsService,
        IAppDiagnostics diagnostics,
        string feBridgePipeName,
        string vsScopeInstancePipeName)
    {
        _paths = paths;
        _settingsService = settingsService;
        _diagnostics = diagnostics;
        _feBridgePipeName = string.IsNullOrWhiteSpace(feBridgePipeName)
            ? IVsScopeBridgeService.DefaultFeBridgePipeName
            : feBridgePipeName.Trim();
        _vsScopeInstancePipeName = string.IsNullOrWhiteSpace(vsScopeInstancePipeName)
            ? IVsScopeBridgeService.DefaultVsScopeInstancePipeName
            : vsScopeInstancePipeName.Trim();
    }

    public void StartBridgeServer()
    {
        lock (_serverLifecycleGate)
        {
            if (_disposed || _serverLoopTask is not null)
            {
                return;
            }

            var cts = new CancellationTokenSource();
            var token = cts.Token;
            _serverCts = cts;
            _serverLoopTask = Task.Run(() => RunBridgeServerLoopAsync(token));
        }
    }

    public VsScopeDetectionResult DetectExecutable(string? configuredPath = null)
    {
        var effectiveConfigured = !string.IsNullOrWhiteSpace(configuredPath)
            ? configuredPath
            : SafeReadConfiguredPath();

        if (TryNormalizeExecutableCandidate(effectiveConfigured) is { } manual)
        {
            return new VsScopeDetectionResult(true, manual, "Configured");
        }

        var managedPath = _paths.GetManagedExternalToolPath(ExternalToolKind.VsScope);
        if (File.Exists(managedPath))
        {
            return new VsScopeDetectionResult(true, Path.GetFullPath(managedPath), "Managed");
        }

        var legacyImportedPath = Path.Combine(_paths.ToolsRootPath, "imported", "vsscope", "VSScope.exe");
        if (File.Exists(legacyImportedPath))
        {
            return new VsScopeDetectionResult(true, Path.GetFullPath(legacyImportedPath), "Imported");
        }

        foreach (var envVar in EnvironmentVariableNames)
        {
            if (TryNormalizeExecutableCandidate(Environment.GetEnvironmentVariable(envVar)) is { } fromEnv)
            {
                return new VsScopeDetectionResult(true, fromEnv, envVar);
            }
        }

        foreach (var (candidatePath, label) in EnumerateSpecialCandidates(_paths))
        {
            return new VsScopeDetectionResult(true, candidatePath, label);
        }

        if (TryDetectFromPath() is { } fromPath)
        {
            return new VsScopeDetectionResult(true, fromPath, "PATH");
        }

        return VsScopeDetectionResult.NotFound;
    }

    internal static IEnumerable<(string Path, string Label)> EnumerateSpecialCandidates(LocalAppPaths paths)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var sidecarCandidates = new[]
        {
            Path.Combine(paths.InstallRootPath, "VSScope", "VSScope.exe"),
            Path.Combine(paths.InstallRootPath, "VSScope.exe"),
            Path.Combine(paths.ToolsRootPath, "vsscope", "VSScope.exe"),
            Path.Combine(paths.ToolsRootPath, "VSScope", "VSScope.exe"),
            Path.Combine(paths.ToolsRootPath, "VSScope.exe")
        };

        foreach (var candidate in sidecarCandidates)
        {
            if (File.Exists(candidate))
            {
                var full = Path.GetFullPath(candidate);
                if (seen.Add(full))
                {
                    yield return (full, "Sidecar");
                }
            }
        }

        if (TryDetectFromRegistry() is { } fromRegistry && seen.Add(fromRegistry))
        {
            yield return (fromRegistry, "Registry");
        }

        if (TryDetectFromCommonInstallLocations() is { } fromCommon && seen.Add(fromCommon))
        {
            yield return (fromCommon, "Installed");
        }
    }

    public string? ResolveCompareSourcePath(string sourcePath, VapourSynthScriptSnapshot? snapshot = null)
    {
        if (!string.IsNullOrWhiteSpace(sourcePath) && File.Exists(sourcePath))
        {
            return Path.GetFullPath(sourcePath);
        }

        if (snapshot is null || string.IsNullOrWhiteSpace(snapshot.Base64Content))
        {
            return null;
        }

        try
        {
            var bytes = Convert.FromBase64String(snapshot.Base64Content);
            var scriptText = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
            var fileName = !string.IsNullOrWhiteSpace(sourcePath)
                ? Path.GetFileName(sourcePath)
                : "source_snapshot.vpy";
            if (string.IsNullOrWhiteSpace(Path.GetExtension(fileName)))
            {
                fileName += ".vpy";
            }

            var originalDir = !string.IsNullOrWhiteSpace(sourcePath)
                ? Path.GetDirectoryName(SafeFullPath(sourcePath))
                : null;
            return StageScriptContent(scriptText, fileName, _paths.VsScopeHandoffRootPath, originalDir);
        }
        catch (Exception ex)
        {
            _diagnostics.WriteException(
                nameof(VsScopeBridgeService),
                "Materialize VapourSynth snapshot for VSScope compare",
                ex,
                AppDiagnosticSeverity.Warning);
            return null;
        }
    }

    public Task<VsScopeLaunchResult> LaunchOrFocusAsync(
        AppThemePreference theme,
        string? configuredPath = null,
        CancellationToken cancellationToken = default)
    {
        var themeArg = MapThemeArgument(theme);
        var request = new VsScopeCliRequest(
            Action: "focus",
            Theme: themeArg,
            FePipeName: _feBridgePipeName);
        var launchArgs = BuildCliArguments(request, isInitialProcessLaunch: true);
        return SendOrLaunchAsync(request, launchArgs, configuredPath, cancellationToken);
    }

    public Task<VsScopeLaunchResult> OpenFileAsync(
        string filePath,
        AppThemePreference theme,
        int? frame = null,
        bool autoPreview = false,
        string? configuredPath = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return LaunchOrFocusAsync(theme, configuredPath, cancellationToken);
        }

        var fullPath = SafeFullPath(filePath);
        uint? normalizedFrame = frame is >= 0 ? (uint)frame.Value : null;
        var request = new VsScopeCliRequest(
            Action: autoPreview ? "preview" : "open",
            Path: fullPath,
            Frame: normalizedFrame,
            Theme: MapThemeArgument(theme),
            FePipeName: _feBridgePipeName);
        var launchArgs = BuildCliArguments(request, isInitialProcessLaunch: true);
        return SendOrLaunchAsync(request, launchArgs, configuredPath, cancellationToken);
    }

    public Task<VsScopeLaunchResult> CompareAsync(
        IReadOnlyList<string> paths,
        AppThemePreference theme,
        int? frame = null,
        string? configuredPath = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedPaths = (paths ?? [])
            .Where(static p => !string.IsNullOrWhiteSpace(p))
            .Select(SafeFullPath)
            .ToArray();

        if (normalizedPaths.Length == 0)
        {
            return LaunchOrFocusAsync(theme, configuredPath, cancellationToken);
        }

        if (normalizedPaths.Length == 1)
        {
            return OpenFileAsync(normalizedPaths[0], theme, frame, autoPreview: true, configuredPath, cancellationToken);
        }

        uint? normalizedFrame = frame is >= 0 ? (uint)frame.Value : null;
        var request = new VsScopeCliRequest(
            Action: "compare",
            Path: normalizedPaths[0],
            PathB: normalizedPaths[1],
            Frame: normalizedFrame,
            Theme: MapThemeArgument(theme),
            FePipeName: _feBridgePipeName,
            Paths: normalizedPaths);
        var launchArgs = BuildCliArguments(request, isInitialProcessLaunch: true);
        return SendOrLaunchAsync(request, launchArgs, configuredPath, cancellationToken);
    }

    internal static IReadOnlyList<string> BuildCliArguments(VsScopeCliRequest request, bool isInitialProcessLaunch)
    {
        var args = new List<string>();

        switch (request.Action)
        {
            case "open" when !string.IsNullOrWhiteSpace(request.Path):
                args.Add("open");
                args.Add(request.Path);
                break;
            case "preview" when !string.IsNullOrWhiteSpace(request.Path):
                args.Add("preview");
                args.Add(request.Path);
                break;
            case "compare" when request.Paths is { Count: >= 2 }:
                args.Add("compare");
                args.AddRange(request.Paths);
                break;
            case "compare" when !string.IsNullOrWhiteSpace(request.Path) && !string.IsNullOrWhiteSpace(request.PathB):
                args.Add("compare");
                args.Add(request.Path);
                args.Add(request.PathB);
                break;
            case "goto" when request.Frame is { } gotoFrame:
                args.Add("goto");
                args.Add(gotoFrame.ToString(CultureInfo.InvariantCulture));
                break;
            case "focus":
                // VSScope CLI exits with code 1 on `focus` (or options-only args) when no
                // instance is running; use `open` on cold launch so the GUI opens with --fe-pipe & --theme.
                args.Add(isInitialProcessLaunch ? "open" : "focus");
                break;
        }

        if (request.Frame is { } frame && request.Action != "goto")
        {
            args.Add("--frame");
            args.Add(frame.ToString(CultureInfo.InvariantCulture));
        }

        if (!string.IsNullOrWhiteSpace(request.Theme))
        {
            args.Add("--theme");
            args.Add(request.Theme);
        }

        if (!string.IsNullOrWhiteSpace(request.FePipeName))
        {
            args.Add("--fe-pipe");
            args.Add(request.FePipeName);
        }

        return args;
    }

    internal static string MapThemeArgument(AppThemePreference theme) => theme switch
    {
        AppThemePreference.Light => "light",
        AppThemePreference.Dark => "dark",
        _ => "system"
    };

    internal static VsScopeEncodeScriptRequest? ResolveOrStageEncodeScript(
        string? scriptPath,
        string? cleanedScript,
        string handoffRoot)
    {
        var hasDiskFile = !string.IsNullOrWhiteSpace(scriptPath) && File.Exists(scriptPath);
        var hasCleaned = !string.IsNullOrWhiteSpace(cleanedScript);

        if (hasDiskFile)
        {
            var fullPath = SafeFullPath(scriptPath!);
            if (!hasCleaned)
            {
                return new VsScopeEncodeScriptRequest(fullPath, fullPath, WasStagedFromBuffer: false);
            }

            try
            {
                var diskContent = File.ReadAllText(fullPath);
                if (string.Equals(NormalizeNewLines(diskContent), NormalizeNewLines(cleanedScript!), StringComparison.Ordinal))
                {
                    return new VsScopeEncodeScriptRequest(fullPath, fullPath, WasStagedFromBuffer: false);
                }
            }
            catch
            {
                // Fall through and stage cleaned buffer if disk read fails.
            }

            var stagedName = Path.GetFileName(fullPath);
            var stagedPath = StageScriptContent(cleanedScript!, stagedName, handoffRoot, Path.GetDirectoryName(fullPath));
            return new VsScopeEncodeScriptRequest(stagedPath, fullPath, WasStagedFromBuffer: true);
        }

        if (hasCleaned)
        {
            var preferredName = !string.IsNullOrWhiteSpace(scriptPath)
                ? Path.GetFileName(scriptPath)
                : $"vsscope_{DateTime.Now:yyyyMMdd_HHmmss}.vpy";
            if (!preferredName.EndsWith(".vpy", StringComparison.OrdinalIgnoreCase)
                && !preferredName.EndsWith(".py", StringComparison.OrdinalIgnoreCase))
            {
                preferredName += ".vpy";
            }

            var originalDir = !string.IsNullOrWhiteSpace(scriptPath) && Path.IsPathRooted(scriptPath)
                ? Path.GetDirectoryName(SafeFullPath(scriptPath))
                : null;
            var stagedPath = StageScriptContent(cleanedScript!, preferredName, handoffRoot, originalDir);
            return new VsScopeEncodeScriptRequest(stagedPath, scriptPath, WasStagedFromBuffer: true);
        }

        return null;
    }

    internal static string? TryParseExecutableFromCommandString(string? command)
    {
        if (string.IsNullOrWhiteSpace(command))
        {
            return null;
        }

        var trimmed = command.Trim();
        string candidate;
        if (trimmed.StartsWith('"'))
        {
            var endQuote = trimmed.IndexOf('"', 1);
            if (endQuote <= 1)
            {
                return null;
            }

            candidate = trimmed[1..endQuote];
        }
        else
        {
            var exeIndex = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            candidate = exeIndex > 0 ? trimmed[..(exeIndex + 4)] : trimmed.Split(' ', 2)[0];
        }

        return TryNormalizeExecutableCandidate(candidate);
    }

    private async Task<VsScopeLaunchResult> SendOrLaunchAsync(
        VsScopeCliRequest request,
        IReadOnlyList<string> launchArgs,
        string? configuredPath,
        CancellationToken cancellationToken)
    {
        if (await TryForwardToRunningInstanceAsync(request, cancellationToken).ConfigureAwait(false))
        {
            return VsScopeLaunchResult.Forwarded();
        }

        var detection = DetectExecutable(configuredPath);
        if (!detection.IsAvailable || string.IsNullOrWhiteSpace(detection.ExecutablePath))
        {
            return VsScopeLaunchResult.NotFound("VSScope executable was not found.");
        }

        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            var exePath = detection.ExecutablePath;
            var startInfo = new ProcessStartInfo
            {
                FileName = exePath,
                WorkingDirectory = Path.GetDirectoryName(exePath) ?? _paths.InstallRootPath,
                UseShellExecute = false
            };

            foreach (var arg in launchArgs)
            {
                startInfo.ArgumentList.Add(arg);
            }

            startInfo.Environment["VSSCOPE_FE_PIPE"] = _feBridgePipeName;
            if (!string.IsNullOrWhiteSpace(Environment.ProcessPath))
            {
                startInfo.Environment["FLOWENCODE_EXE"] = Environment.ProcessPath;
            }

            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return VsScopeLaunchResult.Failed("Failed to start VSScope process.", exePath);
            }

            return VsScopeLaunchResult.Launched(exePath);
        }
        catch (Exception ex)
        {
            _diagnostics.WriteException(
                nameof(VsScopeBridgeService),
                "Launch VSScope process",
                ex,
                AppDiagnosticSeverity.Error);
            return VsScopeLaunchResult.Failed(ex.Message, detection.ExecutablePath);
        }
    }

    private async Task<bool> TryForwardToRunningInstanceAsync(
        VsScopeCliRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            using var ioCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            ioCts.CancelAfter(1500);
            using var client = new NamedPipeClientStream(
                ".",
                _vsScopeInstancePipeName,
                PipeDirection.InOut,
                PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await client.ConnectAsync(150, cancellationToken).ConfigureAwait(false);
            var payload = JsonSerializer.Serialize(request, JsonOptions);
            using var writer = new StreamWriter(client, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(client, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            await writer.WriteLineAsync(payload.AsMemory(), ioCts.Token).ConfigureAwait(false);
            var ack = await reader.ReadLineAsync(ioCts.Token).ConfigureAwait(false);
            return string.Equals(ack, "ok", StringComparison.Ordinal);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return false;
        }
    }

    private async Task RunBridgeServerLoopAsync(CancellationToken ct)
    {
        var consecutiveErrors = 0;
        var activeClients = new ConcurrentDictionary<Task, byte>();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                NamedPipeServerStream? server = null;
                try
                {
                    server = new NamedPipeServerStream(
                        _feBridgePipeName,
                        PipeDirection.InOut,
                        maxNumberOfServerInstances: 4,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                    consecutiveErrors = 0;

                    var connected = server;
                    server = null;
                    var clientTask = HandleBridgeClientAsync(connected, ct);
                    activeClients[clientTask] = 0;
                    _ = clientTask.ContinueWith(
                        static (completed, state) => ((ConcurrentDictionary<Task, byte>)state!).TryRemove(completed, out _),
                        activeClients,
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default);
                }
                catch (OperationCanceledException)
                {
                    server?.Dispose();
                    break;
                }
                catch (Exception ex)
                {
                    server?.Dispose();
                    _diagnostics.WriteException(
                        nameof(VsScopeBridgeService),
                        "Accept VSScope bridge connection",
                        ex,
                        AppDiagnosticSeverity.Warning);
                    if (++consecutiveErrors >= 10)
                    {
                        break;
                    }

                    try
                    {
                        await Task.Delay(250, ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        }
        finally
        {
            var pendingClients = activeClients.Keys.ToArray();
            if (pendingClients.Length > 0)
            {
                await Task.WhenAll(pendingClients).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleBridgeClientAsync(NamedPipeServerStream server, CancellationToken ct)
    {
        using (server)
        {
            try
            {
                using var ioCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                ioCts.CancelAfter(TimeSpan.FromSeconds(5));
                using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
                using var writer = new StreamWriter(server, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };

                var line = await reader.ReadLineAsync(ioCts.Token).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(line))
                {
                    await writer.WriteLineAsync("empty".AsMemory(), ioCts.Token).ConfigureAwait(false);
                    return;
                }

                var message = JsonSerializer.Deserialize<VsScopeFeBridgeMessage>(line, JsonOptions);
                var reply = await ProcessBridgeMessageAsync(message).ConfigureAwait(false);
                await writer.WriteLineAsync((reply ?? "ok").AsMemory(), ioCts.Token).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _diagnostics.WriteException(
                    nameof(VsScopeBridgeService),
                    "Handle VSScope bridge message",
                    ex,
                    AppDiagnosticSeverity.Warning);
            }
        }
    }

    private async Task<string?> ProcessBridgeMessageAsync(VsScopeFeBridgeMessage? message)
    {
        if (message is null || string.IsNullOrWhiteSpace(message.Type))
        {
            return "invalid";
        }

        if (string.Equals(message.Type, "ping", StringComparison.OrdinalIgnoreCase))
        {
            return "ok";
        }

        if (string.Equals(message.Type, "encode_script", StringComparison.OrdinalIgnoreCase))
        {
            var resolved = ResolveOrStageEncodeScript(
                message.ScriptPath,
                message.CleanedScript,
                _paths.VsScopeHandoffRootPath);
            if (resolved is null)
            {
                return "empty script";
            }

            var handler = EncodeScriptReceived;
            if (handler is null)
            {
                _diagnostics.Write(
                    nameof(VsScopeBridgeService),
                    "Rejected VSScope encode_script handoff because no UI handler is subscribed.",
                    AppDiagnosticSeverity.Warning);
                return "error: FlowEncode UI is not ready";
            }

            return await handler(resolved).ConfigureAwait(false) ?? "ok";
        }

        return "ok";
    }

    private string? SafeReadConfiguredPath()
    {
        try
        {
            var settings = _settingsService.Load();
            if (settings.EffectiveManualToolPaths.TryGetValue(
                    ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.VsScope),
                    out var pinnedPath)
                && !string.IsNullOrWhiteSpace(pinnedPath))
            {
                return pinnedPath;
            }

            return settings.VsScopeExecutablePath;
        }
        catch
        {
            return null;
        }
    }

    internal static string? TryNormalizeExecutableCandidate(string? rawPath)
    {
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return null;
        }

        var trimmed = rawPath.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            return null;
        }

        try
        {
            if (File.Exists(trimmed))
            {
                return string.Equals(Path.GetExtension(trimmed), ".exe", StringComparison.OrdinalIgnoreCase)
                    ? Path.GetFullPath(trimmed)
                    : null;
            }

            if (Directory.Exists(trimmed))
            {
                foreach (var name in ExecutableNames)
                {
                    var nested = Path.Combine(trimmed, name);
                    if (File.Exists(nested))
                    {
                        return Path.GetFullPath(nested);
                    }
                }
            }
        }
        catch
        {
        }

        return null;
    }

    private static string? TryDetectFromRegistry()
    {
        if (!OperatingSystem.IsWindows())
        {
            return null;
        }

        string[] subKeys =
        [
            @"Software\Classes\VSScope.Script\shell\open\command",
            @"Software\Classes\Applications\VSScope.exe\shell\open\command"
        ];

        foreach (var subKey in subKeys)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(subKey);
                var command = key?.GetValue(null) as string;
                if (TryParseExecutableFromCommandString(command) is { } found)
                {
                    return found;
                }
            }
            catch
            {
            }
        }

        return null;
    }

    private static string? TryDetectFromPath()
    {
        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv))
        {
            return null;
        }

        foreach (var dir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var trimmed = dir.Trim('"');
            if (string.IsNullOrWhiteSpace(trimmed))
            {
                continue;
            }

            foreach (var name in ExecutableNames)
            {
                try
                {
                    var candidate = Path.Combine(trimmed, name);
                    if (File.Exists(candidate))
                    {
                        return Path.GetFullPath(candidate);
                    }
                }
                catch
                {
                }
            }
        }

        return null;
    }

    private static string? TryDetectFromCommonInstallLocations()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(localAppData))
        {
            candidates.Add(Path.Combine(localAppData, "Programs", "VSScope", "VSScope.exe"));
            candidates.Add(Path.Combine(localAppData, "VSScope", "VSScope.exe"));
            // Also check standard per-user Python Scripts directories (pip install vsscope)
            var pythonRoot = Path.Combine(localAppData, "Programs", "Python");
            if (Directory.Exists(pythonRoot))
            {
                try
                {
                    foreach (var pyDir in Directory.EnumerateDirectories(pythonRoot, "Python*")
                                 .OrderByDescending(static d => d, StringComparer.OrdinalIgnoreCase))
                    {
                        candidates.Add(Path.Combine(pyDir, "Scripts", "vsscope.exe"));
                    }
                }
                catch
                {
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(programFiles))
        {
            candidates.Add(Path.Combine(programFiles, "VSScope", "VSScope.exe"));
        }

        if (!string.IsNullOrWhiteSpace(userProfile))
        {
            candidates.Add(Path.Combine(userProfile, ".local", "bin", "vsscope.exe"));
        }

        foreach (var candidate in candidates)
        {
            if (File.Exists(candidate))
            {
                return Path.GetFullPath(candidate);
            }
        }

        return null;
    }

    private static string StageScriptContent(
        string scriptText,
        string preferredFileName,
        string handoffRoot,
        string? originalDirectory = null)
    {
        var effectiveContent = InjectWorkingDirectoryBootstrap(scriptText, originalDirectory);
        var sanitizedName = SanitizeFileName(preferredFileName);
        var hashBytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{sanitizedName}\n{effectiveContent}"));
        var shortHash = Convert.ToHexString(hashBytes)[..10].ToLowerInvariant();
        var directory = Path.Combine(handoffRoot, shortHash);
        Directory.CreateDirectory(directory);
        var targetPath = Path.Combine(directory, sanitizedName);
        File.WriteAllText(targetPath, effectiveContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        return targetPath;
    }

    internal static string InjectWorkingDirectoryBootstrap(string scriptText, string? originalDirectory)
    {
        scriptText = scriptText.TrimStart('\uFEFF');
        if (string.IsNullOrWhiteSpace(originalDirectory) || !Directory.Exists(originalDirectory))
        {
            return scriptText;
        }

        var fullDir = SafeFullPath(originalDirectory);
        var dirBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(fullDir));
        var bootstrap = string.Join(
            '\n',
            "def _flowencode_restore_origin():",
            "    import base64, os, sys",
            $"    _d = base64.b64decode(\"{dirBase64}\").decode(\"utf-8\")",
            "    if os.path.isdir(_d):",
            "        os.chdir(_d)",
            "        if not sys.path or sys.path[0] != _d:",
            "            sys.path.insert(0, _d)",
            "_flowencode_restore_origin()",
            "del _flowencode_restore_origin",
            string.Empty);

        var normalized = NormalizeNewLines(scriptText);
        var lines = normalized.Split('\n');
        var insertIndex = 0;
        var inFutureParen = false;
        var inFutureBackslash = false;
        var inDocstring = false;
        var docstringDelimiter = string.Empty;

        while (insertIndex < lines.Length)
        {
            var trimmed = lines[insertIndex].Trim();
            if (inFutureParen)
            {
                insertIndex++;
                if (trimmed.Contains(')'))
                {
                    inFutureParen = false;
                }
                continue;
            }

            if (inFutureBackslash)
            {
                insertIndex++;
                if (trimmed.Contains('(') && !trimmed.Contains(')'))
                {
                    inFutureBackslash = false;
                    inFutureParen = true;
                }
                else if (!trimmed.EndsWith('\\'))
                {
                    inFutureBackslash = false;
                }
                continue;
            }

            if (inDocstring)
            {
                insertIndex++;
                if (trimmed.Contains(docstringDelimiter, StringComparison.Ordinal))
                {
                    inDocstring = false;
                }
                continue;
            }

            if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#'))
            {
                insertIndex++;
                continue;
            }

            if ((trimmed.StartsWith("\"\"\"", StringComparison.Ordinal) || trimmed.StartsWith("'''", StringComparison.Ordinal))
                && insertIndex < lines.Length)
            {
                var delim = trimmed[..3];
                insertIndex++;
                var rest = trimmed[3..];
                if (!rest.Contains(delim, StringComparison.Ordinal))
                {
                    inDocstring = true;
                    docstringDelimiter = delim;
                }
                continue;
            }

            if (trimmed.StartsWith("from __future__ import", StringComparison.Ordinal))
            {
                insertIndex++;
                if (trimmed.Contains('(') && !trimmed.Contains(')'))
                {
                    inFutureParen = true;
                }
                else if (trimmed.EndsWith('\\'))
                {
                    inFutureBackslash = true;
                }
                continue;
            }

            break;
        }

        if (insertIndex == 0)
        {
            return bootstrap + scriptText;
        }

        var prefix = string.Join('\n', lines[..insertIndex]);
        var suffix = string.Join('\n', lines[insertIndex..]);
        return $"{prefix}\n{bootstrap}{suffix}";
    }

    private static string SanitizeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim();
        if (string.IsNullOrWhiteSpace(cleaned))
        {
            cleaned = "script.vpy";
        }

        if (!cleaned.EndsWith(".vpy", StringComparison.OrdinalIgnoreCase)
            && !cleaned.EndsWith(".py", StringComparison.OrdinalIgnoreCase))
        {
            cleaned += ".vpy";
        }

        return cleaned;
    }

    private static string NormalizeNewLines(string text) =>
        text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static string SafeFullPath(string raw)
    {
        try
        {
            return Path.GetFullPath(raw);
        }
        catch
        {
            return raw;
        }
    }

    public void Dispose()
    {
        CancellationTokenSource? cts;
        Task? serverLoopTask;

        lock (_serverLifecycleGate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            cts = _serverCts;
            _serverCts = null;
            serverLoopTask = _serverLoopTask;
            _serverLoopTask = null;
        }

        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }

        if (serverLoopTask is null || serverLoopTask.IsCompleted)
        {
            cts.Dispose();
            return;
        }

        _ = serverLoopTask.ContinueWith(
            static (_, state) => ((CancellationTokenSource)state!).Dispose(),
            cts,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    internal sealed record VsScopeCliRequest(
        [property: JsonPropertyName("action")] string Action,
        [property: JsonPropertyName("path")] string? Path = null,
        [property: JsonPropertyName("path_b")] string? PathB = null,
        [property: JsonPropertyName("frame")] uint? Frame = null,
        [property: JsonPropertyName("theme")] string? Theme = null,
        [property: JsonPropertyName("fe_pipe")] string? FePipeName = null,
        [property: JsonPropertyName("paths")] IReadOnlyList<string>? Paths = null);

    internal sealed record VsScopeFeBridgeMessage(
        [property: JsonPropertyName("type")] string Type,
        [property: JsonPropertyName("script_path")] string? ScriptPath = null,
        [property: JsonPropertyName("cleaned_script")] string? CleanedScript = null,
        [property: JsonPropertyName("status")] string? Status = null,
        [property: JsonPropertyName("message")] string? Message = null);
}
