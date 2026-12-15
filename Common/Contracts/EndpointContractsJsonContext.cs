using System.Text.Json.Serialization;
using PasswordManagerLocal.Common.Contracts.Models.Devices;
using PasswordManagerLocal.Common.Contracts.Models.Enrollment;
using PasswordManagerLocal.Common.Contracts.Requests;
using PasswordManagerLocal.Common.Contracts.Requests.Accounts;
using PasswordManagerLocal.Common.Contracts.Requests.Authentication;
using PasswordManagerLocal.Common.Contracts.Requests.Colors;
using PasswordManagerLocal.Common.Contracts.Requests.Passwords;
using PasswordManagerLocal.Common.Contracts.Requests.Tags;
using PasswordManagerLocal.Common.Contracts.Responses;
using PasswordManagerLocal.Common.Contracts.Responses.Devices;
using PasswordManagerLocal.Common.Contracts.Responses.Enrollment;
using PasswordManagerLocal.Common.Contracts.Responses.Vault;

namespace PasswordManagerLocal.Common.Contracts;

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    WriteIndented = false,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(DeviceEnrollmentCodeRequest))]
[JsonSerializable(typeof(ExportCustomUserColorsToUserRequest))]
[JsonSerializable(typeof(ExportPasswordTagsToUserRequest))]
[JsonSerializable(typeof(ExportPasswordsToUserRequest))]
[JsonSerializable(typeof(LoginRequest))]
[JsonSerializable(typeof(MasterPasswordChangeRequest))]
[JsonSerializable(typeof(NewCustomUserColorRequest))]
[JsonSerializable(typeof(NewPasswordRequest))]
[JsonSerializable(typeof(NewPasswordTagRequest))]
[JsonSerializable(typeof(RegistrationRequest))]
[JsonSerializable(typeof(UpdateCustomUserColorRequest))]
[JsonSerializable(typeof(UpdatePasswordRequest))]
[JsonSerializable(typeof(UpdatePasswordTagRequest))]
[JsonSerializable(typeof(UpdateUserProfileRequest))]
[JsonSerializable(typeof(AuthSessionStatusResponse))]
[JsonSerializable(typeof(CustomUserColorInfoResponse))]
[JsonSerializable(typeof(DeviceEnrollmentCodeResponse))]
[JsonSerializable(typeof(DeviceEnrollmentInfoResponse))]
[JsonSerializable(typeof(DeviceEnrollmentStatusResponse))]
[JsonSerializable(typeof(DeviceRemovalResultResponse))]
[JsonSerializable(typeof(LocalDeviceInfoResponse))]
[JsonSerializable(typeof(PasswordInfoResponse))]
[JsonSerializable(typeof(PasswordTagInfoResponse))]
[JsonSerializable(typeof(SavedPasswordsResponse))]
[JsonSerializable(typeof(UserDeviceInfoResponse))]
[JsonSerializable(typeof(UserProfileInfoResponse))]
public partial class EndpointContractsJsonContext : JsonSerializerContext;
