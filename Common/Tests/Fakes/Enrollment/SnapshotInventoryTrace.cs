using Google.Protobuf;
using System.Collections.Concurrent;
using PasswordManagerLocal.Common.Backend.Sync;
using System.Runtime.CompilerServices;
using System.Security.Authentication;
using System.Security.Cryptography;

namespace PasswordManagerLocal.Common.Tests.Fakes.Enrollment;

internal sealed record SnapshotInventoryTrace(int Completed, string LastHints, string? LastFailure);
