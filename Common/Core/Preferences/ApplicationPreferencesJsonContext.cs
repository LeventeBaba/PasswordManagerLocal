using PasswordManagerLocal.Common.Core.Models.Preferences;
using System.Text.Json.Serialization;

namespace PasswordManagerLocal.Common.Core.Preferences;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(ApplicationPreferences))]
internal partial class ApplicationPreferencesJsonContext : JsonSerializerContext;
