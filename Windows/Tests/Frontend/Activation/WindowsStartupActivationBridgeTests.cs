using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Windows.Frontend.Activation;

namespace PasswordManagerLocal.Windows.Tests.Frontend.Activation;

[TestClass]
public sealed class WindowsStartupActivationBridgeTests
{
    [TestMethod]
    public async Task EarlyRequestsAreAcceptedAndCoalescedUntilPresentationIsReady()
    {
        var target = new RecordingWindowActivationBridge();
        using var bridge = new WindowsStartupActivationBridge(target);

        Assert.IsTrue(await bridge.ActivateAsync());
        Assert.IsTrue(await bridge.ActivateAsync());
        Assert.AreEqual(0, target.Calls);
        bridge.MarkPresentationReady();
        Assert.AreEqual(1, target.Calls);
        bridge.MarkPresentationReady();
        Assert.AreEqual(1, target.Calls);
    }


    [TestMethod]
    public async Task ClosingBeforePresentationDiscardsPendingActivation()
    {
        var target = new RecordingWindowActivationBridge();
        using var bridge = new WindowsStartupActivationBridge(target);
        Assert.IsTrue(await bridge.ActivateAsync());

        bridge.Stop();
        bridge.MarkPresentationReady();

        Assert.IsFalse(await bridge.ActivateAsync());
        Assert.AreEqual(0, target.Calls);
    }


    [TestMethod]
    public async Task StopCancelsAnActivationAlreadyQueuedToTheUiDispatcher()
    {
        var target = new RecordingWindowActivationBridge { WaitForCancellation = true };
        using var bridge = new WindowsStartupActivationBridge(target);
        bridge.MarkPresentationReady();
        var activation = bridge.ActivateAsync();
        Assert.AreEqual(1, target.Calls);
        Assert.IsFalse(activation.IsCompleted);

        bridge.Stop();

        Assert.IsFalse(await activation);
        Assert.IsTrue(target.LastToken.IsCancellationRequested);
    }
}
