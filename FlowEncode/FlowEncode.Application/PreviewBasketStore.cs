namespace FlowEncode.Application;

/// <summary>Keeps comparison baskets for the lifetime of the application.</summary>
public sealed class PreviewBasketStore
{
    private readonly Dictionary<string, int[]> _framesByTarget = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<int> Load(string targetKey) =>
        _framesByTarget.TryGetValue(targetKey, out var frames) ? frames.ToArray() : [];

    public void Save(string targetKey, IEnumerable<int> frames)
    {
        var snapshot = frames.Distinct().Order().ToArray();
        if (snapshot.Length == 0)
        {
            _framesByTarget.Remove(targetKey);
        }
        else
        {
            _framesByTarget[targetKey] = snapshot;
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
