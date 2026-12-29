using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using FlowEncode.Application;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class VsScopeBridgeTests
{
    private string _tempRoot = string.Empty;

    [TestInitialize]
    public void Initialize()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"flowencode-vsscope-tests-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
    }

    [TestCleanup]
    public void Cleanup()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
        }
    }

    [TestMethod]
    public void BuildCliArguments_FormatsOpenPreviewCompareAndFocus()
    {
        var openArgs = VsScopeBridgeService.BuildCliArguments(
            new VsScopeBridgeService.VsScopeCliRequest("open", Path: @"D:\work\ep01.vpy", Frame: 120, Theme: "dark", FePipeName: "FlowEncode.VSBridge.v1"),
            isInitialProcessLaunch: true);
        CollectionAssert.AreEqual(
            new[] { "open", @"D:\work\ep01.vpy", "--frame", "120", "--theme", "dark", "--fe-pipe", "FlowEncode.VSBridge.v1" },
            openArgs.ToArray());

        var cmpArgs = VsScopeBridgeService.BuildCliArguments(
            new VsScopeBridgeService.VsScopeCliRequest(
                "compare",
                Path: @"D:\a.mkv",
                PathB: @"D:\b.mkv",
                Frame: 42,
                Theme: "light",
                FePipeName: "FE.Pipe",
                Paths: [@"D:\a.mkv", @"D:\b.mkv"]),
            isInitialProcessLaunch: true);
        CollectionAssert.AreEqual(
            new[] { "compare", @"D:\a.mkv", @"D:\b.mkv", "--frame", "42", "--theme", "light", "--fe-pipe", "FE.Pipe" },
            cmpArgs.ToArray());

        var initialLaunchArgs = VsScopeBridgeService.BuildCliArguments(
            new VsScopeBridgeService.VsScopeCliRequest("focus", Theme: "system", FePipeName: "FlowEncode.VSBridge.v1"),
            isInitialProcessLaunch: true);
        CollectionAssert.AreEqual(
            new[] { "open", "--theme", "system", "--fe-pipe", "FlowEncode.VSBridge.v1" },
            initialLaunchArgs.ToArray());

        var forwardedFocusArgs = VsScopeBridgeService.BuildCliArguments(
            new VsScopeBridgeService.VsScopeCliRequest("focus", Theme: "dark", FePipeName: "FlowEncode.VSBridge.v1"),
            isInitialProcessLaunch: false);
        CollectionAssert.AreEqual(
            new[] { "focus", "--theme", "dark", "--fe-pipe", "FlowEncode.VSBridge.v1" },
            forwardedFocusArgs.ToArray());
    }

    [TestMethod]
    public void ResolveOrStageEncodeScript_ReusesMatchingDiskFileAndStagesModifiedOrUnsaved()
    {
        var handoffRoot = Path.Combine(_tempRoot, "handoff");
        var diskScriptPath = Path.Combine(_tempRoot, "ep01.vpy");
        File.WriteAllText(diskScriptPath, "src = core.std.BlankClip()\r\nsrc.set_output()\r\n", new UTF8Encoding(false));

        // Same content with different line endings reuses the original disk file directly.
        var matching = VsScopeBridgeService.ResolveOrStageEncodeScript(
            diskScriptPath,
            "src = core.std.BlankClip()\nsrc.set_output()\n",
            handoffRoot);
        Assert.IsNotNull(matching);
        Assert.IsFalse(matching.WasStagedFromBuffer);
        Assert.AreEqual(Path.GetFullPath(diskScriptPath), matching.ResolvedScriptPath);

        // Modified/cleaned buffer stages a clean copy preserving the original file name and working directory.
        var modified = VsScopeBridgeService.ResolveOrStageEncodeScript(
            diskScriptPath,
            "from __future__ import annotations\nsrc = core.std.BlankClip(length=100)\nsrc.set_output()\n",
            handoffRoot);
        Assert.IsNotNull(modified);
        Assert.IsTrue(modified.WasStagedFromBuffer);
        Assert.AreEqual("ep01.vpy", Path.GetFileName(modified.ResolvedScriptPath));
        Assert.IsTrue(File.Exists(modified.ResolvedScriptPath));
        var stagedText = File.ReadAllText(modified.ResolvedScriptPath);
        StringAssert.Contains(stagedText, "length=100");
        StringAssert.Contains(stagedText, "_flowencode_restore_origin");
        Assert.IsTrue(
            stagedText.IndexOf("from __future__ import annotations", StringComparison.Ordinal)
            < stagedText.IndexOf("_flowencode_restore_origin", StringComparison.Ordinal),
            "Working-directory bootstrap must appear after `from __future__` imports.");
        StringAssert.Contains(
            stagedText,
            Convert.ToBase64String(Encoding.UTF8.GetBytes(Path.GetFullPath(_tempRoot))));

        // Unsaved buffer creates a staged .vpy script.
        var unsaved = VsScopeBridgeService.ResolveOrStageEncodeScript(
            null,
            "clip.set_output(0)",
            handoffRoot);
        Assert.IsNotNull(unsaved);
        Assert.IsTrue(unsaved.WasStagedFromBuffer);
        Assert.IsTrue(unsaved.ResolvedScriptPath.EndsWith(".vpy", StringComparison.OrdinalIgnoreCase));
        Assert.AreEqual("clip.set_output(0)", File.ReadAllText(unsaved.ResolvedScriptPath));
    }

    [TestMethod]
    public void DetectExecutable_PrefersConfiguredPathAndParsesRegistryCommand()
    {
        var fakeExe = Path.Combine(_tempRoot, "VSScope.exe");
        File.WriteAllBytes(fakeExe, []);

        var paths = new LocalAppPaths(_tempRoot, _tempRoot);
        var settings = new LocalAppSettingsService(paths);
        settings.Save(AppSettings.Default with { VsScopeExecutablePath = fakeExe });

        using var bridge = new VsScopeBridgeService(paths, settings, new LocalAppDiagnostics(paths));
        var detected = bridge.DetectExecutable();
        Assert.IsTrue(detected.IsAvailable);
        Assert.AreEqual(Path.GetFullPath(fakeExe), detected.ExecutablePath);
        Assert.AreEqual("Configured", detected.SourceLabel);

        var parsed = VsScopeBridgeService.TryParseExecutableFromCommandString($"\"{fakeExe}\" \"%1\"");
        Assert.AreEqual(Path.GetFullPath(fakeExe), parsed);

        var manualPinnedExe = Path.Combine(_tempRoot, "PinnedVSScope.exe");
        File.WriteAllBytes(manualPinnedExe, []);
        settings.Save(AppSettings.Default with
        {
            ManualToolPaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                [ManualToolPathKeys.ForRegisteredTool(RegisteredToolKind.VsScope)] = manualPinnedExe
            }
        });
        var pinnedDetected = bridge.DetectExecutable();
        Assert.IsTrue(pinnedDetected.IsAvailable);
        Assert.AreEqual(Path.GetFullPath(manualPinnedExe), pinnedDetected.ExecutablePath);

        // Clearing manual pin falls back to the managed tools\vsscope installation.
        settings.Save(AppSettings.Default);
        var managedPath = paths.GetManagedExternalToolPath(ExternalToolKind.VsScope);
        Directory.CreateDirectory(Path.GetDirectoryName(managedPath)!);
        File.WriteAllBytes(managedPath, []);
        var managedDetected = bridge.DetectExecutable();
        Assert.IsTrue(managedDetected.IsAvailable);
        Assert.AreEqual(Path.GetFullPath(managedPath), managedDetected.ExecutablePath);
        Assert.AreEqual("Managed", managedDetected.SourceLabel);
    }

    [TestMethod]
    public void ResolveCompareSourcePath_MaterializesSnapshotWhenOriginalDeleted()
    {
        var paths = new LocalAppPaths(_tempRoot, _tempRoot);
        var settings = new LocalAppSettingsService(paths);
        using var bridge = new VsScopeBridgeService(paths, settings, new LocalAppDiagnostics(paths));

        var missingScript = Path.Combine(_tempRoot, "deleted_ep02.vpy");
        var snapshot = new VapourSynthScriptSnapshot(Convert.ToBase64String(Encoding.UTF8.GetBytes("out.set_output(0)\n")));

        var resolved = bridge.ResolveCompareSourcePath(missingScript, snapshot);
        Assert.IsNotNull(resolved);
        Assert.IsTrue(File.Exists(resolved));
        Assert.AreEqual("deleted_ep02.vpy", Path.GetFileName(resolved));
        var materialized = File.ReadAllText(resolved);
        StringAssert.Contains(materialized, "_flowencode_restore_origin");
        StringAssert.Contains(materialized, "out.set_output(0)");
    }

    [TestMethod]
    public async Task BridgeServerAndInstanceForwarding_RoundTripOverNamedPipes()
    {
        var paths = new LocalAppPaths(_tempRoot, _tempRoot);
        var settings = new LocalAppSettingsService(paths);
        var fePipe = $"FlowEncode.VSBridge.Test.{Guid.NewGuid():N}";
        var vsPipe = $"VSScope.Instance.Test.{Guid.NewGuid():N}";

        using var bridge = new VsScopeBridgeService(paths, settings, new LocalAppDiagnostics(paths), fePipe, vsPipe);

        var receivedFromVsScope = new TaskCompletionSource<VsScopeEncodeScriptRequest>(TaskCreationOptions.RunContinuationsAsynchronously);
        bridge.EncodeScriptReceived += req =>
        {
            receivedFromVsScope.TrySetResult(req);
            return Task.FromResult<string?>("Loaded in Video Encode: job.vpy");
        };
        bridge.StartBridgeServer();
        await Task.Delay(50);

        // 1. Simulate VSScope pressing F9 and sending encode_script to FlowEncode's pipe server.
        string? bridgeReply;
        using (var client = new NamedPipeClientStream(".", fePipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly))
        {
            await client.ConnectAsync(2000);
            using var writer = new StreamWriter(client, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(client, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            await writer.WriteLineAsync("""{"type":"encode_script","script_path":"job.vpy","cleaned_script":"clip.set_output(0)","status":"ready"}""");
            bridgeReply = await reader.ReadLineAsync();
        }

        Assert.AreEqual("Loaded in Video Encode: job.vpy", bridgeReply);
        var handedOff = await receivedFromVsScope.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.IsTrue(handedOff.WasStagedFromBuffer);
        Assert.AreEqual("job.vpy", Path.GetFileName(handedOff.ResolvedScriptPath));
        Assert.AreEqual("clip.set_output(0)", File.ReadAllText(handedOff.ResolvedScriptPath));

        // 2. Simulate running VSScope listening on VSScope.Instance.v1 and receiving a Compare command from FlowEncode.
        string? receivedByVsScope = null;
        var mockVsScopeTask = Task.Run(async () =>
        {
            using var server = new NamedPipeServerStream(vsPipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await server.WaitForConnectionAsync();
            using var reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
            using var writer = new StreamWriter(server, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            receivedByVsScope = await reader.ReadLineAsync();
            await writer.WriteLineAsync("ok");
        });

        await Task.Delay(50);
        var launchResult = await bridge.CompareAsync([@"D:\src.mkv", @"D:\enc.mkv"], AppThemePreference.Dark, frame: 321);
        await mockVsScopeTask.WaitAsync(TimeSpan.FromSeconds(2));

        Assert.IsTrue(launchResult.Succeeded);
        Assert.IsTrue(launchResult.ForwardedToRunningInstance);
        Assert.IsNotNull(receivedByVsScope);
        using var doc = JsonDocument.Parse(receivedByVsScope);
        Assert.AreEqual("compare", doc.RootElement.GetProperty("action").GetString());
        Assert.AreEqual(321u, doc.RootElement.GetProperty("frame").GetUInt32());
        Assert.AreEqual("dark", doc.RootElement.GetProperty("theme").GetString());
        Assert.AreEqual(fePipe, doc.RootElement.GetProperty("fe_pipe").GetString());
        Assert.AreEqual(2, doc.RootElement.GetProperty("paths").GetArrayLength());
    }

    [TestMethod]
    public void InjectWorkingDirectoryBootstrap_PreservesMultiLineParenthesizedAndBackslashFutureImports()
    {
        const string parenScript = """
            from __future__ import (
                annotations,
                division,
            )
            import vapoursynth as vs
            """;

        var injectedParen = VsScopeBridgeService.InjectWorkingDirectoryBootstrap(parenScript, _tempRoot);
        var closeParenIndex = injectedParen.IndexOf(')', StringComparison.Ordinal);
        var bootstrapIndex = injectedParen.IndexOf("_flowencode_restore_origin", StringComparison.Ordinal);
        var importIndex = injectedParen.IndexOf("import vapoursynth as vs", StringComparison.Ordinal);
        Assert.IsTrue(closeParenIndex >= 0 && bootstrapIndex > closeParenIndex,
            "Bootstrap must appear after closing parenthesis of multi-line `from __future__ import (...)`.");
        Assert.IsTrue(bootstrapIndex < importIndex,
            "Bootstrap must appear before regular script imports.");

        const string backslashScript = """
            from __future__ import \
                annotations, \
                division
            import vapoursynth as vs
            """;

        var injectedBackslash = VsScopeBridgeService.InjectWorkingDirectoryBootstrap(backslashScript, _tempRoot);
        var divisionIndex = injectedBackslash.IndexOf("division", StringComparison.Ordinal);
        var backslashBootstrapIndex = injectedBackslash.IndexOf("_flowencode_restore_origin", StringComparison.Ordinal);
        var backslashImportIndex = injectedBackslash.IndexOf("import vapoursynth as vs", StringComparison.Ordinal);
        Assert.IsTrue(divisionIndex >= 0 && backslashBootstrapIndex > divisionIndex,
            "Bootstrap must appear after backslash-continued `from __future__ import`.");
        Assert.IsTrue(backslashBootstrapIndex < backslashImportIndex,
            "Bootstrap must appear before regular script imports.");
    }

    [TestMethod]
    public void InjectWorkingDirectoryBootstrap_AndResolveCompareSourcePath_StripUtf8Bom()
    {
        var injectedPlain = VsScopeBridgeService.InjectWorkingDirectoryBootstrap(
            "\uFEFFimport vapoursynth as vs\nclip.set_output(0)\n",
            _tempRoot);
        Assert.IsFalse(injectedPlain.Contains('\uFEFF'), "Injected script must not retain UTF-8 BOM.");
        Assert.IsTrue(injectedPlain.StartsWith("def _flowencode_restore_origin():", StringComparison.Ordinal));

        var injectedFuture = VsScopeBridgeService.InjectWorkingDirectoryBootstrap(
            "\uFEFFfrom __future__ import annotations\nimport vapoursynth as vs\n",
            _tempRoot);
        Assert.IsFalse(injectedFuture.Contains('\uFEFF'), "Injected script with __future__ import must not retain UTF-8 BOM.");
        Assert.IsTrue(
            injectedFuture.IndexOf("from __future__ import annotations", StringComparison.Ordinal)
            < injectedFuture.IndexOf("_flowencode_restore_origin", StringComparison.Ordinal));

        var paths = new LocalAppPaths(_tempRoot, _tempRoot);
        var settings = new LocalAppSettingsService(paths);
        using var bridge = new VsScopeBridgeService(paths, settings, new LocalAppDiagnostics(paths));
        var utf8WithBom = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes("clip.set_output(0)\n")).ToArray();
        var snapshot = new VapourSynthScriptSnapshot(Convert.ToBase64String(utf8WithBom));

        var materializedPath = bridge.ResolveCompareSourcePath(Path.Combine(_tempRoot, "bom_source.vpy"), snapshot);
        Assert.IsNotNull(materializedPath);
        var materializedBytes = File.ReadAllBytes(materializedPath);
        Assert.IsFalse(
            materializedBytes.AsSpan().StartsWith(Encoding.UTF8.GetPreamble()),
            "Materialized snapshot script must not start with a UTF-8 BOM.");
        var materializedContent = Encoding.UTF8.GetString(materializedBytes);
        Assert.IsFalse(materializedContent.Contains('\uFEFF'), "Materialized snapshot script must not contain UTF-8 BOM.");
        StringAssert.Contains(materializedContent, "_flowencode_restore_origin");
        StringAssert.Contains(materializedContent, "clip.set_output(0)");
    }

    [TestMethod]
    public void TryNormalizeExecutableCandidate_AndDetectExecutable_RejectsCmdAndBatScripts()
    {
        var cmdDir = Path.Combine(_tempRoot, "cmd-only");
        Directory.CreateDirectory(cmdDir);
        var cmdPath = Path.Combine(cmdDir, "vsscope.cmd");
        var batPath = Path.Combine(cmdDir, "vsscope.bat");
        File.WriteAllText(cmdPath, "@echo off\r\n");
        File.WriteAllText(batPath, "@echo off\r\n");

        Assert.IsNull(VsScopeBridgeService.TryNormalizeExecutableCandidate(cmdPath));
        Assert.IsNull(VsScopeBridgeService.TryNormalizeExecutableCandidate(batPath));
        Assert.IsNull(VsScopeBridgeService.TryNormalizeExecutableCandidate(cmdDir));
        Assert.IsNull(VsScopeBridgeService.TryParseExecutableFromCommandString($"\"{cmdPath}\" \"%1\""));

        var paths = new LocalAppPaths(_tempRoot, _tempRoot);
        var settings = new LocalAppSettingsService(paths);
        settings.Save(AppSettings.Default with { VsScopeExecutablePath = cmdPath });
        using var bridge = new VsScopeBridgeService(paths, settings, new LocalAppDiagnostics(paths));

        var detected = bridge.DetectExecutable(cmdPath);
        Assert.AreNotEqual(Path.GetFullPath(cmdPath), detected.ExecutablePath);
        Assert.AreNotEqual("Configured", detected.SourceLabel);
    }

    [TestMethod]
    public async Task BridgeServer_WithoutEncodeHandler_ReturnsErrorInsteadOfSilentSuccess()
    {
        var paths = new LocalAppPaths(_tempRoot, _tempRoot);
        var settings = new LocalAppSettingsService(paths);
        var fePipe = $"FlowEncode.VSBridge.NoHandler.{Guid.NewGuid():N}";
        var vsPipe = $"VSScope.Instance.NoHandler.{Guid.NewGuid():N}";

        using var bridge = new VsScopeBridgeService(paths, settings, new LocalAppDiagnostics(paths), fePipe, vsPipe);
        bridge.StartBridgeServer();
        await Task.Delay(50);

        using var client = new NamedPipeClientStream(".", fePipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await client.ConnectAsync(2000);
        using var writer = new StreamWriter(client, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
        using var reader = new StreamReader(client, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, leaveOpen: true);
        await writer.WriteLineAsync("""{"type":"encode_script","script_path":"job.vpy","cleaned_script":"clip.set_output(0)","status":"ready"}""");
        var reply = await reader.ReadLineAsync();

        Assert.IsNotNull(reply);
        Assert.IsTrue(reply.StartsWith("error:", StringComparison.OrdinalIgnoreCase), $"Expected error reply, got '{reply}'.");
    }
}
