using FlowEncode.Application;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class TaskCoordinatorLogTests
{
    [TestMethod]
    public async Task LogIsBoundedAndTransientLinesStayOutOfSavedHistory()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var history = new TaskHistoryStore(new LocalAppPaths(root.Path));
        var tasks = new TaskCoordinator(new SharedTaskCoordinatorTests.Settings(), history);
        var job = root.Video();
        var log = new BoundedLog(65536);
        const string ticker = "[ 57.4%] 574/1000 frames, 24 fps, 500 kb/s";
        const string summary = "encoded 1000 frames, 24 fps, 500 kb/s";
        await tasks.RunAsync(job, (updates, _) =>
        {
            for (var i = 0; i < 5000; i++)
            {
                var line = $"worker output line number {i}";
                log.Append(line);
                updates.Report(new(null, "encoding", "encode", line));
            }
            log.Append(" ");
            Assert.AreEqual("worker output line number 4999", log.LastMeaningfulLine);
            Assert.IsTrue(log.Truncated && log.Text.Length <= 65536);
            Assert.AreSame(log.Text, log.Text);
            updates.Report(new(0.574, "progress", "encode", ticker));
            var snapshot = tasks.Get(job.TaskId);
            Assert.AreEqual(log.Text, snapshot.Log);
            Assert.AreEqual(snapshot.Log, tasks.List().Single().Log);
            Assert.IsFalse(snapshot.Log.Contains("line number 0"));
            updates.Report(new(0.575, "warning", "encode", "error frame=50 fps=12"));
            Assert.IsTrue(tasks.Get(job.TaskId).Log.EndsWith("error frame=50 fps=12"));
            return Task.FromResult(1);
        }, _ => new(EncodingJobState.Completed, "done", $"error frame=50 fps=12\n{ticker}\n{summary}", []));
        var saved = history.Load().Single().Snapshot;
        Assert.AreEqual(EncodingJobState.Completed, saved.State);
        Assert.AreEqual($"error frame=50 fps=12{Environment.NewLine}{summary}", saved.Log);
        Assert.AreEqual(saved.Log, tasks.Get(job.TaskId).Log);
        log.Append(new string('x', 100000));
        Assert.AreEqual(65536, log.Text.Length);
    }

    [TestMethod]
    public async Task ReceiptWriteDoesNotBlockReadersOrPermitPrematureIdleAction()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var store = new PausedStore();
        var tasks = new TaskCoordinator(new SharedTaskCoordinatorTests.Settings(), store);
        var job = root.Video();
        var reserve = Task.Run(() => tasks.Reserve(job, key: "once"));
        await store.Writing.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            await Task.Run(async () =>
            {
                Assert.AreEqual(0, tasks.List().Count);
                Assert.IsNull(tasks.FindSubmission("once"));
                Assert.IsFalse(await tasks.TryRunWhenIdleAsync(() => Task.CompletedTask));
            }).WaitAsync(TimeSpan.FromSeconds(3));
        }
        finally
        {
            store.Continue.TrySetResult();
        }
        var receipt = await reserve;
        Assert.AreEqual(receipt.TaskId, tasks.Reserve(job, key: "once").TaskId);
        Assert.AreEqual(1, tasks.List().Count);
    }

    [TestMethod]
    public async Task FailedReceiptReleasesTheClaimAndKey()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var store = new PausedStore { Fail = true };
        store.Continue.SetResult();
        var tasks = new TaskCoordinator(new SharedTaskCoordinatorTests.Settings(), store);
        var job = root.Video();
        Assert.ThrowsExactly<IOException>(() => tasks.Reserve(job, key: "retry"));
        Assert.IsNull(tasks.FindSubmission("retry"));
        Assert.IsTrue(await tasks.TryRunWhenIdleAsync(() => Task.CompletedTask));
        store.Fail = false;
        Assert.IsFalse(tasks.Reserve(job, key: "retry").AlreadyAccepted);
    }

    [TestMethod]
    public async Task ConcurrentReservationsAndTerminalSavesCanPruneWhileRunning()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var store = new TaskHistoryStore(new LocalAppPaths(root.Path));
        var tasks = new TaskCoordinator(new SharedTaskCoordinatorTests.Settings(), store);
        var jobs = Enumerable.Range(0, 48).Select(_ => root.Video()).ToArray();
        var runs = jobs.Select(job => Task.Run(async () =>
        {
            var key = job.TaskId.ToString();
            tasks.Reserve(job, TaskOrigin.Mcp, key: key);
            Assert.IsTrue(tasks.Reserve(job, TaskOrigin.Mcp, key: key).AlreadyAccepted);
            await tasks.RunAsync(job, (_, _) => Task.FromResult(1),
                _ => new(EncodingJobState.Completed, "done", "final", []));
            store.PruneExcessTerminalRecords(12);
        }));
        await Task.WhenAll(runs).WaitAsync(TimeSpan.FromSeconds(30));
        Assert.AreEqual(jobs.Length, tasks.List().Count);
        Assert.IsTrue(tasks.List().All(snapshot => snapshot.State == EncodingJobState.Completed));
        var retained = store.Load();
        Assert.AreEqual(12, retained.Count);
        Assert.IsTrue(retained.All(record => record.Snapshot.Log == "final"));
    }

    private sealed class PausedStore : ITaskHistoryStore
    {
        public TaskCompletionSource Writing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Continue { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Fail { get; set; }
        public IReadOnlyList<TaskHistoryRecord> Load() => [];

        public void Save(TaskHistoryRecord record)
        {
            Writing.TrySetResult();
            Continue.Task.WaitAsync(TimeSpan.FromSeconds(10)).GetAwaiter().GetResult();
            if (Fail) throw new IOException("Simulated disk write failure");
        }
    }
}
