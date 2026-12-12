using System.Diagnostics;
using System.Text;
using System.Text.Json;
using FlowEncode.Application;

namespace FlowEncode.Infrastructure;

// The language service serializes requests. Disposal may race a pending read.
internal sealed class DiagnosticsWorker : IDisposable
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private readonly object _gate = new();
    private Process? _process;
    private bool _disposed;
    private long _version = -1;
    private long _request;

    internal int? ProcessId
    {
        get
        {
            lock (_gate)
            {
                try
                {
                    return _process is { HasExited: false } process ? process.Id : null;
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }
    }

    private Process EnsureStarted(string path, string helper)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_process is { HasExited: false }
                && string.Equals(_process.StartInfo.FileName, path, StringComparison.OrdinalIgnoreCase))
            {
                return _process;
            }

            Reset();
            var start = new ProcessStartInfo(path)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                CreateNoWindow = true,
                ArgumentList = { "-I", "-S", "-X", "utf8", "-u", helper, "--worker" }
            };
            using var _ = ErrorDialogSuppression.Enter();
            return _process = Process.Start(start) ?? throw new IOException("Cannot start diagnostics worker.");
        }
    }

    internal async Task<VapourSynthScriptDiagnosticResult?> DiagnoseAsync(
        string path, string helper, string filePath, string source, JsonElement? index, long version, CancellationToken token)
    {
        var process = EnsureStarted(path, helper);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        try
        {
            if (index is null && _version != -1)
            {
                await ExchangeAsync(process, new { type = "clearIndex" }, deadline.Token);
                _version = -1;
            }
            if (index.HasValue && version != _version)
            {
                var ack = await ExchangeAsync(process, new { type = "setIndex", indexVersion = version, index }, deadline.Token);
                if (ack.GetProperty("indexVersion").GetInt64() != version)
                {
                    throw new InvalidDataException("Unexpected diagnostics index version.");
                }
                _version = version;
            }
            var requestId = ++_request;
            var reply = await ExchangeAsync(process, new { type = "diagnose", requestId, source, filePath }, deadline.Token);
            if (reply.GetProperty("requestId").GetInt64() != requestId)
            {
                throw new InvalidDataException("Unexpected diagnostics response.");
            }
            return reply.TryGetProperty("needsIndex", out _) ? null :
                reply.Deserialize<VapourSynthScriptDiagnosticResult>(Web);
        }
        catch
        {
            Reset();
            throw;
        }
    }

    private static async Task<JsonElement> ExchangeAsync(Process process, object request, CancellationToken token)
    {
        await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request).AsMemory(), token);
        await process.StandardInput.FlushAsync(token);
        var line = await process.StandardOutput.ReadLineAsync(token) ?? throw new EndOfStreamException();
        var response = JsonSerializer.Deserialize<JsonElement>(line);
        if (response.TryGetProperty("error", out var error))
        {
            throw new InvalidDataException(error.GetString());
        }
        return response;
    }

    internal void Reset()
    {
        lock (_gate)
        {
            _version = -1;
            using var process = _process;
            _process = null;
            try
            {
                if (process is { HasExited: false })
                {
                    process.Kill();
                    process.WaitForExit(1000);
                }
            }
            catch (Exception) { }
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _disposed = true;
            Reset();
        }
    }
}
