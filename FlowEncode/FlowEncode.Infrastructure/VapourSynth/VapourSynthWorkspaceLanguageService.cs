using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FlowEncode.Application;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

public sealed class VapourSynthWorkspaceLanguageService : IVapourSynthWorkspaceLanguageService, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly IToolProbeService _toolProbeService;
    private readonly SemaphoreSlim _languageFeaturesLock = new(1, 1);
    private readonly SemaphoreSlim _pythonLspLock = new(1, 1);
    private readonly string _pythonLspRootPath;
    private readonly string _stubsDirectoryPath;
    private readonly PythonLspBootstrapper _pythonLspBootstrapper;
    private string? _languageFeaturesPythonPath;
    private string? _lspPythonPath;
    private VapourSynthLanguageFeaturesSnapshot? _cachedLanguageFeatures;
    private DateTimeOffset _cachedLanguageFeaturesAt;
    private PythonLspClient? _pythonLspClient;
    private volatile bool _disposed;
    private readonly DiagnosticsWorker _worker = new();
    private JsonElement? _index;
    private long _generation;
    private long _indexVersion = -1;
    private (string Path, string Hash, long Version)? _lastKey;
    private VapourSynthScriptDiagnosticResult? _lastResult;

    internal int? WorkerId => _worker.ProcessId;
    internal long IndexVersion => _indexVersion;

    public void InvalidateCaches() => Interlocked.Increment(ref _generation);

    public VapourSynthWorkspaceLanguageService(IToolProbeService toolProbeService)
        : this(toolProbeService, PythonLspBootstrapper.DefaultRuntimeRootPath) { }

    internal VapourSynthWorkspaceLanguageService(IToolProbeService toolProbeService, string root)
    {
        _toolProbeService = toolProbeService;
        _pythonLspRootPath = root;
        _stubsDirectoryPath = Path.Combine(_pythonLspRootPath, "stubs");
        _pythonLspBootstrapper = new PythonLspBootstrapper(_pythonLspRootPath);
    }

    public async Task<VapourSynthLanguageFeaturesSnapshot> GetLanguageFeaturesAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        await _languageFeaturesLock.WaitAsync(cancellationToken);

        try
        {
            if (forceRefresh)
            {
                InvalidateCaches();
            }
            var path = await ResolvePythonPathAsync(cancellationToken);
            return await GetFeaturesLockedAsync(path, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            InvalidateCaches();
            return CreateUnavailableFeatures(ex.Message);
        }
        finally
        {
            _languageFeaturesLock.Release();
        }
    }

    private bool HasFreshIndex(string path) =>
        _indexVersion == Interlocked.Read(ref _generation)
        && string.Equals(path, _languageFeaturesPythonPath, StringComparison.OrdinalIgnoreCase)
        && DateTimeOffset.UtcNow - _cachedLanguageFeaturesAt < TimeSpan.FromMinutes(5);

    private async Task<VapourSynthLanguageFeaturesSnapshot> GetFeaturesLockedAsync(string path, CancellationToken token)
    {
        var activePath = path;
        while (!HasFreshIndex(activePath))
        {
            var version = Interlocked.Increment(ref _generation);
            var json = await RunHelperAsync<JsonElement>(GetHelperPath("introspect_runtime.py"), null, token, activePath);
            var snapshot = json.Deserialize<VapourSynthLanguageFeaturesSnapshot>(JsonOptions)
                ?? throw new InvalidDataException("Missing runtime snapshot.");
            if (snapshot.IsRuntimeReady)
            {
                TryRefreshRuntimeStubFile(snapshot);
            }

            _index = json.TryGetProperty("diagnosticsIndex", out var index)
                ? index
                : CreateUnavailableDiagnosticsIndex(snapshot.RuntimeSummary);
            _languageFeaturesPythonPath = activePath;
            _cachedLanguageFeatures = snapshot;
            _cachedLanguageFeaturesAt = DateTimeOffset.UtcNow;
            _indexVersion = version;

            if (!HasFreshIndex(activePath))
            {
                activePath = await ResolvePythonPathAsync(token);
            }
        }
        return _cachedLanguageFeatures!;
    }

    private static JsonElement CreateUnavailableDiagnosticsIndex(string? summary)
    {
        return JsonSerializer.SerializeToElement(new
        {
            schemaVersion = 1,
            unavailableSummary = string.IsNullOrWhiteSpace(summary) ? "VapourSynth runtime unavailable." : summary
        });
    }

    public async Task<VapourSynthScriptDiagnosticResult> DiagnoseScriptAsync(
        string? filePath,
        string content,
        CancellationToken cancellationToken = default)
    {
        await _languageFeaturesLock.WaitAsync(cancellationToken);
        try
        {
            var path = await ResolvePythonPathAsync(cancellationToken);
            var helper = GetHelperPath("diagnose_script.py");
            var payload = new ScriptDiagnosticRequest(
                string.IsNullOrWhiteSpace(filePath) ? "<untitled.vpy>" : filePath, content ?? string.Empty);
            var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(payload.Content)));
            if (HasFreshIndex(path) && _lastKey == (payload.FilePath, hash, _indexVersion))
            {
                return _lastResult!;
            }

            for (var attempt = 0; attempt < 2; attempt++)
            {
                try
                {
                    // A cold worker can report syntax errors without loading any plugins.
                    var fresh = HasFreshIndex(path);
                    var result = await _worker.DiagnoseAsync(path, helper, payload.FilePath, payload.Content,
                        fresh ? _index : null, fresh ? _indexVersion : -1, cancellationToken);
                    if (result is null && !fresh)
                    {
                        await GetFeaturesLockedAsync(path, cancellationToken);
                        path = _languageFeaturesPythonPath ?? path;
                        if (_index is null)
                        {
                            break;
                        }
                        result = await _worker.DiagnoseAsync(path, helper, payload.FilePath, payload.Content,
                            _index, _indexVersion, cancellationToken);
                    }
                    if (result is null)
                    {
                        break;
                    }
                    if (HasFreshIndex(path))
                    {
                        _lastKey = (payload.FilePath, hash, _indexVersion);
                        _lastResult = result;
                    }
                    return result;
                }
                catch (Exception) when (!cancellationToken.IsCancellationRequested && !_disposed)
                {
                    _worker.Reset();
                }
            }

            if (_disposed)
            {
                return new VapourSynthScriptDiagnosticResult(false, "Language service disposed.", []);
            }

            var fallback = await RunHelperAsync<VapourSynthScriptDiagnosticResult>(helper, payload, cancellationToken, path);
            if (HasFreshIndex(path))
            {
                _lastKey = (payload.FilePath, hash, _indexVersion);
                _lastResult = fallback;
            }
            return fallback;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return new VapourSynthScriptDiagnosticResult(false, ex.Message, []);
        }
        finally
        {
            _languageFeaturesLock.Release();
        }
    }

    public async Task WarmupPythonLanguageServerAsync(CancellationToken cancellationToken = default)
    {
        await _pythonLspLock.WaitAsync(cancellationToken);

        try
        {
            _ = await EnsurePythonLanguageServerClientAsync(cancellationToken);
        }
        finally
        {
            _pythonLspLock.Release();
        }
    }

    public async Task<IReadOnlyList<VapourSynthPythonCompletionItem>> GetPythonCompletionsAsync(
        VapourSynthTextDocumentContext document,
        VapourSynthTextDocumentPosition position,
        string? triggerCharacter = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(position);

        await _pythonLspLock.WaitAsync(cancellationToken);

        try
        {
            return await ExecutePythonLanguageServerRequestAsync(
                client => client.GetCompletionsAsync(document, position, triggerCharacter, cancellationToken),
                cancellationToken);
        }
        finally
        {
            _pythonLspLock.Release();
        }
    }

    public async Task<VapourSynthPythonHoverInfo?> GetPythonHoverAsync(
        VapourSynthTextDocumentContext document,
        VapourSynthTextDocumentPosition position,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(position);

        await _pythonLspLock.WaitAsync(cancellationToken);

        try
        {
            return await ExecutePythonLanguageServerRequestAsync(
                client => client.GetHoverAsync(document, position, cancellationToken),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
        finally
        {
            _pythonLspLock.Release();
        }
    }

    public async Task<VapourSynthPythonSignatureHelp?> GetPythonSignatureHelpAsync(
        VapourSynthTextDocumentContext document,
        VapourSynthTextDocumentPosition position,
        string? triggerCharacter = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(position);

        await _pythonLspLock.WaitAsync(cancellationToken);

        try
        {
            return await ExecutePythonLanguageServerRequestAsync(
                client => client.GetSignatureHelpAsync(document, position, triggerCharacter, cancellationToken),
                cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            return null;
        }
        finally
        {
            _pythonLspLock.Release();
        }
    }

    private async Task<T> RunHelperAsync<T>(
        string helperPath,
        object? inputPayload,
        CancellationToken cancellationToken,
        string? pythonPath = null)
    {
        pythonPath ??= await ResolvePythonPathAsync(cancellationToken);

        var helperWorkDir = Path.Combine(_pythonLspRootPath, "work");
        Directory.CreateDirectory(helperWorkDir);
        var startInfo = new ProcessStartInfo
        {
            FileName = pythonPath,
            UseShellExecute = false,
            RedirectStandardInput = inputPayload is not null,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            WorkingDirectory = helperWorkDir,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        PythonProcessStartInfoHelper.ApplyUtf8(startInfo);
        startInfo.ArgumentList.Add(helperPath);
        VapourSynthRuntimePathResolver.EnrichProcessPath(startInfo);

        using var process = new Process
        {
            StartInfo = startInfo
        };

        using var _ = ErrorDialogSuppression.Enter();
        process.Start();

        if (inputPayload is not null)
        {
            var inputJson = JsonSerializer.Serialize(inputPayload, JsonOptions);
            await process.StandardInput.WriteAsync(inputJson.AsMemory(), cancellationToken);
            await process.StandardInput.FlushAsync();
            process.StandardInput.Close();
        }

        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                }
            }
            catch
            {
            }

            throw;
        }

        var stdout = await stdoutTask;
        var stderr = await stderrTask;

        if (string.IsNullOrWhiteSpace(stdout))
        {
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(stderr)
                ? "Language helper returned no output."
                : stderr.Trim());
        }

        var result = JsonSerializer.Deserialize<T>(stdout, JsonOptions);
        if (result is null)
        {
            throw new InvalidOperationException("Language helper returned invalid JSON.");
        }

        if (process.ExitCode != 0 && !string.IsNullOrWhiteSpace(stderr))
        {
            throw new InvalidOperationException(stderr.Trim());
        }

        return result;
    }

    private async Task<string> ResolvePythonPathAsync(CancellationToken cancellationToken)
    {
        var probe = await _toolProbeService.ProbeAsync(RegisteredToolKind.Python, cancellationToken);
        if (!probe.IsReady || string.IsNullOrWhiteSpace(probe.ExecutablePath))
        {
            throw new InvalidOperationException(string.IsNullOrWhiteSpace(probe.FailureReason)
                ? "Python runtime is unavailable."
                : probe.FailureReason);
        }

        return probe.ExecutablePath;
    }

    private async Task<T> ExecutePythonLanguageServerRequestAsync<T>(
        Func<PythonLspClient, Task<T>> action,
        CancellationToken cancellationToken)
    {
        var client = await EnsurePythonLanguageServerClientAsync(cancellationToken);

        try
        {
            return await action(client);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            DisposePythonLanguageServerClient();
            client = await EnsurePythonLanguageServerClientAsync(cancellationToken);
            return await action(client);
        }
    }

    private async Task<PythonLspClient> EnsurePythonLanguageServerClientAsync(CancellationToken cancellationToken)
    {
        var pythonPath = await ResolvePythonPathAsync(cancellationToken);
        if (_pythonLspClient is { IsRunning: true }
            && string.Equals(_lspPythonPath, pythonPath, StringComparison.OrdinalIgnoreCase))
        {
            return _pythonLspClient;
        }

        DisposePythonLanguageServerClient();

        var additionalPythonPath = await _pythonLspBootstrapper.EnsurePackagePathAsync(pythonPath, cancellationToken);
        var combinedPythonPath = BuildCombinedPythonPath(additionalPythonPath);
        var workspaceRootPath = Path.Combine(_pythonLspRootPath, "workspace");
        var client = new PythonLspClient(pythonPath, combinedPythonPath, workspaceRootPath);

        try
        {
            await client.EnsureStartedAsync(cancellationToken);
            _pythonLspClient = client;
            _lspPythonPath = pythonPath;
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private void DisposePythonLanguageServerClient()
    {
        if (_pythonLspClient is null)
        {
            return;
        }

        _pythonLspClient.Dispose();
        _pythonLspClient = null;
    }

    private static string GetHelperPath(string fileName)
    {
        var path = Path.Combine(
            AppContext.BaseDirectory,
            "Assets",
            "VapourSynthEditor",
            "python",
            fileName);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException("VapourSynth language helper was not found.", path);
        }

        return path;
    }

    private static VapourSynthLanguageFeaturesSnapshot CreateUnavailableFeatures(string detail)
    {
        return new VapourSynthLanguageFeaturesSnapshot(
            false,
            detail,
            [],
            []);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        DisposePythonLanguageServerClient();
        _pythonLspBootstrapper.Dispose();
        _worker.Dispose();
        _pythonLspLock.Dispose();
    }

    private string? BuildCombinedPythonPath(string? additionalPythonPath)
    {
        var paths = new System.Collections.Generic.List<string>(2);
        var stubFilePath = Path.Combine(_stubsDirectoryPath, "vapoursynth.pyi");
        if (File.Exists(stubFilePath))
        {
            paths.Add(_stubsDirectoryPath);
        }

        if (!string.IsNullOrWhiteSpace(additionalPythonPath))
        {
            paths.Add(additionalPythonPath);
        }

        return paths.Count == 0 ? null : string.Join(Path.PathSeparator, paths);
    }

    private void TryRefreshRuntimeStubFile(VapourSynthLanguageFeaturesSnapshot snapshot)
    {
        try
        {
            var stubContent = VapourSynthStubGenerator.GenerateStub(snapshot);
            var hash = VapourSynthStubGenerator.ComputeContentHash(stubContent);
            Directory.CreateDirectory(_stubsDirectoryPath);
            var stubFilePath = Path.Combine(_stubsDirectoryPath, "vapoursynth.pyi");
            var hashFilePath = Path.Combine(_stubsDirectoryPath, "vapoursynth.pyi.sha256");

            if (File.Exists(stubFilePath) && File.Exists(hashFilePath))
            {
                var existingHash = File.ReadAllText(hashFilePath).Trim();
                if (string.Equals(existingHash, hash, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }
            }

            File.WriteAllText(stubFilePath, stubContent, new UTF8Encoding(false));
            File.WriteAllText(hashFilePath, hash, new UTF8Encoding(false));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to refresh VapourSynth runtime stub: {ex.Message}");
        }
    }

    private sealed record ScriptDiagnosticRequest(string FilePath, string Content);
}
