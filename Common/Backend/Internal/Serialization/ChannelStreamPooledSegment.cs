using System.Buffers;
using System.Threading.Channels;

namespace PasswordManagerLocal.Common.Backend.Internal.Serialization;

internal readonly record struct ChannelStreamPooledSegment(byte[] Buffer, int Length);
