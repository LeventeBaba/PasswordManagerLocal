using PasswordManagerLocal.Common.Backend.Notifications;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Services.Authentication;
using static PasswordManagerLocal.Common.Backend.Constants.TokenConstants;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class TokenTestTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    private DateTimeOffset _utcNow = utcNow;

    public override DateTimeOffset GetUtcNow() => _utcNow;


    public void Advance(TimeSpan elapsed) => _utcNow += elapsed;
}
