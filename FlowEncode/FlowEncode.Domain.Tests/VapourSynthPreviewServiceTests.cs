using System.Text.Json;
using System.IO.MemoryMappedFiles;
using System.Runtime.Versioning;
using FlowEncode.Application;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
[SupportedOSPlatform("windows")]
public sealed class VapourSynthPreviewServiceTests
{
    [TestMethod]
    public async Task AnalyzeRepairsAsync_KeepsCropWhenOptionalBandingHostExits()
    {
        using var context = CreateContext();
        context.Session.EnqueueResponse(CreateReadyResponseJson((0, "Preview", 512, 288, 100)));
        context.Session.EnqueueResponse("""{"type":"repairProgress","requestId":1}""");
        context.Session.EnqueueResponse("""
            {"type":"repairAnalysis","requestId":1,"sampledCount":16,"suggestions":[{
              "kind":"crop","frames":[0,50,99],"statements":["crop"],"edges":[0,21,0,21],"remainder":[0,1,0,1]
            }]}
            """);
        await context.Service.OpenSessionAsync(CreateOpenRequest());

        var result = await context.Service.AnalyzeRepairsAsync(0);

        Assert.AreEqual(16, result.SampledCount);
        Assert.IsNotNull(result.BandingScanFailure);
        CollectionAssert.AreEqual(new[] { 0, 21, 0, 21 }, result.Suggestions.Single().Edges);
        CollectionAssert.AreEqual(new[] { 0, 1, 0, 1 }, result.Suggestions.Single().Remainder);
        StringAssert.Contains(context.Session.WrittenLines[1], "analyzeRepairBanding");
        Assert.IsFalse(context.Service.HasActiveSession);
    }

    [TestMethod]
    public async Task AnalyzeRepairsAsync_DeepScanReturnsPlaylistFindingsWithoutBandingPass()
    {
        using var context = CreateContext();
        context.Session.EnqueueResponse(CreateReadyResponseJson((0, "Preview", 512, 288, 100)));
        context.Session.EnqueueResponse("""
            {"type":"repairAnalysis","requestId":1,"sampledCount":100,"deep":true,"chapterCount":2,"playlistSeamCount":3,
              "suggestions":[{"kind":"freeze","frames":[50],"statements":[],"edges":[],"ranges":[{"start":49,"end":55}]}]}
            """);
        await context.Service.OpenSessionAsync(CreateOpenRequest());

        var result = await context.Service.AnalyzeRepairsAsync(0, deep: true, playlistPath: "00001.mpls");

        Assert.IsTrue(result.Deep);
        Assert.AreEqual(3, result.PlaylistSeamCount);
        Assert.AreEqual(new PreviewRepairRange(49, 55), result.Suggestions.Single().Ranges!.Single());
        Assert.IsFalse(result.Suggestions.Single().CanApply);
        Assert.AreEqual(1, context.Session.WrittenLines.Count);
        StringAssert.Contains(context.Session.WrittenLines[0], "00001.mpls");
    }

    [TestMethod]
    public async Task SelectComparisonFramesAsync_SendsSelectionCommandAndParsesResponse()
    {
        using var context = CreateContext();
        context.Session.EnqueueResponse(CreateReadyResponseJson(
            (0, "Source", 1920, 1080, 30000),
            (1, "Encode", 1920, 1080, 30000)));
        context.Session.EnqueueResponse("""{"type":"repairProgress","requestId":1}""");
        context.Session.EnqueueResponse("""
            {
              "type": "comparisonFrameSelection",
              "requestId": 1,
              "frames": [
                {"frameNumber": 6200, "category": "random", "primaryPictureType": "B", "outputPictureTypes": {"0": "B", "1": "B"}, "lumaAverage": null},
                {"frameNumber": 14800, "category": "dark", "primaryPictureType": "B", "outputPictureTypes": {"0": "B", "1": "B"}, "lumaAverage": 0.0812}
              ],
              "requestedCount": 2,
              "selectedCount": 2,
              "probedCount": 14,
              "elapsedMs": 125.4,
              "outputsMissingPictureType": [],
              "noPictureTypeMetadata": false
            }
            """);
        await context.Service.OpenSessionAsync(CreateOpenRequest());

        var result = await context.Service.SelectComparisonFramesAsync(new PreviewComparisonFrameSelectionRequest(
            PrimaryOutputIndex: 0,
            Targets: [new PreviewComparisonFrameTarget(0, 0), new PreviewComparisonFrameTarget(1, 2)],
            StartFrame: 5000,
            EndFrame: 25000,
            NormalCount: 1,
            DarkCount: 1,
            LightCount: 0,
            PictureTypes: ["B"],
            RequireSamePictureType: true,
            SkipCombed: true,
            SyncMode: "time",
            Seed: "42",
            ExcludeFrames: [6000]));

        Assert.AreEqual(2, result.SelectedCount);
        Assert.AreEqual(14, result.ProbedCount);
        Assert.IsFalse(result.NoPictureTypeMetadata);
        Assert.AreEqual(6200, result.Frames[0].FrameNumber);
        Assert.AreEqual("B", result.Frames[0].PrimaryPictureType);
        Assert.AreEqual("dark", result.Frames[1].Category);
        Assert.AreEqual("B", result.Frames[1].OutputPictureTypes[1]);
        StringAssert.Contains(context.Session.WrittenLines[0], "\"command\":\"selectComparisonFrames\"");
        StringAssert.Contains(context.Session.WrittenLines[0], "\"requireSamePictureType\":true");
        StringAssert.Contains(context.Session.WrittenLines[0], "\"skipCombed\":true");
        StringAssert.Contains(context.Session.WrittenLines[0], "\"seed\":\"42\"");
    }

