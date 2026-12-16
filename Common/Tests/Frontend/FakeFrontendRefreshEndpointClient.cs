using System.Collections.Concurrent;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Frontend.Services.Refresh;

namespace PasswordManagerLocal.Common.Tests.Frontend;

internal sealed class FakeFrontendRefreshEndpointClient
{
    private readonly ConcurrentQueue<RefreshEndpointCall> _calls = new();
    private readonly SemaphoreSlim _callSignal = new(0);
    private readonly SemaphoreSlim _completionSignal = new(0);
    private int _activeCalls;
    private int _maximumConcurrentCalls;
    private int _committedCount;
    private int _completedCount;

    public IReadOnlyList<RefreshEndpointCall> Calls => _calls.ToArray();
    public bool Result { get; set; } = true;
    public int MaximumConcurrentCalls => Volatile.Read(ref _maximumConcurrentCalls);
    public int CommittedCount => Volatile.Read(ref _committedCount);
    public int CompletedCount => Volatile.Read(ref _completedCount);
    public Func<RefreshEndpointCall, CancellationToken, Task>? BeforeResult { get; set; }

    public async Task<bool> RefreshAsync(
        FrontendRefreshPage page,
        FrontendChangeScope scopes,
        CancellationToken cancellationToken)
    {
        var index = _calls.Count + 1;
        var call = new RefreshEndpointCall(index, page, scopes);
        _calls.Enqueue(call);
        _callSignal.Release();
        var active = Interlocked.Increment(ref _activeCalls);
        UpdateMaximum(active);
        try
        {
            if (BeforeResult is { } beforeResult)
                await beforeResult(call, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (Result)
                Interlocked.Increment(ref _committedCount);
            return Result;
        }
        finally
        {
            Interlocked.Decrement(ref _activeCalls);
            Interlocked.Increment(ref _completedCount);
            _completionSignal.Release();
        }
    }


    public async Task WaitForCallCountAsync(int count)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            while (_calls.Count < count)
                await _callSignal.WaitAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            throw new AssertFailedException(
                $"Timed out waiting for {count} endpoint calls. " +
                $"Observed={_calls.Count}, completed={CompletedCount}, " +
                $"calls=[{string.Join(", ", _calls.Select(call => $"{call.Index}:{call.Page}:{call.Scopes}"))}].");
        }
    }


    public async Task WaitForCompletedCallCountAsync(int count)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        try
        {
            while (CompletedCount < count)
                await _completionSignal.WaitAsync(timeout.Token);
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            throw new AssertFailedException(
                $"Timed out waiting for {count} completed endpoint calls. " +
                $"Started={_calls.Count}, completed={CompletedCount}, " +
                $"calls=[{string.Join(", ", _calls.Select(call => $"{call.Index}:{call.Page}:{call.Scopes}"))}].");
        }
    }


    private void UpdateMaximum(int active)
    {
        while (active > Volatile.Read(ref _maximumConcurrentCalls))
        {
            var current = Volatile.Read(ref _maximumConcurrentCalls);
            if (active <= current || Interlocked.CompareExchange(ref _maximumConcurrentCalls, active, current) == current)
                return;
        }
    }
}
