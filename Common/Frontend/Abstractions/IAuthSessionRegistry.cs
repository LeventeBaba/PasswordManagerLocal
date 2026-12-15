using PasswordManagerLocal.Common.Frontend.Services.Sessions;
using System;
using System.Collections.Generic;

namespace PasswordManagerLocal.Common.Frontend.Abstractions;

public interface IAuthSessionRegistry
{
    Guid CurrentUserToken { get; set; }
    bool TryAdd(Guid token, bool select = true);


    bool TrySetProfile(Guid token, Guid userId, string displayName, string subtitle, string username, string email, bool isRememberMeEnabled);


    bool TrySetRememberMe(Guid token, bool isRememberMeEnabled);


    bool TrySetExpiresAtUtc(Guid token, DateTimeOffset? expiresAtUtc);


    bool TryReplaceToken(Guid oldToken, Guid newToken);


    bool TryRemove(Guid token);


    bool ContainsUserId(Guid userId, Guid excludedToken = default);


    AuthSessionProfile? GetSession(Guid token);


    IReadOnlyList<Guid> ListTokens();


    IReadOnlyList<AuthSessionProfile> ListSessions();
}
