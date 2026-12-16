namespace PasswordManagerLocal.Common.Tests.Fakes.Presentation;

internal sealed class ScheduledFrontendDeadline(DateTimeOffset deadlineUtc, Action callback) : IDisposable
{
    private readonly Action _callback = callback;

    public DateTimeOffset DeadlineUtc { get; } = deadlineUtc;
    public bool IsDisposed { get; private set; }
    public bool HasRun { get; private set; }

    public void Run()
    {
        if (IsDisposed || HasRun)
            return;
        HasRun = true;
        _callback();
    }


    public void Dispose() => IsDisposed = true;
}
