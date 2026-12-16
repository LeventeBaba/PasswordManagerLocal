using PasswordManagerLocal.Common.Backend.Services.Hosted;
using System.Text;

using static PasswordManagerLocal.Common.Tests.TestInfrastructure.Sync.SyncScenarioAssertions;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure.Sync;

internal sealed class SyncScenarioDriver(TestContext testContext)
{
    internal const int TestTimeoutMilliseconds = 90_000;

    internal const int ThreeDeviceTestTimeoutMilliseconds = 180_000;

    private const int MaxOneWaySessionsPerStep = 12;

    private const int MaxBidirectionalSessionsPerStep = 12;

    internal static readonly TimeSpan StepTimeout = TimeSpan.FromSeconds(20);

    internal async Task SynchronizeThirdMembershipAsync(ThreeDeviceSyncMesh setup)
    {
        // The first reads release the initial-login gates before synchronizing mutations.
        foreach (var host in setup.Hosts)
            await host.Endpoints.GetSavedPasswordsAsync(setup.TokenFor(host));

        await SynchronizeOneWayUntilAsync(
            setup.Middle, setup.Original,
            "the original device receives the third device's membership before the account change",
            () => HasActiveMembershipForDeviceAsync(setup.Original, setup.NewDevice.Identity.LocalDeviceId));

        foreach (var host in setup.Hosts)
            host.EndpointsCache.Clear();
    }


    internal async Task<ThreeDeviceSyncMesh> CreateThreeDeviceSetupAsync(bool automaticDiscovery = false)
    {
        ProductionSyncTestHost? original = null;
        ProductionSyncTestHost? middle = null;
        ProductionSyncTestHost? newDevice = null;

        try
        {
            var network = automaticDiscovery ? new PasswordManagerLocal.Common.Tests.Fakes.Discovery.InProcessDiscoveryNetwork() : null;
            // A and C have no direct discovery route. Their first endpoint must be
            // relayed by B after signed membership reaches both devices.
            network?.BlockPair("192.168.50.1", "192.168.50.3");
            original = await ProductionSyncTestHost.CreateAsync(network?.CreatePort("192.168.50.1"), "192.168.50.1");
            middle = await ProductionSyncTestHost.CreateAsync(network?.CreatePort("192.168.50.2"), "192.168.50.2", DeviceType.AndroidMobile);
            newDevice = await ProductionSyncTestHost.CreateAsync(network?.CreatePort("192.168.50.3"), "192.168.50.3");

            // Keep all transports available, but perform the second enrollment only between the
            // second and third devices. The original device can communicate with the third device
            // later only after ordinary synchronization propagates its membership.
            original.ConnectTo(middle);
            original.ConnectTo(newDevice);
            middle.ConnectTo(original);
            middle.ConnectTo(newDevice);
            newDevice.ConnectTo(original);
            newDevice.ConnectTo(middle);

            var username = $"sync3device{Guid.NewGuid().ToString("N")[..12]}";
            var originalToken = await RunStepAsync("register the original device's profile",
                ct => original.Endpoints.RegisterAsync(original.CreateRegistrationRequest(username), ct));
            await RunStepAsync("write the original device credential",
                ct => AddPasswordAsync(original, originalToken, "Original device credential",
                    Encoding.UTF8.GetBytes("original-device-secret"), ct));
            await RunStepAsync("enable synchronization on the original device", ct => original.EnableSyncAsync(originalToken, ct));

            var middleEnrollmentCode = await RunStepAsync(
                "second device enrollment listener startup",
                ct => middle.Endpoints.StartDeviceEnrollmentAsync(ct));
            await RunStepAsync(
                "first enrollment from original device to second device",
                ct => original.Endpoints.AddDeviceByCodeAsync(originalToken, middleEnrollmentCode.Code, ct));

            var middleToken = await RunStepAsync(
                "second device first login after enrollment",
                ct => middle.Endpoints.LoginAsync(middle.CreateLoginRequest(username), ct));
            await RunStepAsync("enable synchronization on the second device", ct => middle.EnableSyncAsync(middleToken, ct));
            await RunStepAsync("write the second device credential",
                ct => AddPasswordAsync(middle, middleToken, "Second device credential",
                    Encoding.UTF8.GetBytes("second-device-secret"), ct));

            var thirdEnrollmentCode = await RunStepAsync(
                "third device enrollment listener startup",
                ct => newDevice.Endpoints.StartDeviceEnrollmentAsync(ct));
            await RunStepAsync(
                "second enrollment from second device to third device",
                ct => middle.Endpoints.AddDeviceByCodeAsync(middleToken, thirdEnrollmentCode.Code, ct));

            var newDeviceToken = await RunStepAsync(
                "third device first login after enrollment",
                ct => newDevice.Endpoints.LoginAsync(newDevice.CreateLoginRequest(username), ct));
            await RunStepAsync("activate imported synchronization on the third device",
                ct => newDevice.ActivateImportedSynchronizationAsync(ct));

            if (automaticDiscovery)
            {
                foreach (var host in new[] { original, middle, newDevice })
                    await host.Services.GetRequiredService<LocalDiscoveryHostedService>().StartAsync();
            }

            var setup = new ThreeDeviceSyncMesh(
                original,
                middle,
                newDevice,
                username,
                originalToken,
                middleToken,
                newDeviceToken);
            original = null;
            middle = null;
            newDevice = null;
            return setup;
        }
        catch
        {
            if (newDevice is not null)
                await newDevice.DisposeAsync();
            if (middle is not null)
                await middle.DisposeAsync();
            if (original is not null)
                await original.DisposeAsync();
            throw;
        }
    }


