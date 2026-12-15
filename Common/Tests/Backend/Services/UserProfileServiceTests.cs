using global::PasswordManagerLocal.Common.Tests.TestInfrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using System.Text;
using PasswordManagerLocal.Common.Contracts.Exceptions;
using PasswordManagerLocal.Common.Contracts.Requests.Accounts;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class UserProfileServiceTests
{
    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task GetUserProfileInfo_AfterRegister_ReturnsExpected()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var profile = host.Services.GetRequiredService<IUserProfileService>();

        var reg = host.CreateValidRegistrationRequest("alice");
        reg.FirstName = "Alice";
        reg.LastName = "Liddell";
        reg.Email = "alice@example.com";

        var token = await auth.RegisterAsync(reg);

        var info = await profile.GetUserProfileInfoAsync(token);

        Assert.AreEqual("alice", info.Username);
        Assert.AreEqual("Alice", info.FirstName);
        Assert.AreEqual("Liddell", info.LastName);
        Assert.AreEqual("alice@example.com", info.Email);
        Assert.IsTrue(info.RegistrationDate > DateTime.MinValue);
        Assert.AreEqual(TimeZoneInfo.Local.Id, info.RegistrationTimeZoneId);
        Assert.AreEqual(DeviceType.WindowsPc, info.RegistrationDeviceType);
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task Register_WithoutOptionalFields_CanSignInAndReadProfile()
    {
        using var host = new BackendTestHost();
        const string username = "optional_profile";
        var auth = host.Services.GetRequiredService<IAuthService>();
        var profile = host.Services.GetRequiredService<IUserProfileService>();

        await auth.RegisterAsync(new RegistrationRequest
        {
            Username = username,
            FirstName = "Alice",
            Password = host.CreateValidLoginRequest(username).Password
        });

        var token = await auth.LoginAsync(host.CreateValidLoginRequest(username));
        var info = await profile.GetUserProfileInfoAsync(token);

        Assert.AreEqual(username, info.Username);
        Assert.AreEqual("Alice", info.FirstName);
        Assert.AreEqual(string.Empty, info.LastName);
        Assert.AreEqual(string.Empty, info.Email);
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task UpdateUserProfileInfo_ClearsOptionalValuesAndPreservesOmittedValues()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var profile = host.Services.GetRequiredService<IUserProfileService>();
        var cache = host.Services.GetRequiredService<IDataCachingService>();
        var registration = host.CreateValidRegistrationRequest("existing_profile");
        var token = await auth.RegisterAsync(registration);

        await profile.UpdateUserProfileInfoAsync(new UpdateUserProfileRequest
        {
            Token = token,
            NewEamil = string.Empty
        });
        cache.InvalidateToken(token);
        var withoutEmail = await profile.GetUserProfileInfoAsync(token);
        Assert.AreEqual(string.Empty, withoutEmail.Email);
        Assert.AreEqual(registration.LastName, withoutEmail.LastName);

        await profile.UpdateUserProfileInfoAsync(new UpdateUserProfileRequest
        {
            Token = token,
            NewLastName = " "
        });
        cache.InvalidateToken(token);
        var withoutOptionalFields = await profile.GetUserProfileInfoAsync(token);
        Assert.AreEqual(string.Empty, withoutOptionalFields.LastName);
        Assert.AreEqual(string.Empty, withoutOptionalFields.Email);
        Assert.AreEqual(registration.FirstName, withoutOptionalFields.FirstName);
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task UpdateUserProfileInfo_ChangesPersist()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var profile = host.Services.GetRequiredService<IUserProfileService>();
        var cache = host.Services.GetRequiredService<IDataCachingService>();

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("bob"));

        await profile.UpdateUserProfileInfoAsync(new UpdateUserProfileRequest
        {
            Token = token,
            NewEamil = "bob.new@example.com",
            newFirstName = "Bobby",
            NewLastName = "Tables"
        });

        cache.InvalidateToken(token);
        var info = await profile.GetUserProfileInfoAsync(token);

        Assert.AreEqual("bob", info.Username);
        Assert.AreEqual("Bobby", info.FirstName);
        Assert.AreEqual("Tables", info.LastName);
        Assert.AreEqual("bob.new@example.com", info.Email);
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task ChangeUsername_OldLoginFails_NewLoginWorks_AndProfileUpdated()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var profile = host.Services.GetRequiredService<IUserProfileService>();

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("carol"));

        await profile.ChangeUsernameAsync(token, "carol2");

        var info = await profile.GetUserProfileInfoAsync(token);
        Assert.AreEqual("carol2", info.Username);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(async () =>
        {
            await auth.LoginAsync(host.CreateValidLoginRequest("carol"));
        });

        var token2 = await auth.LoginAsync(host.CreateValidLoginRequest("carol2"));
        Assert.AreNotEqual(Guid.Empty, token2);
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task ChangeUsername_DuplicateUsername_ThrowsAndKeepsOriginalUsername()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var profile = host.Services.GetRequiredService<IUserProfileService>();

        var aliceToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("alice_duplicate_test"));
        await auth.RegisterAsync(host.CreateValidRegistrationRequest("bob_duplicate_test"));

        await Assert.ThrowsAsync<InvalidInputException>(async () =>
        {
            await profile.ChangeUsernameAsync(aliceToken, "bob_duplicate_test");
        });

        var info = await profile.GetUserProfileInfoAsync(aliceToken);
        Assert.AreEqual("alice_duplicate_test", info.Username);

        var loginToken = await auth.LoginAsync(host.CreateValidLoginRequest("alice_duplicate_test"));
        Assert.AreNotEqual(Guid.Empty, loginToken);
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task DeleteUserAccount_CorrectPassword_DeletesUser_AndInvalidatesAllSessions()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var profile = host.Services.GetRequiredService<IUserProfileService>();
        var userSessions = host.Services.GetRequiredService<IUserSessionService>();
        var userLookup = host.Services.GetRequiredService<IUserLookupService>();
        var tokens = host.Services.GetRequiredService<ITokenService>();
        var keys = host.Services.GetRequiredService<IKeyVaultService>();

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("dave"));
        var secondToken = await auth.LoginAsync(host.CreateValidLoginRequest("dave"));
        var uid = userSessions.GetUidFromToken(token);

        await profile.DeleteUserAccountAsync(token, Encoding.UTF8.GetBytes("P@ssw0rd12345678"));

        var exists = await userLookup.UserExistsAsync(uid);
        Assert.IsFalse(exists);

        Assert.IsFalse(tokens.Validate(token));
        Assert.IsFalse(keys.HasUserKey(token));
        Assert.IsFalse(tokens.Validate(secondToken));
        Assert.IsFalse(keys.HasUserKey(secondToken));
        Assert.IsTrue(tokens.TryGetInvalidationReason(secondToken, out var reason));
        Assert.AreEqual(AuthSessionInvalidationReason.ProfileRemoved, reason);

        await Assert.ThrowsAsync<InvalidTokenException>(async () =>
        {
            await profile.GetUserProfileInfoAsync(token);
        });
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task InvalidRequests_Throw()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var profile = host.Services.GetRequiredService<IUserProfileService>();

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("erin"));

        await Assert.ThrowsAsync<InvalidInputException>(async () =>
        {
            await profile.UpdateUserProfileInfoAsync(new UpdateUserProfileRequest
            {
                Token = token
            });
        });

        await Assert.ThrowsAsync<InvalidInputException>(async () =>
        {
            await profile.ChangeUsernameAsync(token, "");
        });

        await Assert.ThrowsAsync<InvalidTokenException>(async () =>
        {
            await profile.GetUserProfileInfoAsync(Guid.NewGuid());
        });
    }

}
