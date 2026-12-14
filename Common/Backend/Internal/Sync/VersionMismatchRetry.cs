using PasswordManagerLocal.Common.Backend.Sync.Discovery;
using PasswordManagerLocal.Common.Backend.Abstractions.Sync.Discovery;

namespace PasswordManagerLocal.Common.Backend.Internal.Sync;

internal sealed record VersionMismatchRetry(DiscoveredDeviceEndpoint Endpoint, DateTimeOffset ObservedAt);
