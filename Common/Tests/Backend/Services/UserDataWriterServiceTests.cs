using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Text;
using PasswordManagerLocal.Common.Contracts.Exceptions;
using PasswordManagerLocal.Common.Contracts.Requests.Passwords;

using MSTestAssert = Microsoft.VisualStudio.TestTools.UnitTesting.Assert;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class UserDataWriterServiceTests
{
    [TestMethod]
    public async Task UpdateUserDataBundle_PasswordEditPreservesUntouchedCiphertext()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var lookup = host.Services.GetRequiredService<IUserLookupService>();
        var reader = host.Services.GetRequiredService<IUserDataReaderService>();
        var writer = host.Services.GetRequiredService<IUserDataWriterService>();
        var passwords = host.Services.GetRequiredService<IPasswordService>();

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("partial_password_edit"));
        var original = await lookup.GetAndVerifyUserAsync(token);
        var originalRoot = original.EncryptedPayload.ToArray();
        var originalGeneral = original.EncryptedGeneralUserDataPayload.ToArray();
        var originalPasswords = original.EncryptedUserPasswordsDataPayload.ToArray();
        var originalDevices = original.EncryptedUserDevicesDataPayload.ToArray();

        using var bundle = await reader.GetLoadAndVerifyUserDataBundleAsync(token);
        await passwords.AddNewPassword(new NewPasswordRequest { Name = "Email", Password = [1] }, bundle.UserPasswordsData);
        await writer.UpdateUserDataBundleAsync(bundle, token, UserDataBlobKind.Passwords);

        var persisted = await lookup.GetAndVerifyUserAsync(token);
        CollectionAssert.AreEqual(originalGeneral, persisted.EncryptedGeneralUserDataPayload);
        CollectionAssert.AreEqual(originalDevices, persisted.EncryptedUserDevicesDataPayload);
        MSTestAssert.IsFalse(originalRoot.AsSpan().SequenceEqual(persisted.EncryptedPayload));
        MSTestAssert.IsFalse(originalPasswords.AsSpan().SequenceEqual(persisted.EncryptedUserPasswordsDataPayload));
    }

    [TestMethod]
    public async Task UpdateUserDataBundle_ChangedPasswordWithoutUpdatedChildHash_Throws()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var reader = host.Services.GetRequiredService<IUserDataReaderService>();
        var writer = host.Services.GetRequiredService<IUserDataWriterService>();
        var passwords = host.Services.GetRequiredService<IPasswordService>();

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("integrity_guard"));
        using var bundle = await reader.GetLoadAndVerifyUserDataBundleAsync(token);
        await passwords.AddNewPassword(new NewPasswordRequest
        {
            Name = "Email",
            Password = Encoding.UTF8.GetBytes("SecretPassword123")
        }, bundle.UserPasswordsData);
        await writer.UpdateUserDataBundleAsync(bundle, token, UserDataBlobKind.Passwords);

        bundle.UserPasswordsData.Passwords[0].Name = "Changed without regenerating integrity";

        await MSTestAssert.ThrowsExactlyAsync<InvalidDataIntegrityException>(
            () => writer.UpdateUserDataBundleAsync(bundle, token, UserDataBlobKind.Passwords));

        host.Services.GetRequiredService<IDataCachingService>().InvalidateToken(token);
        using var persisted = await reader.GetLoadAndVerifyUserDataBundleAsync(token);
        MSTestAssert.AreEqual("Email", persisted.UserPasswordsData.Passwords.Single().Name);
    }
}
