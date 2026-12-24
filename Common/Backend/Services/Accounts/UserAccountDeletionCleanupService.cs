using System.Security.Cryptography;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;

namespace PasswordManagerLocal.Common.Backend.Services.Accounts;

/// <summary>Removes mutable state while retaining authoritative deletion and membership evidence.</summary>
public sealed class UserAccountDeletionCleanupService(
    IUserAccountDeletionStore store, IUserRepository users,
    IUnitOfWork? unitOfWork = null, IRememberedKeyProtection? rememberedKeyProtection = null)
    : IUserAccountDeletionCleanupService
{
    public async Task DeleteCanonicalAndPendingStateAsync(Guid userId, CancellationToken ct = default)
    {
        if (userId == Guid.Empty)
            throw new ArgumentException("The deleted user identity is invalid.", nameof(userId));

        await store.DeleteDependentStateAsync(userId, ct);
        var user = await users.GetByIdAsync(userId, ct);
        if (user is null)
            return;

        StageUserDelete(user);
    }


    public async Task DeleteDisconnectedProfileAsync(User user, CancellationToken ct = default)
    {
        await store.DeleteLocalProfileStateAsync(user.UId, ct);
        StageUserDelete(user);
    }


    private void StageUserDelete(User user)
    {
        store.StageUserDelete(user);
        var mode = RememberedKeyBlob.GetMode(user.SavedKey);
        if (unitOfWork is not null && rememberedKeyProtection is not null &&
            mode is RememberedKeyMode.Biometric or RememberedKeyMode.DeviceCredential)
        {
            var id = user.UId;
            var epoch = user.KeyEpoch;
            unitOfWork.RunAfterCommit(() => rememberedKeyProtection.Retire(id, epoch, mode));
        }

        if (user.SavedKey is not null)
            CryptographicOperations.ZeroMemory(user.SavedKey);
        user.SavedKey = null;
        user.ClearEncryptedPayloads();
    }
}
