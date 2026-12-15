using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Abstractions.BackgroundSync;

namespace PasswordManagerLocal.Windows.Tests.EndpointRpc.Frontend;

internal sealed class UiRefreshBackgroundSettingsClient : IBackgroundSyncSettingsClient
{
    public Task<BackgroundSyncClientState> GetStateAsync(CancellationToken token = default) => Task.FromResult(
        new BackgroundSyncClientState(false, true, false, false, BackgroundSyncClientFailureKind.None, null));


    public Task<BackgroundSyncChangeResult> SetEnabledAsync(bool enabled, CancellationToken token = default) =>
        throw new AssertFailedException("Automatic refresh must not change background sync settings.");
}
