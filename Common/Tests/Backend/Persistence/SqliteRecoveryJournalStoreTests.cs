using PasswordManagerLocal.Common.Backend.Persistence;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Persistence;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Repositories;
using PasswordManagerLocal.Common.Backend.Persistence.AccountStorage;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Persistence;

[TestClass]
[TestCategory("Backend")]
[TestCategory("Integration")]
public sealed class SqliteRecoveryJournalStoreTests
{
    [TestMethod]
    public async Task ReadbackUsesFlushedRowsAndReplacementRejectsAnOlderCiphertext()
    {
        await using var baseline = await SqliteRepositoryTestDatabase.CreateAsync();
        using var session = baseline.OpenSession();
        using var otherSession = baseline.OpenSession();
        var journal = new UserRecoveryJournalStore(session);
        var otherJournal = new UserRecoveryJournalStore(otherSession);
        var row = new UserRecoveryJournal
        {
            Id = Guid.NewGuid(),
            UserId = Guid.NewGuid(),
            CreatedAtUtc = DateTimeOffset.UtcNow,
            EncryptedPayload = [1],
            ProtectedKey = [2],
            PayloadHash = [3]
        };

        Assert.IsFalse(journal.HasActiveTransaction);
        await using (var transaction = await session.BeginTransactionAsync())
        {
            Assert.IsTrue(journal.HasActiveTransaction);
            journal.Add(row);
            Assert.IsNull(await journal.ReadPersistedAsync(row.Id, default));
            await session.FlushWritesAsync();
            var persisted = await journal.ReadPersistedAsync(row.Id, default);
            Assert.IsNotNull(persisted);
            Assert.AreNotSame(row, persisted);
            CollectionAssert.AreEqual(row.EncryptedPayload, persisted.EncryptedPayload);
            await transaction.RollbackAsync();
        }
        Assert.IsFalse(journal.HasActiveTransaction);
        Assert.IsNull(await journal.ReadPersistedAsync(row.Id, default));

        await using (var transaction = await session.BeginTransactionAsync())
        {
            journal.Add(row);
            await session.FlushWritesAsync();
            await transaction.CommitAsync();
        }

        var stale = (await otherJournal.GetForWriteAsync(row.Id, default))!;
        await using (var transaction = await session.BeginTransactionAsync())
        {
            row.State = UserRecoveryJournalState.UnresolvedEvidence;
            row.EncryptedPayload = [4];
            journal.Update(row);
            Assert.AreEqual(UserRecoveryJournalState.PendingVerification, (await journal.ReadPersistedAsync(row.Id, default))!.State);
            await session.FlushWritesAsync();
            await transaction.CommitAsync();
        }

        otherJournal.Delete(stale);
        var conflict = await Assert.ThrowsExactlyAsync<StorageWriteException>(() => otherSession.FlushWritesAsync());
        Assert.AreEqual(StorageWriteFailureKind.StaleRow, conflict.Kind);
        var retained = (await baseline.UnitOfWork.ReadAsync("""
            SELECT "State", "EncryptedPayload" FROM "UserRecoveryJournals" WHERE "Id" = $id;
            """, reader => (State: (UserRecoveryJournalState)reader.GetByte(0), EncryptedPayload: reader.Blob(1)),
            default, ("$id", row.Id))).Single();
        Assert.AreEqual(UserRecoveryJournalState.UnresolvedEvidence, retained.State);
        CollectionAssert.AreEqual(row.EncryptedPayload, retained.EncryptedPayload);
    }
}