    internal async Task<EnrolledSyncPair> CreateEnrolledPairAsync()
    {
        ProductionSyncTestHost? source = null;
        ProductionSyncTestHost? target = null;
        try
        {
            source = await ProductionSyncTestHost.CreateAsync();
            target = await ProductionSyncTestHost.CreateAsync();
            source.ConnectTo(target);
            target.ConnectTo(source);

            var username = $"synce2e{Guid.NewGuid().ToString("N")[..16]}";
            var sourceToken = await source.Endpoints.RegisterAsync(source.CreateRegistrationRequest(username));
            await source.EnableSyncAsync(sourceToken);

            var enrollmentCode = await RunStepAsync(
                "target enrollment listener startup for regular-sync test setup",
                ct => target.Endpoints.StartDeviceEnrollmentAsync(ct));
            await RunStepAsync(
                "production enrollment setup before regular synchronization",
                ct => source.Endpoints.AddDeviceByCodeAsync(sourceToken, enrollmentCode.Code, ct));
            var targetToken = await RunStepAsync(
                "first target login before regular synchronization",
                ct => target.Endpoints.LoginAsync(target.CreateLoginRequest(username), ct));
            await target.EnableSyncAsync(targetToken);

            var pair = new EnrolledSyncPair(source, target, sourceToken, targetToken);

            var sourceSnapshotInventoryCalls = pair.Source.Transport.SnapshotInventoryExchangeCalls;
            var targetSnapshotInventoryCalls = pair.Target.Transport.SnapshotInventoryExchangeCalls;
            var sourceControlInventoryCalls = pair.Source.Transport.ControlOperationInventoryExchangeCalls;
            var targetControlInventoryCalls = pair.Target.Transport.ControlOperationInventoryExchangeCalls;
            // A production synchronization session deliberately stops after a transient send,
            // validation, or SQLite contention failure and relies on a later discovery/kick to retry
            // the durable queue. A single test kick therefore makes setup timing-dependent. Keep
            // kicking both directions until anti-entropy has run and both durable queues converge.
            await SynchronizeUntilAsync(
                pair,
                "initial post-enrollment regular-sync sessions and queues become idle",
                async () =>
                    pair.Source.Transport.SnapshotInventoryExchangeCalls > sourceSnapshotInventoryCalls &&
                    pair.Target.Transport.SnapshotInventoryExchangeCalls > targetSnapshotInventoryCalls &&
                    pair.Source.Transport.ControlOperationInventoryExchangeCalls > sourceControlInventoryCalls &&
                    pair.Target.Transport.ControlOperationInventoryExchangeCalls > targetControlInventoryCalls &&
                    !await pair.Source.HasPendingForAsync(pair.Target.Identity.LocalDeviceId) &&
                    !await pair.Target.HasPendingForAsync(pair.Source.Identity.LocalDeviceId));
            await RunStepAsync(
                "stop initial source regular-sync worker",
                ct => pair.Source.SyncTasks.StopAllAsync(ct));
            await RunStepAsync(
                "stop initial target regular-sync worker",
                ct => pair.Target.SyncTasks.StopAllAsync(ct));
            source = null;
            target = null;
            return pair;
        }
        catch
        {
            if (target is not null)
                await target.DisposeAsync();
            if (source is not null)
                await source.DisposeAsync();
            throw;
        }
    }


