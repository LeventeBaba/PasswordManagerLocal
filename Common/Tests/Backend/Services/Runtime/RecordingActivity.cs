using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Internal.Revocation;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;

namespace PasswordManagerLocal.Common.Tests.Backend.Services.Runtime;

internal sealed class RecordingActivity : IRevocationDeliveryActivity
{
    public int Refreshes { get; private set; }
    public bool HasActiveWork => false;
    public IDisposable Enter() => throw new NotSupportedException();


    public void RequestRefresh() => Refreshes++;


    public IAsyncEnumerable<bool> ReadRefreshesAsync(CancellationToken ct) => throw new NotSupportedException();
}