    [TestMethod]
    public async Task ExportFramesAsync_ParsesReturnedFrameTypesAndSkippedFrameInfoCount()
    {
        using var context = CreateContext();
        context.Session.EnqueueResponse("""
            {
              "type": "ready",
              "outputs": [
                {
                  "index": 0,
                  "name": "Source",
                  "width": 1920,
                  "height": 1080,
                  "totalFrames": 100,
                  "fpsNumerator": 24000,
                  "fpsDenominator": 1001,
                  "formatName": "YUV420P8",
                  "bitsPerSample": 8,
                  "hasEmbeddedFrameInfo": true
                }
              ]
            }
            """);
        context.Session.EnqueueResponse("""
            {
              "type": "exportFrames",
              "requestId": 1,
              "exportedCount": 2,
              "elapsedMs": 42.5,
              "encoderUsed": "fpng",
              "frameTypes": ["B", "P"],
              "skippedFrameInfoCount": 2
            }
            """);
        var session = await context.Service.OpenSessionAsync(CreateOpenRequest());
        Assert.IsTrue(session.Outputs[0].HasEmbeddedFrameInfo);

        var result = await context.Service.ExportFramesAsync(
        [
            new PreviewExportFrameRequestItem(10, "#10", 0, "Source", 10, "a.png", FrameInfoTitle: "Source"),
            new PreviewExportFrameRequestItem(20, "#20", 0, "Source", 20, "b.png", FrameInfoTitle: "Source")
        ]);

        Assert.AreEqual(2, result.ExportedCount);
        Assert.AreEqual(2, result.SkippedFrameInfoCount);
        Assert.IsNotNull(result.FrameTypes);
        CollectionAssert.AreEqual(new[] { "B", "P" }, result.FrameTypes.ToArray());
    }

    [TestMethod]
    public async Task UnresponsiveHost_TimesOutAndClosesSession()
    {
        using var context = CreateContext(TimeSpan.FromMilliseconds(100));
        context.Session.WaitWhenNoResponse = true;
        var error = await AssertThrowsAsync<InvalidOperationException>(() => context.Service.OpenSessionAsync(CreateOpenRequest()));
        StringAssert.Contains(error.Message, "timed out");
        Assert.IsFalse(context.Service.HasActiveSession);
    }

    [TestMethod]
    public async Task UnresponsiveRender_TimesOutAndClearsActiveSession()
    {
        using var context = CreateContext(TimeSpan.FromMilliseconds(100));
        context.Session.EnqueueResponse(CreateReadyResponseJson((0, "Preview", 2, 1, 10)));
        await context.Service.OpenSessionAsync(CreateOpenRequest());
        context.Session.WaitWhenNoResponse = true;
        var error = await AssertThrowsAsync<InvalidOperationException>(() => context.Service.RenderFrameAsync(0, 0));
        StringAssert.Contains(error.Message, "timed out");
        Assert.IsFalse(context.Service.HasActiveSession);
    }

