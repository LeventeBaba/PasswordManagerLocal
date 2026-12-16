using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Services.Hosted;
using PasswordManagerLocal.Common.Backend.Sync.Presence;
using PasswordManagerLocal.Common.Backend.Utils;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Text;
using PasswordManagerLocal.Common.Tests.TestInfrastructure.Sync;
using static PasswordManagerLocal.Common.Tests.TestInfrastructure.Sync.SyncScenarioAssertions;
using static PasswordManagerLocal.Common.Tests.TestInfrastructure.Sync.SyncScenarioDriver;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
[DoNotParallelize]
public sealed class SyncMeshIntegrationTests
{
    public TestContext TestContext { get; set; } = null!;

    private SyncScenarioDriver? _sync;

    private SyncScenarioDriver Sync => _sync ??= new(TestContext);

    [TestMethod]
    [Timeout(ThreeDeviceTestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("EndToEnd")]
    public async Task RemovedDevice_ReceivesSignedRevocation_LogsOutAndRelaysItToOtherDevices()
    {
        await using var setup = await Sync.CreateThreeDeviceSetupAsync();
        await Sync.SynchronizeOneWayUntilAsync(
            setup.Middle, setup.Original,
            "original receives third membership before removal",
            () => HasActiveMembershipForDeviceAsync(setup.Original, setup.NewDevice.Identity.LocalDeviceId));

        var removal = await setup.Original.Endpoints.DisconnectUserDeviceAsync(
            setup.OriginalToken, setup.Middle.Identity.LocalDeviceId,
            Encoding.UTF8.GetBytes("P@ssw0rd12345678"));
        Assert.IsTrue(removal.Removed);
        Assert.IsTrue(removal.OperationId.HasValue);
        var removalOperationId = removal.OperationId.Value;
        Assert.AreNotEqual(Guid.Empty, removalOperationId);
        AssertDeviceIds(
            (await setup.Original.Endpoints.GetUserDevicesAsync(setup.OriginalToken)).Select(device => device.DeviceId),
            setup.Original.Identity.LocalDeviceId,
            setup.NewDevice.Identity.LocalDeviceId);

        await Sync.SynchronizeOneWayUntilAsync(
            setup.Original, setup.Middle,
            "removed installation receives its signed revocation",
            async () => await HasAppliedLifecycleOperationAsync(
                setup.Middle, removalOperationId, UserControlOperationType.DeviceRemoval) &&
                !setup.Middle.Services.GetRequiredService<ITokenService>()
                    .TryGetUid(setup.MiddleToken, out _) &&
                await HasRevocationReceiptFromAsync(setup.Original, removalOperationId, setup.Middle));

        await AssertSessionInvalidatedAsync(
            setup.Middle, setup.MiddleToken, AuthSessionInvalidationReason.ProfileRemoved);
        await AssertLoginDeniedAsync(setup.Middle, setup.Username);

        await Sync.SynchronizeOneWayUntilAsync(
            setup.Middle, setup.NewDevice,
            "removed installation relays signed revocation to third device",
            async () => await HasAppliedLifecycleOperationAsync(
                setup.NewDevice, removalOperationId, UserControlOperationType.DeviceRemoval) &&
                await HasRevocationReceiptFromAsync(setup.Middle, removalOperationId, setup.NewDevice));

        setup.Original.Transport.Disconnect();
        setup.Original.ConnectTo(setup.Middle);
        setup.Middle.ConnectTo(setup.Original);
        await Sync.SynchronizeOneWayUntilAsync(setup.Middle, setup.Original,
            "original receives the third installation's unchanged signed receipt through the removed relay",
            () => HasRevocationReceiptFromAsync(setup.Original, removalOperationId, setup.NewDevice));

        AssertDeviceIds(
            (await setup.NewDevice.Endpoints.GetUserDevicesAsync(setup.NewDeviceToken)).Select(device => device.DeviceId),
            setup.Original.Identity.LocalDeviceId,
            setup.NewDevice.Identity.LocalDeviceId);
        Assert.IsTrue((await setup.Original.Endpoints.GetSavedPasswordsAsync(setup.OriginalToken))
            .Passwords.Any(password => password.Name == "Original device credential"));
        Assert.IsTrue((await setup.NewDevice.Endpoints.GetSavedPasswordsAsync(setup.NewDeviceToken))
            .Passwords.Any(password => password.Name == "Original device credential"));

        await using var restarted = await setup.Middle.RestartAsync();
        await AssertLoginDeniedAsync(restarted, setup.Username);
    }


    private static Task AssertLoginDeniedAsync(ProductionSyncTestHost host, string username) =>
        Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => host.Endpoints.LoginAsync(host.CreateLoginRequest(username)));


