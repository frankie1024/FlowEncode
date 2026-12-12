using System;
using FlowEncode.Application;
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
        _taskDispatcher.TryEnqueue(() =>
        {
            if (_isDisposed) return;
            OnPropertyChanged(nameof(HasRunningAppWork));
            RaiseJobStatePropertyChanges();
            TryScheduleQueueCompletionActionAfterSuccessfulQueueDrain();
        });
    }
}