    [TestMethod]
    public async Task OpenSessionAsync_WhenReadyResponseReceived_ReturnsSortedOutputs()
    {
        using var context = CreateContext();
        Assert.IsFalse(context.Service.HasActiveSession);
        context.Session.EnqueueResponse(CreateReadyResponseJson(
            (1, "Output B", 1280, 720, 200),
            (0, "Output A", 1920, 1080, 100)));

        var result = await context.Service.OpenSessionAsync(CreateOpenRequest());

        CollectionAssert.AreEqual(new[] { 0, 1 }, result.Outputs.Select(static output => output.Index).ToArray());
        Assert.AreEqual("Output A", result.Outputs[0].Name);
        Assert.AreEqual("Output B", result.Outputs[1].Name);
        Assert.IsTrue(context.Service.HasActiveSession);

        await context.Service.CloseSessionAsync();

        Assert.IsFalse(context.Service.HasActiveSession);
    }

    [TestMethod]
    public async Task OpenSessionAsync_WhenLogResponsePrecedesReady_EmitsLogAndSucceeds()
    {
        using var context = CreateContext();
        var emittedLogs = new List<VapourSynthPreviewLogEntry>();
        context.Service.LogEmitted += (_, args) => emittedLogs.Add(args.Entry);
        context.Session.EnqueueResponse(CreateLogResponseJson("warning", "helper", "warming up"));
        context.Session.EnqueueResponse(CreateReadyResponseJson((0, "Preview", 1920, 1080, 100)));

        var result = await context.Service.OpenSessionAsync(CreateOpenRequest());

        Assert.AreEqual(1, result.Outputs.Count);
        Assert.AreEqual(1, emittedLogs.Count);
        Assert.AreEqual(VapourSynthPreviewLogLevel.Warning, emittedLogs[0].Level);
        Assert.AreEqual("helper", emittedLogs[0].Source);
        Assert.AreEqual("warming up", emittedLogs[0].Message);
    }

    [TestMethod]
    public async Task OpenSessionAsync_WhenStartupStderrArrivesBeforeHostReturns_PreservesDiagnosticContext()
    {
        using var context = CreateContext();
        var emittedLogs = new List<VapourSynthPreviewLogEntry>();
        context.Service.LogEmitted += (_, args) => emittedLogs.Add(args.Entry);
        context.Factory.StartupStderrLine = "Traceback: helper failed before ready";

        var exception = await AssertThrowsAsync<InvalidOperationException>(
            () => context.Service.OpenSessionAsync(CreateOpenRequest()));

        Assert.AreEqual(1, emittedLogs.Count);
        Assert.AreEqual(VapourSynthPreviewLogLevel.Error, emittedLogs[0].Level);
        StringAssert.Contains(emittedLogs[0].Message, "Traceback");
        StringAssert.Contains(exception.Message, "Traceback");
    }

    [TestMethod]
    public async Task RenderFrameAsync_WhenRequestIdMismatch_Throws()
    {
        using var context = CreateContext();
        context.Session.EnqueueResponse(CreateReadyResponseJson((0, "Preview", 1920, 1080, 100)));
        context.Session.EnqueueResponse(CreateFrameResponseJson(
            requestId: 999,
            outputIndex: 0,
            frameNumber: 12,
            width: 2,
            height: 1,
            pixelBytes: 8));
        await context.Service.OpenSessionAsync(CreateOpenRequest());

        var exception = await AssertThrowsAsync<InvalidOperationException>(
            () => context.Service.RenderFrameAsync(0, 12));

        StringAssert.Contains(exception.Message, "mismatched frame response");
    }

    [TestMethod]
    public async Task RenderFrameAsync_WhenPixelBytesMissing_Throws()
    {
        using var context = CreateContext();
        context.Session.EnqueueResponse(CreateReadyResponseJson((0, "Preview", 1920, 1080, 100)));
        context.Session.EnqueueResponse(CreateFrameResponseJson(
            requestId: 1,
            outputIndex: 0,
            frameNumber: 5,
            width: 2,
            height: 1,
            pixelBytes: 0));
        await context.Service.OpenSessionAsync(CreateOpenRequest());

        var exception = await AssertThrowsAsync<InvalidOperationException>(
            () => context.Service.RenderFrameAsync(0, 5));

        StringAssert.Contains(exception.Message, "did not produce a frame buffer");
    }

    [TestMethod]
    public async Task RenderFrameAsync_WhenFrameResponseValid_ReturnsSharedMemoryPixels()
    {
        using var context = CreateContext();
        var expectedPixels = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 };
        context.Session.EnqueueResponse(CreateReadyResponseJson((0, "Preview", 1920, 1080, 100)));
        context.Session.EnqueueFramePixels(expectedPixels);
        context.Session.EnqueueResponse(CreateFrameResponseJson(
            requestId: 1,
            outputIndex: 0,
            frameNumber: 5,
            width: 2,
            height: 1,
            pixelBytes: expectedPixels.Length));
        await context.Service.OpenSessionAsync(CreateOpenRequest());

