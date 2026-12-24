using PasswordManagerLocal.Common.Backend.Abstractions.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using System.Security.Cryptography;
using PasswordManagerLocal.Common.Core.Exceptions;

namespace PasswordManagerLocal.Common.Backend.Services.Synchronization;

public sealed class UserSyncKeyResolverService : IUserSyncKeyResolverService
{
    private readonly IInteractiveSessionStateService _interactiveSessionState;
    private readonly IKeyProtector _protector;
    private readonly IRememberedKeyProtection? _rememberedKeyProtection;

    public UserSyncKeyResolverService(
        IInteractiveSessionStateService interactiveSessionState,
        IKeyProtector protector,
        IRememberedKeyProtection? rememberedKeyProtection = null)
    {
        _interactiveSessionState = interactiveSessionState
            ?? throw new ArgumentNullException(nameof(interactiveSessionState));
        _protector = protector ?? throw new ArgumentNullException(nameof(protector));
        _rememberedKeyProtection = rememberedKeyProtection;
    }




    public bool TryResolve(User user, out EncryptionKey? key) =>
        TryResolve(user, out key, out _);


    public bool TryResolve(User user, out EncryptionKey? key, out UserSyncKeyConfidence confidence) =>
        TryResolve(user, out key, out confidence, out _);


    public bool TryResolve(
        User user, out EncryptionKey? key, out UserSyncKeyConfidence confidence, out bool invalidSavedKey)
    {
        invalidSavedKey = false;
        if (_interactiveSessionState.TryGetUserEncryptionKey(user.UId, out key) && key is not null)
        {
            confidence = UserSyncKeyConfidence.AuthenticatedSession;
            return true;
        }

        key = null;
        confidence = UserSyncKeyConfidence.UnconfirmedPassword;
        if (user.SavedKey is not { } savedKey ||
            RememberedKeyBlob.GetMode(savedKey) != RememberedKeyMode.Compatibility ||
            (_rememberedKeyProtection?.GetPreferredMode() ?? RememberedKeyMode.Compatibility) !=
                RememberedKeyMode.Compatibility)
        {
            return false;
        }

        byte[]? raw = null;
        try
        {
            raw = _protector.Unprotect(savedKey);
            key = EncryptionKey.FromRaw(raw);
            confidence = UserSyncKeyConfidence.RememberMe;
            return true;
        }
        catch (KeyProtectorUnavailableException) when (_rememberedKeyProtection is not null)
        {
            return false;
        }
        catch (KeyProtectorUnavailableException)
        {
            throw;
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException)
        {
            invalidSavedKey = raw is not null ||
                _rememberedKeyProtection?.IsLegacyRecordInvalid(savedKey, ex) == true;
            return false;
        }
        finally
        {
            if (raw is not null)
                CryptographicOperations.ZeroMemory(raw);
        }
    }
}
