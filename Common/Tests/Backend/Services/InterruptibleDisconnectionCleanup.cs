using PasswordManagerLocal.Common.Backend.Persistence;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NSec.Cryptography;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Security.Cryptography;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class InterruptibleDisconnectionCleanup(UserAccountDeletionCleanupService inner)
    : PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts.IUserAccountDeletionCleanupService
{
    public bool FailAfterStaging { get; set; }

    public Task DeleteCanonicalAndPendingStateAsync(Guid userId, CancellationToken ct = default) =>
        inner.DeleteCanonicalAndPendingStateAsync(userId, ct);


    public async Task DeleteDisconnectedProfileAsync(User user, CancellationToken ct = default)
    {
        await inner.DeleteDisconnectedProfileAsync(user, ct);
        if (FailAfterStaging)
            throw new IOException("Injected failure before committing disconnection cleanup.");
    }
}