        var reusableBuffer = new byte[expectedPixels.Length];
        var frame = await context.Service.RenderFrameAsync(0, 5, reusableBuffer);

        Assert.AreSame(reusableBuffer, frame.Pixels);
        CollectionAssert.AreEqual(expectedPixels, frame.Pixels);
        Assert.IsTrue(frame.HelperRenderElapsed >= TimeSpan.Zero);
        Assert.IsTrue(frame.TransportReadElapsed >= TimeSpan.Zero);
    }

    [TestMethod]
    public async Task CloseSessionAsync_WhenGracefulCloseTimesOut_KillsHostAndCleansSession()
    {
        using var context = CreateContext();
        context.Session.EnqueueResponse(CreateReadyResponseJson((0, "Preview", 1920, 1080, 100)));
        context.Session.EnqueueCancellationWaitBehavior(static cancellationToken => Task.Delay(Timeout.Infinite, cancellationToken));
        context.Session.EnqueueWaitBehavior(session =>
        {
            session.HasExited = true;
            return Task.CompletedTask;
        });

        await context.Service.OpenSessionAsync(CreateOpenRequest());
        var sessionDirectory = Path.GetDirectoryName(context.Factory.StartupPath)!;
        Assert.IsTrue(Directory.Exists(sessionDirectory));

        await context.Service.CloseSessionAsync();

        Assert.IsTrue(context.Session.KillCalled);
        Assert.IsTrue(context.Session.WrittenLines.Any(static line => line.Contains("\"command\":\"close\"", StringComparison.Ordinal)));
        Assert.IsFalse(Directory.Exists(sessionDirectory));
    }

    [TestMethod]
    public async Task Dispose_WhenCloseSessionIsInProgress_WaitsForCloseInsteadOfClosingHostConcurrently()
    {
        using var context = CreateContext();
        var gracefulCloseStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowGracefulClose = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Session.EnqueueResponse(CreateReadyResponseJson((0, "Preview", 1920, 1080, 100)));
        context.Session.EnqueueWaitBehavior(async session =>
        {
            gracefulCloseStarted.SetResult();
            await allowGracefulClose.Task;
            session.HasExited = true;
        });

        await context.Service.OpenSessionAsync(CreateOpenRequest());

        var closeTask = context.Service.CloseSessionAsync();
        await gracefulCloseStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var disposeTask = Task.Run(context.Service.Dispose);
        await Task.Delay(100);

        Assert.IsFalse(disposeTask.IsCompleted);
        allowGracefulClose.SetResult();
        await closeTask.WaitAsync(TimeSpan.FromSeconds(5));
        await disposeTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.IsFalse(context.Session.KillCalled);
        Assert.AreEqual(1, context.Session.WrittenLines.Count(static line => line.Contains("\"command\":\"close\"", StringComparison.Ordinal)));
    }

    [TestMethod]
    public async Task CancelledRender_ReleasesSessionForCloseBeforeFrameResponseTimeout()
    {
        using var context = CreateContext(TimeSpan.FromMinutes(2));
        using var previewLifetime = new CancellationTokenSource();
        context.Session.EnqueueResponse(CreateReadyResponseJson((0, "Preview", 2, 1, 10)));
        context.Session.WaitWhenNoResponse = true;
        context.Session.EnqueueCancellationWaitBehavior(static token => Task.Delay(Timeout.InfiniteTimeSpan, token));
        await context.Service.OpenSessionAsync(CreateOpenRequest(), previewLifetime.Token);
        var rendering = context.Service.RenderFrameAsync(0, 0, cancellationToken: previewLifetime.Token);
        Assert.IsFalse(rendering.IsCompleted);

        previewLifetime.Cancel();
        await context.Service.CloseSessionAsync().WaitAsync(TimeSpan.FromSeconds(5));

        await Assert.ThrowsAsync<OperationCanceledException>(() => rendering);
        Assert.IsFalse(context.Service.HasActiveSession);
        Assert.IsTrue(context.Session.HasExited);
        Assert.IsTrue(context.Session.KillCalled);
    }

    [TestMethod]
    public async Task Dispose_OnDispatcherWithCloseInFlight_DoesNotNeedDispatcherToResume()
    {
        using var context = CreateContext();
        var allowExit = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var startedClosing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        context.Session.EnqueueResponse(CreateReadyResponseJson((0, "Preview", 2, 1, 10)));
        context.Session.EnqueueWaitBehavior(async session =>
        {
            await allowExit.Task.ConfigureAwait(false);
            session.HasExited = true;
        });
        await context.Service.OpenSessionAsync(CreateOpenRequest());

        var dispatcher = new PausedDispatcher();
        var disposeTask = Task.Run(() =>
        {
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(dispatcher);
            try
            {
                var closing = context.Service.CloseSessionAsync();
                startedClosing.SetResult();
                context.Service.Dispose();
                closing.GetAwaiter().GetResult();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        });

        await startedClosing.Task.WaitAsync(TimeSpan.FromSeconds(5));
        allowExit.SetResult();
        var first = await Task.WhenAny(disposeTask, dispatcher.Posted.Task).WaitAsync(TimeSpan.FromSeconds(5));
        if (first == dispatcher.Posted.Task)
            dispatcher.Resume();
        await disposeTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.AreSame(disposeTask, first);
    }

    private sealed class PausedDispatcher : SynchronizationContext
    {
        public TaskCompletionSource Posted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _resumed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override void Post(SendOrPostCallback callback, object? state)
        {
            _ = Task.Run(async () =>
            {
                await _resumed.Task;
                callback(state);
            });
            Posted.TrySetResult();
        }

        public void Resume() => _resumed.TrySetResult();
    }

    private static TestContext CreateContext(TimeSpan? responseTimeout = null)
    {
        var tempRootPath = Path.Combine(Path.GetTempPath(), "FlowEncodePreviewTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRootPath);

        var session = new FakePreviewHostSession();
        var factory = new FakePreviewHostFactory(session);
        var service = new VapourSynthPreviewService(
            new LocalAppPaths(Path.Combine(tempRootPath, "state"), Path.Combine(tempRootPath, "install"), [Path.Combine(tempRootPath, "workspace")]),
            factory,
            sessionRootPath: tempRootPath,
            responseTimeout: responseTimeout);

        return new TestContext(tempRootPath, service, factory, session);
    }

    private static VapourSynthPreviewOpenRequest CreateOpenRequest()
    {
        return new VapourSynthPreviewOpenRequest(
            SourceFilePath: @"D:\preview\script.vpy",
            DisplayName: "script.vpy",
            Content: "clip = core.std.BlankClip()",
            WorkingDirectory: Path.GetTempPath());
    }

    private static string CreateReadyResponseJson(params (int Index, string Name, int Width, int Height, int TotalFrames)[] outputs)
    {
        return JsonSerializer.Serialize(new
        {
            type = "ready",
            outputs = outputs.Select(output => new
            {
                index = output.Index,
                name = output.Name,
                width = output.Width,
                height = output.Height,
                totalFrames = output.TotalFrames,
                fpsNumerator = 24000,
                fpsDenominator = 1001,
                formatName = "YUV420P8",
                bitsPerSample = 8
            }).ToArray()
        });
    }

    private static string CreateLogResponseJson(string level, string source, string message)
    {
        return JsonSerializer.Serialize(new
        {
            type = "log",
            level,
            source,
            message
        });
    }

    private static string CreateFrameResponseJson(
        int requestId,
        int outputIndex,
        int frameNumber,
        int width,
        int height,
        int pixelBytes)
    {
        return JsonSerializer.Serialize(new
        {
            type = "frame",
            requestId,
            outputIndex,
            frameNumber,
            width,
            height,
            pixelBytes,
            frameType = "I",
            properties = Array.Empty<object>()
        });
    }

    private static async Task<TException> AssertThrowsAsync<TException>(Func<Task> action)
        where TException : Exception
    {
        try
        {
            await action();
        }
        catch (TException ex)
        {
            return ex;
        }

        Assert.Fail($"Expected exception of type {typeof(TException).Name} was not thrown.");
        throw new InvalidOperationException("Unreachable assertion path.");
    }

    private sealed class TestContext : IDisposable
    {
        public TestContext(
            string tempRootPath,
            VapourSynthPreviewService service,
            FakePreviewHostFactory factory,
            FakePreviewHostSession session)
        {
            TempRootPath = tempRootPath;
            Service = service;
            Factory = factory;
            Session = session;
        }

        public string TempRootPath { get; }

        public VapourSynthPreviewService Service { get; }

        public FakePreviewHostFactory Factory { get; }

        public FakePreviewHostSession Session { get; }

        public void Dispose()
        {
            Service.Dispose();

            if (Directory.Exists(TempRootPath))
            {
                Directory.Delete(TempRootPath, recursive: true);
            }
        }
    }

    private sealed class FakePreviewHostFactory : IVapourSynthPreviewHostFactory
    {
        private readonly FakePreviewHostSession _session;

        public FakePreviewHostFactory(FakePreviewHostSession session)
        {
            _session = session;
        }

        public string? StartupPath { get; private set; }

        public string? StartupStderrLine { get; set; }

        public Task<IVapourSynthPreviewHostSession> StartAsync(
            string workingDirectory,
            string startupPath,
            Action<string>? stderrLineHandler,
            CancellationToken cancellationToken = default)
        {
            StartupPath = startupPath;
            _session.SetStderrLineHandler(stderrLineHandler);

            if (!string.IsNullOrWhiteSpace(StartupStderrLine))
            {
                _session.EmitStderrLine(StartupStderrLine);
            }

            return Task.FromResult<IVapourSynthPreviewHostSession>(_session);
        }
    }

    private sealed class FakePreviewHostSession : IVapourSynthPreviewHostSession
    {
        private readonly Queue<byte[]?> _framePixels = new();
        private readonly Queue<string?> _responses = new();
        private readonly Queue<Func<FakePreviewHostSession, CancellationToken, Task>> _waitBehaviors = new();
        private Action<string>? _stderrLineHandler;

        public List<string> WrittenLines { get; } = [];

        public bool HasExited { get; set; }

        public int ProcessId { get; set; } = 4242;

        public bool KillCalled { get; private set; }

        public void EnqueueResponse(string response)
        {
            _responses.Enqueue(response);
        }

        public void EnqueueFramePixels(byte[] framePixels)
        {
            _framePixels.Enqueue(framePixels);
        }

        public void SetStderrLineHandler(Action<string>? stderrLineHandler)
        {
            _stderrLineHandler = stderrLineHandler;
        }

        public void EnqueueWaitBehavior(Func<FakePreviewHostSession, Task> behavior)
        {
            _waitBehaviors.Enqueue((session, _) => behavior(session));
        }

        public void EnqueueCancellationWaitBehavior(Func<CancellationToken, Task> behavior)
        {
            _waitBehaviors.Enqueue((_, cancellationToken) => behavior(cancellationToken));
        }

        public Task WriteLineAsync(string line, CancellationToken cancellationToken = default)
        {
            WrittenLines.Add(line);
            TryWriteFramePixelsToSharedMemory(line);
            return Task.CompletedTask;
        }

        public bool WaitWhenNoResponse { get; set; }

        public async Task<string?> ReadLineAsync(CancellationToken cancellationToken = default)
        {
            if (_responses.Count > 0) return _responses.Dequeue();
            if (WaitWhenNoResponse) await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return null;
        }

        public Task WaitForExitAsync(CancellationToken cancellationToken = default)
        {
            if (_waitBehaviors.Count > 0)
            {
                return _waitBehaviors.Dequeue()(this, cancellationToken);
            }

            HasExited = true;
            return Task.CompletedTask;
        }

        public void Kill(bool entireProcessTree = true)
        {
            KillCalled = true;
        }

        public void Dispose()
        {
        }

        public void EmitStderrLine(string line)
        {
            _stderrLineHandler?.Invoke(line);
        }

        private void TryWriteFramePixelsToSharedMemory(string line)
        {
            if (_framePixels.Count == 0)
            {
                return;
            }

            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            if (!root.TryGetProperty("command", out var commandElement)
                || !string.Equals(commandElement.GetString(), "renderFrame", StringComparison.Ordinal)
                || !root.TryGetProperty("sharedMemoryName", out var sharedMemoryNameElement)
                || !root.TryGetProperty("sharedMemoryCapacity", out var sharedMemoryCapacityElement))
            {
                return;
            }

            var pixels = _framePixels.Dequeue();
            if (pixels is null)
            {
                return;
            }

            var sharedMemoryName = sharedMemoryNameElement.GetString();
            var sharedMemoryCapacity = sharedMemoryCapacityElement.GetInt32();
            using var memoryMappedFile = MemoryMappedFile.OpenExisting(sharedMemoryName!);
            using var stream = memoryMappedFile.CreateViewStream(0, sharedMemoryCapacity, MemoryMappedFileAccess.Write);
            stream.Write(pixels, 0, pixels.Length);
            stream.Flush();
        }
    }
}
