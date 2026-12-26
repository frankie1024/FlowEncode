using FlowEncode.Application;
using FlowEncode.Domain;

namespace FlowEncode.Infrastructure;

public sealed class LocalEncoderToolchainService : IEncoderToolchainService
{
    private readonly LocalAppPaths _paths;
    private readonly IEncoderDiscoveryService _discoveryService;
    private readonly IToolProbeService _toolProbeService;
    private readonly IAppSettingsService? _settingsService;

    public LocalEncoderToolchainService(
        LocalAppPaths paths,
        IEncoderDiscoveryService discoveryService,
        IToolProbeService toolProbeService,
        IAppSettingsService? settingsService = null)
    {
        _paths = paths;
        _discoveryService = discoveryService;
        _toolProbeService = toolProbeService;
        _settingsService = settingsService;
    }

    private string T(string en, string zh) =>
        _settingsService?.Load().Language == AppLanguage.English ? en : zh;

    public Task<IReadOnlyList<EncoderCatalogItem>> GetCatalogAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<EncoderCatalogItem>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            var systemBinaries = _discoveryService.DiscoverSystemBinaries();

            return EncoderManifestCatalog
                .GetAll()
                .Select(capability => CreateCatalogItem(capability, systemBinaries))
                .ToList();
        }, cancellationToken);
    }

    public Task<IReadOnlyList<EncoderCatalogItem>> GetCatalogAsync(
        IReadOnlyList<DiscoveredEncoderBinary> prediscoveredSystemBinaries,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(prediscoveredSystemBinaries);

        return Task.Run<IReadOnlyList<EncoderCatalogItem>>(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            return EncoderManifestCatalog
                .GetAll()
                .Select(capability => CreateCatalogItem(capability, prediscoveredSystemBinaries))
                .ToList();
        }, cancellationToken);
    }

    public async Task ImportBinaryAsync(
        EncoderKind kind,
        EncoderArchitecture architecture,
        string sourcePath,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (architecture != EncoderArchitecture.X64)
        {
            throw new InvalidOperationException("FlowEncode only manages x64 encoder binaries.");
        }

        if (string.IsNullOrWhiteSpace(sourcePath))
        {
            throw new ArgumentException("Source path is required.", nameof(sourcePath));
        }

        if (!File.Exists(sourcePath))
        {
            throw new FileNotFoundException("The selected encoder binary was not found.", sourcePath);
        }

        var sourceDirectory = Path.GetDirectoryName(sourcePath)
            ?? throw new InvalidOperationException("The encoder source directory could not be resolved.");
        var canonicalFileName = GetCanonicalExecutableName(kind);
        var filesToCopy = new List<(string SourcePath, string TargetFileName)>
        {
            (sourcePath, canonicalFileName)
        };
        foreach (var dllPath in Directory.EnumerateFiles(sourceDirectory, "*.dll", SearchOption.TopDirectoryOnly))
        {
            var fileName = Path.GetFileName(dllPath);
            if (!string.Equals(fileName, canonicalFileName, StringComparison.OrdinalIgnoreCase))
            {
                filesToCopy.Add((dllPath, fileName));
            }
        }

        await Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            ManagedDirectoryInstaller.ReplaceDirectory(
                _paths.GetBinaryDirectory(kind, architecture),
                stagingDirectory =>
                {
                    foreach (var (filePath, targetFileName) in filesToCopy)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        File.Copy(filePath, Path.Combine(stagingDirectory, targetFileName), overwrite: true);
                    }

                    ValidateStagedEncoder(stagingDirectory, kind, architecture, expectedVersion: null);
                });
        }, cancellationToken);

        InvalidateProbeCaches();
    }

    public Task RemoveBinaryAsync(
        EncoderKind kind,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            cancellationToken.ThrowIfCancellationRequested();

            foreach (var architecture in Enum.GetValues<EncoderArchitecture>())
            {
                foreach (var path in new[]
                         {
                             _paths.GetBinaryPath(kind, architecture),
                             _paths.GetLegacyBinaryPath(kind, architecture)
                         }.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (File.Exists(path))
                    {
                        File.Delete(path);
                    }
                }

                TryDeleteDirectoryIfEmpty(_paths.GetBinaryDirectory(kind, architecture));
            }

            TryDeleteDirectoryIfEmpty(Path.Combine(_paths.ToolsetRootPath, kind.ToShortName()));
            InvalidateProbeCaches();
        }, cancellationToken);
    }

    public string GetToolsetRootPath() => _paths.ToolsetRootPath;

    internal static void ValidateStagedEncoder(
        string stagedDirectory,
        EncoderKind kind,
        EncoderArchitecture architecture,
        string? expectedVersion)
    {
        var executablePath = Path.Combine(stagedDirectory, GetCanonicalExecutableName(kind));
        if (!File.Exists(executablePath))
        {
            throw new FileNotFoundException($"The staged {kind.ToDisplayName()} executable is missing.", executablePath);
        }

        var detectedArchitecture = EncoderBinaryProbe.DetectArchitecture(executablePath);
        if (detectedArchitecture != architecture)
        {
            throw new InvalidOperationException(
                $"The staged {kind.ToDisplayName()} executable is {detectedArchitecture}, expected {architecture}.");
        }

        var detectedVersion = EncoderBinaryProbe.ProbeVersion(executablePath, kind);
        if (detectedVersion.Contains("probe failed", StringComparison.OrdinalIgnoreCase)
            || detectedVersion.Contains("probe timed out", StringComparison.OrdinalIgnoreCase)
            || detectedVersion.Contains("version string unavailable", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException($"The staged {kind.ToDisplayName()} executable could not be launched: {detectedVersion}");
        }

        if (!string.IsNullOrWhiteSpace(expectedVersion)
            && OperatingSystem.IsWindows()
            && !SetupBootstrapService.IsInstalledVersionVerified(
                kind switch
                {
                    EncoderKind.X264 => SetupDependencyKind.X264,
                    EncoderKind.X265 => SetupDependencyKind.X265,
                    EncoderKind.SvtAv1 => SetupDependencyKind.SvtAv1,
                    _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
                },
                detectedVersion,
                expectedVersion))
        {
            throw new InvalidOperationException(
                $"The staged {kind.ToDisplayName()} version could not be verified. Detected: {detectedVersion}; expected: {expectedVersion}.");
        }
    }

    private static string GetCanonicalExecutableName(EncoderKind kind)
    {
        return kind switch
        {
            EncoderKind.X264 => "x264.exe",
            EncoderKind.X265 => "x265.exe",
            EncoderKind.SvtAv1 => "SvtAv1EncApp.exe",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
        };
    }

    private static void TryDeleteDirectoryIfEmpty(string? directory)
    {
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return;
        }

        if (Directory.EnumerateFileSystemEntries(directory).Any())
        {
            return;
        }

        Directory.Delete(directory, false);
    }

    private void InvalidateProbeCaches()
    {
        _discoveryService.InvalidateCache();
        _toolProbeService.InvalidateCache();
    }

    private EncoderCatalogItem CreateCatalogItem(
        EncoderCapability capability,
        IReadOnlyList<DiscoveredEncoderBinary> discoveredSystemBinaries)
    {
        var systemCandidates = discoveredSystemBinaries
            .Where(candidate => candidate.Kind == capability.Kind)
            .ToList();

            var binaries = new[]
            {
                ProbeBinary(capability.Kind, EncoderArchitecture.X64)
            };

        var installedCount = binaries.Count(static binary => binary.Exists);
        var statusHeadline = systemCandidates.Count > 0
            ? T($"Detected {systemCandidates.Count} system encoder(s) ready to use", $"已发现 {systemCandidates.Count} 个系统编码器，可直接调用")
            : installedCount switch
            {
                0 when capability.IsOptional => T("Optional encoder not installed", "可选编码器未安装"),
                0 => T("Local encoder not installed", "尚未安装或导入本地编码器"),
                _ => T("x64 encoder ready", "x64 编码器已就绪")
            };

        var statusDetails = systemCandidates.Count > 0
            ? T($"Detected system {capability.DisplayName} via environment variables or PATH; you can still install or import a local build.", $"检测到系统 PATH / 环境变量中的 {capability.DisplayName}，可直接调用；仍可安装或导入本地版本。")
            : installedCount switch
            {
                0 when capability.IsOptional => T("Optional encoder is not installed yet. Install or import it to use it for encoding and previews.", "可选编码器尚未安装。安装或导入可执行文件后即可用于压制与命令预览。"),
                0 => T("Install or import a local build under Settings → Environment & Dependencies to probe its version.", "可在「设置 → 环境与依赖」自动安装或手动导入本地构建，并自动探测版本信息。"),
                _ => T("Version information is probed from the installed executable and updates on refresh.", "版本信息来自已安装的可执行文件，刷新后会重新探测。")
            };
        return new EncoderCatalogItem(capability, binaries, statusHeadline, statusDetails);
    }

    private EncoderBinaryLocation ProbeBinary(EncoderKind kind, EncoderArchitecture architecture)
    {
        var path = _paths.GetInstalledBinaryPath(kind, architecture);
        var expectedFileName = LocalAppPaths.GetExpectedFileName(kind, architecture);
        var exists = File.Exists(path);
        var canExecute = Environment.Is64BitOperatingSystem;

        string detectedVersion;
        string statusLabel;

        if (!exists)
        {
            detectedVersion = "Missing";
            statusLabel = T("Not installed", "未安装");
        }
        else if (!canExecute)
        {
            detectedVersion = "Present (execution unavailable)";
            statusLabel = T("Unsupported on this OS", "当前系统无法执行");
        }
        else
        {
            detectedVersion = EncoderBinaryProbe.ProbeVersion(path, kind);
            statusLabel = T("Version detected", "版本已探测");
        }

        return new EncoderBinaryLocation(
            kind,
            architecture,
            path,
            expectedFileName,
            exists,
            canExecute,
            detectedVersion,
            statusLabel);
    }
}
