using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Internal.Serialization;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure.Services.TestDoubles;

internal sealed class FailCommitTransaction(IUnitOfWorkTransaction inner) : IUnitOfWorkTransaction
{
    public Task CommitAsync(CancellationToken ct = default) => throw new IOException("Injected failure before commit.");


    public Task RollbackAsync(CancellationToken ct = default) => inner.RollbackAsync(ct);


    public ValueTask DisposeAsync() => inner.DisposeAsync();
}
