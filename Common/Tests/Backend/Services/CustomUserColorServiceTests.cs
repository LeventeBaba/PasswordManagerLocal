using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models.Encrypted;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Services.Vault;
using System.Security.Cryptography;
using PasswordManagerLocal.Common.Contracts.Exceptions;
using PasswordManagerLocal.Common.Contracts.Exceptions.Colors;
using PasswordManagerLocal.Common.Contracts.Requests.Colors;
using static PasswordManagerLocal.Common.Contracts.Constants.PasswordConstants;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class CustomUserColorServiceTests
{
    private static UserPasswordsData CreateEmptyPasswords()
    {
        var passwords = new UserPasswordsData();
        passwords.PasswordKey = RandomNumberGenerator.GetBytes(32);
        passwords.GenerateIntegrityHash();
        return passwords;
    }


    [TestMethod]
    public void AddCustomUserColor_ValidRequest_NormalizesAndPersists()
    {
        var service = new CustomUserColorService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorName = "  Personal  ",
            ColorCode = "#ffabcdef"
        }, passwords);

        Assert.HasCount(1, passwords.CustomColors);
        Assert.AreEqual("Personal", passwords.CustomColors[0].ColorName);
        Assert.AreEqual("#FFABCDEF", passwords.CustomColors[0].ColorCode);
        passwords.CustomColors[0].VerifyIntegrity();
        passwords.VerifyIntegrity();
    }


    [TestMethod]
    public void AddCustomUserColor_InvalidRequest_ThrowsAndDoesNotModifyData()
    {
        var service = new CustomUserColorService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();
        var originalHash = passwords.IntegrityHash.ToArray();

        Assert.Throws<InvalidInputException>(() =>
        {
            service.AddCustomUserColor(new NewCustomUserColorRequest
            {
                ColorName = "Useful",
                ColorCode = "not-a-color"
            }, passwords);
        });

        Assert.IsEmpty(passwords.CustomColors);
        CollectionAssert.AreEqual(originalHash, passwords.IntegrityHash);
        passwords.VerifyIntegrity();
    }


    [TestMethod]
    public void AddCustomUserColor_DuplicateColorCode_ThrowsCaseInsensitively()
    {
        var service = new CustomUserColorService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorCode = "#FF000001"
        }, passwords);

        Assert.Throws<DuplicateCustomUserColorCodeException>(() =>
        {
            service.AddCustomUserColor(new NewCustomUserColorRequest
            {
                ColorCode = "#ff000001"
            }, passwords);
        });

        Assert.HasCount(1, passwords.CustomColors);
        passwords.VerifyIntegrity();
    }


    [TestMethod]
    public void AddCustomUserColor_DuplicateColorName_ThrowsCaseInsensitively()
    {
        var service = new CustomUserColorService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorName = "Personal",
            ColorCode = "#FF000001"
        }, passwords);

        Assert.Throws<DuplicateCustomUserColorNameException>(() =>
        {
            service.AddCustomUserColor(new NewCustomUserColorRequest
            {
                ColorName = "  personal  ",
                ColorCode = "#FF000002"
            }, passwords);
        });

        Assert.HasCount(1, passwords.CustomColors);
        Assert.AreEqual("Personal", passwords.CustomColors[0].ColorName);
        passwords.VerifyIntegrity();
    }


    [TestMethod]
    public void AddCustomUserColor_MultipleUnnamedColors_AreAllowed()
    {
        var service = new CustomUserColorService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorCode = "#FF000001"
        }, passwords);
        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorCode = "#FF000002"
        }, passwords);

        Assert.HasCount(2, passwords.CustomColors);
        Assert.IsTrue(passwords.CustomColors.All(color => color.ColorName is null));
        passwords.VerifyIntegrity();
    }


    [TestMethod]
    public void AddCustomUserColor_WhenLimitReached_ThrowsAndDoesNotModifyData()
    {
        var service = new CustomUserColorService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        for (var i = 0; i < MaxNumberOfCustomUserColors; i++)
        {
            var color = new CustomUserColor
            {
                Id = Guid.NewGuid(),
                ColorName = $"Color {i}",
                ColorCode = $"#FF{i:X6}",
                LastUpdatedAt = DateTime.UtcNow
            };
            color.GenerateIntegrityHash();
            passwords.CustomColors.Add(color);
        }
        passwords.GenerateIntegrityHash();

        Assert.Throws<LimitReachedException>(() =>
        {
            service.AddCustomUserColor(new NewCustomUserColorRequest
            {
                ColorName = "Overflow",
                ColorCode = "#FFFFFFFF"
            }, passwords);
        });

        Assert.HasCount(MaxNumberOfCustomUserColors, passwords.CustomColors);
        Assert.IsFalse(passwords.CustomColors.Any(color => color.ColorName == "Overflow"));
        passwords.VerifyIntegrity();
    }


    [TestMethod]
    public void UpdateCustomUserColor_ValidRequest_CanClearNameAndChangeColorCode()
    {
        var service = new CustomUserColorService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorName = "Work",
            ColorCode = "#FF112233"
        }, passwords);

        var colorId = passwords.CustomColors[0].Id;
        service.UpdateCustomUserColor(new UpdateCustomUserColorRequest
        {
            Id = colorId,
            ClearColorName = true,
            ColorCode = "#ff445566"
        }, passwords);

        Assert.IsNull(passwords.CustomColors[0].ColorName);
        Assert.AreEqual("#FF445566", passwords.CustomColors[0].ColorCode);
        passwords.CustomColors[0].VerifyIntegrity();
        passwords.VerifyIntegrity();
    }


    [TestMethod]
    [DataRow(null, "#ff000001", typeof(DuplicateCustomUserColorCodeException))]
    [DataRow("  primary  ", null, typeof(DuplicateCustomUserColorNameException))]
    public void UpdateCustomUserColor_DuplicateNameOrCode_ThrowsAndKeepsOriginalValues(
        string? duplicateName, string? duplicateCode, Type expectedExceptionType)
    {
        var service = new CustomUserColorService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorName = "Primary",
            ColorCode = "#FF000001"
        }, passwords);
        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorName = "Secondary",
            ColorCode = "#FF000002"
        }, passwords);

        var secondary = passwords.CustomColors.Single(color => color.ColorName == "Secondary");
        var originalHash = passwords.IntegrityHash.ToArray();

        var request = new UpdateCustomUserColorRequest
        {
            Id = secondary.Id,
            ColorName = duplicateName,
            ColorCode = duplicateCode
        };
        var failure = Assert.Throws<Exception>(() => service.UpdateCustomUserColor(request, passwords));
        Assert.AreEqual(expectedExceptionType, failure.GetType());

        var retained = passwords.CustomColors.Single(color => color.Id == secondary.Id);
        Assert.AreEqual("Secondary", retained.ColorName);
        Assert.AreEqual("#FF000002", retained.ColorCode);
        CollectionAssert.AreEqual(originalHash, passwords.IntegrityHash);
        passwords.VerifyIntegrity();
    }



    [TestMethod]
    public void UpdateCustomUserColor_InvalidRequest_ThrowsAndDoesNotModifyData()
    {
        var service = new CustomUserColorService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorName = "Accent",
            ColorCode = "#FFABCDEF"
        }, passwords);

        var color = passwords.CustomColors[0];
        var originalHash = passwords.IntegrityHash.ToArray();

        Assert.Throws<InvalidInputException>(() =>
        {
            service.UpdateCustomUserColor(new UpdateCustomUserColorRequest
            {
                Id = color.Id,
                ColorCode = "#XYZ"
            }, passwords);
        });

        Assert.AreEqual("Accent", color.ColorName);
        Assert.AreEqual("#FFABCDEF", color.ColorCode);
        CollectionAssert.AreEqual(originalHash, passwords.IntegrityHash);
        passwords.VerifyIntegrity();
    }


    [TestMethod]
    public void DeleteCustomUserColors_MultipleItems_RemovesAllAndCreatesTombstones()
    {
        var service = new CustomUserColorService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        service.AddCustomUserColors(
        [
            new NewCustomUserColorRequest { ColorName = "Blue", ColorCode = "#FF010203" },
            new NewCustomUserColorRequest { ColorName = "Green", ColorCode = "#FF040506" },
            new NewCustomUserColorRequest { ColorName = "Red", ColorCode = "#FF070809" }
        ], passwords);

        var blueId = passwords.CustomColors.Single(color => color.ColorName == "Blue").Id;
        var greenId = passwords.CustomColors.Single(color => color.ColorName == "Green").Id;
        var redId = passwords.CustomColors.Single(color => color.ColorName == "Red").Id;

        service.DeleteCustomUserColors([blueId, redId], passwords);

        Assert.HasCount(1, passwords.CustomColors);
        Assert.AreEqual(greenId, passwords.CustomColors[0].Id);
        CollectionAssert.AreEquivalent(
            new[] { blueId, redId },
            passwords.DeletedCustomColors.Select(deleted => deleted.Id).ToArray());
        foreach (var deleted in passwords.DeletedCustomColors)
            deleted.VerifyIntegrity();
        passwords.VerifyIntegrity();
    }


    [TestMethod]
    public void DeleteCustomUserColors_NonExistingColor_ThrowsWithoutDeletingExistingColors()
    {
        var service = new CustomUserColorService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorName = "Existing",
            ColorCode = "#FF123456"
        }, passwords);

        var existingColorId = passwords.CustomColors[0].Id;
        var originalHash = passwords.IntegrityHash.ToArray();

        Assert.Throws<CustomUserColorNotFoundException>(() =>
        {
            service.DeleteCustomUserColors([existingColorId, Guid.NewGuid()], passwords);
        });

        Assert.HasCount(1, passwords.CustomColors);
        Assert.AreEqual(existingColorId, passwords.CustomColors[0].Id);
        Assert.IsEmpty(passwords.DeletedCustomColors);
        CollectionAssert.AreEqual(originalHash, passwords.IntegrityHash);
        passwords.VerifyIntegrity();
    }


    [TestMethod]
    public void ExportCustomUserColors_CopiesSelectedColorsWithNewIds()
    {
        var service = new CustomUserColorService(new EphemeralSyncVersionClockService());
        var sourcePasswords = CreateEmptyPasswords();
        var targetPasswords = CreateEmptyPasswords();

        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorName = "Work",
            ColorCode = "#ff123456"
        }, sourcePasswords);

        var sourceColor = sourcePasswords.CustomColors[0];
        service.ExportCustomUserColors([sourceColor.Id], sourcePasswords, targetPasswords);

        Assert.HasCount(1, sourcePasswords.CustomColors);
        Assert.HasCount(1, targetPasswords.CustomColors);
        Assert.AreNotEqual(sourceColor.Id, targetPasswords.CustomColors[0].Id);
        Assert.AreEqual("Work", targetPasswords.CustomColors[0].ColorName);
        Assert.AreEqual("#FF123456", targetPasswords.CustomColors[0].ColorCode);
        sourcePasswords.VerifyIntegrity();
        targetPasswords.VerifyIntegrity();
    }


    [TestMethod]
    public void ExportCustomUserColors_DuplicateTargetName_ThrowsWithoutModifyingTarget()
    {
        var service = new CustomUserColorService(new EphemeralSyncVersionClockService());
        var sourcePasswords = CreateEmptyPasswords();
        var targetPasswords = CreateEmptyPasswords();

        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorName = "Work",
            ColorCode = "#FF123456"
        }, sourcePasswords);
        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorName = "work",
            ColorCode = "#FF654321"
        }, targetPasswords);

        var targetHash = targetPasswords.IntegrityHash.ToArray();
        Assert.Throws<DuplicateCustomUserColorNameException>(() =>
        {
            service.ExportCustomUserColors(
                [sourcePasswords.CustomColors[0].Id],
                sourcePasswords,
                targetPasswords);
        });

        Assert.HasCount(1, targetPasswords.CustomColors);
        Assert.AreEqual("work", targetPasswords.CustomColors[0].ColorName);
        CollectionAssert.AreEqual(targetHash, targetPasswords.IntegrityHash);
        sourcePasswords.VerifyIntegrity();
        targetPasswords.VerifyIntegrity();
    }


    [TestMethod]
    public void ConvertToCustomUserColorInfoResponses_ReturnsStableSortedResponses()
    {
        var service = new CustomUserColorService(new EphemeralSyncVersionClockService());
        var passwords = CreateEmptyPasswords();

        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorName = "Work",
            ColorCode = "#FF000003"
        }, passwords);
        service.AddCustomUserColor(new NewCustomUserColorRequest
        {
            ColorName = "Personal",
            ColorCode = "#FF000002"
        }, passwords);

        var response = service.ConvertToCustomUserColorInfoResponses(passwords);

        Assert.HasCount(2, response);
        Assert.AreEqual("Personal", response[0].ColorName);
        Assert.AreEqual("Work", response[1].ColorName);
    }


}
