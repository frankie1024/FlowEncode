using FlowEncode.Application;
using FlowEncode.Domain;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using static FlowEncode.Domain.Tests.SharedTaskCoordinatorTests;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class TaskConcurrencyTests
{
    [TestMethod]
    [DataRow(false, true, true)]
    [DataRow(true, true, true)]
    [DataRow(false, false, true)]
    [DataRow(true, false, true)]
    [DataRow(false, true, false)]
    [DataRow(true, true, false)]
    [DataRow(false, false, false)]
    [DataRow(true, false, false)]
    public async Task OnlyOrdinaryVideosCanOverlap(bool independent, bool firstExclusive, bool secondExclusive)
    {
        using var root = new TestRoot();
        var tasks = Create(independent);
        var first = new Job(tasks, Video(root, firstExclusive));
        var second = new Job(tasks, Video(root, secondExclusive));

        await first.Started;
        if (firstExclusive || secondExclusive)
            second.AssertQueued();
        else
            await second.Started;
        await first.Finish();
        await second.Started;
        await second.Finish();
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    [DataRow(true, true)]
    public async Task EarlierAv1anBlocksLaterComputeUntilItFinishes(bool independent, bool autoCompression)
    {
        using var root = new TestRoot();
        var tasks = Create(independent);
        var first = new Job(tasks, autoCompression ? Auto(root) : root.Video());
        var exclusive = new Job(tasks, Video(root, true));
        var last = new Job(tasks, autoCompression ? Auto(root) : root.Video());

        await first.Started;
        exclusive.AssertQueued();
        last.AssertQueued();
        await first.Finish();
        await exclusive.Started;
        last.AssertQueued();
        await exclusive.Finish();
        await last.Started;
        await last.Finish();
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(false, true)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public async Task DesktopAv1anWaitingForVideoBlocksLaterAutoCompression(bool independent, bool cancel)
    {
        using var root = new TestRoot();
        var tasks = Create(independent);
        var first = new Job(tasks, root.Video());
        await first.Started;
        var exclusive = Video(root, true);
        tasks.Reserve(exclusive);
        var later = new Job(tasks, Auto(root));
        later.AssertQueued();

        if (cancel)
        {
            Assert.IsTrue(tasks.Cancel(exclusive.TaskId));
            await later.Started;
            await first.Finish();
        }
        else
        {
            await first.Finish();
            later.AssertQueued();
            var runner = new Job(tasks, exclusive);
            await runner.Started;
            later.AssertQueued();
            await runner.Finish();
            await later.Started;
        }
        await later.Finish();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ParkedAv1anOnlyBlocksAutoCompressionOnceVideoQueueStarts(bool independent)
    {
        using var root = new TestRoot();
        var tasks = Create(independent);
        var exclusive = Video(root, true);
        tasks.Reserve(exclusive, deferUntilVideoQueueStarts: true);
        var auto = new Job(tasks, Auto(root));
        await auto.Started;
        await auto.Finish();

        var manual = new Job(tasks, root.Video());
        await manual.Started;
        var next = new Job(tasks, Auto(root));
        next.AssertQueued();
        await manual.Finish();
        var runner = new Job(tasks, exclusive);
        await runner.Started;
        next.AssertQueued();
        await runner.Finish();
        await next.Started;
        await next.Finish();
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CancellingWaitingAv1anReleasesFollowingVideo(bool independent)
    {
        using var root = new TestRoot();
        var tasks = Create(independent);
        var first = new Job(tasks, root.Video());
        var exclusive = new Job(tasks, Video(root, true));
        var last = new Job(tasks, root.Video());
        last.AssertQueued();
        await exclusive.Cancel();
        await last.Started;
        await Task.WhenAll(first.Finish(), last.Finish());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task WaitingAv1anAllowsNonComputeWithinCurrentBudget(bool independent)
    {
        using var root = new TestRoot();
        using var fixture = new BusinessExecutionSafetyTests.Fixture("success");
        var tasks = Create(independent);
        var first = new Job(tasks, root.Video());
        var exclusive = new Job(tasks, Video(root, true));
        var later = new Job(tasks, Auto(root));
        var audio = new Job(tasks, root.Audio());
        var demux = new Job(tasks, new(TaskKind.BluRay, BluRay: fixture.DemuxRequest(BluRayDemuxBackend.DgDemux)));
        await Task.WhenAll(first.Started, audio.Started);
        exclusive.AssertQueued();
        later.AssertQueued();
        if (independent)
            await demux.Started;
        else
            demux.AssertQueued();
        await first.Finish();
        await exclusive.Started;
        later.AssertQueued();
        await audio.Finish();
        await demux.Started;
        await exclusive.Finish();
        await later.Started;
        await Task.WhenAll(later.Finish(), demux.Finish());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task IndependentLimitsPreserveClaimsCancellationAndQueueCompletion(bool exclusive)
    {
        using var root = new TestRoot();
        using var fixture = new BusinessExecutionSafetyTests.Fixture("success");
        var tasks = Create(true);
        var compute = new Job(tasks, Video(root, exclusive));
        var second = exclusive ? null : new Job(tasks, root.Video());
        var waiting = new Job(tasks, Auto(root));
        var audio = new Job(tasks, root.Audio());
        var demux = new Job(tasks, new(TaskKind.BluRay, BluRay: fixture.DemuxRequest(BluRayDemuxBackend.DgDemux)));
        var moreAudio = new Job(tasks, root.Audio());
        var moreDemux = new Job(tasks, new(TaskKind.BluRay, BluRay: fixture.DemuxRequest(BluRayDemuxBackend.DgDemux)
            with { OutputDirectory = Path.Combine(root.Path, "other"), OutputPrefixPath = Path.Combine(root.Path, "other", "00001") }));

        await Task.WhenAll(compute.Started, second?.Started ?? Task.CompletedTask, audio.Started, demux.Started);
        waiting.AssertQueued();
        moreAudio.AssertQueued();
        moreDemux.AssertQueued();
        Assert.ThrowsExactly<InvalidOperationException>(() => tasks.Reserve(root.Video(audio.Request.OutputPath)));
        Assert.IsFalse(await tasks.TryRunWhenIdleAsync(() => Task.CompletedTask));
        await audio.Cancel();
        await moreAudio.Started;
        moreDemux.AssertQueued();
        await demux.Finish();
        await moreDemux.Started;
        await compute.Finish();
        await waiting.Started;
        await Task.WhenAll(waiting.Finish(), moreAudio.Finish(), second?.Finish() ?? Task.CompletedTask);
        Assert.IsFalse(await tasks.TryRunWhenIdleAsync(() => Task.CompletedTask));
        await moreDemux.Finish();
        Assert.IsTrue(await tasks.TryRunWhenIdleAsync(() => Task.CompletedTask));
    }

    private static TaskCoordinator Create(bool independent) => new(new Settings
    {
        Value = AppSettings.Default with { MaxConcurrentEncodingJobs = 2, AllowIndependentNonVideoConcurrency = independent }
    });

    private static TaskWorkload Video(TestRoot root, bool exclusive) =>
        new(TaskKind.Video, Video: root.Video().Video! with { UseAv1anParallelVideoEncoding = exclusive });

    private static TaskWorkload Auto(TestRoot root) => new(TaskKind.AutoCompression, AutoCompression: new(
        Guid.NewGuid(), root.Video().SourcePath, Path.Combine(root.Path, Guid.NewGuid() + ".mkv"),
        EncoderKind.X264, AutoCompressionMetric.Vmaf, 95, 4, "", "", null));

    private sealed class Job
    {
        private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);
        private readonly TaskCompletionSource _entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly TaskCoordinator _tasks;
        private readonly Task _run;
        public TaskWorkload Request { get; }
        public Task Started => _entered.Task.WaitAsync(Timeout);

        public Job(TaskCoordinator tasks, TaskWorkload request)
        {
            _tasks = tasks;
            Request = request;
            _run = tasks.RunAsync(request, async (_, token) =>
            {
                _entered.SetResult();
                await _release.Task.WaitAsync(Timeout, token);
                return 1;
            }, _ => new(EncodingJobState.Completed, "done", "", []));
        }

        public void AssertQueued()
        {
            var snapshot = _tasks.Get(Request.TaskId);
            Assert.AreEqual(EncodingJobState.Queued, snapshot.State);
            Assert.IsNull(snapshot.StartedAt);
        }

        public Task Finish()
        {
            _release.SetResult();
            return _run.WaitAsync(Timeout);
        }

        public async Task Cancel()
        {
            Assert.IsTrue(_tasks.Cancel(Request.TaskId));
            await Assert.ThrowsAsync<OperationCanceledException>(() => _run.WaitAsync(Timeout));
            Assert.AreEqual(EncodingJobState.Cancelled, _tasks.Get(Request.TaskId).State);
        }
    }
}
