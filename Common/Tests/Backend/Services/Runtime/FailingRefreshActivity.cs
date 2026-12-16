using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Synchronization;
using PasswordManagerLocal.Common.Backend.Internal.Revocation;
using PasswordManagerLocal.Common.Backend.Services.Synchronization;
using PasswordManagerLocal.Common.Tests.Fakes.Hosting;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;

namespace PasswordManagerLocal.Common.Tests.Backend.Services.Runtime;

internal sealed class FailingRefreshActivity : IRevocationDeliveryActivity
{
    public bool Fail { get; set; }
    public bool HasActiveWork => false;
    public IDisposable Enter() => throw new NotSupportedException();


    public void RequestRefresh() { if (Fail) throw new IOException("Injected post-commit notification failure."); }


    public IAsyncEnumerable<bool> ReadRefreshesAsync(CancellationToken ct) => throw new NotSupportedException();
}
