using PasswordManagerLocal.Common.Backend.Notifications;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Persistence;

internal sealed class RecordingDeliveryActivity : IRevocationDeliveryActivity
{
    public int Refreshes { get; private set; }
    public bool HasActiveWork => false;
    public IDisposable Enter() => throw new NotSupportedException();


    public void RequestRefresh() => Refreshes++;


    public IAsyncEnumerable<bool> ReadRefreshesAsync(CancellationToken ct) => throw new NotSupportedException();
}
