using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Windows.Frontend.AgentConnection;
using PasswordManagerLocal.Windows.IPC.Coordination;
using PasswordManagerLocal.Windows.Tests.Fakes.Frontend;

namespace PasswordManagerLocal.Windows.Tests.Frontend.AgentClient;

[TestClass]
public sealed class WindowsAgentLauncherTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task UiLaunchSelectsAgentExecutableAndArguments(bool unifiedExecutable)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"Password Manager ő {Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        var agentPath = Path.Combine(directory, unifiedExecutable
            ? WindowsExecutableNames.UiExecutableFileName
            : WindowsExecutableNames.AgentExecutableFileName);
        await File.WriteAllBytesAsync(agentPath, Array.Empty<byte>());
        try
        {
            var processLauncher = new FakeWindowsAgentProcessLauncher();
            var launcher = new WindowsAgentLauncher(directory, processLauncher, unifiedExecutable);

            Assert.IsTrue(await launcher.LaunchAsync());
            Assert.AreEqual(1, processLauncher.StartCount);
            Assert.IsNotNull(processLauncher.LastStartInfo);
            Assert.AreEqual(agentPath, processLauncher.LastStartInfo.FileName);
            Assert.AreEqual(directory, processLauncher.LastStartInfo.WorkingDirectory);
            Assert.IsFalse(processLauncher.LastStartInfo.UseShellExecute);
            CollectionAssert.AreEqual(
                unifiedExecutable
                    ? new[] { WindowsAgentLaunchArguments.AgentRole, WindowsAgentLaunchArguments.UiRequested }
                    : new[] { WindowsAgentLaunchArguments.UiRequested },
                processLauncher.LastStartInfo.ArgumentList.ToArray());
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }


    [TestMethod]
    public async Task MissingSiblingAgentDoesNotStartAProcess()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var processLauncher = new FakeWindowsAgentProcessLauncher();
            var launcher = new WindowsAgentLauncher(directory, processLauncher);

            Assert.IsFalse(await launcher.LaunchAsync());
            Assert.AreEqual(0, processLauncher.StartCount);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
