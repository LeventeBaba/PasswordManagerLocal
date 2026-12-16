using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class FrontendStatusPollingArchitectureTests
{
    [TestMethod]
    public void AuthenticationAndEnrollmentStatusHaveNoRecurringFrontendLoops()
    {
        var root = TestRepository.Root;
        var mainViewModel = File.ReadAllText(Path.Combine(
            root, "Common", "Frontend", "ViewModels", "Shell", "MainViewModel.cs"));
        var loginViewModel = File.ReadAllText(Path.Combine(
            root, "Common", "Frontend", "ViewModels", "Auth", "LoginViewModel.cs"));

        Assert.IsFalse(mainViewModel.Contains("DispatcherTimer", StringComparison.Ordinal));
        Assert.IsFalse(mainViewModel.Contains("EnsureSessionMonitor", StringComparison.Ordinal));
        Assert.IsFalse(mainViewModel.Contains("CheckAllSessionsAsync", StringComparison.Ordinal));
        Assert.IsFalse(loginViewModel.Contains("StartStatusPolling", StringComparison.Ordinal));
        Assert.IsFalse(loginViewModel.Contains("_deviceTransferPolling", StringComparison.Ordinal));
        Assert.IsFalse(loginViewModel.Contains("Task.Delay(TimeSpan.FromSeconds(2)", StringComparison.Ordinal));
        StringAssert.Contains(mainViewModel, "IFrontendDeadlineScheduler");
        StringAssert.Contains(loginViewModel, "IFrontendDeadlineScheduler");
    }
}
