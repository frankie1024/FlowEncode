using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using FlowEncode.Application;

namespace FlowEncode.Infrastructure;

public sealed partial class SlowPicsUploadService : ISlowPicsUploadService
{
    public const string BaseUrl = "https://slow.pics";
    private const int MaxConcurrentUploads = 6;
    private const int MaxImageUploadAttempts = 5;

    private static readonly Uri BaseUri = new(BaseUrl);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly Func<CookieContainer, HttpMessageHandler> _handlerFactory;
    private readonly Func<TimeSpan, CancellationToken, Task> _delayAsync;
    private readonly ISlowPicsAuthStore? _authStore;
    private readonly string _userAgent;
    private long _authGeneration;

    public SlowPicsUploadService(LocalAppPaths paths)
        : this(
            CreateDefaultHandler,
            static (delay, ct) => Task.Delay(delay, ct),
            new DpapiSlowPicsAuthStore(paths.SlowPicsAuthPath))
    {
    }

    internal SlowPicsUploadService(
        Func<CookieContainer, HttpMessageHandler> handlerFactory,
        Func<TimeSpan, CancellationToken, Task>? delayAsync = null,
        ISlowPicsAuthStore? authStore = null)
    {
        _handlerFactory = handlerFactory ?? throw new ArgumentNullException(nameof(handlerFactory));
        _delayAsync = delayAsync ?? (static (delay, ct) => Task.Delay(delay, ct));
        _authStore = authStore;
        _userAgent = BuildUserAgent();
    }

    public SlowPicsAccountStatus GetAccountStatus()
    {
        if (_authStore is null)
        {
            return SlowPicsAccountStatus.Anonymous;
        }

        var stored = _authStore.Load();
        if (stored.IsEmpty)
        {
            return SlowPicsAccountStatus.Anonymous;
        }

        var isSignedIn = !string.IsNullOrWhiteSpace(stored.Username) && (stored.HasCookies || stored.HasCredentials);
        return new SlowPicsAccountStatus(
            isSignedIn,
            string.IsNullOrWhiteSpace(stored.Username) ? null : stored.Username.Trim(),
            stored.HasCredentials,
            stored.HasCookies);
    }

    public async Task<SlowPicsAccountStatus> SignInAsync(
        string username,
        string password,
        bool rememberCredentials = true,
        CancellationToken cancellationToken = default)
    {
        var cleanUser = username?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(cleanUser) || string.IsNullOrEmpty(password))
        {
            throw new ArgumentException("Username and password are required.");
        }

        var cookies = new CookieContainer();
        using var handler = _handlerFactory(cookies);
        using var client = CreateHttpClient(handler, TimeSpan.FromSeconds(30));

        // Grab initial XSRF token from /comparison (matching vsview-comp).
        using (var initResp = await client.GetAsync("/comparison", cancellationToken).ConfigureAwait(false))
        {
            ThrowIfRateLimited(initResp);
            initResp.EnsureSuccessStatusCode();
        }

        ApplyXsrfHeader(client, cookies);

        var loggedIn = await PerformLoginAsync(client, cookies, cleanUser, password, cancellationToken).ConfigureAwait(false);
        if (!loggedIn)
        {
            throw new InvalidOperationException("slow.pics rejected the sign-in request. Check your username and password.");
        }

        var cookieSnapshot = ExtractCookies(cookies);
        var stored = new SlowPicsStoredAuth(
            cleanUser,
            rememberCredentials ? password : null,
            cookieSnapshot);
        _authStore?.Save(stored);
        Interlocked.Increment(ref _authGeneration);

