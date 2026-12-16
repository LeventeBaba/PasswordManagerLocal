using Microsoft.VisualStudio.TestTools.UnitTesting;
using System.Text.RegularExpressions;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class WindowsRuntimeSourceArchitectureTests
{
    [TestMethod]
    public void AgentIsOnlyWindowsProductionCallerOfRuntimeFactory()
    {
        var root = TestRepository.Root;
        var productionSources = TestRepository.EnumerateProductionFiles(root, "*.cs")
            .ToArray();
        var callers = productionSources
            .Where(path => File.ReadAllText(path).Contains(
                "WindowsBackendRuntimeFactory.Create",
                StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(root, path))
            .ToArray();

        CollectionAssert.AreEqual(
            new[] { Path.Combine("Windows", "Agent", "Backend", "WindowsAgentBackendRuntimeOwner.cs") },
            callers);
    }


    [TestMethod]
    public void WindowsUiStartupAcquiresOwnershipBeforeStartingBackendConnectionInBackground()
    {
        var program = File.ReadAllText(Path.Combine(
            TestRepository.Root, "Windows", "Frontend", "Program.cs"));
        var lockIndex = program.IndexOf("names.UiLockFilePath", StringComparison.Ordinal);
        var primaryIndex = program.IndexOf("WindowsUiInstanceRole.Primary", StringComparison.Ordinal);
        var identityIndex = program.IndexOf("new WindowsUiIpcIdentity", StringComparison.Ordinal);
        var controlIndex = program.IndexOf("new WindowsAgentControlConnection(", StringComparison.Ordinal);
        var endpointIndex = program.IndexOf("new WindowsNamedPipeFrontendBackendClient(", StringComparison.Ordinal);
        var activationIndex = program.IndexOf("activationServer.StartAsync(", StringComparison.Ordinal);
        var backgroundConnection = Regex.Match(program,
            @"var\s+(?<task>\w+)\s*=\s*Task\.Run\(\s*\(\)\s*=>\s*backendClient\.ConnectAsync\(",
            RegexOptions.CultureInvariant);
        var contextIndex = program.IndexOf("new FrontendApplicationContext", StringComparison.Ordinal);
        var frontendIndex = program.IndexOf("BuildAvaloniaApp(frontendContext)", StringComparison.Ordinal);

        Assert.IsTrue(lockIndex >= 0, "UI process ownership must be established first.");
        Assert.IsTrue(primaryIndex > lockIndex);
        Assert.IsTrue(identityIndex > primaryIndex);
        Assert.IsTrue(controlIndex > identityIndex);
        Assert.IsTrue(endpointIndex > controlIndex);
        Assert.IsTrue(activationIndex > endpointIndex, "Early activation must be served before backend startup.");
        Assert.IsTrue(backgroundConnection.Success, "Backend connection must start as background work.");
        Assert.IsTrue(backgroundConnection.Index > activationIndex);
        Assert.IsTrue(contextIndex > backgroundConnection.Index);
        Assert.IsTrue(frontendIndex > contextIndex);

        var taskName = Regex.Escape(backgroundConnection.Groups["task"].Value);
        Assert.IsTrue(Regex.IsMatch(program,
            @"backendConnectionStartup:\s*" + taskName + @"\b", RegexOptions.CultureInvariant),
            "The frontend must join the same owned connection task.");
        var beforeFrontend = program[..frontendIndex];
        Assert.IsFalse(Regex.IsMatch(beforeFrontend,
            @"await\s+" + taskName + @"\b|\b" + taskName + @"\s*\.(?:GetAwaiter|Wait|Result)\b",
            RegexOptions.CultureInvariant), "Starting Avalonia must not wait for the background connection.");
        Assert.IsFalse(Regex.IsMatch(beforeFrontend,
            @"(?:agentConnection|backendClient)\.(?:ConnectAsync|WaitUntilReadyAsync)\([^;]*?\)\s*\.(?:GetAwaiter|Wait|Result)\b",
            RegexOptions.CultureInvariant), "Agent/backend readiness must not synchronously gate Avalonia startup.");
    }


    [TestMethod]
    public void DesktopShowsPreparedPresentationBeforeContinuingBackendInitialization()
    {
        var app = File.ReadAllText(Path.Combine(
            TestRepository.Root, "Common", "Frontend", "App.cs"));
        var prepareIndex = app.IndexOf("await session.PreparePresentationAsync();", StringComparison.Ordinal);
        var showIndex = app.IndexOf("mainWindow.Show();", StringComparison.Ordinal);
        var continueIndex = app.IndexOf("_ = CompleteDesktopInitializationAsync(session);", StringComparison.Ordinal);

        Assert.IsTrue(prepareIndex >= 0, "The selected theme and local UI graph must be prepared.");
        Assert.IsTrue(showIndex > prepareIndex, "The window must not appear before appearance preparation.");
        Assert.IsTrue(continueIndex > showIndex, "Full initialization continues after the themed window is shown.");
        Assert.IsFalse(Regex.IsMatch(app[..showIndex], @"await\s+session\.InitializeAsync\(",
            RegexOptions.CultureInvariant), "The first window must not wait for Remember Me or backend initialization.");
    }


    [TestMethod]
    public void WindowsUiReusesOneIdentityForControlAndEndpointConnectors()
    {
        var program = File.ReadAllText(Path.Combine(
            TestRepository.Root,
            "Windows",
            "Frontend",
            "Program.cs"));

        Assert.AreEqual(1, CountOccurrences(program, "new WindowsUiIpcIdentity"));
        Assert.IsTrue(Regex.IsMatch(
            program,
            @"names\.ControlPipeName,\s*identity,",
            RegexOptions.CultureInvariant));
        Assert.IsTrue(Regex.IsMatch(
            program,
            @"names\.EndpointPipeName,\s*identity",
            RegexOptions.CultureInvariant));
        Assert.IsFalse(program.Contains("identity.ProcessId", StringComparison.Ordinal));
        Assert.IsFalse(program.Contains("identity.InstanceId", StringComparison.Ordinal));
    }


    [TestMethod]
    public void UiEntryPointWiresShutdownAndEndpointClientCancelsLifetimeBeforeDisposingConnections()
    {
        var root = TestRepository.Root;
        var program = File.ReadAllText(Path.Combine(root, "Windows", "Frontend", "Program.cs"));
        var client = File.ReadAllText(Path.Combine(root, "Windows", "EndpointRpc", "Client", "Lifecycle", "WindowsNamedPipeFrontendBackendClient.cs"));

        StringAssert.Contains(program, "new WindowsUiProcessShutdownCoordinator()");
        StringAssert.Contains(program, ".ShutdownAsync(");
        StringAssert.Contains(program, "using var uiProcessLock");
        var cancel = client.IndexOf("_lifetimeSource.Cancel()", StringComparison.Ordinal);
        Assert.IsTrue(cancel >= 0);
        var endpointDispose = client.IndexOf("await DisposeEndpointConnectionLockedAsync()", cancel, StringComparison.Ordinal);
        Assert.IsTrue(endpointDispose > cancel);
        var controlDispose = client.IndexOf("await _agentConnection.DisposeAsync()", endpointDispose, StringComparison.Ordinal);
        Assert.IsTrue(controlDispose > endpointDispose);
    }


    [TestMethod]
    public void WindowsBackgroundSettingUsesAgentIpcWithoutDirectFileOrRegistryOwnership()
    {
        var root = TestRepository.Root;
        var windowsDirectory = Path.Combine(
            root,
            "Windows",
            "Frontend");
        var source = ReadSources(windowsDirectory);
        var program = File.ReadAllText(Path.Combine(windowsDirectory, "Program.cs"));
        var settingsView = File.ReadAllText(Path.Combine(
            root,
            "Common",
            "Frontend",
            "Views",
            "Settings",
            "SettingsView.axaml"));

        StringAssert.Contains(program, "new WindowsAgentBackgroundSyncSettingsClient(agentConnection)");
        StringAssert.Contains(source, "GetBackgroundSyncStateAsync");
        StringAssert.Contains(source, "SetBackgroundSyncEnabledAsync");
        StringAssert.Contains(settingsView, "IsBackgroundSyncToggleEnabled");
        Assert.IsFalse(source.Contains("FileBackgroundSyncSettingsStore", StringComparison.Ordinal));
        // The installer maintenance command may remove its own sign-in entry after
        // explicit data removal. The running frontend must use the Agent for settings.
        var currentUserRegistryReaders = TestRepository.EnumerateProductionFiles(windowsDirectory, "*.cs")
            .Where(path => File.ReadAllText(path).Contains("Registry.CurrentUser", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(windowsDirectory, path))
            .ToArray();
        CollectionAssert.AreEqual(
            new[] { Path.Combine("Installation", "WindowsInteractiveUninstall.cs") },
            currentUserRegistryReaders);
        Assert.IsFalse(source.Contains("BackgroundSyncSettingsFileName", StringComparison.Ordinal));
    }


    [TestMethod]
    public void DatabaseResetClearsSqlitePoolsAfterRuntimeDisposalAndBeforeDeletion()
    {
        var root = TestRepository.Root;
        var runtime = File.ReadAllText(Path.Combine(
            root,
            "Common",
            "Backend",
            "Hosting",
            "BackendRuntime.cs"));
        var cleaner = File.ReadAllText(Path.Combine(
            root,
            "Common",
            "Backend",
            "Persistence",
            "BackendStorageCleaner.cs"));

        Assert.AreEqual(1, CountOccurrences(runtime, "_storageCleaner.ClearSqlitePools()"));
        Assert.AreEqual(1, CountOccurrences(runtime, "_storageCleaner.DeleteDatabaseFilesAsync("));
        var resetDisposeIndex = runtime.IndexOf("await DisposeCurrentHostCoreAsync()", StringComparison.Ordinal);
        var resetClearIndex = runtime.IndexOf("_storageCleaner.ClearSqlitePools()", resetDisposeIndex, StringComparison.Ordinal);
        var resetDeleteIndex = runtime.IndexOf("_storageCleaner.DeleteDatabaseFilesAsync(", resetClearIndex, StringComparison.Ordinal);

        Assert.IsTrue(resetDisposeIndex >= 0);
        Assert.IsTrue(resetClearIndex > resetDisposeIndex);
        Assert.IsTrue(resetDeleteIndex > resetClearIndex);
        StringAssert.Contains(cleaner, "SqliteConnection.ClearAllPools()");
        Assert.IsTrue(cleaner.IndexOf("marker.Flush", StringComparison.Ordinal) <
            cleaner.IndexOf("DeleteDatabaseFilesCore();", StringComparison.Ordinal));
        Assert.IsTrue(cleaner.IndexOf("DeleteDatabaseFilesCore();", StringComparison.Ordinal) <
            cleaner.IndexOf("File.Delete(_paths.DatabaseResetPendingPath)", StringComparison.Ordinal));
    }


    [TestMethod]
    public void AgentEntryPointReturnsShellFailureWhenFinalHostDisposalFails()
    {
        var source = File.ReadAllText(Path.Combine(
            TestRepository.Root,
            "Windows",
            "Agent",
            "Program.cs"));
        var disposeIndex = source.IndexOf(
            "host.DisposeAsync().AsTask().GetAwaiter().GetResult()",
            StringComparison.Ordinal);
        var catchIndex = source.IndexOf("catch", disposeIndex, StringComparison.Ordinal);
        var failureExitIndex = source.IndexOf(
            "exitCode = WindowsAgentExitCode.ShellFailure",
            catchIndex,
            StringComparison.Ordinal);
        var returnIndex = source.LastIndexOf("return (int)exitCode", StringComparison.Ordinal);

        Assert.IsTrue(disposeIndex >= 0);
        Assert.IsTrue(catchIndex > disposeIndex);
        Assert.IsTrue(failureExitIndex > catchIndex);
        Assert.IsTrue(returnIndex > failureExitIndex);
        StringAssert.Contains(source, "ShowShutdownFailure();");
    }


    [TestMethod]
    public void AgentIsTheOnlyWindowsProductionBackgroundSettingWriter()
    {
        var root = TestRepository.Root;
        var productionSources = TestRepository.EnumerateProductionFiles(Path.Combine(root, "Windows"), "*.cs")
            .ToArray();
        var windowsWriters = productionSources
            .Where(path => File.ReadAllText(path).Contains(
                "new FileBackgroundSyncSettingsStore",
                StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(root, path))
            .ToArray();

        CollectionAssert.AreEqual(
            new[] { Path.Combine("Windows", "Agent", "Program.cs") },
            windowsWriters);
    }


    [TestMethod]
    public void ProductionStartupRegistrationUsesOnlyCurrentUserRunAndAgentExecutable()
    {
        var root = TestRepository.Root;
        var backgroundDirectory = Path.Combine(
            root,
            "Windows",
            "Agent",
            "Background");
        var source = ReadSources(backgroundDirectory);
        var launchArgumentsSource = File.ReadAllText(Path.Combine(
            root,
            "Windows",
            "IPC",
            "Constants",
            "Launch",
            "WindowsAgentLaunchArguments.cs"));

        StringAssert.Contains(source, "Registry.CurrentUser");
        StringAssert.Contains(source, @"Software\Microsoft\Windows\CurrentVersion\Run");
        StringAssert.Contains(source, "PasswordManagerLocal.Agent");
        StringAssert.Contains(source, "PasswordManagerLocal.Windows.Agent.exe");
        StringAssert.Contains(source, "WindowsAgentLaunchArguments.Background");
        StringAssert.Contains(
            launchArgumentsSource,
            "public const string Background = \"--background\";");
        Assert.IsFalse(source.Contains("Registry.LocalMachine", StringComparison.Ordinal));
        Assert.IsFalse(source.Contains("HKEY_LOCAL_MACHINE", StringComparison.Ordinal));
        Assert.IsFalse(source.Contains("PasswordManagerLocal.exe", StringComparison.Ordinal));
    }


    [TestMethod]
    public void AgentStartupRegistrationFallsBackToTheCurrentApphostDirectory()
    {
        var source = File.ReadAllText(Path.Combine(
            TestRepository.Root,
            "Windows",
            "Agent",
            "Program.cs"));

        StringAssert.Contains(source, "Environment.ProcessPath");
        StringAssert.Contains(source, "Path.GetFileName(processPath)");
        StringAssert.Contains(source, "AppContext.BaseDirectory");
        StringAssert.Contains(source, "WindowsStartupRegistrationConstants.AgentExecutableFileName");
    }


    [TestMethod]
    public void DesktopWindowCloseWiresExplicitShutdownAndIndependentProcessExit()
    {
        var root = TestRepository.Root;
        var app = File.ReadAllText(Path.Combine(root, "Common", "Frontend", "App.cs"));
        var context = File.ReadAllText(Path.Combine(root, "Common", "Frontend", "FrontendApplicationContext.cs"));
        var program = File.ReadAllText(Path.Combine(root, "Windows", "Frontend", "Program.cs"));
        var exit = File.ReadAllText(Path.Combine(root, "Windows", "Frontend", "Lifecycle", "WindowsUiProcessExitController.cs"));
        var shutdown = File.ReadAllText(Path.Combine(root, "Windows", "Frontend", "Lifecycle", "WindowsUiProcessShutdownCoordinator.cs"));

        StringAssert.Contains(app, "desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;");
        StringAssert.Contains(app, "desktop.TryShutdown();");
        var closed = app.IndexOf("mainWindow.Closed += (_, _) =>", StringComparison.Ordinal);
        var exitRequest = app.IndexOf("DesktopExitRequested?.Invoke();", StringComparison.Ordinal);
        var desktopShutdown = app.IndexOf("TryShutdownDesktop(desktop);", StringComparison.Ordinal);
        Assert.IsTrue(closed >= 0);
        Assert.IsTrue(exitRequest > closed);
        Assert.IsTrue(desktopShutdown > exitRequest);
        StringAssert.Contains(context, "Action? desktopExitRequested = null");
        StringAssert.Contains(context, "DesktopExitRequested = desktopExitRequested;");
        StringAssert.Contains(program, "ShutdownMode.OnExplicitShutdown");
        StringAssert.Contains(program, "new WindowsUiProcessExitController(");
        StringAssert.Contains(program, "() => exitController.RequestExit()");
        StringAssert.Contains(exit, "IsBackground = false");
        StringAssert.Contains(exit, "_terminateProcess(exitCode);");
        StringAssert.Contains(exit, "StopAcceptanceAndReleaseLock(");
        StringAssert.Contains(shutdown, "Task.Factory.StartNew(");
    }


    private static int CountOccurrences(string value, string pattern)
    {
        var count = 0;
        var index = 0;
        while ((index = value.IndexOf(pattern, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += pattern.Length;
        }
        return count;
    }


    private static string ReadSources(string directory) => string.Join(
        Environment.NewLine,
        TestRepository.EnumerateProductionFiles(directory, "*.cs")
            .Select(File.ReadAllText));
}
