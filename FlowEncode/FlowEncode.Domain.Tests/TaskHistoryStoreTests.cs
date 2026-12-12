using FlowEncode.Application;
using FlowEncode.Domain;
using FlowEncode.Infrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class TaskHistoryStoreTests
{
    [TestMethod]
    public void LoadsRetainedTerminalRecordsWithFullLengthLogs()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = new LocalAppPaths(root.Path);
        var store = new TaskHistoryStore(paths);
        var tasks = new TaskCoordinator(new SharedTaskCoordinatorTests.Settings());
        var log = new string('a', 65536);
        for (var n = 0; n < TaskHistoryStore.MaxRetainedTerminalRecords; n++)
        {
            var job = root.Video();
            tasks.Reserve(job);
            var snapshot = tasks.Get(job.TaskId) with
            {
                State = EncodingJobState.Completed,
                FinishedAt = DateTimeOffset.UtcNow,
                Log = log
            };
            store.Save(new(snapshot, job));
        }

        for (var i = 0; i < 5; i++)
        {
            var freshStore = new TaskHistoryStore(paths);
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            var loaded = freshStore.Load();
            Console.WriteLine($"Load: {System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds:F2} ms");
            Assert.AreEqual(TaskHistoryStore.MaxRetainedTerminalRecords, loaded.Count);
            Assert.IsTrue(loaded.All(record => record.Snapshot.Log == log));
        }
    }

    [TestMethod]
    [DataRow("{}")]
    [DataRow("{\"Snapshot\":null,\"Workload\":null}")]
    [DataRow("{\"Snapshot\":{},\"Workload\":{\"Kind\":0,\"Video\":{}}}")]
    public void IncompleteRecord_IsPreservedAndDoesNotPreventStartup(string invalid)
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = new LocalAppPaths(root.Path);
        var directory = Path.Combine(paths.DataRootPath, "tasks");
        Directory.CreateDirectory(directory);
        var damaged = Path.Combine(directory, "damaged.json");
        File.WriteAllText(damaged, invalid);
        var store = new TaskHistoryStore(paths);
        var workload = root.Video();
        var first = new TaskCoordinator(new SharedTaskCoordinatorTests.Settings());
        first.Reserve(workload);
        store.Save(new(first.Get(workload.TaskId), workload));

        var restarted = new TaskCoordinator(new SharedTaskCoordinatorTests.Settings(), store);

        Assert.AreEqual(1, restarted.List().Count);
        Assert.AreEqual(workload.TaskId, restarted.List().Single().TaskId);
        Assert.AreEqual(invalid, File.ReadAllText(damaged));
    }

    [TestMethod]
    public void LegacyReceiptWithOriginAndPlanFieldsStillLoads()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = new LocalAppPaths(root.Path);
        var store = new TaskHistoryStore(paths);
        var tasks = new TaskCoordinator(new SharedTaskCoordinatorTests.Settings(), store);
        var job = root.Video();
        tasks.Reserve(job);
        var path = Path.Combine(paths.DataRootPath, "tasks", job.TaskId.ToString("N") + ".json");
        var record = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!;
        record["Snapshot"]!["Origin"] = 1;
        record["Snapshot"]!["PlanId"] = Guid.NewGuid();
        record["IdempotencyKey"] = "legacy";
        File.WriteAllText(path, record.ToJsonString());
        Assert.AreEqual(job.TaskId, store.Load().Single().Snapshot.TaskId);
    }

    [TestMethod]
    public void MismatchedReceipt_IsNotRestoredAsAnotherTask()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = new LocalAppPaths(root.Path);
        var store = new TaskHistoryStore(paths);
        var tasks = new TaskCoordinator(new SharedTaskCoordinatorTests.Settings());
        var request = root.Video();
        tasks.Reserve(request);
        store.Save(new(tasks.Get(request.TaskId), root.Video(request.OutputPath)));

        Assert.AreEqual(0, store.Load().Count);
        Assert.AreEqual(1, Directory.GetFiles(Path.Combine(paths.DataRootPath, "tasks")).Length);
    }

    [TestMethod]
    public void PruneExcessTerminalRecords_KeepsNewestTerminalAndAllActiveAndDamaged()
    {
        using var root = new SharedTaskCoordinatorTests.TestRoot();
        var paths = new LocalAppPaths(root.Path);
        var store = new TaskHistoryStore(paths);
        var directory = Path.Combine(paths.DataRootPath, "tasks");
        Directory.CreateDirectory(directory);
        var damagedPath = Path.Combine(directory, "damaged.json");
        File.WriteAllText(damagedPath, "{");

        var baseTime = DateTimeOffset.UtcNow.AddHours(-2);
        var terminalIds = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            var workload = root.Video();
            terminalIds.Add(workload.TaskId);
            var snapshot = new TaskSnapshot(
                workload.TaskId,
                workload.Kind,
                EncodingJobState.Completed,
                baseTime.AddMinutes(i),
                baseTime.AddMinutes(i),
                baseTime.AddMinutes(i + 1),
                workload.SourcePath,
                workload.OutputPath,
                1.0,
                "Done",
                "Completed",
                string.Empty,
                []);
            store.Save(new(snapshot, workload));
        }

        var activeWorkload = root.Video();
        var activeSnapshot = new TaskSnapshot(
            activeWorkload.TaskId,
            activeWorkload.Kind,
            EncodingJobState.Queued,
            baseTime.AddMinutes(-10),
            null,
            null,
            activeWorkload.SourcePath,
            activeWorkload.OutputPath,
            null,
            "Queued",
            "queued",
            string.Empty,
            []);
        store.Save(new(activeSnapshot, activeWorkload));

        store.PruneExcessTerminalRecords(maxRetained: 2);

        var loadedIds = store.Load().Select(static r => r.Snapshot.TaskId).ToHashSet();
        Assert.AreEqual(3, loadedIds.Count);
        Assert.IsTrue(loadedIds.Contains(activeWorkload.TaskId));
        Assert.IsTrue(loadedIds.Contains(terminalIds[2]));
        Assert.IsTrue(loadedIds.Contains(terminalIds[3]));
        Assert.IsFalse(loadedIds.Contains(terminalIds[0]));
        Assert.IsFalse(loadedIds.Contains(terminalIds[1]));
        Assert.IsTrue(File.Exists(damagedPath));
    }
}
