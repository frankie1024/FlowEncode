namespace FlowEncode.Application;

public sealed record PreviewBasketFrameMetadata(
    string? PictureType = null,
    string? Category = null);

/// <summary>Keeps comparison baskets for the lifetime of the application.</summary>
public sealed class PreviewBasketStore
{
    private readonly Dictionary<string, int[]> _framesByTarget = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<int, PreviewBasketFrameMetadata>> _metadataByTarget = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<int> Load(string targetKey) =>
        _framesByTarget.TryGetValue(targetKey, out var frames) ? frames.ToArray() : [];

    public PreviewBasketFrameMetadata? GetMetadata(string targetKey, int frameNumber) =>
        _metadataByTarget.TryGetValue(targetKey, out var map) && map.TryGetValue(frameNumber, out var metadata)
            ? metadata
            : null;

    public void SaveMetadata(string targetKey, int frameNumber, PreviewBasketFrameMetadata metadata)
    {
        if (string.IsNullOrWhiteSpace(metadata.PictureType) && string.IsNullOrWhiteSpace(metadata.Category))
        {
            return;
        }

        if (!_metadataByTarget.TryGetValue(targetKey, out var map))
        {
            map = [];
            _metadataByTarget[targetKey] = map;
        }

        map[frameNumber] = metadata;
    }

    public void Save(string targetKey, IEnumerable<int> frames)
    {
        var snapshot = frames.Distinct().Order().ToArray();
        if (snapshot.Length == 0)
        {
            _framesByTarget.Remove(targetKey);
            _metadataByTarget.Remove(targetKey);
        }
        else
        {
            _framesByTarget[targetKey] = snapshot;
            if (_metadataByTarget.TryGetValue(targetKey, out var map))
            {
                var keep = snapshot.ToHashSet();
                foreach (var stale in map.Keys.Where(k => !keep.Contains(k)).ToArray())
                {
                    map.Remove(stale);
                }
            }
        }
    }

    public void SaveVisibleFrames(string targetKey, int totalFrames, IEnumerable<int> frames)
    {
        // A shorter output can hide bookmarks that are still valid in a longer output.
        var hiddenFrames = Load(targetKey).Where(frame => frame >= totalFrames);
        Save(targetKey, frames.Concat(hiddenFrames));
    }

    public static string GetTargetKey(VapourSynthPreviewOpenRequest request)
    {
        if (!string.IsNullOrWhiteSpace(request.PreviewTargetKey))
        {
            return request.PreviewTargetKey;
        }

        if (!string.IsNullOrWhiteSpace(request.SourceFilePath))
        {
            try
            {
                return $"file:{Path.GetFullPath(request.SourceFilePath)}";
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
            {
                return $"file:{request.SourceFilePath.Trim()}";
            }
        }

        return $"buffer:{request.WorkingDirectory}|{request.DisplayName}";
    }

    public static string GetFilePairKey(string sourceAPath, string sourceBPath) =>
        $"compare:{Path.GetFullPath(sourceAPath)}|{Path.GetFullPath(sourceBPath)}";

    public static string GetCurrentVsFileKey(VapourSynthPreviewOpenRequest request, int outputIndex, string sourceBPath) =>
        $"compare-output:{GetTargetKey(request)}|{outputIndex}|{Path.GetFullPath(sourceBPath)}";
}
