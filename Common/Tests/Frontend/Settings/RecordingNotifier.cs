using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.Abstractions.Preferences;
using PasswordManagerLocal.Common.Frontend.Services.Preferences;
using PasswordManagerLocal.Common.Frontend.ViewModels;

namespace PasswordManagerLocal.Common.Tests.Frontend.Settings;

internal sealed class RecordingNotifier(Action? callback = null) :
    IApplicationPreferencesChangeNotifier
{
    public int Count { get; private set; }
    public Exception? Failure { get; init; }

    public Task NotifyLanguagePersistedAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Count++;
        callback?.Invoke();
        return Failure is null ? Task.CompletedTask : Task.FromException(Failure);
    }
}
