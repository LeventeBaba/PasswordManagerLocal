using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Recovery;
using PasswordManagerLocal.Common.Backend.Internal.Serialization;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class InterruptedJournalService(IUserRecoveryJournalService inner) : IUserRecoveryJournalService
{
    public Task<Guid> StageAsync(Guid userId, byte[] snapshot, CancellationToken ct = default) => inner.StageAsync(userId, snapshot, ct);


    public Task<bool> CompleteAsync(Guid id, CancellationToken ct = default) => throw new IOException("Injected interruption before verification cleanup.");


    public Task MaintainAsync(CancellationToken ct = default) => inner.MaintainAsync(ct);
}
