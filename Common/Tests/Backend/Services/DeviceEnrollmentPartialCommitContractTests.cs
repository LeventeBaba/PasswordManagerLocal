using Google.Protobuf;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Abstractions.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Exceptions;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Services;
using PasswordManagerLocal.Common.Backend.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Sync.Enrollment;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Models.Runtime;
using PasswordManagerLocal.Common.Backend.Services.Enrollment;
using PasswordManagerLocal.Common.Tests.Fakes.Discovery;
using PasswordManagerLocal.Common.Tests.Fakes.Enrollment;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Delivery;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using PasswordManagerLocal.Common.Core.Exceptions.Devices;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class DeviceEnrollmentPartialCommitContractTests
{
    private static readonly Guid RemoteDeviceId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid RemoteOriginInstanceId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly byte[] RemoteSignPublicKey = Enumerable.Repeat((byte)0x41, 32).ToArray();
    private static readonly byte[] RemoteAgreementPublicKey = Enumerable.Repeat((byte)0x42, 32).ToArray();
    private const string RemoteTlsFingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task InvalidEnrollmentCodeIsRejectedBeforeAnyEnrollmentCommitExists()
    {
        using var host = new BackendTestHost();
        var (token, userId) = await RegisterSyncingUserAsync(host, "enrollment-invalid-code");
        using var service = CreateService(host.Services);

        var exception = await Assert.ThrowsExactlyAsync<DeviceEnrollmentException>(() =>
            service.AddDeviceByCodeAsync(token, "not-an-enrollment-code"));
        var commits = await host.Services.GetRequiredService<IDeviceEnrollmentCommitRepository>()
            .ListForUserAsync(userId);

        Assert.AreEqual(DeviceEnrollmentErrorCode.InvalidCode, exception.ErrorCode);
        Assert.IsTrue(exception.IsKnownNotCommitted);
        Assert.IsEmpty(commits);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task TargetMissingBeforeCommitDoesNotRecordAnEnrollmentCommit()
    {
        using var host = new BackendTestHost();
        var (token, userId) = await RegisterSyncingUserAsync(host, "enrollment-target-missing");
        var transport = new FakeSyncTransportClientService
        {
            EnrollmentInfoReply = new GetDeviceEnrollmentInfoReply
            {
                Ok = false,
                ErrorCode = DeviceEnrollmentErrorCode.NewDeviceNotFound.ToString(),
                Error = "The target device was not found."
            }
        };
        using var service = CreateService(host.Services, transport);
        var code = CreateRemoteEnrollmentCode();

        var exception = await Assert.ThrowsExactlyAsync<DeviceEnrollmentException>(() =>
            service.AddDeviceByCodeAsync(token, code));
        var commits = await host.Services.GetRequiredService<IDeviceEnrollmentCommitRepository>()
            .ListForUserAsync(userId);

        Assert.AreEqual(DeviceEnrollmentErrorCode.NewDeviceNotFound, exception.ErrorCode);
        Assert.IsTrue(exception.IsKnownNotCommitted);
        Assert.IsEmpty(commits);
        Assert.AreEqual(1, transport.EnrollmentInfoCalls);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public async Task IdentityMismatchBeforeCommitDoesNotRecordAnEnrollmentCommit()
    {
        using var host = new BackendTestHost();
        var (token, userId) = await RegisterSyncingUserAsync(host, "enrollment-identity-mismatch");
        var transport = new FakeSyncTransportClientService
        {
            EnrollmentInfoReply = CreateSuccessfulEnrollmentInfoReply(new string('C', 64))
        };
        using var service = CreateService(host.Services, transport);
        var code = CreateRemoteEnrollmentCode(new string('A', 64));

        var exception = await Assert.ThrowsExactlyAsync<DeviceEnrollmentException>(() =>
            service.AddDeviceByCodeAsync(token, code));
        var commits = await host.Services.GetRequiredService<IDeviceEnrollmentCommitRepository>()
            .ListForUserAsync(userId);

        Assert.AreEqual(DeviceEnrollmentErrorCode.DeviceIdentityConflict, exception.ErrorCode);
        Assert.IsTrue(exception.IsKnownNotCommitted);
        Assert.IsEmpty(commits);
        Assert.AreEqual(1, transport.EnrollmentInfoCalls);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task FullEnrollmentSuccessMarksTheAuthoritativeCommitTransferred()
    {
        using var host = new BackendTestHost();
        var (token, userId) = await RegisterSyncingUserAsync(host, "enrollment-full-success");
        var transport = new FakeSyncTransportClientService
        {
            EnrollmentInfoReply = CreateMatchingEnrollmentInfoReply(),
            EnrollmentCompletionReply = new CompleteDeviceEnrollmentReply { Ok = true }
        };
        using var service = CreateService(host.Services, transport);

        await service.AddDeviceByCodeAsync(token, CreateRemoteEnrollmentCode());
        var commits = await host.Services.GetRequiredService<IDeviceEnrollmentCommitRepository>()
            .ListForUserAsync(userId);

        Assert.HasCount(1, commits);
        Assert.AreEqual(DeviceEnrollmentCommitStatus.Transferred, commits[0].Status);
        Assert.AreEqual(RemoteDeviceId, commits[0].TargetDeviceId);
        Assert.IsNotNull(commits[0].CompletedAtUtc);
        Assert.AreEqual(1, transport.EnrollmentInfoCalls);
        Assert.AreEqual(1, transport.EnrollmentCompletionCalls);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    public async Task SnapshotTransferFailurePreservesARecoverablePartialCommit()
    {
        var transport = new FakeSyncTransportClientService
        {
            EnrollmentInfoReply = CreateMatchingEnrollmentInfoReply(),
            EnrollmentCompletionException = new IOException("snapshot response was lost")
        };

        var exception = await ExerciseRecoverableTransferFailureAsync(transport);

        Assert.IsFalse(exception.RequiresProcessRestart);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Integration")]
    [DataRow(DeviceEnrollmentErrorCode.DeviceIdentityConflict, false)]
    [DataRow(DeviceEnrollmentErrorCode.UnsupportedDatabaseVersion, true)]
    public async Task RejectedTransferAfterCommitPreservesRecoveryAndClassifiesRestart(
        DeviceEnrollmentErrorCode errorCode, bool requiresRestart)
    {
        var transport = new FakeSyncTransportClientService
        {
            EnrollmentInfoReply = CreateMatchingEnrollmentInfoReply(),
            EnrollmentCompletionReply = CreateRejectedCompletionReply(errorCode)
        };

        var exception = await ExerciseRecoverableTransferFailureAsync(transport);

        Assert.AreEqual(errorCode, exception.ErrorCode);
        Assert.AreEqual(requiresRestart, exception.RequiresProcessRestart);
    }


    [TestMethod]
    [TestCategory("Backend")]
    [TestCategory("Unit")]
    public void EnrollmentExceptionRequiresExplicitRollbackCertaintyForUnknownFailures()
    {
        var uncertain = new DeviceEnrollmentException("uncertain transaction outcome");
        var rolledBack = new DeviceEnrollmentException(
            DeviceEnrollmentErrorCode.Unknown,
            "known rollback",
            isKnownNotCommitted: true);

        Assert.IsFalse(uncertain.IsKnownNotCommitted);
        Assert.IsTrue(rolledBack.IsKnownNotCommitted);
    }


    private static async Task<(Guid Token, Guid UserId)> RegisterSyncingUserAsync(BackendTestHost host, string username)
    {
        var endpoints = host.Services.GetRequiredService<PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints>();
        var token = await endpoints.RegisterAsync(host.CreateValidRegistrationRequest(username));
        await endpoints.SetLocalUserSyncOnAsync(token, true);
        var user = await host.Services.GetRequiredService<IUserLookupService>().GetAndVerifyUserAsync(token);
        return (token, user.UId);
    }


    private static async Task<DeviceEnrollmentPartiallyCommittedException> ExerciseRecoverableTransferFailureAsync(
        FakeSyncTransportClientService transport)
    {
        using var host = new BackendTestHost();
        var (token, userId) = await RegisterSyncingUserAsync(host, "enrollment-transfer-failure");
        using var service = CreateService(host.Services, transport);

        var exception = await Assert.ThrowsExactlyAsync<DeviceEnrollmentPartiallyCommittedException>(() =>
            service.AddDeviceByCodeAsync(token, CreateRemoteEnrollmentCode()));
        var commits = await host.Services.GetRequiredService<IDeviceEnrollmentCommitRepository>().ListForUserAsync(userId);

        var commit = commits.Single();
        Assert.AreEqual(DeviceEnrollmentCommitStatus.TransferFailed, commit.Status);
        Assert.AreEqual(commit.CommitId, exception.EnrollmentCommitId);
        Assert.AreEqual(RemoteDeviceId, exception.TargetDeviceId);
        Assert.AreEqual(RemoteOriginInstanceId, exception.TargetOriginInstanceId);
        Assert.IsTrue(exception.RecoveryAvailable);
        Assert.IsTrue(exception.TransferPending);
        Assert.IsTrue(exception.RequiresSignedRemovalToUndo);
        Assert.AreEqual(1, transport.EnrollmentCompletionCalls);
        return exception;
    }


    private static string CreateRemoteEnrollmentCode(string? fingerprint = null) =>
        DeviceEnrollmentCode.Create(new DeviceEnrollmentDirectEndpointInfo
        {
            DeviceId = RemoteDeviceId,
            OriginInstanceId = RemoteOriginInstanceId,
            DeviceType = DeviceType.WindowsPc,
            TlsCertFingerprint = fingerprint ?? RemoteTlsFingerprint,
            SignPublicKey = RemoteSignPublicKey.ToArray(),
            AgreementPublicKey = RemoteAgreementPublicKey.ToArray(),
            Port = 26688,
            Hosts = ["192.168.1.50"]
        }).Code;


    private static GetDeviceEnrollmentInfoReply CreateMatchingEnrollmentInfoReply() =>
        new()
        {
            Ok = true,
            DeviceId = RemoteDeviceId.ToString("N"),
            OriginInstanceId = RemoteOriginInstanceId.ToString("N"),
            DeviceType = (uint)DeviceType.WindowsPc,
            TlsCertFingerprint = RemoteTlsFingerprint,
            SignPub = ByteString.CopyFrom(RemoteSignPublicKey),
            AgreementPub = ByteString.CopyFrom(RemoteAgreementPublicKey)
        };


    private static GetDeviceEnrollmentInfoReply CreateSuccessfulEnrollmentInfoReply(string fingerprint) =>
        new()
        {
            Ok = true,
            DeviceId = Guid.Parse("66666666-6666-6666-6666-666666666666").ToString("N"),
            OriginInstanceId = Guid.Parse("77777777-7777-7777-7777-777777777777").ToString("N"),
            DeviceType = (uint)DeviceType.WindowsPc,
            TlsCertFingerprint = fingerprint,
            SignPub = ByteString.CopyFrom(Enumerable.Repeat((byte)0x61, 32).ToArray()),
            AgreementPub = ByteString.CopyFrom(Enumerable.Repeat((byte)0x62, 32).ToArray())
        };


    private static CompleteDeviceEnrollmentReply CreateRejectedCompletionReply(DeviceEnrollmentErrorCode errorCode) =>
        new()
        {
            Ok = false,
            ErrorCode = errorCode.ToString(),
            Error = "The target rejected the enrollment import."
        };


    private static DeviceEnrollmentService CreateService(
        IServiceProvider services,
        FakeSyncTransportClientService? transport = null)
    {
        var identity = services.GetRequiredService<IDeviceIdentityService>();
        var endpointRegistry = services.GetRequiredService<IDiscoveredDeviceEndpointRegistry>();
        var runtime = services.GetRequiredService<ISyncRuntimeService>();
        transport ??= new FakeSyncTransportClientService();
        var networkAddresses = new FakeLocalNetworkAddressService();
        var snapshotService = new EnrollmentContractSnapshotService(new DeviceEnrollmentSnapshotService(identity));
        var localLinks = new DeviceEnrollmentLocalLinkService(identity);
        var executionProfileProvider = new FakeBackendExecutionProfileProvider();
        executionProfileProvider.SetProfile(
            new BackendExecutionProfile(
                TimeSpan.FromSeconds(15),
                TimeSpan.FromSeconds(15),
                TimeSpan.FromSeconds(35)),
            isInteractive: true);
        var service = new DeviceEnrollmentService(
            services.GetRequiredService<IServiceScopeFactory>(),
            identity,
            endpointRegistry,
            runtime,
            new FakeLocalDiscoveryService(),
            new DeviceEnrollmentEndpointService(identity, transport, networkAddresses),
            new DeviceEnrollmentRegistrationService(identity, endpointRegistry, networkAddresses, localLinks),
            snapshotService,
            new DeviceEnrollmentSnapshotTransferService(identity, transport, snapshotService),
            new DeviceEnrollmentSnapshotImporterService(identity, localLinks),
            services.GetRequiredService<IInteractiveUserDataStateAccessor>(),
            executionProfileProvider);
        service.OpenInteractiveAdmission();
        return service;
    }
}
