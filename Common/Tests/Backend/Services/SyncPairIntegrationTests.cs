using Google.Protobuf;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Repositories;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Sync.Tcp;
using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Internal.Serialization;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Sync.Snapshots;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PasswordManagerLocal.Common.Tests.TestInfrastructure.Sync;
using PasswordManagerLocal.Common.Contracts.Requests.Accounts;
using PasswordManagerLocal.Common.Contracts.Requests.Colors;
using PasswordManagerLocal.Common.Contracts.Requests.Passwords;
using PasswordManagerLocal.Common.Contracts.Requests.Tags;
using static PasswordManagerLocal.Common.Tests.TestInfrastructure.Sync.SyncScenarioAssertions;
using static PasswordManagerLocal.Common.Tests.TestInfrastructure.Sync.SyncScenarioDriver;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
[DoNotParallelize]
public sealed class SyncPairIntegrationTests
{
    public TestContext TestContext { get; set; } = null!;

    private SyncScenarioDriver? _sync;

    private SyncScenarioDriver Sync => _sync ??= new(TestContext);

    [TestMethod]
    [Timeout(TestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("EndToEnd")]
    public async Task PostEnrollmentSyncBeforeFirstTargetLogin_BothDevicesCanAuthenticate()
    {
        await using var source = await ProductionSyncTestHost.CreateAsync();
        await using var target = await ProductionSyncTestHost.CreateAsync();
        source.ConnectTo(target);
        target.ConnectTo(source);

        var username = $"syncfirstlogin{Guid.NewGuid().ToString("N")[..12]}";
        var sourceToken = await source.Endpoints.RegisterAsync(source.CreateRegistrationRequest(username));
        await source.EnableSyncAsync(sourceToken);

        var enrollmentCode = await Sync.RunStepAsync(
            "target enrollment listener startup before realistic post-enrollment synchronization",
            ct => target.Endpoints.StartDeviceEnrollmentAsync(ct));
        await Sync.RunStepAsync(
            "production enrollment before either device reauthenticates",
            ct => source.Endpoints.AddDeviceByCodeAsync(sourceToken, enrollmentCode.Code, ct));

        Assert.IsNotNull(
            await target.GetOnlyCanonicalCheckpointAsync(),
            "The imported account must be covered by a local signed checkpoint before automatic synchronization starts.");
        Assert.AreEqual(
            UserLoginIdentityStatus.Active,
            (await target.GetOnlyLoginIdentityAsync()).Status);

        await target.ActivateImportedSynchronizationAsync();
        var preLoginPair = new EnrolledSyncPair(source, target, sourceToken, Guid.Empty);
        var sourceSnapshotInventoryCalls = source.Transport.SnapshotInventoryExchangeCalls;
        var targetSnapshotInventoryCalls = target.Transport.SnapshotInventoryExchangeCalls;
        await Sync.SynchronizeUntilAsync(
            preLoginPair,
            "automatic-style post-enrollment synchronization before first target login",
            async () =>
                source.Transport.SnapshotInventoryExchangeCalls > sourceSnapshotInventoryCalls &&
                target.Transport.SnapshotInventoryExchangeCalls > targetSnapshotInventoryCalls &&
                !await source.HasPendingForAsync(target.Identity.LocalDeviceId) &&
                !await target.HasPendingForAsync(source.Identity.LocalDeviceId));

        Assert.AreEqual(
            UserLoginIdentityStatus.Active,
            (await target.GetOnlyLoginIdentityAsync()).Status,
            "Post-enrollment synchronization must not invalidate the imported username projection.");

        await source.Endpoints.LogoutAsync(sourceToken);
        var sourceReloginToken = await Sync.RunStepAsync(
            "original device login after enrollment and post-enrollment synchronization",
            ct => source.Endpoints.LoginAsync(source.CreateLoginRequest(username), ct));
        var targetFirstLoginToken = await Sync.RunStepAsync(
            "new device first login after post-enrollment synchronization",
            ct => target.Endpoints.LoginAsync(target.CreateLoginRequest(username), ct));

        Assert.AreEqual(username, (await source.Endpoints.GetUserProfileInfoAsync(sourceReloginToken)).Username);
        Assert.AreEqual(username, (await target.Endpoints.GetUserProfileInfoAsync(targetFirstLoginToken)).Username);

        await source.Endpoints.LogoutAsync(sourceReloginToken);
        await target.Endpoints.LogoutAsync(targetFirstLoginToken);
        Assert.AreNotEqual(
            Guid.Empty,
            await source.Endpoints.LoginAsync(source.CreateLoginRequest(username)));
        Assert.AreNotEqual(
            Guid.Empty,
            await target.Endpoints.LoginAsync(target.CreateLoginRequest(username)));
    }

    [TestMethod]
    [Timeout(TestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("EndToEnd")]
    public async Task RegularSyncBetweenTwoProductionBackends_TransfersAndMergesCompleteUserData()
    {
        await using var pair = await Sync.CreateEnrolledPairAsync();
        var expectedSecret = Encoding.UTF8.GetBytes("regular-sync-secret");
        var deltaSendsBeforeArrangement = pair.Source.Transport.DeltaSendCalls;

        await pair.Source.Endpoints.AddPasswordTagAsync(pair.SourceToken, new NewPasswordTagRequest
        {
            Name = "Regular sync tag",
            Color = "#FF123456"
        });
        await pair.Source.Endpoints.AddCustomUserColorsAsync(pair.SourceToken,
        [
            new NewCustomUserColorRequest
            {
                ColorName = "Regular sync color",
                ColorCode = "#FF654321"
            }
        ]);

        var sourceData = await pair.Source.Endpoints.GetSavedPasswordsAsync(pair.SourceToken);
        var sourceTag = sourceData.Tags.Single(tag => tag.Name == "Regular sync tag");
        var sourceColor = sourceData.CustomColors.Single(color => color.ColorName == "Regular sync color");

        await pair.Source.Endpoints.AddNewPasswordAsync(pair.SourceToken, new NewPasswordRequest
        {
            Name = "Regular sync password",
            Description = "Transferred through the ordinary synchronization pipeline.",
            Color = sourceColor.ColorCode,
            Password = expectedSecret,
            TagIds = [sourceTag.Id]
        });
        await pair.Source.Endpoints.UpdateUserProfileInfoAsync(new UpdateUserProfileRequest
        {
            Token = pair.SourceToken,
            NewEamil = "regular-sync-updated@example.com",
            newFirstName = "Updated",
            NewLastName = "ThroughSync"
        });

        Assert.AreEqual(
            deltaSendsBeforeArrangement,
            pair.Source.Transport.DeltaSendCalls,
            "Test data arrangement unexpectedly started regular synchronization before the explicit sync step.");

        await Sync.SynchronizeOneWayUntilAsync(
            pair.Source,
            pair.Target,
            "target receives the complete ordinary user-data update",
            async () =>
            {
                var targetData = await pair.Target.Endpoints.GetSavedPasswordsAsync(pair.TargetToken);
                var targetProfile = await pair.Target.Endpoints.GetUserProfileInfoAsync(pair.TargetToken);
                return targetData.Passwords.Any(password => password.Name == "Regular sync password") &&
                       targetData.Tags.Any(tag => tag.Name == "Regular sync tag") &&
                       targetData.CustomColors.Any(color => color.ColorName == "Regular sync color") &&
                       targetProfile.Email == "regular-sync-updated@example.com" &&
                       targetProfile.FirstName == "Updated" &&
                       targetProfile.LastName == "ThroughSync";
            });

        var imported = await pair.Target.Endpoints.GetSavedPasswordsAsync(pair.TargetToken);
        var importedPassword = imported.Passwords.Single(password => password.Name == "Regular sync password");
        var importedTag = imported.Tags.Single(tag => tag.Name == "Regular sync tag");
        var importedColor = imported.CustomColors.Single(color => color.ColorName == "Regular sync color");

        Assert.AreEqual(sourceTag.Id, importedTag.Id);
        Assert.AreEqual(sourceColor.Id, importedColor.Id);
        Assert.AreEqual(sourceColor.ColorCode, importedPassword.Color);
        CollectionAssert.AreEqual(new[] { sourceTag.Id }, importedPassword.TagIds.ToArray());
        CollectionAssert.AreEqual(
            expectedSecret,
            await pair.Target.Endpoints.GetUnsecurePasswordAsync(pair.TargetToken, importedPassword.Id));

        Assert.IsFalse(
            await pair.Source.HasPendingForAsync(pair.Target.Identity.LocalDeviceId),
            "The source queue was not acknowledged after the completed synchronization session.");
        Assert.IsTrue(pair.Source.Transport.DeltaSendCalls > 0);
        Assert.IsTrue(pair.Source.Transport.SnapshotInventoryExchangeCalls > 0);
    }

    [TestMethod]
    [Timeout(TestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("EndToEnd")]
    public async Task ConcurrentChangesOnBothDevices_ConvergeAfterBidirectionalRegularSync()
    {
        await using var pair = await Sync.CreateEnrolledPairAsync();
        var sourceSecret = Encoding.UTF8.GetBytes("source-side-secret");
        var targetSecret = Encoding.UTF8.GetBytes("target-side-secret");

        await pair.Source.Endpoints.AddNewPasswordAsync(pair.SourceToken, new NewPasswordRequest
        {
            Name = "Source concurrent password",
            Description = "Created on the original device.",
            Color = "#FF102030",
            Password = sourceSecret,
            TagIds = []
        });
        await pair.Target.Endpoints.AddNewPasswordAsync(pair.TargetToken, new NewPasswordRequest
        {
            Name = "Target concurrent password",
            Description = "Created on the enrolled device.",
            Color = "#FF304050",
            Password = targetSecret,
            TagIds = []
        });

        await Sync.SynchronizeUntilAsync(
            pair,
            "both devices converge after concurrent ordinary changes",
            async () =>
            {
                var sourceData = await pair.Source.Endpoints.GetSavedPasswordsAsync(pair.SourceToken);
                var targetData = await pair.Target.Endpoints.GetSavedPasswordsAsync(pair.TargetToken);
                var requiredNames = new[] { "Source concurrent password", "Target concurrent password" };
                return requiredNames.All(name => sourceData.Passwords.Any(password => password.Name == name)) &&
                       requiredNames.All(name => targetData.Passwords.Any(password => password.Name == name));
            });

        var convergedSource = await pair.Source.Endpoints.GetSavedPasswordsAsync(pair.SourceToken);
        var convergedTarget = await pair.Target.Endpoints.GetSavedPasswordsAsync(pair.TargetToken);
        Assert.AreEqual(2, convergedSource.Passwords.Count);
        Assert.AreEqual(2, convergedTarget.Passwords.Count);

        var sourcePasswordOnTarget = convergedTarget.Passwords.Single(password => password.Name == "Source concurrent password");
        var targetPasswordOnSource = convergedSource.Passwords.Single(password => password.Name == "Target concurrent password");
        CollectionAssert.AreEqual(
            sourceSecret,
            await pair.Target.Endpoints.GetUnsecurePasswordAsync(pair.TargetToken, sourcePasswordOnTarget.Id));
        CollectionAssert.AreEqual(
            targetSecret,
            await pair.Source.Endpoints.GetUnsecurePasswordAsync(pair.SourceToken, targetPasswordOnSource.Id));

        await Sync.SynchronizeUntilAsync(
            pair,
            "both regular-sync queues become idle after convergence",
            async () =>
                !await pair.Source.HasPendingForAsync(pair.Target.Identity.LocalDeviceId) &&
                !await pair.Target.HasPendingForAsync(pair.Source.Identity.LocalDeviceId));
    }

    [TestMethod]
    [Timeout(TestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("EndToEnd")]
    public async Task FailedRegularSync_KeepsDurableQueueAndRetryTransfersTheChange()
    {
        await using var pair = await Sync.CreateEnrolledPairAsync();
        await pair.Source.Endpoints.AddNewPasswordAsync(pair.SourceToken, new NewPasswordRequest
        {
            Name = "Retry after transport failure",
            Description = "The first regular sync send is intentionally rejected.",
            Color = "#FF506070",
            Password = Encoding.UTF8.GetBytes("retry-secret"),
            TagIds = []
        });

        var initialSendCalls = pair.Source.Transport.DeltaSendCalls;
        pair.Source.Transport.FailNextDeltaSend = true;
        await Sync.StartSyncAsync(pair.Source, pair.Target, "regular synchronization with simulated transport failure");

        Assert.IsTrue(
            pair.Source.Transport.DeltaSendCalls > initialSendCalls,
            "The simulated failed send was not attempted before the worker became idle.");
        Assert.IsTrue(await pair.Source.HasPendingForAsync(pair.Target.Identity.LocalDeviceId));
        Assert.IsFalse((await pair.Target.Endpoints.GetSavedPasswordsAsync(pair.TargetToken))
            .Passwords.Any(password => password.Name == "Retry after transport failure"));

        await Sync.SynchronizeOneWayUntilAsync(
            pair.Source,
            pair.Target,
            "the retry transfers and acknowledges the retained change",
            async () =>
                (await pair.Target.Endpoints.GetSavedPasswordsAsync(pair.TargetToken))
                    .Passwords.Any(password => password.Name == "Retry after transport failure") &&
                !await pair.Source.HasPendingForAsync(pair.Target.Identity.LocalDeviceId));

        Assert.IsTrue(pair.Source.Transport.DeltaSendCalls >= initialSendCalls + 2);
    }

    [TestMethod]
    [Timeout(TestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("EndToEnd")]
    public async Task PasswordDeletion_PropagatesAndDoesNotResurrectAfterRoundTripSync()
    {
        await using var pair = await Sync.CreateEnrolledPairAsync();
        await pair.Source.Endpoints.AddNewPasswordAsync(pair.SourceToken, new NewPasswordRequest
        {
            Name = "Regular sync tombstone password",
            Description = "Created before testing deletion propagation.",
            Color = "#FF8090A0",
            Password = Encoding.UTF8.GetBytes("deleted-secret"),
            TagIds = []
        });

        await Sync.SynchronizeOneWayUntilAsync(
            pair.Source,
            pair.Target,
            "target receives the password that will be deleted",
            async () => (await pair.Target.Endpoints.GetSavedPasswordsAsync(pair.TargetToken))
                .Passwords.Any(password => password.Name == "Regular sync tombstone password"));

        var targetPassword = (await pair.Target.Endpoints.GetSavedPasswordsAsync(pair.TargetToken))
            .Passwords.Single(password => password.Name == "Regular sync tombstone password");
        await pair.Target.Endpoints.RemovePasswordsAsync(pair.TargetToken, [targetPassword.Id]);

        await Sync.SynchronizeUntilAsync(
            pair,
            "the deletion tombstone removes the password from both devices",
            async () =>
                !(await pair.Source.Endpoints.GetSavedPasswordsAsync(pair.SourceToken))
                    .Passwords.Any(password => password.Id == targetPassword.Id) &&
                !(await pair.Target.Endpoints.GetSavedPasswordsAsync(pair.TargetToken))
                    .Passwords.Any(password => password.Id == targetPassword.Id));

        await Task.WhenAll(
            Sync.StartSyncAsync(pair.Source, pair.Target, "post-deletion source-to-target round trip"),
            Sync.StartSyncAsync(pair.Target, pair.Source, "post-deletion target-to-source round trip"));

        Assert.IsFalse((await pair.Source.Endpoints.GetSavedPasswordsAsync(pair.SourceToken))
            .Passwords.Any(password => password.Id == targetPassword.Id));
        Assert.IsFalse((await pair.Target.Endpoints.GetSavedPasswordsAsync(pair.TargetToken))
            .Passwords.Any(password => password.Id == targetPassword.Id));
    }

    [TestMethod]
    [Timeout(TestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("EndToEnd")]
    public async Task SnapshotAntiEntropy_RecoversChangeWhenOrdinaryQueueItemIsMissing()
    {
        await using var pair = await Sync.CreateEnrolledPairAsync();
        await pair.Source.Endpoints.AddNewPasswordAsync(pair.SourceToken, new NewPasswordRequest
        {
            Name = "Recovered by anti-entropy",
            Description = "The ordinary target queue entry is removed before synchronization.",
            Color = "#FF708090",
            Password = Encoding.UTF8.GetBytes("anti-entropy-secret"),
            TagIds = []
        });

        await pair.Source.PublishCurrentUserSnapshotAsync();
        var removed = await pair.Source.DeletePendingForAsync(pair.Target.Identity.LocalDeviceId);
        Assert.IsTrue(removed > 0, "The source change did not create a target queue item to remove.");
        Assert.IsFalse(await pair.Source.HasPendingForAsync(pair.Target.Identity.LocalDeviceId));
        var inventoryCallsBefore = pair.Source.Transport.SnapshotInventoryExchangeCalls;

        await Sync.SynchronizeOneWayUntilAsync(
            pair.Source,
            pair.Target,
            "anti-entropy relays the missing snapshot",
            async () => (await pair.Target.Endpoints.GetSavedPasswordsAsync(pair.TargetToken))
                .Passwords.Any(password => password.Name == "Recovered by anti-entropy"));

        Assert.IsTrue(pair.Source.Transport.SnapshotInventoryExchangeCalls > inventoryCallsBefore);
        Assert.IsTrue(pair.Source.Transport.DeltaSendCalls > 0);
    }

    [TestMethod]
    [DataRow("ordinary")]
    [DataRow("concurrent")]
    [DataRow("deletion")]
    [Timeout(TestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task SnapshotInventory_ReturnsOnlyContentTheOriginStillNeeds(string scenario)
    {
        await using var pair = await Sync.CreateEnrolledPairAsync();
        await PauseAutomaticDeliveryAsync(pair);

        const string sourcePassword = "Change from the original device";
        const string receiverPassword = "Concurrent change from the receiver";
        if (scenario == "concurrent")
            await AddPasswordAsync(pair.Target, pair.TargetToken, receiverPassword, Encoding.UTF8.GetBytes("receiver-test-secret"));
        await AddPasswordAsync(pair.Source, pair.SourceToken, sourcePassword, Encoding.UTF8.GetBytes("origin-test-secret"));

        if (scenario == "deletion")
        {
            var initial = await DeliverDeltaAsync(pair, await BuildLatestUserDeltaAsync(pair.Source, pair.Target));
            Assert.AreEqual(UserSnapshotReceiptStateProto.UserSnapshotReceiptMergedImmediately,
                initial.UserSnapshotReceipts.Single().State);
            var item = (await pair.Source.Endpoints.GetSavedPasswordsAsync(pair.SourceToken))
                .Passwords.Single(password => password.Name == sourcePassword);
            await pair.Source.Endpoints.RemovePasswordsAsync(pair.SourceToken, [item.Id]);
        }

        var outgoing = await BuildLatestUserDeltaAsync(pair.Source, pair.Target);
        var acknowledgement = await DeliverDeltaAsync(pair, outgoing);
        Assert.AreEqual(UserSnapshotReceiptStateProto.UserSnapshotReceiptMergedImmediately,
            acknowledgement.UserSnapshotReceipts.Single().State);
        Assert.AreEqual(scenario != "deletion", await HasPasswordAsync(pair.Target, pair.TargetToken, sourcePassword));
        if (scenario != "deletion")
        {
            Assert.AreEqual(scenario == "concurrent",
                await pair.Target.HasPendingForAsync(pair.Source.Identity.LocalDeviceId));
        }

        using var scope = pair.Source.Services.CreateScope();
        var originInventoryService = scope.ServiceProvider.GetRequiredService<IUserSnapshotAntiEntropyService>();
        var inventory = await originInventoryService.BuildInventoryAsync(pair.Target.Identity.LocalDeviceId);
        var reply = await pair.Source.Transport.ExchangeUserSnapshotInventoryAsync("127.0.0.1", 26688,
            pair.Target.Identity.FingerprintHex, inventory);
        var receiverRevision = reply.Users.Single().Revisions.Single(revision =>
            Guid.Parse(revision.OriginDeviceId) == pair.Target.Identity.LocalDeviceId &&
            Guid.Parse(revision.OriginInstanceId) == pair.Target.Identity.OriginInstanceId);
        Assert.IsTrue(receiverRevision.HighestStoredRevision > 0,
            "The receiver must still advertise the exact signed publication.");
        Assert.AreEqual(scenario == "ordinary", receiverRevision.EquivalentPeerSnapshotHash.Length > 0);
        if (scenario == "ordinary")
        {
            using var receiverScope = pair.Target.Services.CreateScope();
            var receiverInventoryService = receiverScope.ServiceProvider.GetRequiredService<IUserSnapshotAntiEntropyService>();
            var (cachedInventory, reads) = await SqliteReadMeasurement.CaptureAsync(() =>
                receiverInventoryService.BuildInventoryAsync(pair.Source.Identity.LocalDeviceId));
            var cachedRevision = cachedInventory.Users.Single().Revisions.Single(revision =>
                revision.OriginDeviceId == receiverRevision.OriginDeviceId &&
                revision.OriginInstanceId == receiverRevision.OriginInstanceId);
            Assert.AreEqual(receiverRevision.EquivalentPeerSnapshotHash, cachedRevision.EquivalentPeerSnapshotHash);
            Assert.AreEqual(0L, reads.EnvelopeBytesRead);
        }

        var missing = originInventoryService.FindMissingSnapshots(inventory, reply.Users, pair.Target.Identity.LocalDeviceId);
        Assert.AreEqual(scenario != "ordinary",
            missing.Any(request => Guid.Parse(request.OriginDeviceId) == pair.Target.Identity.LocalDeviceId),
            "Concurrent changes and deletion receipts still need the receiver snapshot.");
    }

    [TestMethod]
    [Timeout(TestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task SnapshotAcknowledgedDuringInitialReadGate_IsMergedWithoutAnotherTransportDelivery()
    {
        await using var pair = await Sync.CreateEnrolledPairAsync();
        await PauseAutomaticDeliveryAsync(pair);
        Assert.IsTrue(pair.Target.OwnsPostLoginConsumer,
            "The production-composition fixture must own the deferred reconciliation consumer.");
        const string passwordName = "Deferred edit with no further transport";
        await AddPasswordAsync(pair.Source, pair.SourceToken, passwordName, Encoding.UTF8.GetBytes("deferred-sync-secret"));
        var delta = await BuildLatestUserDeltaAsync(pair.Source, pair.Target);
        var sentBefore = pair.Source.Transport.DeltaSendCalls;
        var scheduler = pair.Target.Services.GetRequiredService<UserPostLoginWorkSchedulerService>();
        var lifecycle = pair.Target.Services.GetRequiredService<IUserLifecycleCoordinator>();

        await lifecycle.ExecuteAsync(delta.SnapshotUserId, async ct =>
        {
            using var scope = pair.Target.Services.CreateScope();
            var services = scope.ServiceProvider;
            var user = await services.GetRequiredService<IUserRepository>().GetDetachedByIdAsync(delta.SnapshotUserId, ct)
                ?? throw new InvalidOperationException("The enrolled user is missing.");
            scheduler.DeferUntilInitialRead(user.UId, user.KeyEpoch, user.MembershipEpoch, pair.TargetToken);
            Assert.IsTrue(scheduler.IsInitialReadPending(user.UId));

            // The receiver commits the encrypted snapshot and acknowledges it while
            // the first-read gate still prevents its canonical merge.
            Assert.IsTrue(await pair.Source.Transport.SendDeltasAsync("127.0.0.1", 26688,
                pair.Target.Identity.FingerprintHex, [delta], ct));
            var stored = await services.GetRequiredService<IUserSyncSnapshotRepository>().GetAsync(user.UId,
                pair.Source.Identity.LocalDeviceId, pair.Source.Identity.OriginInstanceId, user.KeyEpoch, ct);
            Assert.IsNotNull(stored);
            Assert.AreEqual(delta.SnapshotOriginRevision, stored.OriginRevision);
            Assert.AreEqual(UserSyncSnapshotStatus.Pending, stored.Status);
            await pair.Source.DeletePendingForAsync(pair.Target.Identity.LocalDeviceId, ct);
            Assert.IsFalse(await pair.Source.HasPendingForAsync(pair.Target.Identity.LocalDeviceId, ct));
            pair.Source.EndpointsCache.Clear();
            pair.Target.EndpointsCache.Clear();

            // Holding lifecycle ownership prevents the background worker from racing
            // this first projection, but the endpoint releases its normal read gate.
            var initial = await pair.Target.Endpoints.GetSavedPasswordsAsync(pair.TargetToken, ct);
            Assert.IsFalse(initial.Passwords.Any(password => password.Name == passwordName));
            Assert.IsFalse(scheduler.IsInitialReadPending(user.UId));
        });

        await Sync.RunStepAsync("deferred consumer merges an acknowledged snapshot without another delivery", async ct =>
        {
            while (!(await pair.Target.Endpoints.GetSavedPasswordsAsync(pair.TargetToken, ct)).Passwords
                       .Any(password => password.Name == passwordName))
                await Task.Delay(10, ct);
        });
        Assert.AreEqual(sentBefore + 1, pair.Source.Transport.DeltaSendCalls,
            "The consumer must finish already stored work without requiring the sender to retransmit.");
        using var verification = pair.Target.Services.CreateScope();
        var knowledge = await verification.ServiceProvider.GetRequiredService<IUserRevisionKnowledgeRepository>()
            .GetAsync(delta.SnapshotUserId, pair.Source.Identity.LocalDeviceId,
                pair.Source.Identity.OriginInstanceId, 1);
        Assert.IsNotNull(knowledge);
        Assert.IsTrue(knowledge.HighestMergedRevision >= delta.SnapshotOriginRevision);
    }

    [TestMethod]
    [Timeout(TestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task ReusedOutgoingBuilder_DoesNotReusePublicationStateFromBeforeOtherScopeCommits()
    {
        await using var pair = await Sync.CreateEnrolledPairAsync();
        await PauseAutomaticDeliveryAsync(pair);
        using var retainedScope = pair.Source.Services.CreateScope();
        var services = retainedScope.ServiceProvider;
        var userId = (await services.GetRequiredService<IUserRepository>().ListUserIdsAsync()).Single();
        var peer = await services.GetRequiredService<IDeviceRepository>()
            .GetByIdWithUserDevicesAsync(pair.Target.Identity.LocalDeviceId)
            ?? throw new InvalidOperationException("The enrolled target is missing.");
        var builder = services.GetRequiredService<IOutgoingDeltaBuilderService>();
        var item = new SyncItem { ModelId = userId, ModelType = SyncModelType.User, ChangeType = SyncChangeType.Updated };
        var first = await builder.BuildAsync(item, peer);

        // Two independent commits/publications make stale sequence reuse observable
        // without depending on timestamp resolution or thread scheduling.
        await AddPasswordAsync(pair.Source, pair.SourceToken, "Independent publication 1", Encoding.UTF8.GetBytes("source-one-secret"));
        await BuildLatestUserDeltaAsync(pair.Source, pair.Target);
        await AddPasswordAsync(pair.Source, pair.SourceToken, "Independent publication 2", Encoding.UTF8.GetBytes("source-two-secret"));
        await BuildLatestUserDeltaAsync(pair.Source, pair.Target);
        long committedRevision;
        byte[] committedHash;
        using (var fresh = pair.Source.Services.CreateScope())
        {
            var publication = await fresh.ServiceProvider.GetRequiredService<IUserSnapshotPublisherService>().GetLatestAsync(userId, 1)
                ?? throw new InvalidOperationException("The current publication is missing.");
            committedRevision = publication.OriginRevision;
            committedHash = publication.SnapshotHash.ToArray();
        }
        Assert.IsTrue(committedRevision >= first.SnapshotOriginRevision + 2);

        var second = await builder.BuildAsync(item, peer);
        Assert.AreEqual(committedRevision, second.SnapshotOriginRevision,
            "A reused transport builder must reuse the latest committed immutable publication, not an old origin sequence.");
        CollectionAssert.AreEqual(committedHash, second.SnapshotHash);
        using var receivingScope = pair.Target.Services.CreateScope();
        await receivingScope.ServiceProvider.GetRequiredService<IIncomingDeltaApplierService>().ApplyAsync(second);
        Assert.IsTrue(await HasPasswordAsync(pair.Target, pair.TargetToken, "Independent publication 1"));
        Assert.IsTrue(await HasPasswordAsync(pair.Target, pair.TargetToken, "Independent publication 2"));
    }

    [TestMethod]
    [Timeout(TestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task ReusedIncomingApplier_PreservesLocalCommitBetweenTwoRemoteDeltas()
    {
        await using var pair = await Sync.CreateEnrolledPairAsync();
        await PauseAutomaticDeliveryAsync(pair);
        using var retainedScope = pair.Target.Services.CreateScope();
        var services = retainedScope.ServiceProvider;
        var userId = (await services.GetRequiredService<IUserRepository>().ListUserIdsAsync()).Single();
        // Read an older generation in the outer transport scope before applying deltas.
        Assert.IsNotNull(await services.GetRequiredService<IUserRepository>().GetByIdWithRelationsAsync(userId));
        var applier = services.GetRequiredService<IIncomingDeltaApplierService>();
        await AddPasswordAsync(pair.Source, pair.SourceToken, "First remote edit", Encoding.UTF8.GetBytes("remote-one-secret"));
        await applier.ApplyAsync(await BuildLatestUserDeltaAsync(pair.Source, pair.Target));
        Assert.IsTrue(await HasPasswordAsync(pair.Target, pair.TargetToken, "First remote edit"));

        await AddPasswordAsync(pair.Target, pair.TargetToken, "Local edit between receives", Encoding.UTF8.GetBytes("target-local-secret"));
        await AddPasswordAsync(pair.Source, pair.SourceToken, "Second remote edit", Encoding.UTF8.GetBytes("remote-two-secret"));
        Assert.IsFalse(await HasPasswordAsync(pair.Source, pair.SourceToken, "Local edit between receives"),
            "The second remote snapshot must not already contain the local edit this regression protects.");
        var result = await applier.ApplyAsync(await BuildLatestUserDeltaAsync(pair.Source, pair.Target));

        Assert.IsNotNull(result.UserSnapshotReceipt);
        Assert.AreEqual(UserSnapshotReceiptState.MergedImmediately, result.UserSnapshotReceipt.State);
        Assert.IsTrue(await HasPasswordAsync(pair.Target, pair.TargetToken, "First remote edit"));
        Assert.IsTrue(await HasPasswordAsync(pair.Target, pair.TargetToken, "Second remote edit"));
        Assert.IsTrue(await HasPasswordAsync(pair.Target, pair.TargetToken, "Local edit between receives"),
            "Merging through a reused transport service must start from the current committed local generation.");
    }

    [TestMethod]
    [Timeout(TestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task SyncHello_BindsClaimedIdentityToConnectedCertificate()
    {
        await using var pair = await Sync.CreateEnrolledPairAsync();
        await PauseAutomaticDeliveryAsync(pair);
        pair.Target.Presence.InvalidateAll("Start the test without prior authenticated presence.");

        var penaltyCountBefore = pair.Target.PeerPenaltyAttempts.Count;
        var genuine = CreateHelloRequest(pair.Source.Identity);
        var unaffiliatedFingerprint = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");
        var unaffiliated = await pair.Target.ProtocolHandler.HelloAsync(genuine,
            new PeerConnectionContext { ClientCertificateFingerprint = unaffiliatedFingerprint }, CancellationToken.None);
        Assert.IsFalse(unaffiliated.Ok);
        Assert.AreEqual(penaltyCountBefore, pair.Target.PeerPenaltyAttempts.Count);
        Assert.IsFalse(pair.Target.IsOnline(pair.Source));

        var wrongSigningKey = genuine.Clone();
        wrongSigningKey.SignPub = ByteString.CopyFrom(pair.Target.Identity.SignPublicKey);
        var wrongDeviceId = genuine.Clone();
        wrongDeviceId.DeviceId = pair.Target.Identity.DeviceIdHex;
        foreach (var request in new[] { wrongSigningKey, wrongDeviceId })
        {
            var rejected = await pair.Target.ProtocolHandler.HelloAsync(request,
                new PeerConnectionContext { ClientCertificateFingerprint = pair.Source.Identity.FingerprintHex },
                CancellationToken.None);
            Assert.IsFalse(rejected.Ok);
        }

        CollectionAssert.AreEqual(
            new[] { pair.Source.Identity.LocalDeviceId, pair.Source.Identity.LocalDeviceId },
            pair.Target.PeerPenaltyAttempts.Skip(penaltyCountBefore).Select(attempt => attempt.PeerId).ToArray());
        Assert.IsFalse(pair.Target.IsOnline(pair.Source));

        await AcceptHelloAsync(pair.Source, pair.Target);
        Assert.IsTrue(pair.Target.IsOnline(pair.Source));
    }

    [TestMethod]
    [Timeout(TestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task IncomingSnapshot_WrongRecipientAndInvalidAuthenticationLeaveNoStoredSnapshot()
    {
        await using var pair = await Sync.CreateEnrolledPairAsync();
        await PauseAutomaticDeliveryAsync(pair);
        const string name = "Authenticated incoming snapshot";
        var secret = Encoding.UTF8.GetBytes("test-only-vault-secret");
        await AddPasswordAsync(pair.Source, pair.SourceToken, name, secret);
        var genuine = await BuildLatestUserDeltaAsync(pair.Source, pair.Target);
        var before = await pair.Target.GetOnlyCanonicalCheckpointAsync();
        Assert.IsNotNull(before);

        var wrongRecipient = DeltaMapping.FromProto(DeltaMapping.ToProto(genuine));
        wrongRecipient.RecipientDeviceId = pair.Source.Identity.LocalDeviceId.ToString("N");
        NetDeltaSigner.FillSignature(wrongRecipient, pair.Source.Identity);
        var wrongRecipientFailure = await Assert.ThrowsExactlyAsync<SyncProtocolException>(() =>
            DeliverDeltaAsync(pair, wrongRecipient));
        Assert.AreEqual(SyncProtocolStatusCode.PermissionDenied, wrongRecipientFailure.StatusCode);

        var tamperedSignature = DeltaMapping.FromProto(DeltaMapping.ToProto(genuine));
        tamperedSignature.Sig[0] ^= 1;
        var signatureFailure = await Assert.ThrowsExactlyAsync<SyncProtocolException>(() =>
            DeliverDeltaAsync(pair, tamperedSignature));
        Assert.AreEqual(SyncProtocolStatusCode.InvalidMessage, signatureFailure.StatusCode);

        var tamperedTag = DeltaMapping.FromProto(DeltaMapping.ToProto(genuine));
        tamperedTag.Tag[0] ^= 1;
        // A valid outer signature cannot replace authenticated encryption of the payload.
        NetDeltaSigner.FillSignature(tamperedTag, pair.Source.Identity);
        var tagFailure = await Assert.ThrowsExactlyAsync<SyncProtocolException>(() =>
            DeliverDeltaAsync(pair, tamperedTag));
        Assert.AreEqual(SyncProtocolStatusCode.InvalidMessage, tagFailure.StatusCode);

        var forgedOrigin = BuildSnapshotWithInvalidOriginSignature(pair, genuine);
        var originFailure = await Assert.ThrowsExactlyAsync<SyncProtocolException>(() =>
            DeliverDeltaAsync(pair, forgedOrigin));
        Assert.AreEqual(SyncProtocolStatusCode.InvalidMessage, originFailure.StatusCode);
        StringAssert.Contains(originFailure.Message, "origin signature");

        Assert.IsFalse(await HasPasswordAsync(pair.Target, pair.TargetToken, name));
        var after = await pair.Target.GetOnlyCanonicalCheckpointAsync();
        Assert.IsNotNull(after);
        CollectionAssert.AreEqual(before.CanonicalContentHash, after.CanonicalContentHash);
        using (var scope = pair.Target.Services.CreateScope())
        {
            var inbox = scope.ServiceProvider.GetRequiredService<IUserSyncSnapshotRepository>();
            Assert.IsNull(await inbox.GetExactAsync(genuine.SnapshotUserId, genuine.SnapshotOriginDeviceId,
                genuine.SnapshotOriginInstanceId, before.KeyEpoch, genuine.SnapshotOriginRevision));
        }

        var accepted = await DeliverDeltaAsync(pair, genuine);
        var receipt = accepted.UserSnapshotReceipts.Single();
        Assert.AreEqual(UserSnapshotReceiptStateProto.UserSnapshotReceiptMergedImmediately, receipt.State);
        Assert.AreEqual(genuine.SnapshotOriginRevision, receipt.OriginRevision);
        CollectionAssert.AreEqual(genuine.SnapshotHash, receipt.SnapshotHash.ToByteArray());
        await AssertPasswordSecretAsync(pair.Target, pair.TargetToken, name, secret);
    }

    [TestMethod]
    [Timeout(TestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task IncomingSnapshot_ReplayingAnOlderSignedRevisionCannotResurrectDeletedPassword()
    {
        await using var pair = await Sync.CreateEnrolledPairAsync();
        await PauseAutomaticDeliveryAsync(pair);
        const string name = "Password deleted before replay";
        await AddPasswordAsync(pair.Source, pair.SourceToken, name, Encoding.UTF8.GetBytes("test-only-deleted-secret"));
        var oldDelta = await BuildLatestUserDeltaAsync(pair.Source, pair.Target);

        var initial = await DeliverDeltaAsync(pair, oldDelta);
        Assert.AreEqual(UserSnapshotReceiptStateProto.UserSnapshotReceiptMergedImmediately,
            initial.UserSnapshotReceipts.Single().State);
        Assert.IsTrue(await HasPasswordAsync(pair.Target, pair.TargetToken, name));

        var sourcePassword = (await pair.Source.Endpoints.GetSavedPasswordsAsync(pair.SourceToken))
            .Passwords.Single(password => password.Name == name);
        await pair.Source.Endpoints.RemovePasswordsAsync(pair.SourceToken, [sourcePassword.Id]);
        var newerDelta = await BuildLatestUserDeltaAsync(pair.Source, pair.Target);
        Assert.IsTrue(newerDelta.SnapshotOriginRevision > oldDelta.SnapshotOriginRevision);
        var deletion = await DeliverDeltaAsync(pair, newerDelta);
        Assert.AreEqual(UserSnapshotReceiptStateProto.UserSnapshotReceiptMergedImmediately,
            deletion.UserSnapshotReceipts.Single().State);
        Assert.IsFalse(await HasPasswordAsync(pair.Target, pair.TargetToken, name));

        var beforeReplay = await pair.Target.GetOnlyCanonicalCheckpointAsync();
        Assert.IsNotNull(beforeReplay);
        var replay = await DeliverDeltaAsync(pair, oldDelta);
        var receipt = replay.UserSnapshotReceipts.Single();
        Assert.AreEqual(UserSnapshotReceiptStateProto.UserSnapshotReceiptObsoleteRevision, receipt.State);
        Assert.AreEqual(oldDelta.SnapshotOriginRevision, receipt.OriginRevision);
        Assert.IsFalse(await HasPasswordAsync(pair.Target, pair.TargetToken, name));
        var afterReplay = await pair.Target.GetOnlyCanonicalCheckpointAsync();
        Assert.IsNotNull(afterReplay);
        CollectionAssert.AreEqual(beforeReplay.CanonicalContentHash, afterReplay.CanonicalContentHash);

        using var scope = pair.Target.Services.CreateScope();
        var retained = await scope.ServiceProvider.GetRequiredService<IUserSyncSnapshotRepository>().GetAsync(
            newerDelta.SnapshotUserId, newerDelta.SnapshotOriginDeviceId, newerDelta.SnapshotOriginInstanceId, beforeReplay.KeyEpoch);
        Assert.IsNotNull(retained);
        Assert.AreEqual(newerDelta.SnapshotOriginRevision, retained.OriginRevision);
        CollectionAssert.AreEqual(newerDelta.SnapshotHash, retained.SnapshotHash);
    }

    [TestMethod]
    [Timeout(TestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task EnrolledPeer_CannotRequestSnapshotForAnotherProfileEvenWithExactMetadata()
    {
        await using var pair = await Sync.CreateEnrolledPairAsync();
        await PauseAutomaticDeliveryAsync(pair);
        var shared = await BuildLatestUserDeltaAsync(pair.Source, pair.Target);
        var privateToken = await pair.Source.Endpoints.RegisterAsync(pair.Source.CreateRegistrationRequest("private_vault"));
        await pair.Source.EnableSyncAsync(privateToken);
        await AddPasswordAsync(pair.Source, privateToken, "Unshared entry", Encoding.UTF8.GetBytes("test-only-unshared-secret"));

        UserSnapshotRequest privateRequest;
        UserSnapshotRequest sharedRequest;
        using (var scope = pair.Source.Services.CreateScope())
        {
            var services = scope.ServiceProvider;
            var users = services.GetRequiredService<IUserRepository>();
            var publisher = services.GetRequiredService<IUserSnapshotPublisherService>();
            var sharedUser = await users.GetByIdAsync(shared.SnapshotUserId);
            var privateUserId = (await users.ListUserIdsAsync()).Single(id => id != shared.SnapshotUserId);
            var privateUser = await users.GetByIdAsync(privateUserId);
            Assert.IsNotNull(sharedUser);
            Assert.IsNotNull(privateUser);
            sharedRequest = CreateSnapshotRequest(await publisher.GetOrCreateAsync(sharedUser));
            privateRequest = CreateSnapshotRequest(await publisher.GetOrCreateAsync(privateUser));
        }

        var context = await AcceptHelloAsync(pair.Target, pair.Source);
        var mixed = new UserSnapshotRequestBatch();
        mixed.Requests.Add(sharedRequest);
        mixed.Requests.Add(privateRequest);
        var denied = await Assert.ThrowsExactlyAsync<SyncProtocolException>(() =>
            pair.Source.ProtocolHandler.RequestUserSnapshotsAsync(mixed, context, CancellationToken.None));
        Assert.AreEqual(SyncProtocolStatusCode.PermissionDenied, denied.StatusCode);

        var allowed = new UserSnapshotRequestBatch();
        allowed.Requests.Add(sharedRequest);
        var retryContext = await AcceptHelloAsync(pair.Target, pair.Source);
        var reply = await pair.Source.ProtocolHandler.RequestUserSnapshotsAsync(allowed, retryContext, CancellationToken.None);
        var returned = reply.Single();
        Assert.AreEqual(shared.SnapshotUserId, returned.SnapshotUserId);
        Assert.AreEqual(pair.Target.Identity.LocalDeviceId.ToString("N"), returned.RecipientDeviceId);
        Assert.IsTrue(returned.Payload.Length > 0);
    }

    private static NetworkDelta BuildSnapshotWithInvalidOriginSignature(EnrolledSyncPair pair, NetworkDelta genuine)
    {
        var receiver = pair.Target.Identity;
        var plaintext = receiver.DecryptFromDevice(genuine.Payload, genuine.EphemeralPublicKey,
            genuine.Nonce, genuine.Tag, SyncCryptoUtil.BuildAssociatedData(genuine));
        SyncDeltaPayload payload;
        try
        {
            payload = JsonSerializer.Deserialize(plaintext, BackendJsonSerializerContext.Default.SyncDeltaPayload)
                ?? throw new AssertFailedException("The genuine snapshot payload is missing.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }

        Assert.IsNotNull(payload.UserSnapshot);
        payload.UserSnapshot.OriginSignature[0] ^= 1;
        SyncCryptoUtil.ValidatePayloadIntegrity(payload, genuine.Ts);

        // Re-encrypt and sign the transport envelope as the enrolled sender.
        // This leaves only the separately authenticated snapshot signature invalid.
        var delta = DeltaMapping.FromProto(DeltaMapping.ToProto(genuine));
        var modifiedPlaintext = JsonSerializer.SerializeToUtf8Bytes(payload, BackendJsonSerializerContext.Default.SyncDeltaPayload);
        try
        {
            delta.PayloadHash = SHA256.HashData(modifiedPlaintext);
            delta.Payload = pair.Source.Identity.EncryptForDevice(modifiedPlaintext, receiver.AgreementPublicKey,
                SyncCryptoUtil.BuildAssociatedData(delta), out var ephemeralKey, out var nonce, out var tag);
            delta.EphemeralPublicKey = ephemeralKey;
            delta.Nonce = nonce;
            delta.Tag = tag;
            NetDeltaSigner.FillSignature(delta, pair.Source.Identity);
            return delta;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(modifiedPlaintext);
        }
    }
}