    internal async Task StartSyncAsync(
        ProductionSyncTestHost source,
        ProductionSyncTestHost target,
        string step,
        CancellationToken ct = default)
    {
        testContext.WriteLine($"[{DateTimeOffset.UtcNow:O}] START: {step}");
        var started = await source.StartSyncToAsync(target, ct);
        testContext.WriteLine(
            started
                ? $"[{DateTimeOffset.UtcNow:O}] STARTED: {step}"
                : $"[{DateTimeOffset.UtcNow:O}] PENDING KICK: {step}");

        await source.WaitForSyncIdleAsync(target.Identity.LocalDeviceId, ct);
        testContext.WriteLine($"[{DateTimeOffset.UtcNow:O}] COMPLETE: {step}");
    }


    internal Task DrainMeshQueuesAsync(ThreeDeviceSyncMesh setup) =>
        RunStepAsync("drain the three-device synchronization queues", async ct =>
        {
            const int maxRounds = 12;
            var routes = setup.DirectedPeerPairs;

            for (var round = 0; ; round++)
            {
                await Task.WhenAll(routes.Select(route =>
                    route.Source.WaitForSyncIdleAsync(route.Target.Identity.LocalDeviceId, ct)));

                var pendingRoutes = new List<(ProductionSyncTestHost Source, ProductionSyncTestHost Target)>();
                foreach (var route in routes)
                {
                    if (await route.Source.HasPendingForAsync(route.Target.Identity.LocalDeviceId, ct))
                        pendingRoutes.Add(route);
                }

                if (pendingRoutes.Count == 0)
                    return;

                if (round == maxRounds)
                {
                    var routeNames = pendingRoutes.Select(route =>
                        $"{route.Source.Identity.LocalDeviceId} -> {route.Target.Identity.LocalDeviceId}");
                    Assert.Fail($"Queues still pending after {maxRounds} mesh rounds: {string.Join(", ", routeNames)}.");
                }

                foreach (var (source, target) in pendingRoutes)
                {
                    await StartSyncAsync(source, target,
                        $"drain {source.Identity.LocalDeviceId} -> {target.Identity.LocalDeviceId} in mesh round {round + 1}", ct);
                }
            }
        });


