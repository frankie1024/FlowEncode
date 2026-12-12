using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace FlowEncode.Application;

public interface ISlowPicsUploadService
{
    SlowPicsAccountStatus GetAccountStatus();

    Task<SlowPicsAccountStatus> SignInAsync(
        string username,
        string password,
        bool rememberCredentials = true,
        CancellationToken cancellationToken = default);

    Task SignOutAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<SlowPicsTag>> GetTagsAsync(CancellationToken cancellationToken = default);

    Task<SlowPicsUploadResult> UploadAsync(
        SlowPicsUploadRequest request,
        IProgress<SlowPicsUploadProgress>? progress = null,
        CancellationToken cancellationToken = default);
}

public sealed record SlowPicsAccountStatus(
    bool IsSignedIn,
    string? Username,
    bool HasSavedCredentials,
    bool HasActiveSessionCookies)
{
    public static SlowPicsAccountStatus Anonymous { get; } = new(false, null, false, false);
}

public sealed record SlowPicsTag(
    string Value,
    string Label);

public sealed record SlowPicsComparisonImage(
    string FilePath,
    int FrameNumber,
    string Timecode,
    string? PictureType = null,
    string? GroupLabel = null);

public sealed record SlowPicsComparisonSource(
    string Name,
    IReadOnlyList<SlowPicsComparisonImage> Images);

public sealed record SlowPicsUploadRequest(
    string CollectionName,
    IReadOnlyList<SlowPicsComparisonSource> Sources,
    bool IsPublic = false,
    bool IsNsfw = false,
    int RemoveAfterDays = 0,
    string? TmdbId = null,
    IReadOnlyList<string>? Tags = null,
    bool AppendPictureTypeToImageName = true,
    string? BrowserId = null);

public enum SlowPicsUploadStage
{
    PreparingSession,
    HashingImages,
    CreatingComparison,
    UploadingImages,
    Completed
}

public sealed record SlowPicsUploadProgress(
    SlowPicsUploadStage Stage,
    int CompletedImages,
    int TotalImages,
    string? CollectionUrl = null);

public sealed record SlowPicsUploadResult(
    string CollectionUrl,
    string CollectionKey,
    int UploadedImages,
    int SkippedImages,
    string BrowserId,
    bool UploadedAsSignedInUser = false,
    string? SignedInUsername = null);

public sealed class SlowPicsSessionExpiredException : InvalidOperationException
{
    public SlowPicsSessionExpiredException(string? username, bool hadSavedCredentials, string message)
        : base(message)
    {
        Username = username;
        HadSavedCredentials = hadSavedCredentials;
    }

    public string? Username { get; }

    public bool HadSavedCredentials { get; }
}
