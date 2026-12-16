using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace PasswordManagerLocal.Common.Tests.Architecture;

[TestClass]
public sealed class RecoveryEnrollmentSecurityArchitectureTests
{
    [TestMethod]
    [TestCategory("EnrollmentSecurity")]
    public void FaultRecoveryAndHistoryCleanup_CannotStartEnrollmentOrTransferBootstrap()
    {
        var root = TestRepository.Root;
        var backend = Path.Combine(root, "Common", "Backend");
        string[] requiredFiles =
        [
            "SelfDiagnosticsService.cs", "UserSyncFaultService.cs", "UserCanonicalHealthService.cs",
            "UserDataRecoveryCoordinatorService.cs", "UserSnapshotInboxService.cs", "UserSnapshotMergeCoordinatorService.cs",
            "UserDataRecoveryHostedService.cs", "UserRecoveryJournalService.cs", "UserRecoveryJournalHostedService.cs",
            "UserRecoverySessionService.cs", "UserDeviceDisconnectionService.cs", "UserForkRecoveryService.cs",
            "UserAccountDeletionCleanupService.cs"
        ];
        var files = TestRepository.EnumerateProductionFiles(backend, "*.cs")
            .Where(path => Path.GetFileName(path).StartsWith("SelfDiagnostics", StringComparison.Ordinal) ||
                requiredFiles.Contains(Path.GetFileName(path), StringComparer.Ordinal))
            .ToArray();
        CollectionAssert.IsSubsetOf(requiredFiles, files.Select(path => Path.GetFileName(path)!).ToArray());
        var forbiddenCalls = new Regex(@"\b(?:StartEnrollmentAsync|StartDeviceEnrollmentAsync|AddDeviceByCodeAsync|BeginEnrollmentOnlyAsync|RegisterRemoteDeviceAsync|RegisterIncomingEnrollmentSourceEndpointAsync|AuthorizeAdditionAsync|CreateAppliedDeviceAdditionUnderLifecycleAsync|CreateGenesisAsync|TransferSnapshotAsync|ImportSnapshotAsync)\s*\(");
        var forbiddenDependencies = new Regex(@"\b(?:IDeviceEnrollmentService|IDeviceEnrollmentRegistrationService|IDeviceEnrollmentSnapshotTransferService|IDeviceEnrollmentSnapshotImporterService|IDeviceEnrollmentSnapshotService|DeviceIdentityService)\b");
        foreach (var file in files)
        {
            var source = File.ReadAllText(file);
            Assert.IsFalse(forbiddenCalls.IsMatch(source), Path.GetRelativePath(root, file));
            Assert.IsFalse(forbiddenDependencies.IsMatch(source), Path.GetRelativePath(root, file));
        }
    }


    [TestMethod]
    [TestCategory("EnrollmentSecurity")]
    public void DatabaseResetAndRecoveryGuidanceCannotGrantMembershipOrDeleteAccountsGlobally()
    {
        var root = TestRepository.Root;
        foreach (var relative in new[]
        {
            "Common/Backend/Persistence/BackendStorageCleaner.cs",
            "Common/Backend/Hosting/BackendRuntime.cs",
            "Common/Frontend/ViewModels/Shell/MainViewModel.cs",
            "Windows/Agent/DatabaseReset/WindowsAgentDatabaseResetCoordinator.cs"
        })
        {
            var source = File.ReadAllText(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
            Assert.IsFalse(Regex.IsMatch(source,
                @"\b(?:StartEnrollmentAsync|StartDeviceEnrollmentAsync|AddDeviceByCodeAsync|AuthorizeAdditionAsync|CreateGenesisAsync|TransferSnapshotAsync|ImportSnapshotAsync|DeleteUserAccountAsync)\s*\("), relative);
        }
    }
}
