using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Internal.Vault;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Vault;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Text;
using PasswordManagerLocal.Common.Contracts.Exceptions;
using PasswordManagerLocal.Common.Contracts.Exceptions.Passwords;
using PasswordManagerLocal.Common.Contracts.Requests.Passwords;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class UserPasswordsServiceTests
{
    [TestMethod]
    public async Task AddNewPassword_PersistsMetadataAndSecret()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var svc = host.Services.GetRequiredService<IUserPasswordsService>();
        var cache = host.Services.GetRequiredService<IDataCachingService>();

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("steve"));

        var secret = Encoding.UTF8.GetBytes("secret");
        await svc.AddNewPasswordAsync(token, new NewPasswordRequest
        {
            Name = "Email",
            Password = secret
        });

        cache.InvalidateToken(token);
        var response = await svc.GetSavedPasswordsAsync(token);

        Assert.HasCount(1, response.Passwords);
        Assert.IsEmpty(response.CustomColors);
        Assert.AreEqual("Email", response.Passwords[0].Name);
        var decrypted = await svc.GetUnsecurePasswordAsync(token, response.Passwords[0].Id);
        CollectionAssert.AreEqual(secret, decrypted);
    }


    [TestMethod]
    public async Task AddNewPassword_DuplicateName_Throws()
    {
        using var host = new BackendTestHost();

        var auth = (IAuthService)host.Services.GetRequiredService(typeof(IAuthService));
        var svc = (IUserPasswordsService)host.Services.GetRequiredService(typeof(IUserPasswordsService));

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("duplicate"));

        await svc.AddNewPasswordAsync(token, new NewPasswordRequest
        {
            Name = "Email",
            Password = Encoding.UTF8.GetBytes("first")
        });

        await Assert.ThrowsAsync<DuplicatePasswordNameException>(async () =>
        {
            await svc.AddNewPasswordAsync(token, new NewPasswordRequest
            {
                Name = "email",
                Password = Encoding.UTF8.GetBytes("second")
            });
        });

        var response = await svc.GetSavedPasswordsAsync(token);
        Assert.HasCount(1, response.Passwords);
    }

    [TestMethod]
    public async Task RemovePasswords_MultipleItems_RemovesAllRequestedPersistently()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var svc = host.Services.GetRequiredService<IUserPasswordsService>();
        var cache = host.Services.GetRequiredService<IDataCachingService>();

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("batch-delete-passwords"));

        foreach (var name in new[] { "Email", "Bank", "Forum" })
        {
            await svc.AddNewPasswordAsync(token, new NewPasswordRequest
            {
                Name = name,
                Password = Encoding.UTF8.GetBytes($"{name}-secret")
            });
        }

        var before = await svc.GetSavedPasswordsAsync(token);
        var idsToRemove = before.Passwords
            .Where(password => password.Name is "Email" or "Forum")
            .Select(password => password.Id)
            .ToList();

        await svc.RemovePasswordsAsync(token, idsToRemove);

        cache.InvalidateToken(token);
        var after = await svc.GetSavedPasswordsAsync(token);

        Assert.HasCount(1, after.Passwords);
        Assert.AreEqual("Bank", after.Passwords[0].Name);
    }

    [TestMethod]
    public async Task UpdatePassword_PersistsChanges()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var svc = host.Services.GetRequiredService<IUserPasswordsService>();
        var cache = host.Services.GetRequiredService<IDataCachingService>();

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("dave"));

        await svc.AddNewPasswordAsync(token, new NewPasswordRequest
        {
            Name = "Old",
            Password = Encoding.UTF8.GetBytes("oldpw")
        });

        var response = await svc.GetSavedPasswordsAsync(token);
        var id = response.Passwords[0].Id;

        await svc.UpdatePasswordAsync(token, new UpdatePasswordRequest
        {
            Id = id,
            Name = "New",
            Password = Encoding.UTF8.GetBytes("newpw")
        });

        cache.InvalidateToken(token);
        var updated = await svc.GetSavedPasswordsAsync(token);
        var decrypted = await svc.GetUnsecurePasswordAsync(token, id);

        Assert.HasCount(1, updated.Passwords);
        Assert.AreEqual("New", updated.Passwords[0].Name);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes("newpw"), decrypted);
    }


    [TestMethod]
    public async Task ExportPasswordsToUser_CopiesSelectedPasswordsAndKeepsSourcePassword()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var svc = host.Services.GetRequiredService<IUserPasswordsService>();
        var cache = host.Services.GetRequiredService<IDataCachingService>();

        var sourceToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("export-source"));
        var targetToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("export-target"));

        var emailPassword = Encoding.UTF8.GetBytes("email-secret");
        var bankPassword = Encoding.UTF8.GetBytes("bank-secret");

        await svc.AddNewPasswordAsync(sourceToken, new NewPasswordRequest
        {
            Name = "Email",
            Description = "Primary email",
            Color = "#FF123456",
            Password = emailPassword
        });

        await svc.AddNewPasswordAsync(sourceToken, new NewPasswordRequest
        {
            Name = "Bank",
            Description = "Bank login",
            Color = "#FF654321",
            Password = bankPassword
        });

        var sourceBefore = await svc.GetSavedPasswordsAsync(sourceToken);
        var exportedIds = sourceBefore.Passwords
            .OrderBy(password => password.Name, StringComparer.OrdinalIgnoreCase)
            .Select(password => password.Id)
            .ToList();

        await svc.ExportPasswordsToUserAsync(sourceToken, new ExportPasswordsToUserRequest
        {
            TargetToken = targetToken,
            PasswordIds = exportedIds,
            DeleteOriginal = false
        });

        cache.InvalidateToken(sourceToken);
        cache.InvalidateToken(targetToken);

        var sourceAfter = await svc.GetSavedPasswordsAsync(sourceToken);
        var targetAfter = await svc.GetSavedPasswordsAsync(targetToken);

        Assert.HasCount(2, sourceAfter.Passwords);
        Assert.HasCount(2, targetAfter.Passwords);

        var targetEmail = targetAfter.Passwords.Single(password => password.Name == "Email");
        var targetBank = targetAfter.Passwords.Single(password => password.Name == "Bank");

        Assert.AreEqual("Primary email", targetEmail.Description);
        Assert.AreEqual("#FF123456", targetEmail.Color);
        CollectionAssert.AreEqual(emailPassword, await svc.GetUnsecurePasswordAsync(targetToken, targetEmail.Id));
        CollectionAssert.AreEqual(bankPassword, await svc.GetUnsecurePasswordAsync(targetToken, targetBank.Id));

        var sourceEmail = sourceAfter.Passwords.Single(password => password.Name == "Email");
        CollectionAssert.AreEqual(emailPassword, await svc.GetUnsecurePasswordAsync(sourceToken, sourceEmail.Id));
    }


    [TestMethod]
    public async Task ExportPasswordsToUser_DeleteOriginalTrue_MovesSelectedPasswords()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var svc = host.Services.GetRequiredService<IUserPasswordsService>();
        var cache = host.Services.GetRequiredService<IDataCachingService>();

        var sourceToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("export-move-source"));
        var targetToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("export-move-target"));

        var emailPassword = Encoding.UTF8.GetBytes("email-secret");
        await svc.AddNewPasswordAsync(sourceToken, new NewPasswordRequest
        {
            Name = "Email",
            Password = emailPassword
        });
        await svc.AddNewPasswordAsync(sourceToken, new NewPasswordRequest
        {
            Name = "Bank",
            Password = Encoding.UTF8.GetBytes("bank-secret")
        });

        var sourceBefore = await svc.GetSavedPasswordsAsync(sourceToken);
        var emailId = sourceBefore.Passwords.Single(password => password.Name == "Email").Id;

        await svc.ExportPasswordsToUserAsync(sourceToken, new ExportPasswordsToUserRequest
        {
            TargetToken = targetToken,
            PasswordIds = [emailId],
            DeleteOriginal = true
        });

        cache.InvalidateToken(sourceToken);
        cache.InvalidateToken(targetToken);

        var sourceAfter = await svc.GetSavedPasswordsAsync(sourceToken);
        var targetAfter = await svc.GetSavedPasswordsAsync(targetToken);

        Assert.HasCount(1, sourceAfter.Passwords);
        Assert.AreEqual("Bank", sourceAfter.Passwords[0].Name);
        Assert.HasCount(1, targetAfter.Passwords);
        Assert.AreEqual("Email", targetAfter.Passwords[0].Name);
        CollectionAssert.AreEqual(
            emailPassword,
            await svc.GetUnsecurePasswordAsync(targetToken, targetAfter.Passwords[0].Id));
    }


    [TestMethod]
    public async Task ExportPasswordsToUser_DuplicateTargetName_WithDeleteOriginalTrue_DoesNotModifyEitherUser()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var svc = host.Services.GetRequiredService<IUserPasswordsService>();

        var sourceToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("export-duplicate-source"));
        var targetToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("export-duplicate-target"));

        await svc.AddNewPasswordAsync(sourceToken, new NewPasswordRequest
        {
            Name = "Email",
            Password = Encoding.UTF8.GetBytes("source-secret")
        });

        await svc.AddNewPasswordAsync(targetToken, new NewPasswordRequest
        {
            Name = "email",
            Password = Encoding.UTF8.GetBytes("target-secret")
        });

        var sourcePasswords = await svc.GetSavedPasswordsAsync(sourceToken);

        await Assert.ThrowsAsync<DuplicatePasswordNameException>(async () =>
        {
            await svc.ExportPasswordsToUserAsync(sourceToken, new ExportPasswordsToUserRequest
            {
                TargetToken = targetToken,
                PasswordIds = [sourcePasswords.Passwords[0].Id],
                DeleteOriginal = true
            });
        });

        var sourceAfter = await svc.GetSavedPasswordsAsync(sourceToken);
        var targetPasswords = await svc.GetSavedPasswordsAsync(targetToken);
        Assert.HasCount(1, sourceAfter.Passwords);
        Assert.AreEqual("Email", sourceAfter.Passwords[0].Name);
        Assert.HasCount(1, targetPasswords.Passwords);
        Assert.AreEqual("email", targetPasswords.Passwords[0].Name);
        CollectionAssert.AreEqual(
            Encoding.UTF8.GetBytes("target-secret"),
            await svc.GetUnsecurePasswordAsync(targetToken, targetPasswords.Passwords[0].Id));
    }


    [TestMethod]
    public async Task Export_SourceCleanupFails_TargetCopyRemainsReadable()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var service = host.Services.GetRequiredService<IUserPasswordsService>();
        var passwordService = host.Services.GetRequiredService<IPasswordService>();
        var mutations = new UserVaultMutations(
            host.Services.GetRequiredService<IUserSessionService>(),
            host.Services.GetRequiredService<IUserDataReaderService>(),
            host.Services.GetRequiredService<IUserDataWriterService>());
        var sourceToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("partial-source"));
        var targetToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("partial-target"));
        var secret = Encoding.UTF8.GetBytes("export-secret");
        await service.AddNewPasswordAsync(sourceToken, new NewPasswordRequest { Name = "Email", Password = secret });
        var sourceId = (await service.GetSavedPasswordsAsync(sourceToken)).Passwords.Single().Id;
        var request = new ExportPasswordsToUserRequest { TargetToken = targetToken, PasswordIds = [sourceId], DeleteOriginal = true };
        var cleanupFailure = new InvalidOperationException("Source cleanup failed.");
        const string message = "Target committed before source cleanup.";

        var failure = await Assert.ThrowsExactlyAsync<MutationPartiallyCommittedException>(() =>
            mutations.ExportAsync(
                sourceToken,
                targetToken,
                request.Validate,
                () => request.PasswordIds!,
                passwordService.ExportPasswordsAsync,
                (_, _) => throw cleanupFailure,
                message,
                CancellationToken.None));

        Assert.AreSame(cleanupFailure, failure.InnerException);
        Assert.AreEqual(message, failure.Message);
        Assert.AreEqual(sourceId, (await service.GetSavedPasswordsAsync(sourceToken)).Passwords.Single().Id);
        var targetId = (await service.GetSavedPasswordsAsync(targetToken)).Passwords.Single().Id;
        CollectionAssert.AreEqual(secret, await service.GetUnsecurePasswordAsync(targetToken, targetId));
    }

    [TestMethod]
    public async Task ExportMove_UsesTheCopiedSelectionForSourceCleanup()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var service = host.Services.GetRequiredService<IUserPasswordsService>();
        var passwordService = host.Services.GetRequiredService<IPasswordService>();
        var mutations = new UserVaultMutations(
            host.Services.GetRequiredService<IUserSessionService>(),
            host.Services.GetRequiredService<IUserDataReaderService>(),
            host.Services.GetRequiredService<IUserDataWriterService>());
        var sourceToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("selection-source"));
        var targetToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("selection-target"));
        await service.AddNewPasswordAsync(sourceToken, new NewPasswordRequest { Name = "Email", Password = [1] });
        await service.AddNewPasswordAsync(sourceToken, new NewPasswordRequest { Name = "Backup", Password = [2] });
        var ids = (await service.GetSavedPasswordsAsync(sourceToken)).Passwords.ToDictionary(password => password.Name, password => password.Id);
        var selectedIds = new List<Guid> { ids["Email"] };
        var request = new ExportPasswordsToUserRequest { TargetToken = targetToken, PasswordIds = selectedIds, DeleteOriginal = true };

        await mutations.ExportAsync(
            sourceToken,
            targetToken,
            request.Validate,
            () => request.PasswordIds!,
            async (selection, source, target) =>
            {
                await passwordService.ExportPasswordsAsync(selection, source, target);
                selectedIds[0] = ids["Backup"];
            },
            passwordService.RemovePasswords,
            "Target committed before source cleanup.",
            CancellationToken.None);

        Assert.AreEqual("Backup", (await service.GetSavedPasswordsAsync(sourceToken)).Passwords.Single().Name);
        Assert.AreEqual("Email", (await service.GetSavedPasswordsAsync(targetToken)).Passwords.Single().Name);
    }

    [TestMethod]
    public async Task ExportPasswordsToUser_InvalidRequest_Throws()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var svc = host.Services.GetRequiredService<IUserPasswordsService>();

        var sourceToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("export-invalid-source"));
        var targetToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("export-invalid-target"));

        await Assert.ThrowsAsync<InvalidInputException>(async () =>
        {
            await svc.ExportPasswordsToUserAsync(sourceToken, new ExportPasswordsToUserRequest
            {
                TargetToken = targetToken,
                PasswordIds = []
            });
        });
    }


    [TestMethod]
    public async Task InvalidToken_Throws()
    {
        using var host = new BackendTestHost();
        var svc = (IUserPasswordsService)host.Services.GetRequiredService(typeof(IUserPasswordsService));

        await Assert.ThrowsAsync<InvalidTokenException>(async () =>
        {
            await svc.GetSavedPasswordsAsync(Guid.NewGuid());
        });
    }

}