using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Abstractions.Security;
using PasswordManagerLocal.Common.Backend.Persistence;

namespace PasswordManagerLocal.Common.Tests.Backend.Security;

internal sealed class OversizedKeyProtector : IKeyProtector
{
    public byte[] Protect(ReadOnlySpan<byte> plaintext) => new byte[StorageCapacityConstants.MaxDatabaseConfigurationBytes];


    public byte[] Unprotect(ReadOnlySpan<byte> protectedBlob) => throw new NotSupportedException();
}
