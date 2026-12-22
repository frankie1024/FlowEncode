using System.Collections.Concurrent;
using FlowEncode.Application;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

public sealed class CachedSourceMetadataService : ISourceMetadataSnapshotService
{
    private const int MaxScriptCacheEntries = 64;
    private const long MaxScriptBytes = 256 * 1024;

    private readonly SourceVideoInfoProbe _probe;
    private readonly ConcurrentDictionary<string, CachedScriptEntry> _scriptCache = new(StringComparer.OrdinalIgnoreCase);

    private sealed record CachedScriptEntry(long Length, long LastWriteTicks, string Content);

    public CachedSourceMetadataService(LocalAppPaths paths, IAppSettingsService settingsService)
    {
        var toolLocator = new ExternalToolLocator(paths, settingsService);
        _probe = new SourceVideoInfoProbe(toolLocator);
    }

    public SourceVideoMetadataSnapshot? TryGetCached(string? sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            return null;
        }

        InputPipelineKind pipelineKind;
        try
        {
            pipelineKind = InputSourceSupport.ResolvePipelineKind(sourcePath);
        }
        catch (NotSupportedException)
        {
            return null;
        }

        var cached = _probe.TryGetCached(sourcePath, pipelineKind);
        return cached is null ? null : ToSnapshot(cached, pipelineKind);
    }

    public Task<SourceVideoMetadataSnapshot?> ProbeLightweightAsync(
        string? sourcePath,
        bool yieldToActiveWork = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            return Task.FromResult<SourceVideoMetadataSnapshot?>(null);
        }

        InputPipelineKind pipelineKind;
        try
        {
            pipelineKind = InputSourceSupport.ResolvePipelineKind(sourcePath);
        }
        catch (NotSupportedException)
        {
            return Task.FromResult<SourceVideoMetadataSnapshot?>(null);
        }

        // Fast path: O(1) cache hit without spawning any process or touching disk beyond stat.
        var cached = _probe.TryGetCached(sourcePath, pipelineKind);
        if (cached is not null)
        {
            return Task.FromResult<SourceVideoMetadataSnapshot?>(ToSnapshot(cached, pipelineKind));
        }

        // Never cold-launch Python/vspipe or AviSynth for script files during editing/preflight:
        // heavy filters (QTGMC/BM3D/BestSource) could spike RAM/CPU/disk IO.
        if (pipelineKind is InputPipelineKind.VapourSynth or InputPipelineKind.AviSynth or InputPipelineKind.RawYuvFile)
        {
            return Task.FromResult<SourceVideoMetadataSnapshot?>(null);
        }

        // Yield disk/CPU IO while encoding or demux jobs are actively running.
        if (yieldToActiveWork)
        {
            return Task.FromResult<SourceVideoMetadataSnapshot?>(null);
        }

        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!File.Exists(sourcePath))
            {
                return (SourceVideoMetadataSnapshot?)null;
            }

            try
            {
                var info = _probe.Probe(sourcePath, pipelineKind, progress: null, cancellationToken, allowCached: true);
                return info is null ? null : ToSnapshot(info, pipelineKind);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                return null;
            }
        }, cancellationToken);
    }

    public string? TryReadCachedScriptText(string? scriptPath)
    {
        if (string.IsNullOrWhiteSpace(scriptPath))
        {
            return null;
        }

        var extension = Path.GetExtension(scriptPath);
        if (!string.Equals(extension, ".vpy", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(extension, ".py", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            var fullPath = Path.GetFullPath(scriptPath.Trim());
            var info = new FileInfo(fullPath);
            if (!info.Exists || info.Length == 0 || info.Length > MaxScriptBytes)
            {
                return null;
            }

            if (_scriptCache.TryGetValue(fullPath, out var cached)
                && cached.Length == info.Length
                && cached.LastWriteTicks == info.LastWriteTimeUtc.Ticks)
            {
                return cached.Content;
            }

            var content = File.ReadAllText(fullPath);
            if (_scriptCache.Count >= MaxScriptCacheEntries)
            {
                _scriptCache.Clear();
            }

            _scriptCache[fullPath] = new CachedScriptEntry(info.Length, info.LastWriteTimeUtc.Ticks, content);
            return content;
        }
        catch
        {
            return null;
        }
    }

    public void InvalidateScriptCache(string? scriptPath)
    {
        if (string.IsNullOrWhiteSpace(scriptPath))
        {
            return;
        }

        try
        {
            _scriptCache.TryRemove(Path.GetFullPath(scriptPath.Trim()), out _);
        }
        catch
        {
        }
    }

    private static SourceVideoMetadataSnapshot ToSnapshot(SourceVideoInfo info, InputPipelineKind pipelineKind) =>
        new(
            info.Width,
            info.Height,
            info.BitDepth,
            info.PixelFormat,
            info.ColorRange,
            info.ColorPrimaries,
            info.ColorTransfer,
            info.ColorMatrix,
            info.MasteringDisplay,
            info.ContentLightLevel,
            IsFromScript: pipelineKind is InputPipelineKind.VapourSynth or InputPipelineKind.AviSynth);
}
