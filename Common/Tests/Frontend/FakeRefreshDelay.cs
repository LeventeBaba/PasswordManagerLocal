using System.Collections.Concurrent;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Frontend.Abstractions.Refresh;
using PasswordManagerLocal.Common.Frontend.Services.Refresh;

namespace PasswordManagerLocal.Common.Tests.Frontend;

internal sealed class FakeRefreshDelay : IFrontendRefreshDelay
{
    private readonly object _gate = new();
    private readonly List<TaskCompletionSource> _pending = [];
    private readonly SemaphoreSlim _scheduled = new(0);
    private int _scheduledCount;

    public int ScheduledCount
    {
        get { lock (_gate) return _scheduledCount; }
    }

    public Task DelayAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _pending.Add(completion);
            _scheduledCount++;
        }
        _scheduled.Release();
        return completion.Task.WaitAsync(cancellationToken);
    }


    public async Task WaitForScheduledCountAsync(int count)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (true)
        {
            lock (_gate)
            {
                if (_scheduledCount >= count)
                    return;
            }
            await _scheduled.WaitAsync(timeout.Token);
        }
    }


    public void AdvanceAll()
    {
        TaskCompletionSource[] pending;
        lock (_gate)
        {
            pending = _pending.ToArray();
            _pending.Clear();
        }
        foreach (var completion in pending)
            completion.TrySetResult();
    }
}
