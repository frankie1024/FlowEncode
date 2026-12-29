using System.Net;
using System.Text.Json;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class LocalExternalToolServiceTests
{
    [TestMethod]
    public async Task ManagedAv1an_UsesLatestMaintainedReleaseAndRequiresDigest()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var factory = new Av1anReleaseFixture();
        using var service = new LocalExternalToolService(new LocalAppPaths(root.Path), factory);
        var package = await service.GetLatestPackageAsync(ExternalToolKind.Av1an, useBaseline: false);
        Assert.IsNotNull(package);
        Assert.AreEqual(ExternalToolKind.Av1an, package.Kind);
        Assert.AreEqual("0.6.0-flowencode.1", package.ReleaseName);
        StringAssert.Contains(package.DownloadUrl, "/releases/download/v0.6.0-flowencode.1/av1an.exe");
        Assert.IsTrue(package.IsAutomatic);
        factory.Digest = null;
        var unsigned = await service.GetLatestPackageAsync(ExternalToolKind.Av1an, useBaseline: false);
        Assert.IsNotNull(unsigned);
        Assert.IsFalse(unsigned.IsAutomatic);
        CollectionAssert.Contains(factory.Paths, "/repos/frankie1024/Av1an/releases");
    }

    private sealed class Av1anReleaseFixture : HttpMessageHandler, IFlowEncodeHttpClientFactory
    {
        public string? Digest = "ded80fced3cbcbd80ee31fe6243eca6c8970c48367a47064a61698e2e288df6b";
        public List<string> Paths { get; } = [];
        public HttpClient CreateClient(FlowEncodeHttpClientProfile profile) => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            if (request.RequestUri.AbsolutePath != "/repos/frankie1024/Av1an/releases")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        tag_name = "v0.6.0-flowencode.1", draft = false, prerelease = false,
                        html_url = "https://github.com/frankie1024/Av1an/releases/tag/v0.6.0-flowencode.1",
                        published_at = "2026-11-12T06:00:00Z",
                        assets = new[] { new { name = "av1an.exe", digest = Digest is null ? null : "sha256:" + Digest,
                            browser_download_url = "https://github.com/frankie1024/Av1an/releases/download/v0.6.0-flowencode.1/av1an.exe" } }
                    }
                }))
            });
        }
    }

    [TestMethod]
    public void GetManagedAv1anRepositoryCandidates_WithoutOverride_ReturnsManagedForkRepository()
    {
        Environment.SetEnvironmentVariable("FLOWENCODE_AV1AN_RELEASE_REPO", null);

        var candidates = LocalExternalToolService.GetManagedAv1anRepositoryCandidates();

        CollectionAssert.AreEqual(new[] { "frankie1024/Av1an" }, candidates.ToArray());
    }

    [TestMethod]
    public void IsManagedAv1anAssetName_WithExecutableOrArchiveNames_ReturnsExpectedResult()
    {
        Assert.IsTrue(LocalExternalToolService.IsManagedAv1anAssetName("av1an.exe"));
        Assert.IsTrue(LocalExternalToolService.IsManagedAv1anAssetName("flowencode-av1an-r76.zip"));
        Assert.IsFalse(LocalExternalToolService.IsManagedAv1anAssetName("av1an.exe.sha256"));
        Assert.IsFalse(LocalExternalToolService.IsManagedAv1anAssetName("FlowEncode_Setup_v1.9.2.exe"));
    }

    [TestMethod]
    public void IsManagedVsScopeAssetName_MatchesWindowsX64DesktopZipOnly()
    {
        Assert.IsTrue(LocalExternalToolService.IsManagedVsScopeAssetName("VSScope-0.1.0-win-x64.zip"));
        Assert.IsTrue(LocalExternalToolService.IsManagedVsScopeAssetName("vsscope-1.2.3-windows-x64.zip"));
        Assert.IsFalse(LocalExternalToolService.IsManagedVsScopeAssetName("VSScope-0.1.0-linux-x64.tar.gz"));
        Assert.IsFalse(LocalExternalToolService.IsManagedVsScopeAssetName("vsscope-0.1.0-py3-none-win_amd64.whl"));
        Assert.IsFalse(LocalExternalToolService.IsManagedVsScopeAssetName("VSScope-0.1.0-win-x64.zip.sha256"));
        Assert.IsFalse(LocalExternalToolService.IsManagedVsScopeAssetName("VSScope-0.1.0-win-arm64.zip"));
    }

    [TestMethod]
    public async Task LatestVsScopePackage_SelectsWindowsX64ArchiveWithSha256Digest()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var previousRepo = Environment.GetEnvironmentVariable("FLOWENCODE_VSSCOPE_RELEASE_REPO");
        try
        {
            Environment.SetEnvironmentVariable("FLOWENCODE_VSSCOPE_RELEASE_REPO", null);
            var digest = new string('b', 64);
            var factory = new VsScopeReleaseFixture(digest);
            using var service = new LocalExternalToolService(new LocalAppPaths(root.Path), factory);

            var package = await service.GetLatestPackageAsync(ExternalToolKind.VsScope, useBaseline: false);

            Assert.IsNotNull(package);
            Assert.AreEqual(ExternalToolKind.VsScope, package.Kind);
            Assert.AreEqual("0.1.0", package.ReleaseName);
            Assert.AreEqual("VSScope-0.1.0-win-x64.zip", package.AssetName);
            Assert.AreEqual(digest, package.Sha256);
            Assert.IsTrue(package.IsAutomatic);
            CollectionAssert.AreEqual(new[] { "/repos/frankie1024/VSScope/releases" }, factory.Paths);
        }
        finally
        {
            Environment.SetEnvironmentVariable("FLOWENCODE_VSSCOPE_RELEASE_REPO", previousRepo);
        }
    }

    [TestMethod]
    public async Task ImportBinaryAsync_VsScope_RejectsUnsafeSourceDirectories()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var installRoot = Path.Combine(root.Path, "install");
        var workspaceRoot = Path.Combine(root.Path, "workspace");
        Directory.CreateDirectory(installRoot);
        var paths = new LocalAppPaths(root.Path, installRoot, [workspaceRoot]);
        using var service = new LocalExternalToolService(paths, new VsScopeReleaseFixture(new string('c', 64)));

        var unsafeDirectories = new[]
        {
            root.Path,
            paths.WorkspaceRootPath,
            paths.DownloadsRootPath,
            paths.ToolsRootPath,
            paths.InstallRootPath
        };

        foreach (var unsafeDir in unsafeDirectories)
        {
            var fakeExe = Path.Combine(unsafeDir, "VSScope.exe");
            File.WriteAllBytes(fakeExe, []);
            try
            {
                await Assert.ThrowsExactlyAsync<InvalidOperationException>(
                    () => service.ImportBinaryAsync(ExternalToolKind.VsScope, fakeExe));
            }
            finally
            {
                File.Delete(fakeExe);
            }
        }
    }

    [TestMethod]
    [DoNotParallelize]
    public void DiscoverSystemBinaries_VsScope_IgnoresNonExeEnvironmentOverrides()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = new LocalAppPaths(root.Path, Path.Combine(root.Path, "install"), [Path.Combine(root.Path, "workspace")]);
        var cmdPath = Path.Combine(root.Path, "vsscope.cmd");
        File.WriteAllText(cmdPath, "@echo off\r\n");

        var previous = Environment.GetEnvironmentVariable("FLOWENCODE_VSSCOPE");
        try
        {
            Environment.SetEnvironmentVariable("FLOWENCODE_VSSCOPE", cmdPath);
            using var service = new LocalExternalToolService(paths, new VsScopeReleaseFixture(new string('d', 64)));
            var discovered = service.DiscoverSystemBinaries();

            Assert.IsFalse(discovered.Any(item =>
                item.Kind == ExternalToolKind.VsScope
                && string.Equals(item.ExecutablePath, cmdPath, StringComparison.OrdinalIgnoreCase)));
        }
        finally
        {
            Environment.SetEnvironmentVariable("FLOWENCODE_VSSCOPE", previous);
        }
    }

    private sealed class VsScopeReleaseFixture(string digest) : HttpMessageHandler, IFlowEncodeHttpClientFactory
    {
        public List<string> Paths { get; } = [];
        public HttpClient CreateClient(FlowEncodeHttpClientProfile profile) => new(this, disposeHandler: false);
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            if (request.RequestUri.AbsolutePath != "/repos/frankie1024/VSScope/releases")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new[]
                {
                    new
                    {
                        tag_name = "v0.1.0",
                        name = "VSScope v0.1.0",
                        draft = false,
                        prerelease = false,
                        html_url = "https://github.com/frankie1024/VSScope/releases/tag/v0.1.0",
                        published_at = "2026-12-25T10:00:00Z",
                        assets = new[]
                        {
                            new
                            {
                                name = "vsscope-0.1.0-py3-none-win_amd64.whl",
                                digest = "sha256:" + new string('1', 64),
                                browser_download_url = "https://github.com/frankie1024/VSScope/releases/download/v0.1.0/vsscope-0.1.0-py3-none-win_amd64.whl"
                            },
                            new
                            {
                                name = "VSScope-0.1.0-linux-x64.tar.gz",
                                digest = "sha256:" + new string('2', 64),
                                browser_download_url = "https://github.com/frankie1024/VSScope/releases/download/v0.1.0/VSScope-0.1.0-linux-x64.tar.gz"
                            },
                            new
                            {
                                name = "VSScope-0.1.0-win-x64.zip",
                                digest = "sha256:" + digest,
                                browser_download_url = "https://github.com/frankie1024/VSScope/releases/download/v0.1.0/VSScope-0.1.0-win-x64.zip"
                            }
                        }
                    }
                }))
            });
        }
    }

    [TestMethod]
    [DataRow("v1.0-rc1")]
    [DataRow("v1.0-rc")]
    [DataRow("v1.0.rc2")]
    [DataRow("v1.0_rc1")]
    [DataRow("v1.0 rc")]
    [DataRow("rc1")]
    [DataRow("rc")]
    [DataRow("v2.5.0-RC3")]
    public void ContainsUnstableReleaseMarker_ReleaseCandidateFormats_ReturnsTrue(string value)
    {
        Assert.IsTrue(LocalExternalToolService.ContainsUnstableReleaseMarker(value));
    }

    [TestMethod]
    [DataRow("source")]
    [DataRow("resource")]
    [DataRow("architecture")]
    [DataRow("March")]
    [DataRow("arc")]
    [DataRow("search")]
    [DataRow("recorder")]
    [DataRow("v1.0-source")]
    [DataRow("resource-pack")]
    public void ContainsUnstableReleaseMarker_WordsContainingRc_ReturnsFalse(string value)
    {
        Assert.IsFalse(LocalExternalToolService.ContainsUnstableReleaseMarker(value));
    }

    [TestMethod]
    [DataRow("v1.0-beta1")]
    [DataRow("nightly-build")]
    [DataRow("dev-20260517")]
    [DataRow("alpha")]
    [DataRow("preview")]
    [DataRow("unstable")]
    [DataRow("latest")]
    public void ContainsUnstableReleaseMarker_OtherUnstableMarkers_ReturnsTrue(string value)
    {
        Assert.IsTrue(LocalExternalToolService.ContainsUnstableReleaseMarker(value));
    }

    [TestMethod]
    [DataRow("v1.0.0")]
    [DataRow("2026.05.17")]
    [DataRow("")]
    [DataRow(null)]
    [DataRow("   ")]
    public void ContainsUnstableReleaseMarker_StableOrNull_ReturnsFalse(string? value)
    {
        Assert.IsFalse(LocalExternalToolService.ContainsUnstableReleaseMarker(value));
    }

    [TestMethod]
    public void GetFfmpegRuntimeLibraryFileNames_UsesReportedMajorVersionsOnly()
    {
        const string output = """
            ffmpeg version N-123
            libavutil      61.  3.100 / 61.  3.100
            libavcodec     63.  5.100 / 63.  5.100
            libavformat    63.  2.100 / 63.  2.100
            libswresample   7.  1.100 /  7.  1.100
            """;

        var names = LocalExternalToolService.GetFfmpegRuntimeLibraryFileNames(output);

        CollectionAssert.AreEquivalent(
            new[] { "avutil-61.dll", "avcodec-63.dll", "avformat-63.dll", "swresample-7.dll" },
            names.ToArray());
        Assert.IsFalse(names.Contains("avcodec-54.dll", StringComparer.OrdinalIgnoreCase));
        Assert.IsFalse(names.Contains("avutil-52.dll", StringComparer.OrdinalIgnoreCase));
    }
}