    internal async Task SynchronizeOneWayUntilAsync(
        ProductionSyncTestHost source,
        ProductionSyncTestHost target,
        string description,
        Func<Task<bool>> condition)
    {
        testContext.WriteLine($"[{DateTimeOffset.UtcNow:O}] START: {description}");
        using var cancellation = new CancellationTokenSource(StepTimeout);
        var sessionCount = 0;

        try
        {
            while (!await condition())
            {
                if (sessionCount >= MaxOneWaySessionsPerStep)
                {
                    var pending = await source.HasPendingForAsync(target.Identity.LocalDeviceId);
                    Assert.Fail(
                        $"Exceeded {MaxOneWaySessionsPerStep} synchronization sessions while waiting for {description}. " +
                        $"Pending={pending}, DeltaSendCalls={source.Transport.DeltaSendCalls}, " +
                        $"SnapshotInventoryCalls={source.Transport.SnapshotInventoryExchangeCalls}, " +
                        $"ControlInventoryCalls={source.Transport.ControlOperationInventoryExchangeCalls}.");
                }

                await StartSyncAsync(
                    source,
                    target,
                    $"{description} (session {sessionCount + 1})",
                    cancellation.Token);
                sessionCount++;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            var pending = await source.HasPendingForAsync(target.Identity.LocalDeviceId);
            Assert.Fail(
                $"Timed out waiting for {description}. " +
                $"CompletedSessionCount={sessionCount}, Pending={pending}, " +
                $"DeltaSendCalls={source.Transport.DeltaSendCalls}, " +
                $"SnapshotInventoryCalls={source.Transport.SnapshotInventoryExchangeCalls}, " +
                $"ControlInventoryCalls={source.Transport.ControlOperationInventoryExchangeCalls}.");
        }

        testContext.WriteLine(
            $"[{DateTimeOffset.UtcNow:O}] COMPLETE: {description}; completedSessionCount={sessionCount}");
    }


    internal async Task SynchronizeUntilAsync(
        EnrolledSyncPair pair,
        string description,
        Func<Task<bool>> condition)
    {
        testContext.WriteLine($"[{DateTimeOffset.UtcNow:O}] START: {description}");
        using var cancellation = new CancellationTokenSource(StepTimeout);
        var bidirectionalSessionCount = 0;

        try
        {
            while (!await condition())
            {
                if (bidirectionalSessionCount >= MaxBidirectionalSessionsPerStep)
                {
                    var sourcePending = await pair.Source.HasPendingForAsync(pair.Target.Identity.LocalDeviceId);
                    var targetPending = await pair.Target.HasPendingForAsync(pair.Source.Identity.LocalDeviceId);
                    Assert.Fail(
                        $"Exceeded {MaxBidirectionalSessionsPerStep} bidirectional synchronization sessions while waiting for {description}. " +
                        $"SourcePending={sourcePending}, TargetPending={targetPending}, " +
                        $"SourceSnapshotInventoryCalls={pair.Source.Transport.SnapshotInventoryExchangeCalls}, " +
                        $"TargetSnapshotInventoryCalls={pair.Target.Transport.SnapshotInventoryExchangeCalls}, " +
                        $"SourceControlInventoryCalls={pair.Source.Transport.ControlOperationInventoryExchangeCalls}, " +
                        $"TargetControlInventoryCalls={pair.Target.Transport.ControlOperationInventoryExchangeCalls}.");
                }

                await Task.WhenAll(
                    StartSyncAsync(
                        pair.Source,
                        pair.Target,
                        $"{description}: source-to-target session {bidirectionalSessionCount + 1}",
                        cancellation.Token),
                    StartSyncAsync(
                        pair.Target,
                        pair.Source,
                        $"{description}: target-to-source session {bidirectionalSessionCount + 1}",
                        cancellation.Token));
                bidirectionalSessionCount++;
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            var sourcePending = await pair.Source.HasPendingForAsync(pair.Target.Identity.LocalDeviceId);
            var targetPending = await pair.Target.HasPendingForAsync(pair.Source.Identity.LocalDeviceId);
            Assert.Fail(
                $"Timed out waiting for {description}. " +
                $"CompletedBidirectionalSessionCount={bidirectionalSessionCount}, " +
                $"SourcePending={sourcePending}, TargetPending={targetPending}, " +
                $"SourceSnapshotInventoryCalls={pair.Source.Transport.SnapshotInventoryExchangeCalls}, " +
                $"TargetSnapshotInventoryCalls={pair.Target.Transport.SnapshotInventoryExchangeCalls}, " +
                $"SourceControlInventoryCalls={pair.Source.Transport.ControlOperationInventoryExchangeCalls}, " +
                $"TargetControlInventoryCalls={pair.Target.Transport.ControlOperationInventoryExchangeCalls}.");
        }

        testContext.WriteLine(
            $"[{DateTimeOffset.UtcNow:O}] COMPLETE: {description}; " +
            $"completedBidirectionalSessionCount={bidirectionalSessionCount}");
    }


    internal async Task<T> RunStepAsync<T>(
        string step,
        Func<CancellationToken, Task<T>> operation)
    {
        testContext.WriteLine($"[{DateTimeOffset.UtcNow:O}] START: {step}");
        using var cancellation = new CancellationTokenSource();
        var operationTask = Task.Run(() => operation(cancellation.Token));
        var completed = await Task.WhenAny(operationTask, Task.Delay(StepTimeout));
        if (completed == operationTask || operationTask.IsCompleted)
        {
            var result = await operationTask;
            testContext.WriteLine($"[{DateTimeOffset.UtcNow:O}] COMPLETE: {step}");
            return result;
        }

        testContext.WriteLine($"[{DateTimeOffset.UtcNow:O}] TIMEOUT: {step}; requesting cancellation.");
        _ = Task.Run(() =>
        {
            try
            {
                cancellation.Cancel();
            }
            catch
            {
            }
        });

        try
        {
            await operationTask.WaitAsync(TimeSpan.FromSeconds(2));
        }
        catch
        {
        }

        if (!operationTask.IsCompleted)
        {
            _ = operationTask.ContinueWith(
                static task => _ = task.Exception,
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }

        throw new AssertFailedException(
            $"Regular synchronization end-to-end step '{step}' did not complete within " +
            $"{StepTimeout.TotalSeconds:0} seconds.");
    }


    internal async Task RunStepAsync(
        string step,
        Func<CancellationToken, Task> operation)
    {
        await RunStepAsync<object?>(
            step,
            async ct =>
            {
                await operation(ct);
                return null;
            });
    }
}
