using Google.Protobuf;
using System.Collections.Concurrent;
using PasswordManagerLocal.Common.Backend.Sync;
using PasswordManagerLocal.Common.Backend.Sync.Tcp;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Devices;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Security.Cryptography;

namespace PasswordManagerLocal.Common.Tests.Fakes.Enrollment;

internal sealed record InProcessEnrollmentPeer(
    SyncPeerProtocolHandler Handler,
    IDeviceIdentityService Identity);
