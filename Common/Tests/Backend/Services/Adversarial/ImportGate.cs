using Google.Protobuf;
using PasswordManagerLocal.Common.Backend.Sync.Enrollment;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Enrollment;
using PasswordManagerLocal.Common.Backend.Services.Enrollment;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Net.Sockets;
using System.Net;
using System.Security.Authentication;
using System.Security.Cryptography;
using static PasswordManagerLocal.Common.Tests.TestInfrastructure.EnrollmentIntegrationTestSupport;

namespace PasswordManagerLocal.Common.Tests.Backend.Services.Adversarial;

internal sealed class ImportGate(IDeviceEnrollmentSnapshotImporterService inner, bool failFirst)
    : IDeviceEnrollmentSnapshotImporterService
{
    private int _entries;
    public TaskCompletionSource FirstEntry { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource SecondEntry { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource ReleaseFirst { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public async Task ImportAsync(IServiceProvider services, DeviceEnrollmentSnapshot snapshot, CancellationToken ct = default)
    {
        if (Interlocked.Increment(ref _entries) == 1)
        {
            FirstEntry.TrySetResult();
            await ReleaseFirst.Task.WaitAsync(ct);
            if (failFirst)
                throw new InvalidDataException("Controlled test import failure.");
        }
        else
        {
            SecondEntry.TrySetResult();
        }

        await inner.ImportAsync(services, snapshot, ct);
    }
}
