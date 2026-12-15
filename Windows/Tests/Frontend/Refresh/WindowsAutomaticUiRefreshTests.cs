using System.Runtime.ExceptionServices;
using Avalonia.Headless;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Models.Notifications;
using PasswordManagerLocal.Common.Tests.TestInfrastructure.Ui;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts;

namespace PasswordManagerLocal.Windows.Tests.EndpointRpc.Frontend;

/// <summary>
/// Runs the production Windows runtime client, UI-session wiring, forwarder, coordinator,
/// page view models, dispatcher and XAML bindings. Only the Agent/endpoint transports are
/// controlled. No input, F5, refresh command, or direct automatic-refresh call is injected.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class WindowsAutomaticUiRefreshTests
{
    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public Task PasswordAndProfileChangesReachVisibleControlsWithoutUserInput() =>
        RunScenarioAsync(async (fixture, token) =>
        {
            fixture.Progress.Record("Checking initial password control.");
            Assert.AreEqual("Initial password", fixture.Session.ViewModel!.PasswordsViewModel.Passwords.SingleOrDefault()?.Name,
                "The controlled RPC response must reach the view model before checking its XAML projection.");
            Assert.IsTrue(fixture.HasVisibleText("Initial password"));
            fixture.State.PasswordName = "Password from incoming sync";
            await fixture.DeliverAsync(FrontendChangeScope.Passwords, token);
            Assert.AreEqual("Password from incoming sync", fixture.Session.ViewModel!.PasswordsViewModel.Passwords.SingleOrDefault()?.Name);
            Assert.IsTrue(fixture.HasVisibleText("Password from incoming sync"),
                "The password list's actual TextBlock must update without F5 or pointer input.");
            Assert.IsFalse(fixture.HasVisibleText("Initial password"));

            ((System.Windows.Input.ICommand)fixture.Session.ViewModel!.ShowProfileCommand).Execute(null);
            fixture.State.FirstName = "SyncedFirstName";
            await fixture.DeliverAsync(FrontendChangeScope.UserProfile, token);
            Assert.IsTrue(fixture.HasVisibleText("SyncedFirstName"),
                "Profile XAML must display the new authoritative first name.");
        });


    [TestMethod]
    public Task DeviceRenameAndOnlineOfflineTransitionsReachVisibleControlsWithoutProbing() =>
        RunScenarioAsync(async (fixture, token) =>
        {
            fixture.Progress.Record("Navigating to devices.");
            var devicesLoaded = fixture.WaitForDevicesLoadedAsync(token);
            ((System.Windows.Input.ICommand)fixture.Session.ViewModel!.ShowDevicesCommand).Execute(null);
            await devicesLoaded;
            await fixture.FlushBindingsAsync(token);
            Assert.IsTrue(fixture.HasVisibleText("Initial remote device"));

            fixture.State.DeviceName = "Device renamed by sync";
            fixture.State.IsOnline = true;
            var renameNotificationStart = fixture.Transport.Operations.Count;
            await fixture.DeliverAsync(FrontendChangeScope.Devices | FrontendChangeScope.DevicePresence, token);
            Assert.IsTrue(fixture.Transport.Operations
                    .Skip(renameNotificationStart)
                    .Contains(EndpointOperationId.GetUserDevices),
                "A backend device notification must trigger the cached GetUserDevices endpoint read.");
            var device = fixture.Session.ViewModel.ProfileViewModel.Devices.Single();
            Assert.IsTrue(device.ShowOnlineStatus);
            Assert.IsTrue(fixture.HasVisibleText("Device renamed by sync"));
            Assert.IsTrue(fixture.HasVisibleText(device.OnlineStateText));

            fixture.State.IsOnline = false;
            var offlineNotificationStart = fixture.Transport.Operations.Count;
            await fixture.DeliverAsync(FrontendChangeScope.DevicePresence, token);
            Assert.IsTrue(fixture.Transport.Operations
                    .Skip(offlineNotificationStart)
                    .Contains(EndpointOperationId.GetUserDevices),
                "A backend presence notification must trigger another cached device read.");
            device = fixture.Session.ViewModel.ProfileViewModel.Devices.Single();
            Assert.IsTrue(device.ShowOfflineStatus);
            Assert.IsTrue(fixture.HasVisibleText(device.OnlineStateText));
        });


    [TestMethod]
    public Task ReconnectReconcilesMissedChangesAndDisposedSessionRejectsFurtherDelivery() =>
        RunScenarioAsync(async (fixture, token) =>
        {
            fixture.Agent.Deliver(FrontendChangeStreamEventKind.Disconnected, FrontendChangeScope.Everything);
            fixture.State.PasswordName = "Changed while disconnected";
            await fixture.DeliverAsync(FrontendChangeScope.Everything, token,
                FrontendChangeStreamEventKind.Connected);
            Assert.AreEqual("Changed while disconnected", fixture.Session.ViewModel!.PasswordsViewModel.Passwords.SingleOrDefault()?.Name);
            Assert.IsTrue(fixture.HasVisibleText("Changed while disconnected"));
            await fixture.DisposeSessionAsync();
            Assert.AreEqual(0, fixture.Agent.ReaderCount, "Session disposal must drain its stream reader.");
            var reads = fixture.Transport.Operations.Count;
            fixture.State.PasswordName = "Must not be read after close";
            fixture.Agent.Deliver(FrontendChangeStreamEventKind.Change, FrontendChangeScope.Passwords);
            // Disposal drains the old pump; it cannot admit another endpoint read.
            Assert.AreEqual(reads, fixture.Transport.Operations.Count);
            Assert.IsNull(fixture.Session.View.DataContext);
        });


    private async Task RunScenarioAsync(Func<UiRefreshFixture, CancellationToken, Task> scenario)
    {
        var progress = new UiTestProgress(line => TestContext.WriteLine(line));
        var sessionGate = new object();
        HeadlessUnitTestSession? headless = null;
        var shutdownRequested = false;
        await BoundedUiTestRunner.RunAsync(
            async token =>
            {
                progress.Record("Headless session startup.");
                var created = HeadlessUnitTestSession.StartNew(typeof(RefreshTestAppBuilder));
                bool disposeLateStartup;
                lock (sessionGate)
                {
                    disposeLateStartup = shutdownRequested;
                    if (!disposeLateStartup)
                        headless = created;
                }
                if (disposeLateStartup)
                {
                    BoundedUiTestRunner.ObserveFailure(Task.Run(async () => await created.DisposeAsync()));
                    throw new OperationCanceledException(token);
                }

                progress.Record("Headless dispatch queued.");
                await created.Dispatch<bool>(async () =>
                {
                    UiRefreshFixture? fixture = null;
                    Exception? failure = null;
                    try
                    {
                        progress.Record("Creating UI fixture.");
                        fixture = new UiRefreshFixture(progress);
                        await fixture.InitializeAsync(token);
                        await scenario(fixture, token);
                        progress.Record("Scenario assertions completed.");
                    }
                    catch (Exception exception)
                    {
                        failure = exception;
                        progress.Record($"UI body failed: {exception.GetType().Name}: {exception.Message}");
                    }
                    finally
                    {
                        if (fixture is not null)
                        {
                            try { await fixture.DisposeAsync(); }
                            catch (Exception exception)
                            {
                                failure = failure is null ? exception : new AggregateException(failure, exception);
                            }
                        }
                    }

                    if (failure is not null)
                        ExceptionDispatchInfo.Capture(failure).Throw();
                    return true;
                // Do not stop the dispatcher frame when the scenario deadline expires:
                // the canceled scenario still needs this UI loop for async cleanup.
                }, CancellationToken.None).ConfigureAwait(false);
                progress.Record("Headless dispatch completed.");
            },
            async () =>
            {
                HeadlessUnitTestSession? current;
                lock (sessionGate)
                {
                    shutdownRequested = true;
                    current = headless;
                }
                if (current is not null)
                    await current.DisposeAsync().ConfigureAwait(false);
            },
            progress,
            scenarioTimeout: TimeSpan.FromSeconds(20),
            completionGrace: TimeSpan.FromSeconds(15),
            shutdownTimeout: TimeSpan.FromSeconds(5)).ConfigureAwait(false);
    }
}
