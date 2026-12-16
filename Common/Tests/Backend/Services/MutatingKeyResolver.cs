using Google.Protobuf;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;

using MSTestAssert = Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class MutatingKeyResolver(Func<int> mutate) : IUserSyncKeyResolverService
{
    public bool TryResolve(User user, out EncryptionKey? key)
    {
        MSTestAssert.AreEqual(1, mutate());
        key = EncryptionKey.Create();
        return true;
    }
}
