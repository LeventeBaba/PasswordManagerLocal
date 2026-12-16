using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Internal.Serialization;

namespace PasswordManagerLocal.Common.Tests.TestInfrastructure.Services.TestDoubles;

internal sealed class FailCommitUnitOfWork(IUnitOfWork inner) : IUnitOfWork
{
    public async Task<IUnitOfWorkTransaction> BeginTransactionAsync(CancellationToken ct = default) =>
        new FailCommitTransaction(await inner.BeginTransactionAsync(ct));


    public Task<int> FlushWritesAsync(CancellationToken ct = default) => inner.FlushWritesAsync(ct);


    public void DiscardPendingWrites() => inner.DiscardPendingWrites();
}
