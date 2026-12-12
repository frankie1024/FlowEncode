namespace FlowEncode.Domain;

// Owned by the desktop dispatcher. A batch spans every job until the whole queue drains.
internal sealed class QueueCompletionBatch
{
    private int _pendingResults;
    private bool _failed;
    public bool IsArmed { get; private set; }

    public void Arm() => IsArmed = true;

    public void JobStarted(QueueCompletionAction action)
    {
        _pendingResults++;
        if (action != QueueCompletionAction.None)
            Arm();
    }

    public void JobFinished() => _pendingResults--;

    public void RecordFailure()
    {
        if (IsArmed) _failed = true;
    }

    public bool TryComplete(bool hasActiveWork)
    {
        // A coordinator notification may arrive before the UI processes a failed result.
        if (!IsArmed || _pendingResults != 0 || hasActiveWork)
            return false;

        var success = !_failed;
        Reset();
        return success;
    }

    public void Reset()
    {
        IsArmed = false;
        _failed = false;
    }
}
