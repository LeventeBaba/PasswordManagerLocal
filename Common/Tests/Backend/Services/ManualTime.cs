using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Services.Authentication;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class ManualTime : TimeProvider
{
    private DateTimeOffset _now = new(2026, 11, 3, 0, 0, 0, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => _now;


    public void Advance(TimeSpan duration) => _now += duration;
}
