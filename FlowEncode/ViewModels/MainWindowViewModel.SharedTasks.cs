using System;
using FlowEncode.Application;
using FlowEncode.Domain;
using System.Linq;
using System.Threading;
using Microsoft.UI.Dispatching;

namespace FlowEncode.ViewModels;

public partial class MainWindowViewModel
{
    private readonly TaskCoordinator _tasks;
    private readonly DispatcherQueue _taskDispatcher = DispatcherQueue.GetForCurrentThread();
    private int _sharedActiveCount;

    private void SharedTasksChanged(object? sender, EventArgs e)
    {
        var count = _tasks.ActiveTaskCount;
        if (Interlocked.Exchange(ref _sharedActiveCount, count) == count) return;
        var snapshots = _tasks.List();
        _taskDispatcher.TryEnqueue(() =>
        {
            if (_isDisposed) return;
            foreach (var job in Jobs.Where(j => j.State == EncodingJobState.Queued))
                if (snapshots.FirstOrDefault(s => s.TaskId == job.Request.JobId)?.State == EncodingJobState.Cancelled)
                    job.MarkCancelled(Texts.JobStateLabel(EncodingJobState.Cancelled), "Cancelled by task ID");
            OnPropertyChanged(nameof(HasRunningAppWork));
            RaiseJobStatePropertyChanges();
            TryScheduleQueueCompletionActionAfterSuccessfulQueueDrain();
        });
    }
}
