namespace PasswordManagerLocal.Common.Backend.Services;

internal sealed class RevocationDeliveryActivityLease(RevocationDeliveryActivity owner) : IDisposable
{
    private RevocationDeliveryActivity? _owner = owner;
    public void Dispose()
    {
        var value = Interlocked.Exchange(ref _owner, null);
        if (value is null) return;
        value.Leave();
    }
}
