using System.Text.Json.Serialization;

namespace PasswordManagerLocal.Common.Profiling;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(ProfilingReport))]
internal sealed partial class ProfilingJsonContext : JsonSerializerContext;
