using global::PasswordManagerLocal.Common.Tests.TestInfrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Contracts.Errors;
using PasswordManagerLocal.Common.Contracts.Requests;
using PasswordManagerLocal.Common.Tests.Fakes;
using System.Text;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class AuthServiceTests
{
    [TestMethod]
    public async Task Register_AtDemoCapacity_RejectsAnotherAccountAndKeepsExistingProfiles()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var users = host.Services.GetRequiredService<IUserRepository>();
        for (var index = 0; index < DemoLimits.AccountsPerDevice; index++)
            await auth.RegisterAsync(host.CreateValidRegistrationRequest($"demo_profile_{index}"));
        var originalIds = (await users.ListUserIdsAsync()).ToArray();

        var error = await MSTestAssert.ThrowsExactlyAsync<LimitReachedException>(() =>
            auth.RegisterAsync(host.CreateValidRegistrationRequest("demo_overflow")));

        MSTestAssert.AreEqual(DemoLimits.AccountsPerDevice, error.Limit);
        CollectionAssert.AreEquivalent(originalIds, (await users.ListUserIdsAsync()).ToArray());
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    [TestCategory("Security")]
    public async Task Register_CreatesGenesisAuthorizationAndExactLocalSequencingState()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var userSessions = host.Services.GetRequiredService<IUserSessionService>();
        var userRepository = host.Services.GetRequiredService<IUserRepository>();
        var identity = host.Services.GetRequiredService<IDeviceIdentityService>();
        var authorizations = host.Services.GetRequiredService<IUserMembershipAuthorizationRepository>();
        var controlStates = host.Services.GetRequiredService<IUserControlStateRepository>();
        var syncStates = host.Services.GetRequiredService<IUserSyncStateRepository>();

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("genesis_member"));
        var userId = userSessions.GetUidFromToken(token);
        var user = await userRepository.GetByIdAsync(userId);
        var authorization = await authorizations.GetActiveAsync(userId, identity.LocalDeviceId, identity.OriginInstanceId);
        var controlState = await controlStates.GetAsync(userId);
        var syncState = await syncStates.GetAsync(userId);

        Assert.IsNotNull(user);
        Assert.AreEqual(1L, user.MembershipEpoch);
        Assert.IsNotNull(authorization);
        Assert.IsTrue(authorization.IsGenesis);
        Assert.AreEqual(identity.OriginInstanceId, authorization.OriginInstanceId);
        CollectionAssert.AreEqual(identity.SignPublicKey, authorization.SignPublicKey);
        Assert.IsNotNull(controlState);
        Assert.AreEqual(identity.OriginInstanceId, controlState.LocalOriginInstanceId);
        Assert.AreEqual(1L, controlState.NextOriginSequence);
        Assert.AreEqual(user.KeyEpoch, controlState.AppliedKeyEpoch);
        Assert.AreEqual(1L, controlState.AppliedMembershipEpoch);
        Assert.IsNotNull(syncState);
        Assert.AreEqual(identity.OriginInstanceId, syncState.LocalOriginInstanceId);
        Assert.AreEqual(1L, syncState.NextOriginRevision);
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task Register_ThenLogin_Roundtrip_Works()
    {
        using var host = new BackendTestHost();

        var auth = (IAuthService)host.Services.GetRequiredService(typeof(IAuthService));
        var cache = (IDataCachingService)host.Services.GetRequiredService(typeof(IDataCachingService));
        var keys = (IKeyVaultService)host.Services.GetRequiredService(typeof(IKeyVaultService));
        var tokens = (ITokenService)host.Services.GetRequiredService(typeof(ITokenService));
        var identity = host.Services.GetRequiredService<IDeviceIdentityService>();

        var reg = host.CreateValidRegistrationRequest("alice");
        var token1 = await auth.RegisterAsync(reg);

        Assert.AreNotEqual(Guid.Empty, token1);
        Assert.IsTrue(tokens.Validate(token1));
        Assert.IsTrue(keys.HasUserKey(token1));
        Assert.IsTrue(cache.TryGetUserDataBundle(token1, out var ud1));
        Assert.IsNotNull(ud1);
        Assert.AreEqual("alice", ud1.GeneralUserData.Username);
        var registrationDevice = ud1.UserDevicesData.Devices.Single(device => device.Id == identity.LocalDeviceId);
        var registrationLoginDate = registrationDevice.LastLoginDate;
        Assert.IsNull(registrationDevice.PreviousLoginDate);

        var login = host.CreateValidLoginRequest("alice");
        var token2 = await auth.LoginAsync(login);

        Assert.AreNotEqual(Guid.Empty, token2);
        Assert.IsTrue(tokens.Validate(token2));
        Assert.IsTrue(keys.HasUserKey(token2));
        Assert.IsTrue(cache.TryGetUserDataBundle(token2, out var ud2));
        Assert.IsNotNull(ud2);
        Assert.AreEqual("alice", ud2.GeneralUserData.Username);
        var loginDevice = ud2.UserDevicesData.Devices.Single(device => device.Id == identity.LocalDeviceId);
        Assert.IsNotNull(loginDevice.PreviousLoginDate);
        Assert.AreEqual(registrationLoginDate, loginDevice.PreviousLoginDate.Value);
        Assert.IsTrue(loginDevice.LastLoginDate >= registrationLoginDate);

        Assert.AreNotEqual(token1, token2);
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task Login_UnknownUsernameAndWrongPassword_ShareFailureAndDoNotCreateSessionState()
    {
        var timeProvider = new LoginDelayTimeProvider();
        using var host = new BackendTestHost(timeProvider: timeProvider);

        var auth = host.Services.GetRequiredService<IAuthService>();
        var userSessions = host.Services.GetRequiredService<IUserSessionService>();
        var tokens = host.Services.GetRequiredService<ITokenService>();

        var registrationToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("failed_login"));
        var uid = userSessions.GetUidFromToken(registrationToken);
        var tokensBefore = tokens.ListTokensByUid(uid).OrderBy(token => token).ToArray();

        var request = host.CreateValidLoginRequest("failed_login");
        request.Password = Encoding.UTF8.GetBytes("WrongPassword12345678");

        var wrongPassword = await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => auth.LoginAsync(request));
        request.Username = "missing_user";
        var unknownUsername = await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => auth.LoginAsync(request));

        Assert.AreEqual("Authentication failed.", wrongPassword.Message);
        Assert.AreEqual(wrongPassword.Message, unknownUsername.Message);
        CollectionAssert.AreEqual(
            new[] { TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(250) },
            timeProvider.RequestedDelays);

        var tokensAfter = tokens.ListTokensByUid(uid).OrderBy(token => token).ToArray();
        CollectionAssert.AreEqual(tokensBefore, tokensAfter);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task Register_DuplicateUsername_ReportsUsernameUnavailable()
    {
        using var host = new BackendTestHost();

        var auth = (IAuthService)host.Services.GetRequiredService(typeof(IAuthService));

        await auth.RegisterAsync(host.CreateValidRegistrationRequest("bob"));

        var exception = await Assert.ThrowsExactlyAsync<InvalidInputException>(() =>
            auth.RegisterAsync(host.CreateValidRegistrationRequest("bob")));

        CollectionAssert.Contains(exception.Errors, RegistrationValidationErrors.UsernameUnavailable);
        CollectionAssert.DoesNotContain(exception.Errors, RegistrationValidationErrors.UsernameAvailabilityIndeterminate);
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task Register_UnrelatedRepairableInvalidProjection_IsRepairedBeforeAvailabilityDecision()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var users = host.Services.GetRequiredService<IUserRepository>();
        var userSessions = host.Services.GetRequiredService<IUserSessionService>();

        var existingToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("existing_projection_user"));
        var existingUserId = userSessions.GetUidFromToken(existingToken);
        var projection = await users.GetLoginIdentityStateAsync(existingUserId)
            ?? throw new AssertFailedException("The registered user must have a login-identity projection.");
        projection.Status = UserLoginIdentityStatus.InvalidSource;
        projection.StatusReason = "Injected stale projection for registration availability test.";
        users.UpdateLoginIdentityState(projection);

        var newToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("definitely_new_username"));

        Assert.AreNotEqual(Guid.Empty, newToken);
        var repairedProjection = await users.GetLoginIdentityStateAsync(existingUserId);
        Assert.IsNotNull(repairedProjection);
        Assert.AreEqual(UserLoginIdentityStatus.Active, repairedProjection.Status);
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task Register_UnrelatedUnrepairableProjection_ReportsAvailabilityIndeterminate_NotTaken()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var users = host.Services.GetRequiredService<IUserRepository>();
        var userSessions = host.Services.GetRequiredService<IUserSessionService>();

        var existingToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("broken_projection_user"));
        var existingUserId = userSessions.GetUidFromToken(existingToken);
        var existingUser = await users.GetByIdAsync(existingUserId)
            ?? throw new AssertFailedException("The registered user must exist.");
        existingUser.UsernameHash = [];
        users.Update(existingUser);

        var projection = await users.GetLoginIdentityStateAsync(existingUserId)
            ?? throw new AssertFailedException("The registered user must have a login-identity projection.");
        projection.Status = UserLoginIdentityStatus.InvalidSource;
        projection.StatusReason = "Injected unrepairable projection for registration availability test.";
        users.UpdateLoginIdentityState(projection);

        var exception = await Assert.ThrowsExactlyAsync<InvalidInputException>(() =>
            auth.RegisterAsync(host.CreateValidRegistrationRequest("another_new_username")));

        CollectionAssert.Contains(exception.Errors, RegistrationValidationErrors.UsernameAvailabilityIndeterminate);
        CollectionAssert.DoesNotContain(exception.Errors, RegistrationValidationErrors.UsernameUnavailable);
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public void Logout_InvalidToken_Throws()
    {
        using var host = new BackendTestHost();

        var auth = (IAuthService)host.Services.GetRequiredService(typeof(IAuthService));

        Assert.Throws<InvalidTokenException>(() =>
        {
            auth.Logout(Guid.NewGuid());
        });
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task Logout_ValidToken_InvalidatesEverything()
    {
        using var host = new BackendTestHost();

        var auth = (IAuthService)host.Services.GetRequiredService(typeof(IAuthService));
        var cache = (IDataCachingService)host.Services.GetRequiredService(typeof(IDataCachingService));
        var keys = (IKeyVaultService)host.Services.GetRequiredService(typeof(IKeyVaultService));
        var tokens = (ITokenService)host.Services.GetRequiredService(typeof(ITokenService));

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("charlie"));

        Assert.IsTrue(tokens.Validate(token));
        Assert.IsTrue(keys.HasUserKey(token));
        Assert.IsTrue(cache.TryGetUserDataBundle(token, out var cachedBundle));
        using var cached = cachedBundle;

        auth.Logout(token);

        Assert.IsFalse(tokens.Validate(token));
        Assert.IsFalse(keys.HasUserKey(token));
        Assert.IsFalse(cache.TryGetUserDataBundle(token, out _));
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task ChangeMasterPassword_ValidRequest_Works()
    {
        using var host = new BackendTestHost();

        var auth = (IAuthService)host.Services.GetRequiredService(typeof(IAuthService));

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("dave"));

        var newPassword = Encoding.UTF8.GetBytes("N3wP@ssw0rd_123456");

        var request = new MasterPasswordChangeRequest
        {
            Token = token,
            Password = Encoding.UTF8.GetBytes("P@ssw0rd12345678"),
            NewPassword = newPassword
        };

        await auth.ChangeMasterPasswordAsync(request);

        var userLookup = host.Services.GetRequiredService<IUserLookupService>();
        var changedUser = await userLookup.GetUserByUsernameAsync(Encoding.UTF8.GetBytes("dave"));
        var merge = host.Services.GetRequiredService<IUserSnapshotMergeCoordinator>() as FakeUserSnapshotMergeCoordinator;
        var controlWriter = host.Services.GetRequiredService<IUserControlOperationWriterService>() as FakeUserControlOperationWriterService;
        var queueWriter = host.Services.GetRequiredService<ISyncQueueWriterService>() as FakeSyncQueueWriterService;
        Assert.IsNotNull(changedUser);
        Assert.AreEqual(2L, changedUser.KeyEpoch);
        Assert.AreEqual(1, merge?.Calls);
        Assert.AreEqual(1, controlWriter?.Calls);
        Assert.HasCount(1, queueWriter?.EnqueuedItems ?? []);

        var login = new LoginRequest
        {
            Username = "dave",
            Password = newPassword,
            RememberMe = false
        };

        var newToken = await auth.LoginAsync(login);

        Assert.AreNotEqual(Guid.Empty, newToken);
        Assert.AreNotEqual(token, newToken);
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task ChangeMasterPassword_InvalidatesOtherSessions()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var tokens = host.Services.GetRequiredService<ITokenService>();
        var keys = host.Services.GetRequiredService<IKeyVaultService>();
        var cache = host.Services.GetRequiredService<IDataCachingService>();

        var currentToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("multi_session"));
        var otherToken = await auth.LoginAsync(host.CreateValidLoginRequest("multi_session"));

        await auth.ChangeMasterPasswordAsync(new MasterPasswordChangeRequest
        {
            Token = currentToken,
            Password = Encoding.UTF8.GetBytes("P@ssw0rd12345678"),
            NewPassword = Encoding.UTF8.GetBytes("N3wP@ssw0rd_123456")
        });

        Assert.IsTrue(tokens.Validate(currentToken));
        Assert.IsTrue(keys.HasUserKey(currentToken));
        Assert.IsFalse(tokens.Validate(otherToken));
        Assert.IsFalse(keys.HasUserKey(otherToken));
        Assert.IsFalse(cache.TryGetUserDataBundle(otherToken, out _));
        Assert.IsTrue(tokens.TryGetInvalidationReason(otherToken, out var reason));
        Assert.AreEqual(AuthSessionInvalidationReason.ProfilePasswordChanged, reason);
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    [TestCategory("Security")]
    public async Task ChangeMasterPassword_CurrentEpochQuarantine_BlocksBeforeRotation()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var userLookup = host.Services.GetRequiredService<IUserLookupService>();
        var snapshots = host.Services.GetRequiredService<IUserSyncSnapshotRepository>() as FakeUserSyncSnapshotRepository;
        var controlWriter = host.Services.GetRequiredService<IUserControlOperationWriterService>() as FakeUserControlOperationWriterService;
        var tokens = host.Services.GetRequiredService<ITokenService>();
        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("quarantined_rotation"));
        var user = await userLookup.GetUserByUsernameAsync(Encoding.UTF8.GetBytes("quarantined_rotation"));
        Assert.IsNotNull(user);
        Assert.IsNotNull(snapshots);
        await snapshots.AddAsync(new UserSyncSnapshot
        {
            UserId = user.UId,
            OriginDeviceId = Guid.NewGuid(),
            OriginInstanceId = Guid.NewGuid(),
            OriginRevision = 1,
            UserKeyEpoch = user.KeyEpoch,
            MembershipEpoch = user.MembershipEpoch,
            SnapshotHash = new byte[32],
            OriginSignPublicKey = new byte[32],
            OriginSignature = new byte[64],
            EnvelopePayload = [0x01],
            CreatedAtUtc = DateTimeOffset.UtcNow,
            ReceivedAtUtc = DateTimeOffset.UtcNow,
            Status = UserSyncSnapshotStatus.IsolatedFork
        });

        await Assert.ThrowsAsync<InvalidOperationException>(() => auth.ChangeMasterPasswordAsync(new MasterPasswordChangeRequest
        {
            Token = token,
            Password = Encoding.UTF8.GetBytes("P@ssw0rd12345678"),
            NewPassword = Encoding.UTF8.GetBytes("N3wP@ssw0rd_123456")
        }));

        var unchanged = await userLookup.GetUserByUsernameAsync(Encoding.UTF8.GetBytes("quarantined_rotation"));
        Assert.IsNotNull(unchanged);
        Assert.AreEqual(1L, unchanged.KeyEpoch);
        Assert.AreEqual(0, controlWriter?.Calls);
        Assert.IsTrue(tokens.Validate(token));
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    [TestCategory("Security")]
    public async Task ChangeMasterPassword_RememberMeEnabled_RewritesSavedKeyForNewEpoch()
    {
        using var host = new BackendTestHost();
        var auth = host.Services.GetRequiredService<IAuthService>();
        var userLookup = host.Services.GetRequiredService<IUserLookupService>();
        var registration = host.CreateValidRegistrationRequest("remembered_rotation");
        registration.RememberMe = true;
        var token = await auth.RegisterAsync(registration);
        var before = await userLookup.GetUserByUsernameAsync(Encoding.UTF8.GetBytes("remembered_rotation"));
        Assert.IsNotNull(before);
        Assert.IsNotNull(before.SavedKey);
        var oldSavedKey = before.SavedKey.ToArray();

        await auth.ChangeMasterPasswordAsync(new MasterPasswordChangeRequest
        {
            Token = token,
            Password = Encoding.UTF8.GetBytes("P@ssw0rd12345678"),
            NewPassword = Encoding.UTF8.GetBytes("N3wP@ssw0rd_123456")
        });

        var after = await userLookup.GetUserByUsernameAsync(Encoding.UTF8.GetBytes("remembered_rotation"));
        Assert.IsNotNull(after);
        Assert.IsNotNull(after.SavedKey);
        Assert.AreEqual(2L, after.KeyEpoch);
        Assert.IsFalse(oldSavedKey.SequenceEqual(after.SavedKey));
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task ChangeMasterPassword_WrongCurrentPassword_Throws()
    {
        using var host = new BackendTestHost();

        var auth = (IAuthService)host.Services.GetRequiredService(typeof(IAuthService));

        var token = await auth.RegisterAsync(host.CreateValidRegistrationRequest("eve"));

        var request = new MasterPasswordChangeRequest
        {
            Token = token,
            Password = Encoding.UTF8.GetBytes("WRONG_PASSWORD"),
            NewPassword = Encoding.UTF8.GetBytes("AnotherValidPassword123")
        };

        await Assert.ThrowsAsync<InvalidInputException>(async () =>
        {
            await auth.ChangeMasterPasswordAsync(request);
        });
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task Register_RememberMeEnabled_SavesKey()
    {
        using var host = new BackendTestHost();

        var auth = (IAuthService)host.Services.GetRequiredService(typeof(IAuthService));
        var userLookup = host.Services.GetRequiredService<IUserLookupService>();

        var reg = host.CreateValidRegistrationRequest("remember_me_user");
        reg.RememberMe = true;

        await auth.RegisterAsync(reg);

        var user = await userLookup.GetUserByUsernameAsync(Encoding.UTF8.GetBytes("remember_me_user"));
        Assert.IsNotNull(user);
        Assert.IsNotNull(user.SavedKey);
        Assert.IsNotEmpty(user.SavedKey);
    }

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task RenewSession_MigratesKeyAndCache_AndRevokesOldToken()
    {
        using var host = new BackendTestHost();

        var auth = host.Services.GetRequiredService<IAuthService>();
        var tokens = host.Services.GetRequiredService<ITokenService>();
        var keys = host.Services.GetRequiredService<IKeyVaultService>();
        var cache = host.Services.GetRequiredService<IDataCachingService>();
        var oldToken = await auth.RegisterAsync(host.CreateValidRegistrationRequest("renew_user"));
        Assert.IsTrue(cache.TryGetUserDataBundle(oldToken, out var oldUserData));

        var newToken = await auth.RenewSessionAsync(oldToken);

        Assert.AreNotEqual(oldToken, newToken);
        Assert.IsFalse(tokens.Validate(oldToken));
        Assert.IsFalse(keys.HasUserKey(oldToken));
        Assert.IsFalse(cache.TryGetUserDataBundle(oldToken, out _));
        Assert.IsTrue(tokens.TryGetInvalidationReason(oldToken, out var oldReason));
        Assert.AreEqual(AuthSessionInvalidationReason.LoggedOut, oldReason);
        Assert.IsTrue(tokens.Validate(newToken));
        Assert.IsTrue(keys.HasUserKey(newToken));
        Assert.IsTrue(cache.TryGetUserDataBundle(newToken, out var newUserData));
        Assert.AreNotSame(oldUserData, newUserData);
        CollectionAssert.AreEqual(oldUserData!.CanonicalGeneration!, newUserData!.CanonicalGeneration!);
        oldUserData.Dispose();
        newUserData.Dispose();
        Assert.IsTrue(auth.GetSessionStatus(newToken).IsAuthenticated);
        Assert.IsFalse(auth.GetSessionStatus(oldToken).IsAuthenticated);
    }

    private sealed class LoginDelayTimeProvider : TimeProvider
    {
        public List<TimeSpan> RequestedDelays { get; } = [];

        public override long GetTimestamp() => 0;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            RequestedDelays.Add(dueTime);
            return base.CreateTimer(callback, state, TimeSpan.Zero, period);
        }
    }

}
