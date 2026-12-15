using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using PasswordManagerLocal.Common.Contracts.Exceptions;
using PasswordManagerLocal.Common.Contracts.Exceptions.Colors;
using PasswordManagerLocal.Common.Contracts.Requests.Colors;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class UserCustomColorServiceTests
{
    [TestMethod]
    public async Task AddCustomUserColors_AddsEveryColorInSingleBatch()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var customColorService = host.Services.GetRequiredService<IUserCustomColorService>();
        var passwordService = host.Services.GetRequiredService<IUserPasswordsService>();

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("colors-batch"));

        await customColorService.AddCustomUserColorsAsync(token,
        [
            new NewCustomUserColorRequest { ColorName = "Blue", ColorCode = "#FF010203" },
            new NewCustomUserColorRequest { ColorName = "Green", ColorCode = "#FF040506" },
            new NewCustomUserColorRequest { ColorName = "Red", ColorCode = "#FF070809" }
        ]);

        var response = await passwordService.GetSavedPasswordsAsync(token);
        Assert.HasCount(3, response.CustomColors);
        CollectionAssert.AreEquivalent(
            new[] { "Blue", "Green", "Red" },
            response.CustomColors.Select(color => color.ColorName).ToArray());
    }


    [TestMethod]
    public async Task AddCustomUserColors_DuplicateWithinBatch_ThrowsWithoutAddingAnyColor()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var customColorService = host.Services.GetRequiredService<IUserCustomColorService>();
        var passwordService = host.Services.GetRequiredService<IUserPasswordsService>();

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("colors-batch-atomic"));

        await Assert.ThrowsAsync<DuplicateCustomUserColorNameException>(async () =>
        {
            await customColorService.AddCustomUserColorsAsync(token,
            [
                new NewCustomUserColorRequest { ColorName = "Duplicate", ColorCode = "#FF010203" },
                new NewCustomUserColorRequest { ColorName = " duplicate ", ColorCode = "#FF040506" }
            ]);
        });

        var response = await passwordService.GetSavedPasswordsAsync(token);
        Assert.IsEmpty(response.CustomColors);
    }



    [TestMethod]
    public async Task AddUpdateDeleteCustomUserColor_PersistsThroughEncryptedUserPasswordsBlob()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var customColorService = host.Services.GetRequiredService<IUserCustomColorService>();
        var passwordService = host.Services.GetRequiredService<IUserPasswordsService>();
        var cache = host.Services.GetRequiredService<IDataCachingService>();

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("colors-crud"));

        await AddColorAsync(customColorService, token, new NewCustomUserColorRequest
        {
            ColorName = "Work",
            ColorCode = "#ff123456"
        });

        cache.InvalidateToken(token);
        var added = await passwordService.GetSavedPasswordsAsync(token);
        Assert.HasCount(1, added.CustomColors);
        Assert.AreEqual("Work", added.CustomColors[0].ColorName);
        Assert.AreEqual("#FF123456", added.CustomColors[0].ColorCode);

        var colorId = added.CustomColors[0].Id;
        await customColorService.UpdateCustomUserColorAsync(token, new UpdateCustomUserColorRequest
        {
            Id = colorId,
            ClearColorName = true,
            ColorCode = "#FF654321"
        });

        cache.InvalidateToken(token);
        var updated = await passwordService.GetSavedPasswordsAsync(token);
        Assert.HasCount(1, updated.CustomColors);
        Assert.IsNull(updated.CustomColors[0].ColorName);
        Assert.AreEqual("#FF654321", updated.CustomColors[0].ColorCode);

        await customColorService.DeleteCustomUserColorsAsync(token, [colorId]);

        cache.InvalidateToken(token);
        var deleted = await passwordService.GetSavedPasswordsAsync(token);
        Assert.IsEmpty(deleted.CustomColors);
    }


    [TestMethod]
    public async Task DeleteCustomUserColors_MultipleItems_RemovesAllRequestedPersistently()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var customColorService = host.Services.GetRequiredService<IUserCustomColorService>();
        var passwordService = host.Services.GetRequiredService<IUserPasswordsService>();
        var cache = host.Services.GetRequiredService<IDataCachingService>();

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("colors-batch-delete"));

        await customColorService.AddCustomUserColorsAsync(token,
        [
            new NewCustomUserColorRequest { ColorName = "Blue", ColorCode = "#FF010203" },
            new NewCustomUserColorRequest { ColorName = "Green", ColorCode = "#FF040506" },
            new NewCustomUserColorRequest { ColorName = "Red", ColorCode = "#FF070809" }
        ]);

        var before = await passwordService.GetSavedPasswordsAsync(token);
        var idsToDelete = before.CustomColors
            .Where(color => color.ColorName is "Blue" or "Red")
            .Select(color => color.Id)
            .ToList();

        await customColorService.DeleteCustomUserColorsAsync(token, idsToDelete);

        cache.InvalidateToken(token);
        var after = await passwordService.GetSavedPasswordsAsync(token);

        Assert.HasCount(1, after.CustomColors);
        Assert.AreEqual("Green", after.CustomColors[0].ColorName);
    }


    [TestMethod]
    public async Task ExportCustomUserColorsToUser_DeleteOriginalFalse_CopiesAndKeepsSourceColors()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var customColorService = host.Services.GetRequiredService<IUserCustomColorService>();
        var passwordService = host.Services.GetRequiredService<IUserPasswordsService>();
        var cache = host.Services.GetRequiredService<IDataCachingService>();

        var sourceToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("color-export-copy-source"));
        var targetToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("color-export-copy-target"));

        await customColorService.AddCustomUserColorsAsync(sourceToken,
        [
            new NewCustomUserColorRequest { ColorName = "Work", ColorCode = "#FF123456" },
            new NewCustomUserColorRequest { ColorName = "Personal", ColorCode = "#FF654321" }
        ]);

        var sourceBefore = await passwordService.GetSavedPasswordsAsync(sourceToken);
        var sourceColorIds = sourceBefore.CustomColors.Select(color => color.Id).ToList();

        await customColorService.ExportCustomUserColorsToUserAsync(sourceToken, new ExportCustomUserColorsToUserRequest
        {
            TargetToken = targetToken,
            CustomUserColorIds = sourceColorIds,
            DeleteOriginal = false
        });

        cache.InvalidateToken(sourceToken);
        cache.InvalidateToken(targetToken);

        var sourceAfter = await passwordService.GetSavedPasswordsAsync(sourceToken);
        var targetAfter = await passwordService.GetSavedPasswordsAsync(targetToken);

        Assert.HasCount(2, sourceAfter.CustomColors);
        Assert.HasCount(2, targetAfter.CustomColors);
        CollectionAssert.AreEquivalent(
            new[] { "Personal", "Work" },
            targetAfter.CustomColors.Select(color => color.ColorName).ToArray());
        Assert.IsFalse(targetAfter.CustomColors.Any(color => sourceColorIds.Contains(color.Id)));
    }


    [TestMethod]
    public async Task ExportCustomUserColorsToUser_DeleteOriginalTrue_MovesSelectedColors()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var customColorService = host.Services.GetRequiredService<IUserCustomColorService>();
        var passwordService = host.Services.GetRequiredService<IUserPasswordsService>();
        var cache = host.Services.GetRequiredService<IDataCachingService>();

        var sourceToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("color-export-move-source"));
        var targetToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("color-export-move-target"));

        await customColorService.AddCustomUserColorsAsync(sourceToken,
        [
            new NewCustomUserColorRequest { ColorName = "Work", ColorCode = "#FF123456" },
            new NewCustomUserColorRequest { ColorName = "Personal", ColorCode = "#FF654321" }
        ]);

        var sourceBefore = await passwordService.GetSavedPasswordsAsync(sourceToken);
        var workColorId = sourceBefore.CustomColors.Single(color => color.ColorName == "Work").Id;

        await customColorService.ExportCustomUserColorsToUserAsync(sourceToken, new ExportCustomUserColorsToUserRequest
        {
            TargetToken = targetToken,
            CustomUserColorIds = [workColorId],
            DeleteOriginal = true
        });

        cache.InvalidateToken(sourceToken);
        cache.InvalidateToken(targetToken);

        var sourceAfter = await passwordService.GetSavedPasswordsAsync(sourceToken);
        var targetAfter = await passwordService.GetSavedPasswordsAsync(targetToken);

        Assert.HasCount(1, sourceAfter.CustomColors);
        Assert.AreEqual("Personal", sourceAfter.CustomColors[0].ColorName);
        Assert.HasCount(1, targetAfter.CustomColors);
        Assert.AreEqual("Work", targetAfter.CustomColors[0].ColorName);
        Assert.AreNotEqual(workColorId, targetAfter.CustomColors[0].Id);
    }


    [TestMethod]
    public async Task InvalidToken_Throws()
    {
        using var host = new BackendTestHost();
        var customColorService = host.Services.GetRequiredService<IUserCustomColorService>();

        await Assert.ThrowsAsync<InvalidTokenException>(async () =>
        {
            await AddColorAsync(customColorService, Guid.NewGuid(), new NewCustomUserColorRequest
            {
                ColorCode = "#FF000001"
            });
        });
    }


    private static Task AddColorAsync(
        IUserCustomColorService customColorService,
        Guid token,
        NewCustomUserColorRequest request) =>
        customColorService.AddCustomUserColorsAsync(token, [request]);


}
