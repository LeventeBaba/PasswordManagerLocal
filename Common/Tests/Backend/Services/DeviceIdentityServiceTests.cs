using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Services.Devices;
using PasswordManagerLocal.Common.Tests.Fakes.Devices;
using PasswordManagerLocal.Common.Tests.Fakes.Persistence;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Security.Cryptography;
using PasswordManagerLocal.Common.Core.Exceptions.Devices;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class DeviceIdentityServiceTests
{
    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public void IdentityProperties_BeforeInitialization_Throw()
    {
        using var provider = CreateProvider(new FakeDeviceIdentityRepository(), new FakeUnitOfWork());
        var service = CreateService(provider);

        Assert.Throws<DeviceIdentityNotInitilaizedException>(() => _ = service.LocalDeviceId);
        Assert.Throws<DeviceIdentityNotInitilaizedException>(() => _ = service.AgreementPublicKey);
        Assert.Throws<DeviceIdentityNotInitilaizedException>(() => _ = service.SignPublicKey);
        Assert.Throws<DeviceIdentityNotInitilaizedException>(() => _ = service.Certificate);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task Initialize_CreatesPersistedIdentity_AndSecondInstanceLoadsSameKeys()
    {
        var repository = new FakeDeviceIdentityRepository();
        var unitOfWork = new FakeUnitOfWork();
        using var provider = CreateProvider(repository, unitOfWork);
        var first = CreateService(provider);

        await first.InitializeAsync();

        Assert.IsTrue(first.IsInitialized);
        Assert.AreNotEqual(Guid.Empty, first.LocalDeviceId);
        Assert.AreEqual(32, first.AgreementPublicKey.Length);
        Assert.AreEqual(32, first.SignPublicKey.Length);
        Assert.IsFalse(string.IsNullOrWhiteSpace(first.FingerprintHex));
        Assert.AreEqual(DeviceType.WindowsPc, first.DeviceType);
        Assert.AreEqual(DeviceType.WindowsPc, repository.Snapshot()!.DeviceType);
        Assert.AreEqual(1, repository.CreateCalls);
        Assert.AreEqual(1, unitOfWork.FlushCalls);

        var second = CreateService(provider);
        await second.InitializeAsync();

        Assert.AreEqual(first.LocalDeviceId, second.LocalDeviceId);
        CollectionAssert.AreEqual(first.AgreementPublicKey, second.AgreementPublicKey);
        CollectionAssert.AreEqual(first.SignPublicKey, second.SignPublicKey);
        Assert.AreEqual(first.FingerprintHex, second.FingerprintHex);
        Assert.AreEqual(DeviceType.WindowsPc, second.DeviceType);
        Assert.AreEqual(1, repository.CreateCalls);
        Assert.AreEqual(1, unitOfWork.FlushCalls);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task EncryptForDevice_RecipientDecrypts_AndChangedAssociatedDataIsRejected()
    {
        using var senderProvider = CreateProvider(new FakeDeviceIdentityRepository(), new FakeUnitOfWork());
        using var recipientProvider = CreateProvider(new FakeDeviceIdentityRepository(), new FakeUnitOfWork());
        var sender = CreateService(senderProvider);
        var recipient = CreateService(recipientProvider);
        await sender.InitializeAsync();
        await recipient.InitializeAsync();

        var plaintext = "sensitive sync payload"u8.ToArray();
        var associatedData = "delta-metadata"u8.ToArray();
        var ciphertext = sender.EncryptForDevice(
            plaintext,
            recipient.AgreementPublicKey,
            associatedData,
            out var ephemeralPublicKey,
            out var nonce,
            out var tag);

        var decrypted = recipient.DecryptFromDevice(ciphertext, ephemeralPublicKey, nonce, tag, associatedData);

        CollectionAssert.AreEqual(plaintext, decrypted);
        Assert.IsFalse(ciphertext.SequenceEqual(plaintext));

        Assert.Throws<CryptographicException>(() =>
            recipient.DecryptFromDevice(ciphertext, ephemeralPublicKey, nonce, tag, "different"u8.ToArray()));
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task Initialize_UnsupportedDeviceType_DoesNotPersistInvalidIdentity()
    {
        var repository = new FakeDeviceIdentityRepository();
        var unitOfWork = new FakeUnitOfWork();
        using var provider = CreateProvider(repository, unitOfWork);
        var service = CreateService(provider, DeviceType.Unknown);

        await Assert.ThrowsAsync<PlatformNotSupportedException>(() => service.InitializeAsync());

        Assert.IsFalse(service.IsInitialized);
        Assert.AreEqual(0, repository.CreateCalls);
        Assert.AreEqual(0, unitOfWork.FlushCalls);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task SetSyncOn_PersistsOnlyWhenValueChanges()
    {
        var repository = new FakeDeviceIdentityRepository();
        var unitOfWork = new FakeUnitOfWork();
        using var provider = CreateProvider(repository, unitOfWork);
        var service = CreateService(provider);
        await service.InitializeAsync();

        await service.SetSyncOnAsync(true);
        await service.SetSyncOnAsync(true);

        Assert.IsTrue(service.IsSyncOn);
        Assert.AreEqual(1, repository.UpdateCalls);
        Assert.AreEqual(2, unitOfWork.FlushCalls);
        Assert.IsTrue(repository.Snapshot()?.IsSyncOn ?? false);
    }


    private static ServiceProvider CreateProvider(
        FakeDeviceIdentityRepository repository,
        FakeUnitOfWork unitOfWork)
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDeviceIdentityRepository>(repository);
        services.AddSingleton<IUnitOfWork>(unitOfWork);
        services.AddSingleton<IKeyProtector, TestKeyProtector>();
        return services.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
    }


    private static DeviceIdentityService CreateService(
        IServiceProvider provider,
        DeviceType deviceType = DeviceType.WindowsPc) =>
        new(
            provider.GetRequiredService<IServiceScopeFactory>(),
            () => deviceType);

}
