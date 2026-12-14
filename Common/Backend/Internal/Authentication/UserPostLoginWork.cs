namespace PasswordManagerLocal.Common.Backend.Internal.Authentication;

internal sealed class UserPostLoginWork(Guid userId, Guid? token, long? keyEpoch, long? membershipEpoch, DateTimeOffset readyAt)
{
    private readonly object _cancellationGate = new();
    private bool _disposed;
    public Guid UserId { get; } = userId;
    public Guid? Token { get; } = token;
    public long? KeyEpoch { get; } = keyEpoch;
    public long? MembershipEpoch { get; } = membershipEpoch;
    public CancellationTokenSource Cancellation { get; } = new();
    public DateTimeOffset ReadyAt { get; set; } = readyAt;
    public bool WaitingForInitialRead { get; set; }
    public bool Running { get; set; }
    public bool Dirty { get; set; }

    public void Cancel()
    {
        lock (_cancellationGate)
        {
            if (_disposed) return;
            Cancellation.Cancel();
            if (!Running) DisposeCancellation();
        }
    }


    public void DisposeCancellation()
    {
        lock (_cancellationGate)
        {
            if (_disposed) return;
            _disposed = true;
            Cancellation.Dispose();
        }
    }
}
