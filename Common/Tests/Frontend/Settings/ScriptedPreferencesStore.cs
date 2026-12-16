using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Frontend.Services.Preferences;
using PasswordManagerLocal.Common.Frontend.Theming;
using PasswordManagerLocal.Common.Frontend.ViewModels;
using PasswordManagerLocal.Common.Core.Abstractions.Preferences;

namespace PasswordManagerLocal.Common.Tests.Frontend.Settings;

internal sealed class ScriptedPreferencesStore(ApplicationPreferences initial) :
    IApplicationPreferencesStore
{
    private readonly object _gate = new();
    private ApplicationPreferences _current = initial;
    private int _writeCount;
    private int _concurrentWrites;

    public Func<int, ApplicationPreferences, CancellationToken, Task>? BeforeWrite { get; init; }
    public HashSet<int> FailWriteNumbers { get; } = [];
    public List<ApplicationPreferences> SuccessfulWrites { get; } = [];
    public int MaximumConcurrentWrites { get; private set; }

    public ApplicationPreferences Current
    {
        get { lock (_gate) return _current; }
    }

    public Task<ApplicationPreferences> ReadAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Current);
    }


    public async Task WriteAsync(
        ApplicationPreferences preferences,
        CancellationToken cancellationToken = default)
    {
        var concurrent = Interlocked.Increment(ref _concurrentWrites);
        MaximumConcurrentWrites = Math.Max(MaximumConcurrentWrites, concurrent);
        try
        {
            var writeNumber = Interlocked.Increment(ref _writeCount);
            if (BeforeWrite is not null)
                await BeforeWrite(writeNumber, preferences, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            if (FailWriteNumbers.Contains(writeNumber))
                throw new IOException("simulated preference write failure");
            lock (_gate)
            {
                _current = preferences;
                SuccessfulWrites.Add(preferences);
            }
        }
        finally
        {
            Interlocked.Decrement(ref _concurrentWrites);
        }
    }
}
