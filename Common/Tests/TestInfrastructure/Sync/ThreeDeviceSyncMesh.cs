
namespace PasswordManagerLocal.Common.Tests.TestInfrastructure.Sync;

internal sealed class ThreeDeviceSyncMesh : IAsyncDisposable
{
    public ThreeDeviceSyncMesh(
        ProductionSyncTestHost original,
        ProductionSyncTestHost middle,
        ProductionSyncTestHost newDevice,
        string username,
        Guid originalToken,
        Guid middleToken,
        Guid newDeviceToken)
    {
        Original = original;
        Middle = middle;
        NewDevice = newDevice;
        Username = username;
        OriginalToken = originalToken;
        MiddleToken = middleToken;
        NewDeviceToken = newDeviceToken;
    }

    public ProductionSyncTestHost Original { get; }
    public ProductionSyncTestHost Middle { get; }
    public ProductionSyncTestHost NewDevice { get; }
    public string Username { get; }
    public Guid OriginalToken { get; set; }
    public Guid MiddleToken { get; set; }
    public Guid NewDeviceToken { get; set; }
    public IReadOnlyList<ProductionSyncTestHost> Hosts => [Original, Middle, NewDevice];

    public IReadOnlyList<(ProductionSyncTestHost Source, ProductionSyncTestHost Target)> DirectedPeerPairs =>
    [
        (Original, Middle),
        (Middle, Original),
        (Original, NewDevice),
        (NewDevice, Original),
        (Middle, NewDevice),
        (NewDevice, Middle)
    ];

    public Guid TokenFor(ProductionSyncTestHost host)
    {
        if (ReferenceEquals(host, Original))
            return OriginalToken;
        if (ReferenceEquals(host, Middle))
            return MiddleToken;
        if (ReferenceEquals(host, NewDevice))
            return NewDeviceToken;

        throw new ArgumentException("The host does not belong to this three-device setup.", nameof(host));
    }


    public async ValueTask DisposeAsync()
    {
        Original.Transport.Disconnect();
        Middle.Transport.Disconnect();
        NewDevice.Transport.Disconnect();
        await NewDevice.DisposeAsync();
        await Middle.DisposeAsync();
        await Original.DisposeAsync();
    }
}