    [TestMethod]
    [Timeout(ThreeDeviceTestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("EndToEnd")]
    public async Task EnrollingThirdDevice_ExistingUninvolvedDeviceLearnsItsMembershipAndData()
    {
        await using var setup = await Sync.CreateThreeDeviceSetupAsync();

        var devicesBeforeSecondEnrollmentSync = await Sync.RunStepAsync("read the original device membership before propagation",
            ct => setup.Original.Endpoints.GetUserDevicesAsync(setup.OriginalToken, ct));
        Assert.AreEqual(2, devicesBeforeSecondEnrollmentSync.Count);
        Assert.IsFalse(devicesBeforeSecondEnrollmentSync.Any(device =>
            device.DeviceId == setup.NewDevice.Identity.LocalDeviceId),
            "The first device must not learn about the third device merely because the second device enrolled it.");

        Assert.AreEqual(
            DeviceEnrollmentState.Completed,
            (await setup.NewDevice.Endpoints.GetDeviceEnrollmentStatusAsync()).State);
        AssertDeviceIds(
            (await setup.Middle.Endpoints.GetUserDevicesAsync(setup.MiddleToken)).Select(device => device.DeviceId),
            setup.Original.Identity.LocalDeviceId,
            setup.Middle.Identity.LocalDeviceId,
            setup.NewDevice.Identity.LocalDeviceId);
        AssertDeviceIds(
            (await setup.NewDevice.Endpoints.GetUserDevicesAsync(setup.NewDeviceToken)).Select(device => device.DeviceId),
            setup.Original.Identity.LocalDeviceId,
            setup.Middle.Identity.LocalDeviceId,
            setup.NewDevice.Identity.LocalDeviceId);

        var newDeviceSecret = Encoding.UTF8.GetBytes("third-device-created-secret");
        await Sync.RunStepAsync("write a credential on the newly enrolled third device",
            ct => AddPasswordAsync(setup.NewDevice, setup.NewDeviceToken, "Third device credential", newDeviceSecret, ct));

        var enrolledData = await setup.NewDevice.Endpoints.GetSavedPasswordsAsync(setup.NewDeviceToken);
        CollectionAssert.AreEqual(
            new[] { "Original device credential", "Second device credential", "Third device credential" },
            enrolledData.Passwords.Select(password => password.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray());

        await Sync.SynchronizeOneWayUntilAsync(
            setup.Middle,
            setup.Original,
            "the uninvolved original device receives the third device membership",
            () => HasActiveMembershipForDeviceAsync(
                setup.Original,
                setup.NewDevice.Identity.LocalDeviceId));

        // Keep the original authenticated session alive across membership and snapshot arrival.
        var originalDevices = await setup.Original.Endpoints.GetUserDevicesAsync(setup.OriginalToken);
        AssertDeviceIds(
            originalDevices.Select(device => device.DeviceId),
            setup.Original.Identity.LocalDeviceId,
            setup.Middle.Identity.LocalDeviceId,
            setup.NewDevice.Identity.LocalDeviceId);

        await setup.Original.CacheEndpointForAsync(setup.NewDevice);
        await Sync.SynchronizeOneWayUntilAsync(
            setup.NewDevice,
            setup.Original,
            "the uninvolved original device receives data created on the newly enrolled device",
            async () => (await setup.Original.Endpoints.GetSavedPasswordsAsync(setup.OriginalToken))
                .Passwords.Any(password => password.Name == "Third device credential"));

        var receivedData = await setup.Original.Endpoints.GetSavedPasswordsAsync(setup.OriginalToken);
        Assert.IsTrue(receivedData.Passwords.Any(password => password.Name == "Second device credential"));
        var receivedPassword = receivedData.Passwords.Single(password => password.Name == "Third device credential");
        CollectionAssert.AreEqual(
            new[] { "Original device credential", "Second device credential", "Third device credential" },
            receivedData.Passwords.Select(password => password.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray());
        CollectionAssert.AreEqual(
            newDeviceSecret,
            await setup.Original.Endpoints.GetUnsecurePasswordAsync(setup.OriginalToken, receivedPassword.Id));
    }


    [TestMethod]
    [Timeout(ThreeDeviceTestTimeoutMilliseconds)]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [TestCategory("EndToEnd")]
    public async Task ThreeEnrolledDevices_SyncInBothDirectionsAndSeeEachOtherOnline()
    {
        await using var setup = await Sync.CreateThreeDeviceSetupAsync();

        await Sync.SynchronizeThirdMembershipAsync(setup);

        var credentials = new Dictionary<ProductionSyncTestHost, (string Name, byte[] Secret)>
        {
            [setup.Original] = ("Original-only credential", Encoding.UTF8.GetBytes("three-way-original-secret")),
            [setup.Middle] = ("Second-only credential", Encoding.UTF8.GetBytes("three-way-middle-secret")),
            [setup.NewDevice] = ("Third-only credential", Encoding.UTF8.GetBytes("three-way-third-secret"))
        };
        foreach (var (host, credential) in credentials)
            await AddPasswordAsync(host, setup.TokenFor(host), credential.Name, credential.Secret);

        foreach (var (source, target) in setup.DirectedPeerPairs)
        {
            var fingerprint = target.Identity.FingerprintHex;
            var completedExchanges = source.Transport.GetCompletedSnapshotInventoryExchanges(fingerprint);
            var (name, _) = credentials[source];
            await Sync.SynchronizeOneWayUntilAsync(source, target, $"authenticated mesh exchange to {target.Identity.LocalDeviceId}",
                async () => source.Transport.GetCompletedSnapshotInventoryExchanges(fingerprint) > completedExchanges &&
                    await HasPasswordAsync(target, setup.TokenFor(target), name));
        }

        string[] expectedCredentialNames =
        [
            "Original device credential",
            "Second device credential",
            .. credentials.Values.Select(credential => credential.Name)
        ];
        foreach (var host in setup.Hosts)
        {
            var data = await host.Endpoints.GetSavedPasswordsAsync(setup.TokenFor(host));
            CollectionAssert.AreEquivalent(
                expectedCredentialNames,
                data.Passwords.Select(password => password.Name).ToArray());
        }

        await Sync.DrainMeshQueuesAsync(setup);

        foreach (var (source, target) in setup.DirectedPeerPairs)
        {
            var (name, secret) = credentials[source];
            await AssertPasswordSecretAsync(target, setup.TokenFor(target), name, secret);
        }

        foreach (var host in setup.Hosts)
        {
            await host.Services.GetRequiredService<DevicePresencePollingHostedService>().StopAsync();
            host.Presence.InvalidateAll("arrange three-device authenticated online visibility test");
        }

        foreach (var (observer, remote) in setup.DirectedPeerPairs)
        {
            var remoteDevice = await observer.CacheEndpointForAsync(remote);
            var probe = await observer.ProbeAsync(remoteDevice, force: true);

            Assert.IsTrue(
                probe.IsSuccess,
                $"Authenticated presence probe from {observer.Identity.LocalDeviceId} to " +
                $"{remote.Identity.LocalDeviceId} failed ({probe.FailureKind}).");
            Assert.IsTrue(observer.IsOnline(remote));
            Assert.IsTrue(observer.Presence.TryGetSnapshot(remote.Identity.FingerprintHex, out var snapshot));
            // Another authenticated sync may race the successful direct probe and become
            // the most recent observation. The probe result above proves direct reachability.
            Assert.IsTrue(snapshot!.LastObservationSource is
                DevicePresenceObservationSource.DirectProbe or
                DevicePresenceObservationSource.IncomingSync or
                DevicePresenceObservationSource.OutgoingSync);
        }

        await AssertOnlineDevicesAsync(setup.Original,
            setup.OriginalToken,
            setup.Middle.Identity.LocalDeviceId,
            setup.NewDevice.Identity.LocalDeviceId);
        await AssertOnlineDevicesAsync(setup.Middle,
            setup.MiddleToken,
            setup.Original.Identity.LocalDeviceId,
            setup.NewDevice.Identity.LocalDeviceId);
        await AssertOnlineDevicesAsync(setup.NewDevice,
            setup.NewDeviceToken,
            setup.Original.Identity.LocalDeviceId,
            setup.Middle.Identity.LocalDeviceId);
    }


    [TestMethod]
    [Timeout(ThreeDeviceTestTimeoutMilliseconds)]
    [TestCategory("Integration")]
    [TestCategory("EndToEnd")]
    public async Task ThreeDevices_DiscoverAutomatically_KeepOriginalSessions_AndLoginAfterRestart()
    {
        await using var setup = await Sync.CreateThreeDeviceSetupAsync(automaticDiscovery: true);
        // A did not participate in B -> C enrollment. No endpoint seeding or StartSync calls.
        await WaitForAutomaticAsync(async () => await HasActiveMembershipForDeviceAsync(setup.Original, setup.NewDevice.Identity.LocalDeviceId));
        for (var round = 0; round < 3; round++)
        {
            await setup.NewDevice.Endpoints.SetLocalDeviceNameAsync(setup.NewDeviceToken, $"Third PC {round}");
            await AddPasswordAsync(setup.Middle, setup.MiddleToken, $"B edit {round}", Encoding.UTF8.GetBytes($"BSecret{round}Password!"));
            await AddPasswordAsync(setup.NewDevice, setup.NewDeviceToken, $"C edit {round}", Encoding.UTF8.GetBytes($"CSecret{round}Password!"));
            await setup.Original.Endpoints.GetUserDevicesAsync(setup.OriginalToken);
        }
        await WaitForAutomaticAsync(async () =>
        {
            foreach (var host in setup.Hosts)
            {
                var token = setup.TokenFor(host);
                if (!await HasPasswordAsync(host, token, "B edit 2") || !await HasPasswordAsync(host, token, "C edit 2")) return false;
                var devices = await host.Endpoints.GetUserDevicesAsync(token);
                if (!devices.Any(x => x.DeviceId == setup.NewDevice.Identity.LocalDeviceId && x.Name == "Third PC 2")) return false;
                var penalized = devices.Where(x => x.IsBlocked || x.InvalidSyncAttemptCount != 0).ToArray();
                Assert.IsFalse(penalized.Length != 0,
                    $"Unexpected peer penalties on {host.Identity.LocalDeviceId}: " +
                    string.Join(", ", penalized.Select(x => $"{x.DeviceId}: count={x.InvalidSyncAttemptCount}, blocked={x.IsBlocked}, reason={x.BlockedReason}")) +
                    "; recorded attempts: " +
                    string.Join("; ", host.PeerPenaltyAttempts.Select(x => $"{x.PeerId}: {x.Reason}")));
            }
            return true;
        }, failureDiagnostics: () => DescribeAutomaticConvergenceAsync(setup));
        // Passwords and device names can converge before A and C learn each other's
        // addresses through B's authenticated endpoint hints. Unlike the adjacent peers,
        // A and C cannot exchange multicast announcements in this scenario. Wait for
        // both relayed endpoints rather than assuming they arrived with the last edit.
        // Do not inject endpoints or start a direct synchronization session here: that
        // would bypass the automatic discovery path this regression test protects.
        TestContext.WriteLine("Waiting for A and C to discover each other through B's authenticated endpoint hints.");
        await WaitForAutomaticAsync(
            () => Task.FromResult(
                setup.Original.EndpointsCache.TryGetByFingerprint(setup.NewDevice.Identity.FingerprintHex, out _) &&
                setup.NewDevice.EndpointsCache.TryGetByFingerprint(setup.Original.Identity.FingerprintHex, out _)),
            "A and C did not both learn each other's endpoints through authenticated relay via B.",
            failureDiagnostics: () => DescribeAutomaticConvergenceAsync(setup));
        Assert.IsTrue(setup.Original.EndpointsCache.TryGetByFingerprint(setup.NewDevice.Identity.FingerprintHex, out _));
        Assert.IsTrue(setup.NewDevice.EndpointsCache.TryGetByFingerprint(setup.Original.Identity.FingerprintHex, out _));
        foreach (var host in setup.Hosts)
        {
            await using var restarted = await host.RestartAsync();
            Guid token;
            try { token = await restarted.Endpoints.LoginAsync(restarted.CreateLoginRequest(setup.Username)); }
            catch
            {
                try { TestContext.WriteLine(await DescribeLoginSecurityStateAsync(restarted)); }
                catch (Exception diagnosticFailure) { TestContext.WriteLine($"Security diagnostics failed: {diagnosticFailure.GetType().Name}."); }
                throw;
            }
            Assert.IsTrue(await HasPasswordAsync(restarted, token, "B edit 2"));
            Assert.IsTrue(await HasPasswordAsync(restarted, token, "C edit 2"));
            Assert.IsTrue((await restarted.Endpoints.GetUserDevicesAsync(token)).Any(x => x.Name == "Third PC 2"));
        }
    }


    private static async Task<string> DescribeLoginSecurityStateAsync(ProductionSyncTestHost host)
    {
        using var scope = host.Services.CreateScope();
        var services = scope.ServiceProvider;
        var lines = new List<string> { $"Restart login rejected on device {host.Identity.LocalDeviceId:N}." };
        foreach (var userId in await services.GetRequiredService<IUserRepository>().ListUserIdsAsync())
        {
            var state = await services.GetRequiredService<IUserControlStateRepository>().GetAsync(userId);
            lines.Add($"User={userId:N}, KeyEpoch={state?.AppliedKeyEpoch}, MembershipEpoch={state?.AppliedMembershipEpoch}, ControlConflict={state?.HasConflict}.");
            foreach (var operation in await services.GetRequiredService<IUserControlOperationRepository>().ListForUserAsync(userId))
                lines.Add($"Operation={operation.OperationId:N}, Type={operation.OperationType}, Status={operation.Status}, " +
                    $"KeyEpoch={operation.PreviousKeyEpoch}->{operation.ResultingKeyEpoch}, MembershipEpoch={operation.PreviousMembershipEpoch}->{operation.ResultingMembershipEpoch}, Reason={operation.StatusReason}.");
            foreach (var fault in await services.GetRequiredService<IUserSyncFaultRepository>().ListActiveForUserAsync(userId))
                lines.Add($"Fault={fault.Kind}, Status={fault.Status}, BlocksLogin={fault.BlocksLogin}, BlocksLifecycle={fault.BlocksLifecycle}, Code={fault.DiagnosticCode}.");
        }
        return string.Join(Environment.NewLine, lines);
    }


    private static async Task WaitForAutomaticAsync(
        Func<Task<bool>> condition,
        string? failureMessage = null,
        Func<Task<string>>? failureDiagnostics = null)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(70));
        while (!await condition())
        {
            try
            {
                await Task.Delay(100, timeout.Token);
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                var message = failureMessage ?? "Automatic synchronization did not converge within 70 seconds.";
                if (failureDiagnostics is not null)
                {
                    try { message += Environment.NewLine + await failureDiagnostics(); }
                    catch (Exception exception) { message += $" Diagnostics failed: {exception.GetType().Name}."; }
                }
                Assert.Fail(message);
            }
        }
    }


    private static async Task<string> DescribeAutomaticConvergenceAsync(ThreeDeviceSyncMesh setup)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var lines = new List<string>();
        foreach (var host in setup.Hosts)
        {
            var prefix = $"Device={host.Identity.LocalDeviceId:N}";
            try
            {
                var token = setup.TokenFor(host);
                var saved = await host.Endpoints.GetSavedPasswordsAsync(token, timeout.Token);
                var devices = await host.Endpoints.GetUserDevicesAsync(token, timeout.Token);
                var pendingTargets = new List<string>();
                using var scope = host.Services.CreateScope();
                var queue = scope.ServiceProvider.GetRequiredService<ISyncQueueRepository>();
                var faults = scope.ServiceProvider.GetRequiredService<IUserSyncFaultRepository>();
                var users = scope.ServiceProvider.GetRequiredService<IUserRepository>();
                var faultDescriptions = new List<string>();
                var snapshotDescriptions = new List<string>();
                var knowledgeDescriptions = new List<string>();
                var initialReadGates = new List<string>();
                var hintRoutes = new List<string>();
                var userDevices = scope.ServiceProvider.GetRequiredService<IUserDeviceRepository>();
                var localUsers = scope.ServiceProvider.GetRequiredService<ILocalUserDeviceRepository>();
                var peers = setup.Hosts.Where(peer => !ReferenceEquals(peer, host)).ToArray();
                var postLogin = scope.ServiceProvider.GetRequiredService<IUserPostLoginWorkScheduler>();
                foreach (var userId in await users.ListUserIdsAsync(timeout.Token))
                {
                    initialReadGates.Add($"{userId:N}={postLogin.IsInitialReadPending(userId)}");
                    var localSyncOn = await localUsers.IsSyncOnAsync(userId, timeout.Token);
                    var links = (await userDevices.ListByUserWithDevicesAsync(userId, timeout.Token))
                        .ToDictionary(link => link.DeviceId);
                    foreach (var peer in peers)
                    {
                        var peerId = peer.Identity.LocalDeviceId;
                        var link = links.GetValueOrDefault(peerId);
                        var device = link?.Device;
                        var fingerprintMatches = device is not null && string.Equals(
                            FingerprintUtil.NormalizeOrEmpty(device.TlsCertFingerprint),
                            FingerprintUtil.NormalizeOrEmpty(peer.Identity.FingerprintHex), StringComparison.OrdinalIgnoreCase);
                        hintRoutes.Add($"{userId:N}/{peerId:N}/LocalSync={localSyncOn}/" +
                            $"LinkSync={link?.IsSyncOn}/Deleted={link?.IsDeleted}/LinkValid={link?.IsIntegrityValid()}/" +
                            $"Trusted={device?.IsTrusted}/Blocked={device?.IsBlocked}/DeviceValid={device?.IsIntegrityValid()}/" +
                            $"FingerprintMatches={fingerprintMatches}");
                    }
                    foreach (var fault in await faults.ListActiveForUserAsync(userId, timeout.Token))
                        faultDescriptions.Add($"{fault.Kind}/{fault.Status}/{fault.DiagnosticCode}/BlocksLogin={fault.BlocksLogin}");
                    foreach (var snapshot in await scope.ServiceProvider.GetRequiredService<IUserSyncSnapshotRepository>().ListForUserAsync(userId, timeout.Token))
                        snapshotDescriptions.Add($"{snapshot.OriginDeviceId:N}/r{snapshot.OriginRevision}/{snapshot.Status}/k{snapshot.UserKeyEpoch}/m{snapshot.MembershipEpoch}");
                    foreach (var knowledge in await scope.ServiceProvider.GetRequiredService<IUserRevisionKnowledgeRepository>().ListForUserAsync(userId, timeout.Token))
                        knowledgeDescriptions.Add($"{knowledge.OriginDeviceId:N}/stored={knowledge.HighestStoredRevision}/merged={knowledge.HighestMergedRevision}");
                }
                var discoveredPeers = peers.Select(peer =>
                {
                    var fingerprint = peer.Identity.FingerprintHex;
                    var cached = host.EndpointsCache.TryGetByFingerprint(fingerprint, out _);
                    var recent = host.EndpointsCache.IsRecentlyDiscovered(fingerprint, TimeSpan.FromMinutes(2));
                    return $"{peer.Identity.LocalDeviceId:N}={cached}/Recent={recent}";
                });
                var inventoryExchanges = peers.Select(peer => $"{peer.Identity.LocalDeviceId:N}/" +
                    host.Transport.DescribeSnapshotInventoryExchanges(peer.Identity.FingerprintHex));
                var sendFailures = new List<string>();
                foreach (var peer in peers)
                {
                    var lastFailure = host.Transport.GetLastDeltaSendFailure(peer.Identity.FingerprintHex);
                    if (lastFailure is not null)
                        sendFailures.Add($"{peer.Identity.LocalDeviceId:N}={lastFailure}");
                    if (await queue.HasPendingForDeviceAsync(peer.Identity.LocalDeviceId, timeout.Token))
                        pendingTargets.Add(peer.Identity.LocalDeviceId.ToString("N"));
                }
                lines.Add($"{prefix}; HasBEdit2={saved.Passwords.Any(item => item.Name == "B edit 2")}; " +
                    $"HasCEdit2={saved.Passwords.Any(item => item.Name == "C edit 2")}; " +
                    $"HasThirdName2={devices.Any(item => item.DeviceId == setup.NewDevice.Identity.LocalDeviceId && item.Name == "Third PC 2")}; " +
                    $"PendingTargets=[{string.Join(",", pendingTargets)}]; " +
                    $"PenalizedPeers={devices.Count(item => item.IsBlocked || item.InvalidSyncAttemptCount != 0)}; " +
                    $"PenaltyAttempts={host.PeerPenaltyAttempts.Count}; " +
                    $"Endpoints=[{string.Join(",", discoveredPeers)}]; " +
                    $"HintRoutes=[{string.Join(",", hintRoutes)}]; " +
                    $"InventoryExchanges=[{string.Join(",", inventoryExchanges)}]; " +
                    $"Faults=[{string.Join(",", faultDescriptions)}]; " +
                    $"Snapshots=[{string.Join(",", snapshotDescriptions)}]; " +
                    $"Knowledge=[{string.Join(",", knowledgeDescriptions)}]; " +
                    $"LastSendFailures=[{string.Join(",", sendFailures)}]; " +
                    $"PostLoginConsumerOwned={host.OwnsPostLoginConsumer}; InitialReadGates=[{string.Join(",", initialReadGates)}]; " +
                    $"DeltaSends={host.Transport.DeltaSendCalls}; Inventories={host.Transport.SnapshotInventoryExchangeCalls}.");
            }
            catch (Exception exception)
            {
                lines.Add($"{prefix}; DiagnosticReadFailure={exception.GetType().Name}.");
            }
        }
        return string.Join(Environment.NewLine, lines);
    }
}
