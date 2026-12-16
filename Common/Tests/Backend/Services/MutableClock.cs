using PasswordManagerLocal.Common.Backend.Notifications;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Sync;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class MutableClock
{
    public DateTimeOffset Now { get; set; }
}