        return new SlowPicsAccountStatus(
            IsSignedIn: true,
            Username: cleanUser,
            HasSavedCredentials: rememberCredentials,
            HasActiveSessionCookies: cookieSnapshot.Count > 0);
    }

    public Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Interlocked.Increment(ref _authGeneration);
        _authStore?.Clear();
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<SlowPicsTag>> GetTagsAsync(CancellationToken cancellationToken = default)
    {
        var cookies = new CookieContainer();
        using var handler = _handlerFactory(cookies);
        using var client = CreateHttpClient(handler, TimeSpan.FromSeconds(20));

        using var response = await client.GetAsync("/api/tags", cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var items = JsonSerializer.Deserialize<List<SlowPicsTagDto>>(json, JsonOptions) ?? [];
        return items
            .Where(static item => !string.IsNullOrWhiteSpace(item.Value))
            .Select(static item => new SlowPicsTag(
                item.Value!.Trim(),
                string.IsNullOrWhiteSpace(item.Label) ? item.Value.Trim() : item.Label.Trim()))
            .ToArray();
    }

    public async Task<SlowPicsUploadResult> UploadAsync(
        SlowPicsUploadRequest request,
        IProgress<SlowPicsUploadProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ValidateRequest(request);

        var totalImages = request.Sources.Sum(static s => s.Images.Count);
        var browserId = string.IsNullOrWhiteSpace(request.BrowserId)
            ? Guid.NewGuid().ToString()
            : request.BrowserId.Trim();

        var authGeneration = Volatile.Read(ref _authGeneration);
        var storedAuth = _authStore?.Load() ?? SlowPicsStoredAuth.Empty;
        var cookies = new CookieContainer();
        if (storedAuth.HasCookies && storedAuth.Cookies is not null)
        {
            ApplyStoredCookies(cookies, storedAuth.Cookies);
        }

        using var handler = _handlerFactory(cookies);
        using var client = CreateHttpClient(handler, TimeSpan.FromSeconds(60));

        progress?.Report(new SlowPicsUploadProgress(SlowPicsUploadStage.PreparingSession, 0, totalImages));
        var sessionState = await PrepareSessionAsync(client, cookies, browserId, storedAuth, authGeneration, cancellationToken).ConfigureAwait(false);
        browserId = sessionState.BrowserId;

        progress?.Report(new SlowPicsUploadProgress(SlowPicsUploadStage.HashingImages, 0, totalImages));
        var hashes = await ComputeImageHashesAsync(request, cancellationToken).ConfigureAwait(false);

        progress?.Report(new SlowPicsUploadProgress(SlowPicsUploadStage.CreatingComparison, 0, totalImages));
        var isComparison = request.Sources.Count > 1;
        var uploadPath = isComparison ? "/upload/comparison" : "/upload/collection";
        var formFields = BuildCreatePayload(request, browserId, hashes);

        using var createContent = new FormUrlEncodedContent(formFields);
        using var createResponse = await client.PostAsync(uploadPath, createContent, cancellationToken).ConfigureAwait(false);
        ThrowIfRateLimited(createResponse);

        if (!createResponse.IsSuccessStatusCode)
        {
            var errorHeader = TryGetHeader(createResponse.Headers, "X-Error-Message");
            var body = await createResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var detail = !string.IsNullOrWhiteSpace(errorHeader)
                ? errorHeader
                : string.IsNullOrWhiteSpace(body) ? createResponse.ReasonPhrase : body.Trim();
            throw new InvalidOperationException($"slow.pics rejected the comparison ({(int)createResponse.StatusCode}): {detail}");
        }

        var createJson = await createResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var createData = JsonSerializer.Deserialize<SlowPicsUploadResponseDto>(createJson, JsonOptions)
            ?? throw new InvalidOperationException("slow.pics returned an empty comparison response.");

        if (string.IsNullOrWhiteSpace(createData.CollectionUuid) || string.IsNullOrWhiteSpace(createData.Key) || createData.Images is null)
        {
            throw new InvalidOperationException("slow.pics returned an incomplete comparison response.");
        }

        var collectionUrl = $"{BaseUrl}/c/{createData.Key}";
        var completeSet = new HashSet<string>(createData.CompleteImageUuids ?? [], StringComparer.Ordinal);
        var pendingUploads = new List<(string ImageUuid, string FilePath)>();
        var skippedCount = 0;

        for (var sourceIndex = 0; sourceIndex < request.Sources.Count; sourceIndex++)
        {
            var images = request.Sources[sourceIndex].Images;
            for (var frameIndex = 0; frameIndex < images.Count; frameIndex++)
            {
                var imageUuid = ResolveImageUuid(createData.Images, isComparison, frameIndex, sourceIndex);
                if (completeSet.Contains(imageUuid))
                {
                    skippedCount++;
                }
                else
                {
                    pendingUploads.Add((imageUuid, images[frameIndex].FilePath));
                }
            }
        }

        var completedCount = skippedCount;
        progress?.Report(new SlowPicsUploadProgress(SlowPicsUploadStage.UploadingImages, completedCount, totalImages, collectionUrl));

        if (pendingUploads.Count > 0)
        {
            using var semaphore = new SemaphoreSlim(MaxConcurrentUploads, MaxConcurrentUploads);
            var uploadTasks = pendingUploads.Select(async item =>
            {
                await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    await UploadSingleImageAsync(
                        client,
                        createData.CollectionUuid,
                        item.ImageUuid,
                        item.FilePath,
                        browserId,
                        cancellationToken).ConfigureAwait(false);

                    var nowDone = Interlocked.Increment(ref completedCount);
                    progress?.Report(new SlowPicsUploadProgress(SlowPicsUploadStage.UploadingImages, nowDone, totalImages, collectionUrl));
                }
                finally
                {
                    semaphore.Release();
                }
            }).ToArray();

            await Task.WhenAll(uploadTasks).ConfigureAwait(false);
        }

        if (sessionState.IsSignedIn)
        {
            TrySaveRefreshedCookies(storedAuth, cookies, authGeneration);
        }

        progress?.Report(new SlowPicsUploadProgress(SlowPicsUploadStage.Completed, totalImages, totalImages, collectionUrl));
        return new SlowPicsUploadResult(
            collectionUrl,
            createData.Key,
            pendingUploads.Count,
            skippedCount,
            browserId,
            sessionState.IsSignedIn,
            sessionState.SignedInUsername);
    }

    internal static Dictionary<string, string> BuildCreatePayload(
        SlowPicsUploadRequest request,
        string browserId,
        IReadOnlyDictionary<string, string> imageHashes)
    {
        var isComparison = request.Sources.Count > 1;
        var payload = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["collectionName"] = string.IsNullOrWhiteSpace(request.CollectionName) ? "Untitled" : request.CollectionName.Trim(),
            ["optimizeImages"] = "true",
            ["desiredFileType"] = "image/png",
            ["hentai"] = request.IsNsfw ? "true" : "false",
            ["public"] = request.IsPublic ? "true" : "false",
            ["visibility"] = request.IsPublic ? "PUBLIC" : "LINK_ONLY",
            ["removeAfter"] = request.RemoveAfterDays >= 1 ? request.RemoveAfterDays.ToString(CultureInfo.InvariantCulture) : string.Empty,
            ["browserId"] = browserId
        };

        if (isComparison)
        {
            payload["canvasMode"] = "none";
            payload["imageFit"] = "none";

            var frameCount = request.Sources[0].Images.Count;
            for (var j = 0; j < frameCount; j++)
            {
                var reference = request.Sources[0].Images[j];
                var groupName = !string.IsNullOrWhiteSpace(reference.GroupLabel)
                    ? reference.GroupLabel.Trim()
                    : $"{reference.Timecode} / {reference.FrameNumber}";
                payload[$"comparisons[{j}].name"] = groupName;
                payload[$"comparisons[{j}].hentai"] = request.IsNsfw ? "true" : "false";

                for (var i = 0; i < request.Sources.Count; i++)
                {
                    var source = request.Sources[i];
                    var img = source.Images[j];
                    payload[$"comparisons[{j}].images[{i}].name"] = FormatImageDisplayName(
                        source.Name,
                        img.PictureType,
                        request.AppendPictureTypeToImageName);
                }
            }
        }
        else
        {
            var source = request.Sources[0];
            for (var j = 0; j < source.Images.Count; j++)
            {
                var img = source.Images[j];
                var displaySource = FormatImageDisplayName(source.Name, img.PictureType, request.AppendPictureTypeToImageName);
                payload[$"images[{j}].name"] = $"{img.Timecode} / {img.FrameNumber} - {displaySource}";
            }
        }

        if (request.IsPublic && request.Tags is { Count: > 0 })
        {
            var tagIndex = 0;
            foreach (var tag in request.Tags)
            {
                if (!string.IsNullOrWhiteSpace(tag))
                {
                    payload[$"tags[{tagIndex++}]"] = tag.Trim();
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(request.TmdbId))
        {
            payload["tmdbId"] = request.TmdbId.Trim();
        }

        foreach (var (key, hash) in imageHashes)
        {
            payload[key] = hash;
        }

        return payload;
    }

    private static string FormatImageDisplayName(string sourceName, string? pictureType, bool appendPictureType)
    {
        var cleanName = string.IsNullOrWhiteSpace(sourceName) ? "Output" : sourceName.Trim();
        if (!appendPictureType || string.IsNullOrWhiteSpace(pictureType))
        {
            return cleanName;
        }

        var pt = pictureType.Trim().ToUpperInvariant();
        if (pt == "?" || pt == "N/A")
        {
            return cleanName;
        }

        if (cleanName.EndsWith($"({pt})", StringComparison.OrdinalIgnoreCase))
        {
            return cleanName;
        }

        return $"{cleanName} ({pt})";
    }

    private async Task<(string BrowserId, bool IsSignedIn, string? SignedInUsername)> PrepareSessionAsync(
        HttpClient client,
        CookieContainer cookies,
        string browserId,
        SlowPicsStoredAuth storedAuth,
        long expectedAuthGeneration,
        CancellationToken cancellationToken)
    {
        string homepageHtml;
        using (var response = await client.GetAsync("/comparison", cancellationToken).ConfigureAwait(false))
        {
            ThrowIfRateLimited(response);
            response.EnsureSuccessStatusCode();
            homepageHtml = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }

        var existingBrowserId = GetCookieValue(cookies, "BROWSER-ID");
        if (!string.IsNullOrWhiteSpace(existingBrowserId))
        {
            browserId = existingBrowserId;
        }
        else
        {
            cookies.Add(BaseUri, new Cookie("BROWSER-ID", browserId, "/"));
        }

        ApplyXsrfHeader(client, cookies);

        if (storedAuth.IsEmpty)
        {
            return (browserId, false, null);
        }

        if (ContainsLogoutMarker(homepageHtml))
        {
            TrySaveRefreshedCookies(storedAuth, cookies, expectedAuthGeneration);
            return (browserId, true, storedAuth.Username);
        }

        // Cookies expired or missing: attempt automatic re-login if credentials were saved.
        if (storedAuth.HasCredentials && !string.IsNullOrWhiteSpace(storedAuth.Username) && !string.IsNullOrEmpty(storedAuth.Password))
        {
            var reloggedIn = await PerformLoginAsync(
                client,
                cookies,
                storedAuth.Username,
                storedAuth.Password,
                cancellationToken).ConfigureAwait(false);

            if (reloggedIn)
            {
                if (string.IsNullOrWhiteSpace(GetCookieValue(cookies, "XSRF-TOKEN")))
                {
                    using var refreshResp = await client.GetAsync("/comparison", cancellationToken).ConfigureAwait(false);
                    ThrowIfRateLimited(refreshResp);
                    refreshResp.EnsureSuccessStatusCode();
                }

                ApplyXsrfHeader(client, cookies);
                TrySaveRefreshedCookies(storedAuth, cookies, expectedAuthGeneration);
                return (browserId, true, storedAuth.Username);
            }
        }

        // Never silently downgrade a signed-in user to an anonymous upload.
        if (_authStore is not null && Volatile.Read(ref _authGeneration) == expectedAuthGeneration)
        {
            _authStore.Clear();
            Interlocked.Increment(ref _authGeneration);
        }

        var message = storedAuth.HasCredentials
            ? "Your slow.pics session expired and automatic re-login failed. Saved credentials were cleared; please sign in again or retry to upload anonymously."
            : "Your slow.pics session expired. Please sign in again or retry to upload anonymously.";
        throw new SlowPicsSessionExpiredException(storedAuth.Username, storedAuth.HasCredentials, message);
    }

    private void TrySaveRefreshedCookies(SlowPicsStoredAuth storedAuth, CookieContainer cookies, long expectedAuthGeneration)
    {
        if (_authStore is null || Volatile.Read(ref _authGeneration) != expectedAuthGeneration)
        {
            return;
        }

        var current = _authStore.Load();
        if (current.IsEmpty || !string.Equals(current.Username, storedAuth.Username, StringComparison.Ordinal))
        {
            return;
        }

        _authStore.Save(storedAuth with { Cookies = ExtractCookies(cookies) });
    }

    private async Task<bool> PerformLoginAsync(
        HttpClient client,
        CookieContainer cookies,
        string username,
        string password,
        CancellationToken cancellationToken)
    {
        ApplyXsrfHeader(client, cookies);

        string loginHtml;
        using (var loginPage = await client.GetAsync("/login", cancellationToken).ConfigureAwait(false))
        {
            ThrowIfRateLimited(loginPage);
            loginPage.EnsureSuccessStatusCode();
            loginHtml = await loginPage.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }

        var csrfToken = ExtractCsrfToken(loginHtml);
        if (string.IsNullOrWhiteSpace(csrfToken))
        {
            return false;
        }

        var form = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["username"] = username,
            ["password"] = password,
            ["_csrf"] = csrfToken,
            ["remember-me"] = "on"
        };

        string postHtml;
        Uri? finalUri;
        using (var content = new FormUrlEncodedContent(form))
        using (var loginResp = await client.PostAsync("/login", content, cancellationToken).ConfigureAwait(false))
        {
            ThrowIfRateLimited(loginResp);
            if (!loginResp.IsSuccessStatusCode)
            {
                return false;
            }

            finalUri = loginResp.RequestMessage?.RequestUri;
            postHtml = await loginResp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        }

        if (ContainsLogoutMarker(postHtml))
        {
            ApplyXsrfHeader(client, cookies);
            return true;
        }

        if (finalUri is not null && finalUri.AbsolutePath.StartsWith("/login", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        using var verifyResp = await client.GetAsync("/comparison", cancellationToken).ConfigureAwait(false);
        if (!verifyResp.IsSuccessStatusCode)
        {
            return false;
        }

        var verifyHtml = await verifyResp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        ApplyXsrfHeader(client, cookies);
        return ContainsLogoutMarker(verifyHtml);
    }

    internal static string? ExtractCsrfToken(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return null;
        }

        var match = CsrfNameFirstRegex().Match(html);
        if (match.Success)
        {
            return match.Groups["token"].Value;
        }

        match = CsrfValueFirstRegex().Match(html);
        return match.Success ? match.Groups["token"].Value : null;
    }

    private static bool ContainsLogoutMarker(string? html) =>
        !string.IsNullOrWhiteSpace(html)
        && html.Contains("id=\"logoutBtn\"", StringComparison.Ordinal);

    private static void ApplyXsrfHeader(HttpClient client, CookieContainer cookies)
    {
        var xsrfToken = GetCookieValue(cookies, "XSRF-TOKEN");
        if (!string.IsNullOrWhiteSpace(xsrfToken))
        {
            client.DefaultRequestHeaders.Remove("X-XSRF-TOKEN");
            client.DefaultRequestHeaders.TryAddWithoutValidation("X-XSRF-TOKEN", xsrfToken);
        }
    }

    private static void ApplyStoredCookies(CookieContainer container, IReadOnlyDictionary<string, string> stored)
    {
        foreach (var (name, value) in stored)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            try
            {
                container.Add(BaseUri, new Cookie(name.Trim(), value ?? string.Empty, "/"));
            }
            catch
            {
            }
        }
    }

    private static Dictionary<string, string> ExtractCookies(CookieContainer container)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (Cookie cookie in container.GetCookies(BaseUri))
        {
            if (!string.IsNullOrWhiteSpace(cookie.Name))
            {
                result[cookie.Name] = cookie.Value ?? string.Empty;
            }
        }

        return result;
    }

    private static void ThrowIfRateLimited(HttpResponseMessage response)
    {
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
        {
            var waitSeconds = (int)Math.Ceiling(ParseRetryAfterSeconds(response.Headers, 60));
            throw new InvalidOperationException($"slow.pics rate limit reached. Please retry after {waitSeconds}s.");
        }
    }

    private static async Task<Dictionary<string, string>> ComputeImageHashesAsync(
        SlowPicsUploadRequest request,
        CancellationToken cancellationToken)
    {
        var isComparison = request.Sources.Count > 1;
        var frameCount = request.Sources[0].Images.Count;
        var maxConcurrentHashes = Math.Max(1, Math.Min(Environment.ProcessorCount, MaxConcurrentUploads));
        using var hashSemaphore = new SemaphoreSlim(maxConcurrentHashes, maxConcurrentHashes);
        var tasks = new List<Task<(string Key, string Hash)>>(frameCount * request.Sources.Count);

        for (var j = 0; j < frameCount; j++)
        {
            for (var i = 0; i < request.Sources.Count; i++)
            {
                var filePath = request.Sources[i].Images[j].FilePath;
                var key = isComparison
                    ? $"comparisons[{j}].images[{i}].hashSum"
                    : $"images[{j}].hashSum";

                tasks.Add(HashSingleFileThrottledAsync(key, filePath, hashSemaphore, cancellationToken));
            }
        }

        var results = await Task.WhenAll(tasks).ConfigureAwait(false);
        return results.ToDictionary(static r => r.Key, static r => r.Hash, StringComparer.Ordinal);
    }

    private static async Task<(string Key, string Hash)> HashSingleFileThrottledAsync(
        string key,
        string filePath,
        SemaphoreSlim semaphore,
        CancellationToken cancellationToken)
    {
        await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await HashSingleFileAsync(key, filePath, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            semaphore.Release();
        }
    }

    private static async Task<(string Key, string Hash)> HashSingleFileAsync(
        string key,
        string filePath,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, useAsync: true);
        var digest = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return (key, Convert.ToHexString(digest).ToLowerInvariant());
    }

    private async Task UploadSingleImageAsync(
        HttpClient client,
        string collectionUuid,
        string imageUuid,
        string imagePath,
        string browserId,
        CancellationToken cancellationToken)
    {
        var fileName = Path.GetFileName(imagePath);
        var endpoint = $"/upload/image/{imageUuid}";

        for (var attempt = 0; attempt < MaxImageUploadAttempts; attempt++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            using var multipart = new MultipartFormDataContent();
            multipart.Add(new StringContent(collectionUuid), "collectionUuid");
            multipart.Add(new StringContent(imageUuid), "imageUuid");
            multipart.Add(new StringContent(browserId), "browserId");

            await using var fileStream = new FileStream(
                imagePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                bufferSize: 65536,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            var fileContent = new StreamContent(fileStream, 65536);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            multipart.Add(fileContent, "file", fileName);

            try
            {
                using var response = await client.PostAsync(endpoint, multipart, cancellationToken).ConfigureAwait(false);
                if (response.StatusCode == HttpStatusCode.BadRequest)
                {
                    var errorMessage = TryGetHeader(response.Headers, "X-Error-Message");
                    if (string.Equals(errorMessage, "IMAGE_IS_COMPLETE", StringComparison.Ordinal))
                    {
                        return;
                    }

                    throw new InvalidOperationException(string.IsNullOrWhiteSpace(errorMessage)
                        ? $"slow.pics rejected image {fileName} (HTTP 400)."
                        : $"slow.pics rejected image {fileName}: {errorMessage}");
                }

                if (response.StatusCode == HttpStatusCode.TooManyRequests)
                {
                    if (attempt == MaxImageUploadAttempts - 1)
                    {
                        throw new InvalidOperationException($"slow.pics rate limited image {fileName} on every attempt.");
                    }

                    var waitSeconds = Math.Ceiling(ParseRetryAfterSeconds(response.Headers, (attempt + 1) * 2));
                    await _delayAsync(TimeSpan.FromSeconds(waitSeconds), cancellationToken).ConfigureAwait(false);
                    continue;
                }

                response.EnsureSuccessStatusCode();
                return;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (InvalidOperationException)
            {
                throw;
            }
            catch (Exception) when (attempt < MaxImageUploadAttempts - 1)
            {
                await _delayAsync(TimeSpan.FromSeconds((attempt + 1) * 2), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static string ResolveImageUuid(
        List<List<string>> imagesMatrix,
        bool isComparison,
        int frameIndex,
        int sourceIndex)
    {
        if (isComparison)
        {
            if (frameIndex < imagesMatrix.Count && sourceIndex < imagesMatrix[frameIndex].Count)
            {
                return imagesMatrix[frameIndex][sourceIndex];
            }
        }
        else
        {
            if (imagesMatrix.Count > 0 && frameIndex < imagesMatrix[0].Count)
            {
                return imagesMatrix[0][frameIndex];
            }
        }

        throw new InvalidOperationException("slow.pics response image matrix did not match the uploaded images.");
    }

    private static void ValidateRequest(SlowPicsUploadRequest request)
    {
        if (request.Sources is null || request.Sources.Count == 0)
        {
            throw new ArgumentException("At least one comparison source is required.", nameof(request));
        }

        var expectedFrames = request.Sources[0].Images.Count;
        if (expectedFrames == 0)
        {
            throw new ArgumentException("At least one frame is required to upload to slow.pics.", nameof(request));
        }

        if (expectedFrames > 100)
        {
            throw new ArgumentException("slow.pics supports at most 100 comparison frames per upload.", nameof(request));
        }

        foreach (var source in request.Sources)
        {
            if (source.Images.Count != expectedFrames)
            {
                throw new ArgumentException("All sources must have the exact same number of frames.", nameof(request));
            }

            foreach (var image in source.Images)
            {
                if (string.IsNullOrWhiteSpace(image.FilePath) || !File.Exists(image.FilePath))
                {
                    throw new FileNotFoundException("Comparison image file was not found.", image.FilePath);
                }
            }
        }
    }

    private HttpClient CreateHttpClient(HttpMessageHandler handler, TimeSpan timeout)
    {
        var client = new HttpClient(handler, disposeHandler: false)
        {
            BaseAddress = BaseUri,
            Timeout = timeout
        };

        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept", "*/*");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Origin", BaseUrl);
        client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", $"{BaseUrl}/comparison");
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", _userAgent);
        return client;
    }

    private static SocketsHttpHandler CreateDefaultHandler(CookieContainer cookies) => new()
    {
        CookieContainer = cookies,
        UseCookies = true,
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
        MaxConnectionsPerServer = MaxConcurrentUploads
    };

    private static string? GetCookieValue(CookieContainer cookies, string name)
    {
        foreach (Cookie cookie in cookies.GetCookies(BaseUri))
        {
            if (string.Equals(cookie.Name, name, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(cookie.Value))
            {
                return cookie.Value;
            }
        }

        return null;
    }

    private static string? TryGetHeader(HttpResponseHeaders headers, string name) =>
        headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    private static double ParseRetryAfterSeconds(HttpResponseHeaders headers, double fallbackSeconds)
    {
        if (headers.RetryAfter?.Delta is { } delta)
        {
            return Math.Max(0.0, delta.TotalSeconds);
        }

        var raw = TryGetHeader(headers, "Retry-After");
        if (!string.IsNullOrWhiteSpace(raw)
            && double.TryParse(raw.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
        {
            return Math.Max(0.0, parsed);
        }

        return fallbackSeconds;
    }

    private static string BuildUserAgent()
    {
        var assembly = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? assembly.GetName().Version?.ToString()
            ?? "1.0.0";
        var plusIdx = version.IndexOf('+');
        if (plusIdx > 0)
        {
            version = version[..plusIdx];
        }

        return $"FlowEncode/{version} (https://github.com/frankie1024/FlowEncode)";
    }

    [GeneratedRegex("<input[^>]*name\\s*=\\s*\"_csrf\"[^>]*value\\s*=\\s*\"(?<token>[a-zA-Z0-9\\-_]+)\"[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex CsrfNameFirstRegex();

    [GeneratedRegex("<input[^>]*value\\s*=\\s*\"(?<token>[a-zA-Z0-9\\-_]+)\"[^>]*name\\s*=\\s*\"_csrf\"[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex CsrfValueFirstRegex();

    private sealed class SlowPicsTagDto
    {
        [JsonPropertyName("value")]
        public string? Value { get; set; }

        [JsonPropertyName("label")]
        public string? Label { get; set; }
    }

    private sealed class SlowPicsUploadResponseDto
    {
        [JsonPropertyName("collectionUuid")]
        public string? CollectionUuid { get; set; }

        [JsonPropertyName("key")]
        public string? Key { get; set; }

        [JsonPropertyName("images")]
        public List<List<string>>? Images { get; set; }

        [JsonPropertyName("completeImageUuids")]
        public List<string>? CompleteImageUuids { get; set; }
    }
}
