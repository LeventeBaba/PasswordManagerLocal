using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Preferences;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.Services.Preferences;
using PasswordManagerLocal.Common.Frontend.ViewModels;
using PasswordManagerLocal.Common.Core.Abstractions.Preferences;

namespace PasswordManagerLocal.Common.Tests.Frontend.Settings;

internal sealed class CoordinatedPreferencesStore(ApplicationPreferences initial) :
    IApplicationPreferencesStore
{
    private readonly object _gate = new();
    private ApplicationPreferences _current = initial;
    private int _writeCount;

    public Func<int, ApplicationPreferences, CancellationToken, Task>? BeforeWrite { get; init; }
    public Exception? Failure { get; init; }
    public bool HonorCancellation { get; init; } = true;
    public List<ApplicationPreferences> Writes { get; } = [];

    public ApplicationPreferences Current
    {
        get { lock (_gate) return _current; }
    }

    public Task<ApplicationPreferences> ReadAsync(
        CancellationToken cancellationToken = default)
    {
        if (HonorCancellation)
            cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Current);
    }


    public async Task WriteAsync(
        ApplicationPreferences preferences,
        CancellationToken cancellationToken = default)
    {
        var writeNumber = Interlocked.Increment(ref _writeCount);
        if (BeforeWrite is not null)
            await BeforeWrite(writeNumber, preferences, cancellationToken);
        if (HonorCancellation)
            cancellationToken.ThrowIfCancellationRequested();
        if (Failure is not null)
            throw Failure;
        lock (_gate)
        {
            _current = preferences;
            Writes.Add(preferences);
        }
    }
}
