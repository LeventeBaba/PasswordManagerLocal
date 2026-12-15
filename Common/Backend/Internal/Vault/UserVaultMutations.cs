using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using System.Runtime.CompilerServices;
using PasswordManagerLocal.Common.Contracts.Exceptions;

namespace PasswordManagerLocal.Common.Backend.Internal.Vault;

internal sealed class UserVaultMutations(
    IUserSessionService sessions,
    IUserDataReaderService reader,
    IUserDataWriterService writer)
{

    public Task EditAsync(Guid token, Action<UserPasswordsData> edit, CancellationToken ct) =>
        EditAsync(token, editAsync: data =>
        {
            edit(data);
            return Task.CompletedTask;
        }, ct);


    public Task EditAsync(Guid token, Func<UserPasswordsData, Task> editAsync, CancellationToken ct) =>
        writer.ExecuteMutationAsync(token, async ownedToken =>
        {
            using var bundle = await reader.GetLoadAndVerifyUserDataBundleAsync(token, ownedToken);
            await editAsync(bundle.UserPasswordsData);
            await SaveAsync(bundle, token, ownedToken);
        }, ct);


    public Task DeleteAsync(
        Guid token,
        IReadOnlyList<Guid> ids,
        Action<IReadOnlyList<Guid>, UserPasswordsData> delete,
        CancellationToken ct,
        [CallerArgumentExpression(nameof(ids))] string? idsParameterName = null) =>
        writer.ExecuteMutationAsync(token, async ownedToken =>
        {
            ArgumentNullException.ThrowIfNull(ids, idsParameterName);
            using var bundle = await reader.GetLoadAndVerifyUserDataBundleAsync(token, ownedToken);
            if (ids.Count == 0)
                return;

            delete(ids, bundle.UserPasswordsData);
            await SaveAsync(bundle, token, ownedToken);
        }, ct);


    public Task ExportAsync(
        Guid sourceToken,
        Guid targetToken,
        ValidateExport validate,
        Func<IReadOnlyList<Guid>> getSelectedIds,
        Func<IReadOnlyList<Guid>, UserPasswordsData, UserPasswordsData, Task> copyAsync,
        Action<IReadOnlyList<Guid>, UserPasswordsData>? deleteOriginal,
        string sourceCleanupFailureMessage,
        CancellationToken ct) =>
        writer.ExecuteMutationsAsync(sourceToken, targetToken, async ownedToken =>
        {
            if (!validate(out var errors))
                throw new InvalidInputException(errors);

            if (sessions.GetUidFromToken(sourceToken) == sessions.GetUidFromToken(targetToken))
                throw new InvalidInputException(["TargetToken"]);

            var selectedIds = getSelectedIds().ToArray();
            using var source = await reader.GetLoadAndVerifyUserDataBundleAsync(sourceToken, ownedToken);
            using var target = await reader.GetLoadAndVerifyUserDataBundleAsync(targetToken, ownedToken);

            await copyAsync(selectedIds, source.UserPasswordsData, target.UserPasswordsData);
            await SaveAsync(target, targetToken, ownedToken);

            if (deleteOriginal is null)
                return;

            try
            {
                deleteOriginal(selectedIds, source.UserPasswordsData);
                await SaveAsync(source, sourceToken, ownedToken);
            }
            catch (Exception ex) when (ex is not MutationPartiallyCommittedException)
            {
                throw new MutationPartiallyCommittedException(sourceCleanupFailureMessage, innerException: ex);
            }
        }, ct);


    private Task SaveAsync(UserDataBundle bundle, Guid token, CancellationToken ct) =>
        writer.UpdateUserDataBundleAsync(bundle, token, UserDataBlobKind.Passwords, enqueueSync: true, ct);
}
