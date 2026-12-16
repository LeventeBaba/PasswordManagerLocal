using PasswordManagerLocal.Common.Frontend.Abstractions;

namespace PasswordManagerLocal.Common.Tests.Fakes.Presentation;

public sealed class ManualFrontendDeadlineScheduler : IFrontendDeadlineScheduler
{
    private readonly List<ScheduledFrontendDeadline> _entries = [];

    public DateTimeOffset NowUtc { get; private set; } = DateTimeOffset.UnixEpoch;
    public int ActiveCount => _entries.Count(entry => !entry.IsDisposed && !entry.HasRun);

    public IDisposable Schedule(DateTimeOffset deadlineUtc, Action callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        var entry = new ScheduledFrontendDeadline(deadlineUtc.ToUniversalTime(), callback);
        _entries.Add(entry);
        return entry;
    }


    public void AdvanceTo(DateTimeOffset nowUtc)
    {
        NowUtc = nowUtc.ToUniversalTime();
        foreach (var entry in _entries
                     .Where(entry => !entry.IsDisposed && !entry.HasRun && entry.DeadlineUtc <= NowUtc)
                     .OrderBy(entry => entry.DeadlineUtc)
                     .ToArray())
        {
            entry.Run();
        }
    }
}
