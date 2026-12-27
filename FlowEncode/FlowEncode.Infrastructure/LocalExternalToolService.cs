using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using FlowEncode.Application;
using FlowEncode.Domain;
using SharpCompress.Archives.SevenZip;

namespace FlowEncode.Infrastructure;

public sealed class LocalExternalToolService : IExternalToolService, IDisposable
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const string ManagedAv1anRepositoryOverrideVariable = "FLOWENCODE_AV1AN_RELEASE_REPO";
    private const string ManagedVsScopeRepositoryOverrideVariable = "FLOWENCODE_VSSCOPE_RELEASE_REPO";
    private static readonly string[] ManagedAv1anRepositoryCandidates =
    [
        "frankie1024/Av1an"
    ];
    private static readonly string[] ManagedVsScopeRepositoryCandidates =
    [
        "frankie1024/VSScope"
    ];

    private static readonly IReadOnlyDictionary<ExternalToolKind, string[]> ExecutableNames = new Dictionary<ExternalToolKind, string[]>
    {
        [ExternalToolKind.Av1an] = ["av1an.exe", "Av1an.exe"],
        [ExternalToolKind.Ffmpeg] = ["ffmpeg.exe", "ffmpeg64.exe"],
        [ExternalToolKind.VsScope] = ["VSScope.exe", "vsscope.exe"]
    };

    private static readonly IReadOnlyDictionary<ExternalToolKind, string[]> EnvironmentVariableNames = new Dictionary<ExternalToolKind, string[]>
    {
        [ExternalToolKind.Av1an] = ["FLOWENCODE_AV1AN", "AV1AN_PATH", "AV1AN_EXE", "AV1AN"],
        [ExternalToolKind.Ffmpeg] = ["FLOWENCODE_FFMPEG", "FFMPEG_PATH", "FFMPEG_EXE", "FFMPEG"],
        [ExternalToolKind.VsScope] = ["FLOWENCODE_VSSCOPE", "VSSCOPE_EXE", "VSSCOPE_PATH"]
    };

    private readonly LocalAppPaths _paths;
    private readonly HttpClient _apiHttpClient;
    private readonly HttpClient _downloadHttpClient;
    private readonly IAppSettingsService? _settingsService;

    public LocalExternalToolService(
        LocalAppPaths paths,
        IFlowEncodeHttpClientFactory httpClientFactory,
        IAppSettingsService? settingsService = null)
    {
        ArgumentNullException.ThrowIfNull(httpClientFactory);

        _paths = paths;
        _apiHttpClient = httpClientFactory.CreateClient(FlowEncodeHttpClientProfile.Api);
        _downloadHttpClient = httpClientFactory.CreateClient(FlowEncodeHttpClientProfile.Download);
        _settingsService = settingsService;
        MigrateLegacyManagedFiles();
    }

    private AppLanguage GetLanguage() => _settingsService?.Load().Language ?? AppLanguage.Chinese;

    private string T(string en, string zh) => GetLanguage() == AppLanguage.English ? en : zh;

    public IReadOnlyList<DiscoveredExternalToolBinary> DiscoverSystemBinaries()
    {
        var results = new List<DiscoveredExternalToolBinary>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var kind in Enum.GetValues<ExternalToolKind>())
        {
            foreach (var variableName in EnvironmentVariableNames[kind])
            {
                var value = Environment.GetEnvironmentVariable(variableName, EnvironmentVariableTarget.Process)
                    ?? Environment.GetEnvironmentVariable(variableName, EnvironmentVariableTarget.User)
                    ?? Environment.GetEnvironmentVariable(variableName, EnvironmentVariableTarget.Machine);

                var resolvedPath = ExecutablePathResolver.ResolveFromInput(value, ExecutableNames[kind], EnumerateCurrentPathRoots());
                if (string.IsNullOrWhiteSpace(resolvedPath) || !seen.Add($"{kind}:{resolvedPath}"))
                {
                    continue;
                }

                results.Add(CreateCandidate(kind, resolvedPath, ExternalToolBinarySource.Path, variableName));
            }

            foreach (var resolvedPath in EnumeratePathMatches(kind))
            {
                if (!seen.Add($"{kind}:{resolvedPath}"))
                {
                    continue;
                }

                results.Add(CreateCandidate(kind, resolvedPath, ExternalToolBinarySource.Path, "PATH"));
            }
        }

        return results
            .OrderBy(static item => item.Kind)
            .ThenBy(static item => item.Source)
            .ThenBy(static item => item.ExecutablePath, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public DiscoveredExternalToolBinary? ResolveTool(ExternalToolKind kind)
    {
        var localPath = GetLocalToolPath(kind);
        if (File.Exists(localPath))
        {
            return CreateCandidate(kind, localPath, ExternalToolBinarySource.LocalTools, "tools");
        }

        return DiscoverSystemBinaries()
            .FirstOrDefault(candidate => candidate.Kind == kind);
    }

    public async Task ImportBinaryAsync(
        ExternalToolKind kind,
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            throw new ArgumentException("Source path is required.", nameof(sourcePath));
        }

        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("The selected tool binary was not found.", sourcePath);
        }

        var fullSourcePath = Path.GetFullPath(sourcePath);
        var sourceDirectory = Path.GetDirectoryName(fullSourcePath) ?? string.Empty;
        var stagingDirectory = Path.Combine(_paths.DownloadsRootPath, $"import-{kind.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}");
        if (kind == ExternalToolKind.VsScope)
        {
            ValidateVsScopeImportSourceDirectory(sourceDirectory, stagingDirectory);
        }

        Directory.CreateDirectory(stagingDirectory);
        try
        {
            switch (kind)
            {
                case ExternalToolKind.Av1an:
                    await CopyFileAsync(fullSourcePath, Path.Combine(stagingDirectory, "av1an.exe"), cancellationToken);
                    break;
                case ExternalToolKind.Ffmpeg:
                {
                    await CopyFileAsync(fullSourcePath, Path.Combine(stagingDirectory, "ffmpeg.exe"), cancellationToken);
                    foreach (var fileName in new[] { "ffprobe.exe", "ffplay.exe" })
                    {
                        var siblingPath = Path.Combine(sourceDirectory, fileName);
                        if (File.Exists(siblingPath))
                        {
                            await CopyFileAsync(siblingPath, Path.Combine(stagingDirectory, fileName), cancellationToken);
                        }
                    }

                    foreach (var dllPath in GetFfmpegRuntimeLibraryPaths(fullSourcePath))
                    {
                        await CopyFileAsync(dllPath, Path.Combine(stagingDirectory, Path.GetFileName(dllPath)), cancellationToken);
                    }

                    break;
                }
                case ExternalToolKind.VsScope:
                {
                    if (!string.IsNullOrWhiteSpace(sourceDirectory) && Directory.Exists(sourceDirectory))
                    {
                        foreach (var file in Directory.EnumerateFiles(sourceDirectory, "*", SearchOption.AllDirectories))
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var relative = Path.GetRelativePath(sourceDirectory, file);
                            await CopyFileAsync(file, Path.Combine(stagingDirectory, relative), cancellationToken);
                        }
                    }
                    else
                    {
                        await CopyFileAsync(fullSourcePath, Path.Combine(stagingDirectory, "VSScope.exe"), cancellationToken);
                    }

                    break;
                }
                default:
                    throw new ArgumentOutOfRangeException(nameof(kind), kind, null);
            }

            InstallManagedDirectory(stagingDirectory, kind, expectedVersion: null);
        }
        finally
        {
            DeleteDirectoryQuietly(stagingDirectory);
        }
    }

    private void ValidateVsScopeImportSourceDirectory(string sourceDirectory, string stagingDirectory)
    {
        if (string.IsNullOrWhiteSpace(sourceDirectory))
        {
            return;
        }

        var fullSourceDir = NormalizeDirectoryPath(sourceDirectory);
        var pathRoot = Path.GetPathRoot(fullSourceDir);
        if (!string.IsNullOrWhiteSpace(pathRoot) && AreSameDirectory(fullSourceDir, pathRoot))
        {
            throw CreateUnsafeVsScopeImportDirectoryException();
        }

        var ancestorProtectedPaths = new[]
        {
            stagingDirectory,
            _paths.DownloadsRootPath,
            _paths.ToolsRootPath,
            _paths.WorkspaceRootPath,
            _paths.LocalStateRootPath,
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };
        if (ancestorProtectedPaths.Any(protectedPath => !string.IsNullOrWhiteSpace(protectedPath)
            && IsSameOrDescendantDirectory(protectedPath, fullSourceDir)))
        {
            throw CreateUnsafeVsScopeImportDirectoryException();
        }

        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var disallowedSharedRoots = new[]
        {
            string.IsNullOrWhiteSpace(userProfile) ? string.Empty : Path.Combine(userProfile, "Downloads"),
            Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Path.GetTempPath(),
            _paths.InstallRootPath
        };
        if (disallowedSharedRoots.Any(sharedRoot => !string.IsNullOrWhiteSpace(sharedRoot)
            && AreSameDirectory(fullSourceDir, sharedRoot)))
        {
            throw CreateUnsafeVsScopeImportDirectoryException();
        }
    }

    private InvalidOperationException CreateUnsafeVsScopeImportDirectoryException() =>
        new(T(
            "VSScope must be imported from its own application folder, not a drive root, shared user folder, or FlowEncode workspace directory.",
            "请从独立的 VSScope 程序目录导入，不能从磁盘根目录、系统共享目录或 FlowEncode 工作目录导入。"));

    private static string NormalizeDirectoryPath(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full);
        if (!string.IsNullOrWhiteSpace(root)
            && string.Equals(full, root, StringComparison.OrdinalIgnoreCase))
        {
            return root;
        }

        return full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }

    private static bool AreSameDirectory(string left, string right) =>
        string.Equals(NormalizeDirectoryPath(left), NormalizeDirectoryPath(right), StringComparison.OrdinalIgnoreCase);

    private static bool IsSameOrDescendantDirectory(string candidatePath, string ancestorDirectory)
    {
        var normalizedCandidate = NormalizeDirectoryPath(candidatePath);
        var normalizedAncestor = NormalizeDirectoryPath(ancestorDirectory);
        if (string.Equals(normalizedCandidate, normalizedAncestor, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var prefix = normalizedAncestor.EndsWith(Path.DirectorySeparatorChar)
            ? normalizedAncestor
            : normalizedAncestor + Path.DirectorySeparatorChar;
        return normalizedCandidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<ExternalToolUpdatePackage>> GetAvailableUpdatesAsync(CancellationToken cancellationToken = default)
        => await GetPackagesAsync(useBaseline: false, cancellationToken);

    public async Task<IReadOnlyList<ExternalToolUpdatePackage>> GetBaselinePackagesAsync(CancellationToken cancellationToken = default)
        => await GetPackagesAsync(useBaseline: true, cancellationToken);

    public Task<ExternalToolUpdatePackage?> GetLatestPackageAsync(
        ExternalToolKind kind,
        bool useBaseline,
        CancellationToken cancellationToken = default)
    {
        return kind switch
        {
            ExternalToolKind.Av1an => useBaseline
                ? TryGetManagedAv1anPackageFromRepositoryAsync("frankie1024/Av1an", cancellationToken, "v" + ToolchainBaseline.VersionFor(SetupDependencyKind.Av1an))
                : GetAv1anPackageAsync(cancellationToken),
            ExternalToolKind.Ffmpeg => GetFfmpegPackageAsync(cancellationToken, useBaseline),
            ExternalToolKind.VsScope => GetVsScopePackageAsync(cancellationToken),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        };
    }

    private async Task<IReadOnlyList<ExternalToolUpdatePackage>> GetPackagesAsync(bool useBaseline, CancellationToken cancellationToken)
    {
        var packages = new List<ExternalToolUpdatePackage>();

        var av1an = await GetLatestPackageAsync(ExternalToolKind.Av1an, useBaseline, cancellationToken);
        if (av1an is not null)
        {
            packages.Add(av1an);
        }

        var ffmpeg = await GetLatestPackageAsync(ExternalToolKind.Ffmpeg, useBaseline, cancellationToken);
        if (ffmpeg is not null)
        {
            packages.Add(ffmpeg);
        }

        if (!useBaseline)
        {
            var vsScope = await GetLatestPackageAsync(ExternalToolKind.VsScope, useBaseline: false, cancellationToken);
            if (vsScope is not null)
            {
                packages.Add(vsScope);
            }
        }

        return packages;
    }

    public async Task<string> InstallUpdateAsync(
        ExternalToolUpdatePackage package,
        CancellationToken cancellationToken = default,
        IProgress<PackageDownloadProgress>? downloadProgress = null)
    {
        var language = GetLanguage();
        if (string.IsNullOrWhiteSpace(package.Sha256))
        {
            throw new InvalidOperationException(T(
                "This package does not provide a SHA256 digest; automatic installation was refused. Download and verify it manually instead.",
                "更新包未提供 SHA256 摘要，已拒绝自动安装。请改为手动下载并完成校验。"));
        }

        var downloadPath = Path.Combine(_paths.DownloadsRootPath, package.AssetName);
        var extractRoot = Path.Combine(_paths.DownloadsRootPath, Guid.NewGuid().ToString("N"));

        try
        {
            await ResumablePackageDownloader.DownloadAsync(
                _downloadHttpClient,
                package.DownloadUrl,
                downloadPath,
                downloadProgress,
                cancellationToken);
        await PackageIntegrityVerifier.VerifySha256Async(
            downloadPath,
            package.Sha256,
            cancellationToken,
            T("External tool package", "外部工具更新包"),
            language);

            if (downloadPath.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                Directory.CreateDirectory(extractRoot);
                await CopyFileAsync(
                    downloadPath,
                    Path.Combine(extractRoot, package.Kind.ToExpectedExecutableName()),
                    cancellationToken);
                return InstallManagedDirectory(extractRoot, package.Kind, package.ReleaseName);
            }

            Directory.CreateDirectory(extractRoot);
            ExtractArchive(downloadPath, extractRoot);

            var result = package.Kind switch
            {
                ExternalToolKind.Av1an => InstallAv1anFromExtracted(extractRoot, package.ReleaseName),
                ExternalToolKind.Ffmpeg => InstallFfmpegFromExtracted(extractRoot, package.ReleaseName),
                ExternalToolKind.VsScope => InstallVsScopeFromExtracted(extractRoot, package.ReleaseName),
                _ => throw new ArgumentOutOfRangeException()
            };

            return result;
        }
        finally
        {
            BestEffortCleanup.DeleteFile(downloadPath, $"工具更新包 '{package.AssetName}'", WriteDiagnostic);

            try
            {
                if (Directory.Exists(extractRoot))
                {
                    Directory.Delete(extractRoot, true);
                }
            }
            catch (Exception ex)
            {
                WriteDiagnostic($"Failed to delete extracted update directory '{extractRoot}'. {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    public Task RemoveManagedBinaryAsync(
        ExternalToolKind kind,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            var managedDirectory = _paths.GetManagedExternalToolDirectory(kind);
            if (Directory.Exists(managedDirectory))
            {
                try
                {
                    Directory.Delete(managedDirectory, recursive: true);
                }
                catch (Exception ex) when (kind == ExternalToolKind.VsScope && ex is IOException or UnauthorizedAccessException)
                {
                    throw new InvalidOperationException(
                        T("Unable to delete VSScope files. Close any running VSScope window and try again.", "无法删除 VSScope 文件，请先关闭正在运行的 VSScope 后再重试。"),
                        ex);
                }
            }

            if (kind == ExternalToolKind.VsScope)
            {
                var legacyImported = Path.Combine(_paths.ToolsRootPath, "imported", "vsscope");
                if (Directory.Exists(legacyImported))
                {
                    try
                    {
                        Directory.Delete(legacyImported, recursive: true);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        throw new InvalidOperationException(
                            T("Unable to delete VSScope files. Close any running VSScope window and try again.", "无法删除 VSScope 文件，请先关闭正在运行的 VSScope 后再重试。"),
                            ex);
                    }
                }
            }
        }, cancellationToken);
    }

    public string GetToolsRootPath() => _paths.ToolsRootPath;

    public void Dispose()
    {
        _apiHttpClient.Dispose();
        _downloadHttpClient.Dispose();
    }

    private void WriteDiagnostic(string message)
    {
        AppDiagnosticsLog.Write(_paths, nameof(LocalExternalToolService), message);
    }

    private void MigrateLegacyManagedFiles()
    {
        TryMigrateLegacyManagedFiles(ExternalToolKind.Av1an, ["av1an.exe"]);

        var ffmpegFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "ffmpeg.exe",
            "ffmpeg64.exe",
            "ffprobe.exe",
            "ffplay.exe"
        };
        var legacyFfmpegPath = new[]
        {
            Path.Combine(_paths.ToolsRootPath, "ffmpeg.exe"),
            Path.Combine(_paths.ToolsRootPath, "ffmpeg64.exe")
        }.FirstOrDefault(File.Exists);
        if (!string.IsNullOrWhiteSpace(legacyFfmpegPath))
        {
            foreach (var dllPath in GetFfmpegRuntimeLibraryPaths(legacyFfmpegPath))
            {
                ffmpegFiles.Add(Path.GetFileName(dllPath));
            }
        }

        TryMigrateLegacyManagedFiles(ExternalToolKind.Ffmpeg, ffmpegFiles);
    }

    private void TryMigrateLegacyManagedFiles(ExternalToolKind kind, IEnumerable<string> fileNames)
    {
        var targetDirectory = _paths.GetManagedExternalToolDirectory(kind);
        if (Directory.Exists(targetDirectory))
        {
            return;
        }

        var sourcePaths = fileNames
            .Select(fileName => Path.Combine(_paths.ToolsRootPath, fileName))
            .Where(File.Exists)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (sourcePaths.Length == 0)
        {
            return;
        }

        var stagingDirectory = Path.Combine(_paths.DownloadsRootPath, $"migrate-{kind.ToString().ToLowerInvariant()}-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(stagingDirectory);
            foreach (var sourcePath in sourcePaths)
            {
                var destinationName = kind == ExternalToolKind.Ffmpeg
                    && Path.GetFileName(sourcePath).Equals("ffmpeg64.exe", StringComparison.OrdinalIgnoreCase)
                        ? "ffmpeg.exe"
                        : Path.GetFileName(sourcePath);
                File.Copy(sourcePath, Path.Combine(stagingDirectory, destinationName), overwrite: true);
            }

            InstallManagedDirectory(stagingDirectory, kind, expectedVersion: null);
            foreach (var sourcePath in sourcePaths)
            {
                File.Delete(sourcePath);
            }
        }
        catch (Exception ex)
        {
            WriteDiagnostic($"Failed to migrate legacy {kind.ToDisplayName()} files. {ex.GetType().Name}: {ex.Message}");
        }
        finally
        {
            DeleteDirectoryQuietly(stagingDirectory);
        }
    }

    internal static IReadOnlyList<string> GetFfmpegRuntimeLibraryPaths(string ffmpegPath)
    {
        if (!File.Exists(ffmpegPath))
        {
            return [];
        }

        try
        {
            var output = RunValidationProbe(ffmpegPath, "-version");
            var sourceDirectory = Path.GetDirectoryName(ffmpegPath)!;
            return GetFfmpegRuntimeLibraryFileNames(output)
                .Select(fileName => Path.Combine(sourceDirectory, fileName))
                .Where(File.Exists)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch
        {
            return [];
        }
    }

    internal static IReadOnlyList<string> GetFfmpegRuntimeLibraryFileNames(string versionOutput)
    {
        return Regex.Matches(
                versionOutput ?? string.Empty,
                @"lib(?<name>avcodec|avdevice|avfilter|avformat|avutil|postproc|swresample|swscale)\s+(?<major>\d+)\.",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
            .Select(match => $"{match.Groups["name"].Value.ToLowerInvariant()}-{match.Groups["major"].Value}.dll")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static void DeleteDirectoryQuietly(string directoryPath)
    {
        try
        {
            if (Directory.Exists(directoryPath))
            {
                Directory.Delete(directoryPath, recursive: true);
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to delete directory '{directoryPath}'. {ex}");
        }
    }

    private async Task<ExternalToolUpdatePackage?> GetAv1anPackageAsync(CancellationToken cancellationToken)
    {
        foreach (var repository in GetManagedAv1anRepositoryCandidates())
        {
            var package = await TryGetManagedAv1anPackageFromRepositoryAsync(repository, cancellationToken);
            if (package is not null)
            {
                return package;
            }
        }

        return null;
    }

    private async Task<ExternalToolUpdatePackage?> TryGetManagedAv1anPackageFromRepositoryAsync(
        string repository,
        CancellationToken cancellationToken,
        string? baselineTag = null)
    {
        using var response = await _apiHttpClient.GetAsync(
            $"https://api.github.com/repos/{repository}/releases" + (baselineTag is null ? "?per_page=20" : "/tags/" + baselineTag),
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        await using var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var releases = baselineTag is null
            ? await JsonSerializer.DeserializeAsync<List<GitHubRelease>>(contentStream, JsonOptions, cancellationToken)
            : new List<GitHubRelease> { (await JsonSerializer.DeserializeAsync<GitHubRelease>(contentStream, JsonOptions, cancellationToken))! };
        if (releases is null || releases.Count == 0)
        {
            return null;
        }

        var candidates = releases
            .Where(static release => IsStableGitHubRelease(release))
            .Where(release => baselineTag is null || release.TagName == baselineTag)
            .SelectMany(release => (release.Assets ?? [])
                .Where(static asset => IsManagedAv1anAssetName(asset.Name))
                .Select(asset => new { Release = release, Asset = asset }))
            .OrderByDescending(static candidate => candidate.Release.PublishedAt)
            .ThenByDescending(static candidate => ScoreManagedAv1anAssetName(candidate.Asset.Name))
            .ToList();

        if (candidates.Count == 0)
        {
            return null;
        }

        var selected = candidates[0];
        var sha256 = PackageIntegrityVerifier.NormalizeSha256Digest(selected.Asset.Digest);
        if (baselineTag is not null && sha256 != "ded80fced3cbcbd80ee31fe6243eca6c8970c48367a47064a61698e2e288df6b") return null;
        var isAutomatic = !string.IsNullOrWhiteSpace(sha256);
        var notes = T("Uses the FlowEncode-compatible managed Av1an release package.", "使用 FlowEncode 兼容的 Av1an 托管发布包。");
        if (!isAutomatic)
        {
            notes += T(" No SHA256 digest was published for this asset; automatic installation is disabled.", " 当前资源未提供 SHA256 摘要，已禁用自动安装。");
        }

        return new ExternalToolUpdatePackage(
            ExternalToolKind.Av1an,
            ResolveGitHubReleaseLabel(selected.Release),
            selected.Asset.Name,
            selected.Release.HtmlUrl,
            selected.Asset.BrowserDownloadUrl,
            selected.Release.PublishedAt,
            notes,
            sha256,
            isAutomatic);
    }

    private async Task<ExternalToolUpdatePackage?> GetFfmpegPackageAsync(CancellationToken cancellationToken, bool useBaseline = true)
    {
        using var response = await _apiHttpClient.GetAsync(
            useBaseline ? FfmpegReleasePolicy.ApiUrl : "https://api.github.com/repos/GyanD/codexffmpeg/releases/latest",
            cancellationToken);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }
        response.EnsureSuccessStatusCode();
        return FfmpegReleasePolicy.SelectPackage(await response.Content.ReadAsStringAsync(cancellationToken), useBaseline);
    }

    private async Task<ExternalToolUpdatePackage?> GetVsScopePackageAsync(CancellationToken cancellationToken)
    {
        foreach (var repository in GetManagedVsScopeRepositoryCandidates())
        {
            var package = await TryGetManagedVsScopePackageFromRepositoryAsync(repository, cancellationToken);
            if (package is not null)
            {
                return package;
            }
        }

        return null;
    }

    private async Task<ExternalToolUpdatePackage?> TryGetManagedVsScopePackageFromRepositoryAsync(
        string repository,
        CancellationToken cancellationToken)
    {
        using var response = await _apiHttpClient.GetAsync(
            $"https://api.github.com/repos/{repository}/releases?per_page=20",
            cancellationToken);

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();

        await using var contentStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        var releases = await JsonSerializer.DeserializeAsync<List<GitHubRelease>>(contentStream, JsonOptions, cancellationToken);
        if (releases is null || releases.Count == 0)
        {
            return null;
        }

        var candidates = releases
            .Where(static release => IsStableGitHubRelease(release))
            .SelectMany(release => (release.Assets ?? [])
                .Where(static asset => IsManagedVsScopeAssetName(asset.Name))
                .Select(asset => new { Release = release, Asset = asset }))
            .OrderByDescending(static candidate => candidate.Release.PublishedAt)
            .ThenByDescending(static candidate => ScoreManagedVsScopeAssetName(candidate.Asset.Name))
            .ToList();

        if (candidates.Count == 0)
        {
            return null;
        }

        var selected = candidates[0];
        var sha256 = PackageIntegrityVerifier.NormalizeSha256Digest(selected.Asset.Digest);
        var isAutomatic = !string.IsNullOrWhiteSpace(sha256);
        var notes = T("Uses the official VSScope Windows x64 desktop release package.", "使用 VSScope 官方 Windows x64 桌面发布包。");
        if (!isAutomatic)
        {
            notes += T(" No SHA256 digest was published for this asset; automatic installation is disabled.", " 当前资源未提供 SHA256 摘要，已禁用自动安装。");
        }

        return new ExternalToolUpdatePackage(
            ExternalToolKind.VsScope,
            ResolveGitHubReleaseLabel(selected.Release),
            selected.Asset.Name,
            selected.Release.HtmlUrl,
            selected.Asset.BrowserDownloadUrl,
            selected.Release.PublishedAt,
            notes,
            sha256,
            isAutomatic);
    }

    private string InstallAv1anFromExtracted(string extractRoot, string expectedVersion)
    {
        var av1anPath = Directory
            .EnumerateFiles(extractRoot, "av1an.exe", SearchOption.AllDirectories)
            .FirstOrDefault();

        if (string.IsNullOrWhiteSpace(av1anPath))
        {
            throw new FileNotFoundException(T("av1an.exe was not found in the archive.", "压缩包内未找到 av1an.exe。"));
        }

        var sourceDirectory = Path.GetDirectoryName(av1anPath)
            ?? throw new InvalidOperationException(T("Unable to resolve the av1an.exe directory.", "无法解析 av1an.exe 所在目录。"));
        return InstallManagedDirectory(sourceDirectory, ExternalToolKind.Av1an, expectedVersion);
    }

    private string InstallFfmpegFromExtracted(string extractRoot, string expectedVersion)
    {
        var ffmpegPath = Directory
            .EnumerateFiles(extractRoot, "ffmpeg.exe", SearchOption.AllDirectories)
            .FirstOrDefault();
        if (string.IsNullOrWhiteSpace(ffmpegPath))
        {
            throw new FileNotFoundException(T("ffmpeg.exe was not found in the archive.", "压缩包内未找到 ffmpeg.exe。"));
        }

        var sourceDirectory = Path.GetDirectoryName(ffmpegPath)
            ?? throw new InvalidOperationException(T("Unable to resolve the ffmpeg.exe directory.", "无法解析 ffmpeg.exe 所在目录。"));

        return InstallManagedDirectory(sourceDirectory, ExternalToolKind.Ffmpeg, expectedVersion);
    }

    private string InstallVsScopeFromExtracted(string extractRoot, string expectedVersion)
    {
        var vsScopePath = Directory
            .EnumerateFiles(extractRoot, "*.exe", SearchOption.AllDirectories)
            .FirstOrDefault(static path => Path.GetFileName(path).Equals("VSScope.exe", StringComparison.OrdinalIgnoreCase));
        if (string.IsNullOrWhiteSpace(vsScopePath))
        {
            throw new FileNotFoundException(T("VSScope.exe was not found in the archive.", "压缩包内未找到 VSScope.exe。"));
        }

        var sourceDirectory = Path.GetDirectoryName(vsScopePath)
            ?? throw new InvalidOperationException(T("Unable to resolve the VSScope.exe directory.", "无法解析 VSScope.exe 所在目录。"));

        return InstallManagedDirectory(sourceDirectory, ExternalToolKind.VsScope, expectedVersion);
    }

    private string InstallManagedDirectory(
        string sourceDirectory,
        ExternalToolKind kind,
        string? expectedVersion)
    {
        var targetDirectory = _paths.GetManagedExternalToolDirectory(kind);
        try
        {
            ManagedDirectoryInstaller.ReplaceDirectoryByMove(
                sourceDirectory,
                targetDirectory,
                stagedDirectory => ValidateStagedToolDirectory(stagedDirectory, kind, expectedVersion));
        }
        catch (Exception ex) when (kind == ExternalToolKind.VsScope && ex is IOException or UnauthorizedAccessException)
        {
            throw new InvalidOperationException(
                T("Unable to replace VSScope files. Close any running VSScope window and try again.", "无法替换 VSScope 文件，请先关闭正在运行的 VSScope 后再重试。"),
                ex);
        }

        return GetLocalToolPath(kind);
    }

    private static void ValidateStagedToolDirectory(
        string stagedDirectory,
        ExternalToolKind kind,
        string? expectedVersion)
    {
        var executablePath = Path.Combine(stagedDirectory, kind.ToExpectedExecutableName());
        if (!File.Exists(executablePath))
        {
            throw new FileNotFoundException($"The staged {kind.ToDisplayName()} executable is missing.", executablePath);
        }

        if (kind == ExternalToolKind.VsScope)
        {
            var workerPath = Path.Combine(stagedDirectory, "vsscope-worker.exe");
            if (!File.Exists(workerPath))
            {
                throw new FileNotFoundException("The staged VSScope package does not contain vsscope-worker.exe.", workerPath);
            }
        }

        var versionResult = RunValidationProbe(
            executablePath,
            kind == ExternalToolKind.Ffmpeg ? "-version" : "--version");
        if (!string.IsNullOrWhiteSpace(expectedVersion))
        {
            var dependencyKind = kind switch
            {
                ExternalToolKind.Ffmpeg => SetupDependencyKind.FfmpegBundle,
                ExternalToolKind.Av1an => SetupDependencyKind.Av1an,
                ExternalToolKind.VsScope => SetupDependencyKind.VsScope,
                _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
            };
            var detectedVersion = FirstMeaningfulLine(versionResult);
            if (!OperatingSystem.IsWindows()
                || !SetupBootstrapService.IsInstalledVersionVerified(dependencyKind, detectedVersion, expectedVersion))
            {
                throw new InvalidOperationException(
                    $"The staged {kind.ToDisplayName()} version could not be verified. Detected: {detectedVersion}; expected: {expectedVersion}.");
            }
        }

        if (kind == ExternalToolKind.Ffmpeg)
        {
            var ffprobePath = Path.Combine(stagedDirectory, "ffprobe.exe");
            if (!File.Exists(ffprobePath))
            {
                throw new FileNotFoundException("The staged FFmpeg bundle does not contain ffprobe.exe.", ffprobePath);
            }

            FfmpegCapabilityProbe.ValidatePair(executablePath, ffprobePath);
            FfmpegCapabilityProbe.RequireVideo(executablePath);
        }
        else if (kind == ExternalToolKind.Av1an)
        {
            _ = RunValidationProbe(executablePath, "--protocol-version");
        }
    }

    private static string RunValidationProbe(string executablePath, string arguments)
    {
        using var _ = ErrorDialogSuppression.Enter();
        var result = ProcessProbeRunner.Run(
            new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = arguments,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(executablePath) ?? string.Empty
            },
            TimeSpan.FromSeconds(20),
            $"Validation timed out for {Path.GetFileName(executablePath)}.");
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException(
                $"Validation failed for {Path.GetFileName(executablePath)} with exit code {result.ExitCode}: "
                + FirstMeaningfulLine(string.Concat(result.StandardOutput, Environment.NewLine, result.StandardError)));
        }

        return string.Concat(result.StandardOutput, Environment.NewLine, result.StandardError).Trim();
    }

    private static string FirstMeaningfulLine(string value)
        => value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault(static line => !string.IsNullOrWhiteSpace(line))
            ?? string.Empty;

    private static async Task CopyFileAsync(string sourcePath, string targetPath, CancellationToken cancellationToken)
    {
        var targetDirectory = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrWhiteSpace(targetDirectory))
        {
            Directory.CreateDirectory(targetDirectory);
        }

        await using var source = File.Open(sourcePath, FileMode.Open, FileAccess.Read, FileShare.Read);
        await using var target = File.Open(targetPath, FileMode.Create, FileAccess.Write, FileShare.None);
        await source.CopyToAsync(target, cancellationToken);
    }

    private static void ExtractArchive(string archivePath, string extractRoot)
    {
        var normalizedExtractRoot = Path.GetFullPath(extractRoot);

        if (archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            using var archive = ZipFile.OpenRead(archivePath);
            foreach (var entry in archive.Entries.Where(static entry => !string.IsNullOrWhiteSpace(entry.Name)))
            {
                var entryPath = entry.FullName.TrimStart('/', '\\');
                var destinationPath = Path.GetFullPath(Path.Combine(normalizedExtractRoot, entryPath));
                EnsureDestinationPath(normalizedExtractRoot, destinationPath, entryPath);
                EnsureParentDirectory(destinationPath);
                entry.ExtractToFile(destinationPath, true);
            }

            return;
        }

        using var archiveStream = File.OpenRead(archivePath);
        using var archive7z = SevenZipArchive.OpenArchive(archiveStream);

        foreach (var entry in archive7z.Entries.Where(static entry => !entry.IsDirectory))
        {
            var entryKey = entry.Key?.TrimStart('/', '\\');
            if (string.IsNullOrWhiteSpace(entryKey))
            {
                continue;
            }

            var relativePath = entryKey
                .Replace('\\', Path.DirectorySeparatorChar)
                .Replace('/', Path.DirectorySeparatorChar);
            var destinationPath = Path.GetFullPath(Path.Combine(normalizedExtractRoot, relativePath));
            EnsureDestinationPath(normalizedExtractRoot, destinationPath, entryKey);
            EnsureParentDirectory(destinationPath);

            using var entryStream = entry.OpenEntryStream();
            using var fileStream = File.Open(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None);
            entryStream.CopyTo(fileStream);
        }
    }

    private static void EnsureParentDirectory(string filePath)
    {
        var directory = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    private static void EnsureDestinationPath(string normalizedExtractRoot, string destinationPath, string entryName)
    {
        if (!destinationPath.StartsWith(normalizedExtractRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"压缩包包含非法路径：{entryName}");
        }
    }

    private string GetLocalToolPath(ExternalToolKind kind)
    {
        return _paths.GetManagedExternalToolPath(kind);
    }

    private DiscoveredExternalToolBinary CreateCandidate(
        ExternalToolKind kind,
        string executablePath,
        ExternalToolBinarySource source,
        string sourceLabel)
    {
        return new DiscoveredExternalToolBinary(
            kind,
            executablePath,
            source,
            sourceLabel,
            ProbeVersion(executablePath, kind));
    }

    private static string ProbeVersion(string executablePath, ExternalToolKind kind)
    {
        try
        {
            if (kind == ExternalToolKind.Av1an)
            {
                var versionInfo = FileVersionInfo.GetVersionInfo(executablePath);
                var version = versionInfo.ProductVersion ?? versionInfo.FileVersion;
                return string.IsNullOrWhiteSpace(version)
                    ? "Present (version probe skipped)"
                    : $"Av1an {version}";
            }

            var arguments = kind == ExternalToolKind.Ffmpeg ? "-version" : "--version";
            using var _ = ErrorDialogSuppression.Enter();
            var result = ProcessProbeRunner.Run(
                new ProcessStartInfo
                {
                    FileName = executablePath,
                    Arguments = arguments,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                },
                TimeSpan.FromSeconds(5),
                "Version probe timed out.");

            var output = string.Concat(
                result.StandardOutput,
                Environment.NewLine,
                result.StandardError).Trim();
            if (string.IsNullOrWhiteSpace(output))
            {
                return "Present (version string unavailable)";
            }

            if (kind == ExternalToolKind.Ffmpeg)
            {
                var versionLine = output
                    .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .FirstOrDefault(static line => line.StartsWith("ffmpeg version ", StringComparison.OrdinalIgnoreCase));
                if (!string.IsNullOrWhiteSpace(versionLine))
                {
                    return versionLine;
                }
            }

            return output
                .Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .FirstOrDefault(static line => !string.IsNullOrWhiteSpace(line))
                ?? "Present";
        }
        catch (InvalidOperationException ex) when (string.Equals(ex.Message, "Version probe timed out.", StringComparison.Ordinal))
        {
            return "Present (version probe timed out)";
        }
        catch (Exception ex)
        {
            // System probe is best-effort, but keep a breadcrumb for environment-specific failures.
            Debug.WriteLine($"Failed to probe external tool version for '{executablePath}'. {ex}");
            return "Present (version probe failed)";
        }
    }

    private IEnumerable<string> EnumeratePathMatches(ExternalToolKind kind)
    {
        foreach (var root in EnumerateCurrentPathRoots())
        {
            foreach (var fileName in ExecutableNames[kind])
            {
                var candidate = Path.GetFullPath(Path.Combine(root, fileName));
                if (File.Exists(candidate))
                {
                    yield return candidate;
                }
            }
        }
    }

    private static bool IsStableGitHubRelease(GitHubRelease release) =>
        !release.Draft
        && !release.Prerelease
        && !ContainsUnstableReleaseMarker(release.TagName)
        && !ContainsUnstableReleaseMarker(release.Name);

    internal static bool ContainsUnstableReleaseMarker(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var normalized = value.Trim();
        return normalized.Contains("night", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("nightly", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("dev", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("beta", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("alpha", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("preview", StringComparison.OrdinalIgnoreCase)
            || IsReleaseCandidateMarker(normalized)
            || normalized.Contains("unstable", StringComparison.OrdinalIgnoreCase)
            || string.Equals(normalized, "latest", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsReleaseCandidateMarker(string value)
    {
        // Match "rc" only as a release-candidate marker:
        // preceded by start/separator (-._ ) and optionally followed by digits.
        return Regex.IsMatch(value, @"(?:^|[-._\s])rc\d*(?:[-._\s]|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    }

    private static string ResolveGitHubReleaseLabel(GitHubRelease release)
    {
        return NormalizeGitHubReleaseLabel(release.TagName)
            ?? NormalizeGitHubReleaseLabel(release.Name)
            ?? release.TagName;
    }

    private static string? NormalizeGitHubReleaseLabel(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        if (string.Equals(trimmed, "latest", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var versionMatch = Regex.Match(trimmed, @"(\d+\.\d+(?:\.\d+)*(?:-flowencode\.\d+)?)", RegexOptions.IgnoreCase);
        if (versionMatch.Success)
        {
            return versionMatch.Groups[1].Value;
        }

        if (trimmed.Length > 1
            && (trimmed[0] == 'v' || trimmed[0] == 'V')
            && char.IsDigit(trimmed[1]))
        {
            return trimmed[1..];
        }

        return trimmed;
    }

    private static IEnumerable<string> EnumerateCurrentPathRoots()
    {
        var pathVariable = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathVariable))
        {
            yield break;
        }

        foreach (var root in pathVariable.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            yield return root;
        }
    }

    internal static IReadOnlyList<string> GetManagedAv1anRepositoryCandidates()
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var overrideRepository = Environment.GetEnvironmentVariable(ManagedAv1anRepositoryOverrideVariable);
        if (!string.IsNullOrWhiteSpace(overrideRepository))
        {
            var normalizedOverride = overrideRepository.Trim().Trim('/');
            if (seen.Add(normalizedOverride))
            {
                result.Add(normalizedOverride);
            }
        }

        foreach (var candidate in ManagedAv1anRepositoryCandidates)
        {
            if (seen.Add(candidate))
            {
                result.Add(candidate);
            }
        }

        return result;
    }

    internal static bool IsManagedAv1anAssetName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var normalized = value.Trim();
        if (normalized.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var hasRecognizedExtension =
            normalized.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            || normalized.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            || normalized.EndsWith(".7z", StringComparison.OrdinalIgnoreCase);
        if (!hasRecognizedExtension)
        {
            return false;
        }

        return normalized.Contains("av1an", StringComparison.OrdinalIgnoreCase);
    }

    internal static IReadOnlyList<string> GetManagedVsScopeRepositoryCandidates()
    {
        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var overrideRepository = Environment.GetEnvironmentVariable(ManagedVsScopeRepositoryOverrideVariable);
        if (!string.IsNullOrWhiteSpace(overrideRepository))
        {
            var normalizedOverride = overrideRepository.Trim().Trim('/');
            if (seen.Add(normalizedOverride))
            {
                result.Add(normalizedOverride);
            }
        }

        foreach (var candidate in ManagedVsScopeRepositoryCandidates)
        {
            if (seen.Add(candidate))
            {
                result.Add(candidate);
            }
        }

        return result;
    }

    internal static bool IsManagedVsScopeAssetName(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var normalized = value.Trim();
        if (normalized.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase)
            || normalized.EndsWith(".whl", StringComparison.OrdinalIgnoreCase)
            || normalized.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!normalized.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!normalized.Contains("vsscope", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (normalized.Contains("linux", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("macos", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("darwin", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("arm64", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return normalized.Contains("win-x64", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("win_x64", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("win64", StringComparison.OrdinalIgnoreCase)
            || normalized.Contains("windows", StringComparison.OrdinalIgnoreCase);
    }

    private static int ScoreManagedVsScopeAssetName(string value)
    {
        var score = 0;
        if (value.Contains("win-x64", StringComparison.OrdinalIgnoreCase))
        {
            score += 300;
        }
        else if (value.Contains("win_x64", StringComparison.OrdinalIgnoreCase)
                 || value.Contains("win64", StringComparison.OrdinalIgnoreCase))
        {
            score += 200;
        }

        if (value.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            score += 100;
        }

        return score;
    }

    private static int ScoreManagedAv1anAssetName(string value)
    {
        var score = 0;
        if (value.Equals("av1an.exe", StringComparison.OrdinalIgnoreCase))
        {
            score += 500;
        }

        if (value.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            score += 300;
        }
        else if (value.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            score += 200;
        }
        else if (value.EndsWith(".7z", StringComparison.OrdinalIgnoreCase))
        {
            score += 100;
        }

        if (value.Contains("flowencode", StringComparison.OrdinalIgnoreCase))
        {
            score += 25;
        }

        return score;
    }
}
