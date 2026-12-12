using FlowEncode.Domain;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace FlowEncode.Domain.Tests;

[TestClass]
public sealed class QueueCompletionBatchTests
{
    [TestMethod]
    [DataRow(QueueCompletionAction.Shutdown)]
    [DataRow(QueueCompletionAction.Sleep)]
    public void UnattendedFailureSurvivesSerialHandoffAndOtherLanes(QueueCompletionAction action)
    {
        var batch = new QueueCompletionBatch();
        batch.JobStarted(action);
        batch.RecordFailure();
        batch.JobFinished();
        Assert.IsFalse(batch.TryComplete(hasActiveWork: true));

        // An exclusive encode starts when the number of running video jobs has reached zero.
        batch.JobStarted(action);
        batch.JobFinished();
        Assert.IsFalse(batch.TryComplete(hasActiveWork: true));
        Assert.IsFalse(batch.TryComplete(hasActiveWork: false));
        Assert.IsFalse(batch.IsArmed);

        batch.JobStarted(action);
        batch.JobFinished();
        Assert.IsTrue(batch.TryComplete(hasActiveWork: false));
        Assert.IsFalse(batch.TryComplete(hasActiveWork: false));
    }

    [TestMethod]
    [DataRow(QueueCompletionAction.Sleep)]
    [DataRow(QueueCompletionAction.Shutdown)]
    public void FailureInLastNonVideoLanePreventsIdleAction(QueueCompletionAction action)
    {
        var batch = new QueueCompletionBatch();
        batch.JobStarted(action);
        batch.JobFinished();
        Assert.IsFalse(batch.TryComplete(hasActiveWork: true));
        batch.RecordFailure();
        Assert.IsFalse(batch.TryComplete(hasActiveWork: false));
        Assert.IsFalse(batch.IsArmed);
    }

    [TestMethod]
    public void CoordinatorDrainWaitsForOutstandingUiResults()
    {
        var batch = new QueueCompletionBatch();
        batch.JobStarted(QueueCompletionAction.Shutdown);
        batch.JobStarted(QueueCompletionAction.Shutdown);
        batch.JobFinished();
        Assert.IsFalse(batch.TryComplete(hasActiveWork: false));
        batch.RecordFailure();
        batch.JobFinished();
        Assert.IsFalse(batch.TryComplete(hasActiveWork: false));
    }

    [TestMethod]
    public void DisablingOrEnablingDuringExecutionKeepsTrackOfPendingResults()
    {
        var batch = new QueueCompletionBatch();
        batch.JobStarted(QueueCompletionAction.None);
        batch.Arm();
        Assert.IsFalse(batch.TryComplete(hasActiveWork: false));
        batch.Reset();
        batch.JobFinished();
        Assert.IsFalse(batch.TryComplete(hasActiveWork: false));
        batch.JobStarted(QueueCompletionAction.Sleep);
        batch.JobFinished();
        Assert.IsTrue(batch.TryComplete(hasActiveWork: false));
    }
}
