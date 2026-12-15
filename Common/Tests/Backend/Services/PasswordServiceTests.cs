using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Services.Vault;
using System.Security.Cryptography;
using System.Text;
using PasswordManagerLocal.Common.Contracts.Exceptions;
using PasswordManagerLocal.Common.Contracts.Exceptions.Passwords;
using PasswordManagerLocal.Common.Contracts.Exceptions.Tags;
using PasswordManagerLocal.Common.Contracts.Requests.Passwords;
using static PasswordManagerLocal.Common.Contracts.Constants.PasswordConstants;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class PasswordServiceTests
{
    private static UserPasswordsData CreateEmptyPasswords()
    {
        var passwords = new UserPasswordsData();
        passwords.PasswordKey = RandomNumberGenerator.GetBytes(32);
        passwords.GenerateIntegrityHash();
        return passwords;
    }

    [TestMethod]
    public async Task AddNewPassword_InvalidInput_Throws()
    {
        var service = new PasswordService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        var req = new NewPasswordRequest();

        await Assert.ThrowsAsync<InvalidInputException>(async () =>
        {
            await service.AddNewPassword(req, passwords);
        });
    }


    [TestMethod]
    public async Task AddNewPassword_DuplicateName_Throws()
    {
        var service = new PasswordService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        await service.AddNewPassword(new NewPasswordRequest
        {
            Name = "Email",
            Password = Encoding.UTF8.GetBytes("first")
        }, passwords);

        await Assert.ThrowsAsync<DuplicatePasswordNameException>(async () =>
        {
            await service.AddNewPassword(new NewPasswordRequest
            {
                Name = " email ",
                Password = Encoding.UTF8.GetBytes("second")
            }, passwords);
        });

        Assert.HasCount(1, passwords.Passwords);
    }

    [TestMethod]
    public async Task AddNewPassword_WhenLimitReached_Throws()
    {
        var service = new PasswordService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        for (var i = 0; i < MaxNumberOfPasswords; i++)
        {
            var password = new SecurePassword
            {
                Id = Guid.NewGuid(),
                Name = $"Password {i}",
                Password = []
            };
            password.GenerateIntegrityHash();
            passwords.Passwords.Add(password);
        }
        passwords.GenerateIntegrityHash();

        await Assert.ThrowsAsync<LimitReachedException>(async () =>
        {
            await service.AddNewPassword(new NewPasswordRequest
            {
                Name = "Too many",
                Password = Encoding.UTF8.GetBytes("secret")
            }, passwords);
        });
    }


    [TestMethod]
    public async Task ExportPasswordsAsync_WhenTargetLimitWouldBeExceeded_ThrowsAndDoesNotModifyTarget()
    {
        var service = new PasswordService(new EphemeralSyncVersionClockService());
        var sourcePasswords = CreateEmptyPasswords();
        var targetPasswords = CreateEmptyPasswords();

        await service.AddNewPassword(new NewPasswordRequest
        {
            Name = "Exported",
            Password = Encoding.UTF8.GetBytes("source-secret")
        }, sourcePasswords);

        for (var i = 0; i < MaxNumberOfPasswords; i++)
        {
            var password = new SecurePassword
            {
                Id = Guid.NewGuid(),
                Name = $"Target Password {i}",
                Password = []
            };
            password.GenerateIntegrityHash();
            targetPasswords.Passwords.Add(password);
        }
        targetPasswords.GenerateIntegrityHash();

        var sourceId = sourcePasswords.Passwords[0].Id;

        await Assert.ThrowsAsync<LimitReachedException>(async () =>
        {
            await service.ExportPasswordsAsync([sourceId], sourcePasswords, targetPasswords);
        });

        Assert.HasCount(MaxNumberOfPasswords, targetPasswords.Passwords);
        Assert.IsFalse(targetPasswords.Passwords.Any(password => password.Name == "Exported"));
        targetPasswords.VerifyIntegrity();
    }


    [TestMethod]
    public async Task ExportPasswordsAsync_CopiesPasswordWithNewIdAndTargetEncryptionKey()
    {
        var service = new PasswordService(new EphemeralSyncVersionClockService());
        var sourcePasswords = CreateEmptyPasswords();
        var targetPasswords = CreateEmptyPasswords();

        var raw = Encoding.UTF8.GetBytes("source-secret");
        await service.AddNewPassword(new NewPasswordRequest
        {
            Name = "Email",
            Description = "Description",
            Color = "#FF010203",
            Password = raw
        }, sourcePasswords);

        var sourcePassword = sourcePasswords.Passwords[0];

        await service.ExportPasswordsAsync([sourcePassword.Id], sourcePasswords, targetPasswords);

        Assert.HasCount(1, sourcePasswords.Passwords);
        Assert.HasCount(1, targetPasswords.Passwords);
        Assert.AreNotEqual(sourcePassword.Id, targetPasswords.Passwords[0].Id);
        Assert.AreEqual("Email", targetPasswords.Passwords[0].Name);
        Assert.AreEqual("Description", targetPasswords.Passwords[0].Description);
        Assert.AreEqual("#FF010203", targetPasswords.Passwords[0].Color);
        CollectionAssert.AreEqual(raw, await service.GetUnsecurePasswordAsync(targetPasswords.Passwords[0].Id, targetPasswords));
        sourcePasswords.VerifyIntegrity();
        targetPasswords.VerifyIntegrity();
    }


    [TestMethod]
    public async Task UpdatePassword_DuplicateName_Throws()
    {
        var service = new PasswordService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        await service.AddNewPassword(new NewPasswordRequest
        {
            Name = "Email",
            Password = Encoding.UTF8.GetBytes("first")
        }, passwords);

        await service.AddNewPassword(new NewPasswordRequest
        {
            Name = "Bank",
            Password = Encoding.UTF8.GetBytes("second")
        }, passwords);

        var bankId = passwords.Passwords.Single(password => password.Name == "Bank").Id;

        await Assert.ThrowsAsync<DuplicatePasswordNameException>(async () =>
        {
            await service.UpdatePasswordAsync(new UpdatePasswordRequest
            {
                Id = bankId,
                Name = "email"
            }, passwords);
        });

        Assert.AreEqual("Bank", passwords.Passwords.Single(password => password.Id == bankId).Name);
    }

    [TestMethod]
    public void RemovePasswords_MultipleItems_RemovesAllAndCreatesTombstones()
    {
        var service = new PasswordService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        var first = new SecurePassword
        {
            Id = Guid.NewGuid(),
            Name = "First",
            Password = Encoding.UTF8.GetBytes("one")
        };
        var second = new SecurePassword
        {
            Id = Guid.NewGuid(),
            Name = "Second",
            Password = Encoding.UTF8.GetBytes("two")
        };
        var kept = new SecurePassword
        {
            Id = Guid.NewGuid(),
            Name = "Kept",
            Password = Encoding.UTF8.GetBytes("three")
        };
        first.GenerateIntegrityHash();
        second.GenerateIntegrityHash();
        kept.GenerateIntegrityHash();
        passwords.Passwords.AddRange([first, second, kept]);
        passwords.GenerateIntegrityHash();

        var firstId = first.Id;
        var secondId = second.Id;
        var keptId = kept.Id;

        service.RemovePasswords([firstId, secondId], passwords);

        Assert.HasCount(1, passwords.Passwords);
        Assert.AreEqual(keptId, passwords.Passwords[0].Id);
        CollectionAssert.AreEquivalent(
            new[] { firstId, secondId },
            passwords.DeletedPasswords.Select(deleted => deleted.Id).ToArray());
        foreach (var deleted in passwords.DeletedPasswords)
            deleted.VerifyIntegrity();
        passwords.VerifyIntegrity();
    }

    [TestMethod]
    public void RemovePasswords_NonExisting_ThrowsWithoutRemovingExistingPasswords()
    {
        var service = new PasswordService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        var existing = new SecurePassword
        {
            Id = Guid.NewGuid(),
            Name = "Existing",
            Password = Encoding.UTF8.GetBytes("secret")
        };
        existing.GenerateIntegrityHash();
        passwords.Passwords.Add(existing);
        passwords.GenerateIntegrityHash();
        var originalHash = passwords.IntegrityHash.ToArray();

        Assert.Throws<PasswordNotFoundException>(() =>
        {
            service.RemovePasswords([existing.Id, Guid.NewGuid()], passwords);
        });

        Assert.HasCount(1, passwords.Passwords);
        Assert.AreEqual(existing.Id, passwords.Passwords[0].Id);
        Assert.IsEmpty(passwords.DeletedPasswords);
        CollectionAssert.AreEqual(originalHash, passwords.IntegrityHash);
        passwords.VerifyIntegrity();
    }

    [TestMethod]
    public async Task UpdatePassword_AllowsClearingDescription()
    {
        var service = new PasswordService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        await service.AddNewPassword(new NewPasswordRequest
        {
            Name = "Email",
            Description = "Remove me",
            Password = Encoding.UTF8.GetBytes("secret")
        }, passwords);

        var id = passwords.Passwords[0].Id;

        await service.UpdatePasswordAsync(new UpdatePasswordRequest
        {
            Id = id,
            Description = string.Empty
        }, passwords);

        Assert.AreEqual(string.Empty, passwords.Passwords[0].Description);
        passwords.VerifyIntegrity();
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Security")]
    public async Task GetUnsecurePassword_WhenStoredEntryWasTampered_ThrowsIntegrityException()
    {
        var service = new PasswordService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        await service.AddNewPassword(new NewPasswordRequest
        {
            Name = "Protected",
            Password = Encoding.UTF8.GetBytes("secret")
        }, passwords);

        var stored = passwords.Passwords.Single();
        stored.Password[0] ^= 0x01;

        await Assert.ThrowsAsync<InvalidDataIntegrityException>(() =>
            service.GetUnsecurePasswordAsync(stored.Id, passwords));
    }


    [TestMethod]
    public async Task AddNewPassword_WithTagIds_PersistsTagIds()
    {
        var service = new PasswordService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();
        var tag = new PasswordTag
        {
            Id = Guid.NewGuid(),
            Name = "Work",
            Color = "#FF123456",
            LastUpdatedAt = DateTime.UtcNow
        };
        tag.GenerateIntegrityHash();
        passwords.Tags.Add(tag);
        passwords.GenerateIntegrityHash();

        await service.AddNewPassword(new NewPasswordRequest
        {
            Name = "Email",
            Password = Encoding.UTF8.GetBytes("secret"),
            TagIds = [tag.Id]
        }, passwords);

        Assert.HasCount(1, passwords.Passwords);
        Assert.HasCount(1, passwords.Passwords[0].TagIds);
        Assert.AreEqual(tag.Id, passwords.Passwords[0].TagIds[0]);
        passwords.VerifyIntegrity();
    }


    [TestMethod]
    public async Task AddNewPassword_WithMissingTag_ThrowsAndDoesNotModifyData()
    {
        var service = new PasswordService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();
        var originalHash = passwords.IntegrityHash.ToArray();

        await Assert.ThrowsAsync<PasswordTagNotFoundException>(async () =>
        {
            await service.AddNewPassword(new NewPasswordRequest
            {
                Name = "Email",
                Password = Encoding.UTF8.GetBytes("secret"),
                TagIds = [Guid.NewGuid()]
            }, passwords);
        });

        Assert.IsEmpty(passwords.Passwords);
        CollectionAssert.AreEqual(originalHash, passwords.IntegrityHash);
        passwords.VerifyIntegrity();
    }


    [TestMethod]
    public async Task UpdatePassword_CanReplaceAndClearTagIds()
    {
        var service = new PasswordService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();
        var workTag = new PasswordTag
        {
            Id = Guid.NewGuid(),
            Name = "Work",
            Color = "#FF123456",
            LastUpdatedAt = DateTime.UtcNow
        };
        var personalTag = new PasswordTag
        {
            Id = Guid.NewGuid(),
            Name = "Personal",
            Color = "#FF654321",
            LastUpdatedAt = DateTime.UtcNow
        };
        workTag.GenerateIntegrityHash();
        personalTag.GenerateIntegrityHash();
        passwords.Tags.Add(workTag);
        passwords.Tags.Add(personalTag);
        passwords.GenerateIntegrityHash();

        await service.AddNewPassword(new NewPasswordRequest
        {
            Name = "Email",
            Password = Encoding.UTF8.GetBytes("secret"),
            TagIds = [workTag.Id]
        }, passwords);

        var passwordId = passwords.Passwords[0].Id;
        await service.UpdatePasswordAsync(new UpdatePasswordRequest
        {
            Id = passwordId,
            TagIds = [personalTag.Id]
        }, passwords);

        CollectionAssert.AreEqual(new[] { personalTag.Id }, passwords.Passwords[0].TagIds);

        await service.UpdatePasswordAsync(new UpdatePasswordRequest
        {
            Id = passwordId,
            TagIds = []
        }, passwords);

        Assert.IsEmpty(passwords.Passwords[0].TagIds);
        passwords.VerifyIntegrity();
    }

}