using PasswordManagerLocal.Common.Core.Models.Devices;
using PasswordManagerLocal.Common.Core.Validation;
using PasswordManagerLocal.Common.Core.Requests.Colors;
using PasswordManagerLocal.Common.Core.Responses;
using PasswordManagerLocal.Common.Core.Responses.Devices;
using PasswordManagerLocal.Common.Core.Responses.Enrollment;
using PasswordManagerLocal.Common.Core.Responses.Vault;
using PasswordManagerLocal.Common.Core.Models;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Accounts;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Authentication;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Colors;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Devices;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Passwords;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Recovery;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Tags;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Accounts;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Authentication;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Devices;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Passwords;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Recovery;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Metadata;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Serialization;

namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Validation;

public sealed class EndpointRpcContractValidator
{
    private static readonly IReadOnlySet<Type> RequestTypes = new HashSet<Type>
    {
        typeof(RegisterEndpointRequest),
        typeof(LoginEndpointRequest),
        typeof(RenewAuthSessionEndpointRequest),
        typeof(LogoutEndpointRequest),
        typeof(GetAuthSessionStatusEndpointRequest),
        typeof(ChangeMasterPasswordEndpointRequest),
        typeof(GetUserProfileInfoEndpointRequest),
        typeof(DeleteUserAccountEndpointRequest),
        typeof(ChangeUsernameEndpointRequest),
        typeof(UpdateUserProfileInfoEndpointRequest),
        typeof(EmptyEndpointRequest),
        typeof(GetLocalUserSyncOnEndpointRequest),
        typeof(SetLocalUserSyncOnEndpointRequest),
        typeof(SetLocalDeviceNameEndpointRequest),
        typeof(GetUserDevicesEndpointRequest),
        typeof(SetUserDeviceNameEndpointRequest),
        typeof(SetUserDeviceSyncOnEndpointRequest),
        typeof(UnblockUserDeviceEndpointRequest),
        typeof(DisconnectUserDeviceEndpointRequest),
        typeof(AddDeviceByCodeEndpointRequest),
        typeof(InitializeRememberMeSessionEndpointRequest),
        typeof(SetRememberMeEndpointRequest),
        typeof(GetSavedPasswordsEndpointRequest),
        typeof(AddNewPasswordEndpointRequest),
        typeof(RemovePasswordsEndpointRequest),
        typeof(GetUnsecurePasswordEndpointRequest),
        typeof(UpdatePasswordEndpointRequest),
        typeof(ExportPasswordsToUserEndpointRequest),
        typeof(AddCustomUserColorsEndpointRequest),
        typeof(DeleteCustomUserColorsEndpointRequest),
        typeof(ExportCustomUserColorsToUserEndpointRequest),
        typeof(UpdateCustomUserColorEndpointRequest),
        typeof(AddPasswordTagEndpointRequest),
        typeof(DeletePasswordTagEndpointRequest),
        typeof(ExportPasswordTagsToUserEndpointRequest),
        typeof(UpdatePasswordTagEndpointRequest),
        typeof(RunSelfDiagnosticsAndRepairEndpointRequest),
        typeof(ConfirmSelfDiagnosticsRepairEndpointRequest),
    };

    private static readonly IReadOnlySet<Type> ResponseTypes = new HashSet<Type>
    {
        typeof(RegisterEndpointResponse),
        typeof(LoginEndpointResponse),
        typeof(RenewAuthSessionEndpointResponse),
        typeof(EmptyEndpointResponse),
        typeof(GetAuthSessionStatusEndpointResponse),
        typeof(GetUserProfileInfoEndpointResponse),
        typeof(GetLocalDeviceInfoEndpointResponse),
        typeof(GetLocalUserSyncOnEndpointResponse),
        typeof(GetUserDevicesEndpointResponse),
        typeof(DisconnectUserDeviceEndpointResponse),
        typeof(StartDeviceEnrollmentEndpointResponse),
        typeof(GetDeviceEnrollmentStatusEndpointResponse),
        typeof(RestoreRememberedSessionsEndpointResponse),
        typeof(InitializeRememberMeSessionEndpointResponse),
        typeof(GetSavedPasswordsEndpointResponse),
        typeof(GetUnsecurePasswordEndpointResponse),
        typeof(RunSelfDiagnosticsAndRepairEndpointResponse),
        typeof(ConfirmSelfDiagnosticsRepairEndpointResponse),
    };

    public bool CanValidateRequest(Type type) => RequestTypes.Contains(type);


    public bool CanValidateResponse(Type type) => ResponseTypes.Contains(type);


    public void ValidateRequest(EndpointOperationId operationId, object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        bool valid;
        try
        {
            valid = operationId switch
            {
            EndpointOperationId.Register when value is RegisterEndpointRequest request => Validate(request),
            EndpointOperationId.Login when value is LoginEndpointRequest request => Validate(request),
            EndpointOperationId.RenewAuthSession when value is RenewAuthSessionEndpointRequest request => Validate(request),
            EndpointOperationId.Logout when value is LogoutEndpointRequest request => Validate(request),
            EndpointOperationId.GetAuthSessionStatus when value is GetAuthSessionStatusEndpointRequest request => Validate(request),
            EndpointOperationId.ChangeMasterPassword when value is ChangeMasterPasswordEndpointRequest request => Validate(request),
            EndpointOperationId.GetUserProfileInfo when value is GetUserProfileInfoEndpointRequest request => Validate(request),
            EndpointOperationId.DeleteUserAccount when value is DeleteUserAccountEndpointRequest request => Validate(request),
            EndpointOperationId.ChangeUsername when value is ChangeUsernameEndpointRequest request => Validate(request),
            EndpointOperationId.UpdateUserProfileInfo when value is UpdateUserProfileInfoEndpointRequest request => Validate(request),
            EndpointOperationId.GetLocalDeviceInfo when value is EmptyEndpointRequest request => Validate(request),
            EndpointOperationId.GetLocalUserSyncOn when value is GetLocalUserSyncOnEndpointRequest request => Validate(request),
            EndpointOperationId.SetLocalUserSyncOn when value is SetLocalUserSyncOnEndpointRequest request => Validate(request),
            EndpointOperationId.SetLocalDeviceName when value is SetLocalDeviceNameEndpointRequest request => Validate(request),
            EndpointOperationId.GetUserDevices when value is GetUserDevicesEndpointRequest request => Validate(request),
            EndpointOperationId.SetUserDeviceName when value is SetUserDeviceNameEndpointRequest request => Validate(request),
            EndpointOperationId.SetUserDeviceSyncOn when value is SetUserDeviceSyncOnEndpointRequest request => Validate(request),
            EndpointOperationId.UnblockUserDevice when value is UnblockUserDeviceEndpointRequest request => Validate(request),
            EndpointOperationId.DisconnectUserDevice when value is DisconnectUserDeviceEndpointRequest request => Validate(request),
            EndpointOperationId.StartDeviceEnrollment when value is EmptyEndpointRequest request => Validate(request),
            EndpointOperationId.GetDeviceEnrollmentStatus when value is EmptyEndpointRequest request => Validate(request),
            EndpointOperationId.CancelDeviceEnrollment when value is EmptyEndpointRequest request => Validate(request),
            EndpointOperationId.AddDeviceByCode when value is AddDeviceByCodeEndpointRequest request => Validate(request),
            EndpointOperationId.RestoreRememberedSessions when value is EmptyEndpointRequest request => Validate(request),
            EndpointOperationId.InitializeRememberMeSession when value is InitializeRememberMeSessionEndpointRequest request => Validate(request),
            EndpointOperationId.SetRememberMe when value is SetRememberMeEndpointRequest request => Validate(request),
            EndpointOperationId.GetSavedPasswords when value is GetSavedPasswordsEndpointRequest request => Validate(request),
            EndpointOperationId.AddNewPassword when value is AddNewPasswordEndpointRequest request => Validate(request),
            EndpointOperationId.RemovePasswords when value is RemovePasswordsEndpointRequest request => Validate(request),
            EndpointOperationId.GetUnsecurePassword when value is GetUnsecurePasswordEndpointRequest request => Validate(request),
            EndpointOperationId.UpdatePassword when value is UpdatePasswordEndpointRequest request => Validate(request),
            EndpointOperationId.ExportPasswordsToUser when value is ExportPasswordsToUserEndpointRequest request => Validate(request),
            EndpointOperationId.AddCustomUserColors when value is AddCustomUserColorsEndpointRequest request => Validate(request),
            EndpointOperationId.DeleteCustomUserColors when value is DeleteCustomUserColorsEndpointRequest request => Validate(request),
            EndpointOperationId.ExportCustomUserColorsToUser when value is ExportCustomUserColorsToUserEndpointRequest request => Validate(request),
            EndpointOperationId.UpdateCustomUserColor when value is UpdateCustomUserColorEndpointRequest request => Validate(request),
            EndpointOperationId.AddPasswordTag when value is AddPasswordTagEndpointRequest request => Validate(request),
            EndpointOperationId.DeletePasswordTag when value is DeletePasswordTagEndpointRequest request => Validate(request),
            EndpointOperationId.ExportPasswordTagsToUser when value is ExportPasswordTagsToUserEndpointRequest request => Validate(request),
            EndpointOperationId.UpdatePasswordTag when value is UpdatePasswordTagEndpointRequest request => Validate(request),
            EndpointOperationId.RunSelfDiagnosticsAndRepair when value is RunSelfDiagnosticsAndRepairEndpointRequest request => Validate(request),
            EndpointOperationId.ConfirmSelfDiagnosticsRepair when value is ConfirmSelfDiagnosticsRepairEndpointRequest request => Validate(request),
                _ => false
            };
        }
        catch (Exception exception) when (exception is NullReferenceException or ArgumentException or InvalidOperationException)
        {
            valid = false;
        }

        if (!valid)
            throw new EndpointRpcPayloadException("The endpoint RPC request is semantically invalid.");
    }


    public void ValidateResponse(EndpointOperationId operationId, object value)
    {
        ArgumentNullException.ThrowIfNull(value);
        bool valid;
        try
        {
            valid = operationId switch
            {
            EndpointOperationId.Register when value is RegisterEndpointResponse response => Validate(response),
            EndpointOperationId.Login when value is LoginEndpointResponse response => Validate(response),
            EndpointOperationId.RenewAuthSession when value is RenewAuthSessionEndpointResponse response => Validate(response),
            EndpointOperationId.Logout when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.GetAuthSessionStatus when value is GetAuthSessionStatusEndpointResponse response => Validate(response),
            EndpointOperationId.ChangeMasterPassword when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.GetUserProfileInfo when value is GetUserProfileInfoEndpointResponse response => Validate(response),
            EndpointOperationId.DeleteUserAccount when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.ChangeUsername when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.UpdateUserProfileInfo when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.GetLocalDeviceInfo when value is GetLocalDeviceInfoEndpointResponse response => Validate(response),
            EndpointOperationId.GetLocalUserSyncOn when value is GetLocalUserSyncOnEndpointResponse response => Validate(response),
            EndpointOperationId.SetLocalUserSyncOn when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.SetLocalDeviceName when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.GetUserDevices when value is GetUserDevicesEndpointResponse response => Validate(response),
            EndpointOperationId.SetUserDeviceName when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.SetUserDeviceSyncOn when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.UnblockUserDevice when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.DisconnectUserDevice when value is DisconnectUserDeviceEndpointResponse response => Validate(response),
            EndpointOperationId.StartDeviceEnrollment when value is StartDeviceEnrollmentEndpointResponse response => Validate(response),
            EndpointOperationId.GetDeviceEnrollmentStatus when value is GetDeviceEnrollmentStatusEndpointResponse response => Validate(response),
            EndpointOperationId.CancelDeviceEnrollment when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.AddDeviceByCode when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.RestoreRememberedSessions when value is RestoreRememberedSessionsEndpointResponse response => Validate(response),
            EndpointOperationId.InitializeRememberMeSession when value is InitializeRememberMeSessionEndpointResponse response => Validate(response),
            EndpointOperationId.SetRememberMe when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.GetSavedPasswords when value is GetSavedPasswordsEndpointResponse response => Validate(response),
            EndpointOperationId.AddNewPassword when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.RemovePasswords when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.GetUnsecurePassword when value is GetUnsecurePasswordEndpointResponse response => Validate(response),
            EndpointOperationId.UpdatePassword when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.ExportPasswordsToUser when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.AddCustomUserColors when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.DeleteCustomUserColors when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.ExportCustomUserColorsToUser when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.UpdateCustomUserColor when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.AddPasswordTag when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.DeletePasswordTag when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.ExportPasswordTagsToUser when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.UpdatePasswordTag when value is EmptyEndpointResponse response => Validate(response),
            EndpointOperationId.RunSelfDiagnosticsAndRepair when value is RunSelfDiagnosticsAndRepairEndpointResponse response => Validate(response),
            EndpointOperationId.ConfirmSelfDiagnosticsRepair when value is ConfirmSelfDiagnosticsRepairEndpointResponse response => Validate(response),
                _ => false
            };
        }
        catch (Exception exception) when (exception is NullReferenceException or ArgumentException or InvalidOperationException)
        {
            valid = false;
        }

        if (!valid)
            throw new EndpointRpcPayloadException("The endpoint RPC response is semantically invalid.");
    }


    public void Validate(EndpointRpcErrorResponse error)
    {
        ArgumentNullException.ThrowIfNull(error);
        if (!Enum.IsDefined(error.ErrorCode) ||
            !Enum.IsDefined(error.FailureKind) ||
            !Enum.IsDefined(error.MutationOutcome) ||
            string.IsNullOrWhiteSpace(error.SafeMessage) ||
            error.SafeMessage.Length > EndpointRpcLimits.MaximumSafeErrorMessageLength ||
            !HasValidFailureKind(error) ||
            !HasValidMutationOutcome(error) ||
            (error.RequiresProcessRestart &&
                error.ErrorCode is not EndpointRpcErrorCode.RuntimeUnavailable and
                    not EndpointRpcErrorCode.OperationOutcomeUnknown and
                    not EndpointRpcErrorCode.OperationPartiallyCommitted))
        {
            throw new EndpointRpcPayloadException("The endpoint RPC error is semantically invalid.");
        }
    }


    public void Validate(EndpointOperationId operationId, EndpointRpcErrorResponse error)
    {
        Validate(error);
        var descriptor = EndpointOperationManifest.Get(operationId);
        var valid = descriptor.MutatesState
            ? HasValidMutationOutcomeForMutation(descriptor, error)
            : error.MutationOutcome == EndpointMutationOutcome.NotApplicable;

        if (!valid)
            throw new EndpointRpcPayloadException("The endpoint RPC error does not match the operation mutation policy.");
    }


    private static bool HasValidMutationOutcome(EndpointRpcErrorResponse error) => error.ErrorCode switch
    {
        EndpointRpcErrorCode.OperationPartiallyCommitted =>
            error.MutationOutcome == EndpointMutationOutcome.PartiallyCommittedRecoveryRequired,
        EndpointRpcErrorCode.OperationOutcomeUnknown =>
            error.MutationOutcome == EndpointMutationOutcome.OutcomeUnknown,
        _ =>
            error.MutationOutcome is EndpointMutationOutcome.NotApplicable or EndpointMutationOutcome.NotCommitted
    };


    private static bool HasValidMutationOutcomeForMutation(
        EndpointOperationDescriptor descriptor,
        EndpointRpcErrorResponse error)
    {
        if (error.ErrorCode == EndpointRpcErrorCode.OperationPartiallyCommitted)
            return descriptor.CanPartiallyCommit;

        if (error.ErrorCode == EndpointRpcErrorCode.OperationOutcomeUnknown)
            return error.MutationOutcome == EndpointMutationOutcome.OutcomeUnknown;

        return error.MutationOutcome == EndpointMutationOutcome.NotCommitted;
    }


    private static bool HasValidFailureKind(EndpointRpcErrorResponse error)
    {
        if (error.EnrollmentErrorCode.HasValue && !Enum.IsDefined(error.EnrollmentErrorCode.Value))
            return false;
        if ((error.FailureKind == EndpointFailureKind.DeviceEnrollment) != error.EnrollmentErrorCode.HasValue)
            return false;

        return error.ErrorCode switch
        {
        EndpointRpcErrorCode.AuthenticationFailed => error.FailureKind == EndpointFailureKind.InvalidCredentials,
        EndpointRpcErrorCode.AuthorizationFailed => error.FailureKind is EndpointFailureKind.InvalidSession or EndpointFailureKind.Generic,
        EndpointRpcErrorCode.ValidationFailed or EndpointRpcErrorCode.OperationRejected or
            EndpointRpcErrorCode.RequestPayloadTooLarge =>
                error.FailureKind is EndpointFailureKind.InvalidInput or
                    EndpointFailureKind.LimitReached or
                    EndpointFailureKind.RegistrationUsernameUnavailable or
                    EndpointFailureKind.RegistrationUsernameAvailabilityIndeterminate or
                    EndpointFailureKind.DeviceEnrollment or
                    EndpointFailureKind.Generic,
        EndpointRpcErrorCode.ResponsePayloadTooLarge or EndpointRpcErrorCode.UnknownOperation =>
            error.FailureKind == EndpointFailureKind.Generic,
        EndpointRpcErrorCode.NotFound =>
            error.FailureKind is EndpointFailureKind.NotFound or EndpointFailureKind.DeviceEnrollment,
        EndpointRpcErrorCode.Conflict =>
            error.FailureKind is EndpointFailureKind.DuplicatePasswordName or
                EndpointFailureKind.DuplicatePasswordTagName or
                EndpointFailureKind.DuplicateCustomColorName or
                EndpointFailureKind.DuplicateCustomColorCode or
                EndpointFailureKind.DeviceEnrollment or
                EndpointFailureKind.Generic,
        EndpointRpcErrorCode.InteractiveSessionUnavailable or EndpointRpcErrorCode.RuntimeUnavailable or
            EndpointRpcErrorCode.Disconnected =>
                error.FailureKind is EndpointFailureKind.DeviceIdentityUnavailable or
                    EndpointFailureKind.DeviceEnrollment or
                    EndpointFailureKind.Generic,
        EndpointRpcErrorCode.OperationCancelled or EndpointRpcErrorCode.OperationOutcomeUnknown or
            EndpointRpcErrorCode.EndpointCorrelationMismatch =>
                error.FailureKind == EndpointFailureKind.Generic,
        EndpointRpcErrorCode.OperationPartiallyCommitted =>
            error.FailureKind is EndpointFailureKind.DeviceEnrollment or EndpointFailureKind.Generic,
        EndpointRpcErrorCode.BackendFailure =>
            error.FailureKind is EndpointFailureKind.DataIntegrity or
                EndpointFailureKind.DeviceEnrollment or
                EndpointFailureKind.Generic,
        _ => false
        };
    }


    private static bool Validate(EmptyEndpointRequest value) => true;


    private static bool Validate(EmptyEndpointResponse value) => true;


    private static bool Validate(RegisterEndpointRequest value) =>
        value.Request is not null && ValidSensitive(value.Request.Password) && value.Request.Validate(out _);


    private static bool Validate(LoginEndpointRequest value) =>
        value.Request is not null && ValidSensitive(value.Request.Password) && value.Request.Validate();


    private static bool Validate(RenewAuthSessionEndpointRequest value) => ValidGuid(value.Token);


    private static bool Validate(LogoutEndpointRequest value) => ValidGuid(value.Token);


    private static bool Validate(GetAuthSessionStatusEndpointRequest value) => ValidGuid(value.Token);


    private static bool Validate(ChangeMasterPasswordEndpointRequest value) =>
        value.Request is not null &&
        ValidSensitive(value.Request.Password) && ValidSensitive(value.Request.NewPassword) &&
        value.Request.Validate(out _);


    private static bool Validate(GetUserProfileInfoEndpointRequest value) => ValidGuid(value.Token);


    private static bool Validate(DeleteUserAccountEndpointRequest value) => ValidGuid(value.Token) && ValidSensitive(value.Password);


    private static bool Validate(ChangeUsernameEndpointRequest value) => ValidGuid(value.Token) && DataValidation.IsValidUsername(value.NewUsername);


    private static bool Validate(UpdateUserProfileInfoEndpointRequest value) =>
        value.Request is not null && value.Request.Validate(out _);


    private static bool Validate(GetLocalUserSyncOnEndpointRequest value) => ValidGuid(value.Token);


    private static bool Validate(SetLocalUserSyncOnEndpointRequest value) => ValidGuid(value.Token);


    private static bool Validate(SetLocalDeviceNameEndpointRequest value) => ValidGuid(value.Token) && DataValidation.IsValidUserDeviceName(value.Name);


    private static bool Validate(GetUserDevicesEndpointRequest value) => ValidGuid(value.Token);


    private static bool Validate(SetUserDeviceNameEndpointRequest value) => ValidGuid(value.Token) && ValidGuid(value.DeviceId) && DataValidation.IsValidUserDeviceName(value.Name);


    private static bool Validate(SetUserDeviceSyncOnEndpointRequest value) => ValidGuid(value.Token) && ValidGuid(value.DeviceId);


    private static bool Validate(UnblockUserDeviceEndpointRequest value) => ValidGuid(value.Token) && ValidGuid(value.DeviceId);


    private static bool Validate(DisconnectUserDeviceEndpointRequest value) => ValidGuid(value.Token) && ValidGuid(value.DeviceId) && ValidSensitive(value.MasterPassword);


    private static bool Validate(AddDeviceByCodeEndpointRequest value) => ValidGuid(value.Token) && ValidString(value.Code, 1, EndpointRpcLimits.MaximumEnrollmentCodeLength);


    private static bool Validate(InitializeRememberMeSessionEndpointRequest value) => ValidGuid(value.UserId);


    private static bool Validate(SetRememberMeEndpointRequest value) => ValidGuid(value.Token);


    private static bool Validate(GetSavedPasswordsEndpointRequest value) => ValidGuid(value.Token);


    private static bool Validate(AddNewPasswordEndpointRequest value) =>
        ValidGuid(value.Token) && value.Request is not null && ValidSensitive(value.Request.Password) &&
        ValidIds(value.Request.TagIds, requireNonEmpty: false) && value.Request.Validate(out _);


    private static bool Validate(RemovePasswordsEndpointRequest value) => ValidGuid(value.Token) && ValidIds(value.PasswordIds, requireNonEmpty: true);


    private static bool Validate(GetUnsecurePasswordEndpointRequest value) => ValidGuid(value.Token) && ValidGuid(value.PasswordId);


    private static bool Validate(UpdatePasswordEndpointRequest value) =>
        ValidGuid(value.Token) && value.Request is not null &&
        (value.Request.Password is null || ValidSensitive(value.Request.Password)) &&
        (value.Request.TagIds is null || ValidIds(value.Request.TagIds, requireNonEmpty: false)) &&
        value.Request.Validate(out _);


    private static bool Validate(ExportPasswordsToUserEndpointRequest value) => ValidGuid(value.SourceToken) && value.Request is not null && value.Request.Validate(out _);


    private static bool Validate(AddCustomUserColorsEndpointRequest value) => ValidGuid(value.Token) && ValidColorRequests(value.Requests);


    private static bool Validate(DeleteCustomUserColorsEndpointRequest value) => ValidGuid(value.Token) && ValidIds(value.CustomUserColorIds, requireNonEmpty: true);


    private static bool Validate(ExportCustomUserColorsToUserEndpointRequest value) => ValidGuid(value.SourceToken) && value.Request is not null && value.Request.Validate(out _);


    private static bool Validate(UpdateCustomUserColorEndpointRequest value) => ValidGuid(value.Token) && value.Request is not null && value.Request.Validate(out _);


    private static bool Validate(AddPasswordTagEndpointRequest value) => ValidGuid(value.Token) && value.Request is not null && value.Request.Validate(out _);


    private static bool Validate(DeletePasswordTagEndpointRequest value) => ValidGuid(value.Token) && ValidGuid(value.PasswordTagId);


    private static bool Validate(ExportPasswordTagsToUserEndpointRequest value) => ValidGuid(value.SourceToken) && value.Request is not null && value.Request.Validate(out _);


    private static bool Validate(UpdatePasswordTagEndpointRequest value) => ValidGuid(value.Token) && value.Request is not null && value.Request.Validate(out _);


    private static bool Validate(RunSelfDiagnosticsAndRepairEndpointRequest value) => ValidGuid(value.Token);


    private static bool Validate(ConfirmSelfDiagnosticsRepairEndpointRequest value) => ValidGuid(value.Token) && ValidRecoveryPlanId(value.PlanId) && ValidSensitive(value.MasterPassword);


    private static bool Validate(RegisterEndpointResponse value) => ValidGuid(value.Token);


    private static bool Validate(LoginEndpointResponse value) => ValidGuid(value.Token);


    private static bool Validate(RenewAuthSessionEndpointResponse value) => ValidGuid(value.RenewedToken);


    private static bool Validate(GetAuthSessionStatusEndpointResponse value) => ValidAuthSessionStatus(value.Status);


    private static bool Validate(GetUserProfileInfoEndpointResponse value) => ValidProfile(value.Profile);


    private static bool Validate(GetLocalDeviceInfoEndpointResponse value) => ValidLocalDevice(value.Device);


    private static bool Validate(GetLocalUserSyncOnEndpointResponse value) => true;


    private static bool Validate(GetUserDevicesEndpointResponse value) =>
        value.Devices is not null && value.Devices.Count <= EndpointRpcLimits.MaximumCollectionItems &&
        value.Devices.All(ValidUserDevice) &&
        value.Devices.Select(device => device.DeviceId).Distinct().Count() == value.Devices.Count;


    private static bool Validate(DisconnectUserDeviceEndpointResponse value) => ValidRemovalResult(value.Result);


    private static bool Validate(StartDeviceEnrollmentEndpointResponse value) => ValidEnrollmentCode(value.Enrollment);


    private static bool Validate(GetDeviceEnrollmentStatusEndpointResponse value) => ValidEnrollmentStatus(value.Status);


    private static bool Validate(RestoreRememberedSessionsEndpointResponse value) => ValidIds(value.Tokens, requireNonEmpty: false);


    private static bool Validate(InitializeRememberMeSessionEndpointResponse value) => ValidGuid(value.Token);


    private static bool Validate(GetSavedPasswordsEndpointResponse value) => ValidSavedPasswords(value.Passwords);


    private static bool Validate(GetUnsecurePasswordEndpointResponse value) => ValidSensitive(value.Password);


    private static bool Validate(RunSelfDiagnosticsAndRepairEndpointResponse value) => ValidSelfDiagnostics(value.Result);


    private static bool Validate(ConfirmSelfDiagnosticsRepairEndpointResponse value) => ValidSelfDiagnostics(value.Result);


    private static bool ValidRecoveryPlanId(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);


    private static bool ValidSelfDiagnostics(PasswordManagerLocal.Common.Core.Responses.SelfDiagnosticsResultResponse? value) =>
        value is not null && value.RepairedCount is >= 0 and <= 100_000 &&
        value.Findings is not null && value.Findings.Count <= 32 && value.Findings.All(code => ValidString(code, 1, 64)) &&
        value.RecoveryRisks is not null && value.RecoveryRisks.Count <= 16 && value.RecoveryRisks.All(code => ValidString(code, 1, 64)) &&
        (value.RecoveryPlanId is null || (!value.Healthy && ValidRecoveryPlanId(value.RecoveryPlanId))) &&
        (value.RecoveryJournalId is null || ValidGuid(value.RecoveryJournalId.Value)) &&
        value.RecoveryAffectedDevices is >= 0 and <= 100_000 && value.RecoveryPendingSnapshots is >= 0 and <= 100_000;


    private static bool ValidGuid(Guid value) => value != Guid.Empty;


    private static bool ValidSensitive(byte[]? value) =>
        value is not null && value.Length >= 1 && value.Length <= EndpointRpcLimits.MaximumSensitiveBinaryFieldSize;


    private static bool ValidString(string? value, int minimum, int maximum) =>
        value is not null && value.Length >= minimum && value.Length <= maximum;


    private static bool ValidIds(IReadOnlyList<Guid>? values, bool requireNonEmpty)
    {
        if (values is null || values.Count > EndpointRpcLimits.MaximumCollectionItems ||
            (requireNonEmpty && values.Count == 0) || values.Any(id => id == Guid.Empty))
        {
            return false;
        }
        return values.Distinct().Count() == values.Count;
    }


    private static bool ValidColorRequests(IReadOnlyList<NewCustomUserColorRequest>? values) =>
        values is not null && values.Count > 0 && values.Count <= EndpointRpcLimits.MaximumCollectionItems &&
        values.All(value => value is not null && value.Validate(out _));


    private static bool ValidAuthSessionStatus(AuthSessionStatusResponse? value) =>
        value is not null && Enum.IsDefined(value.InvalidationReason) &&
        (!value.ExpiresAtUtc.HasValue || value.ExpiresAtUtc.Value.Offset == TimeSpan.Zero);


    private static bool ValidProfile(UserProfileInfoResponse? value) =>
        value is not null && ValidGuid(value.UId) &&
        DataValidation.IsValidUsername(value.Username) &&
        DataValidation.IsValidFirstName(value.FirstName) &&
        (value.LastName == string.Empty || DataValidation.IsValidLastName(value.LastName)) &&
        (value.Email == string.Empty || DataValidation.IsValidEmail(value.Email)) &&
        value.RegistrationDate.Kind == DateTimeKind.Utc &&
        ValidString(value.RegistrationTimeZoneId, 1, EndpointRpcLimits.MaximumTimeZoneIdLength) &&
        Enum.IsDefined(value.RegistrationDeviceType);


    private static bool ValidLocalDevice(LocalDeviceInfoResponse? value) =>
        value is not null && ValidGuid(value.DeviceId) &&
        ValidString(value.TlsCertFingerprint, 1, EndpointRpcLimits.MaximumFingerprintLength) &&
        Enum.IsDefined(value.DeviceType) && value.CreatedAt.Offset == TimeSpan.Zero;


    private static bool ValidUserDevice(UserDeviceInfoResponse value) =>
        value is not null && ValidGuid(value.DeviceId) &&
        DataValidation.IsValidUserDeviceName(value.Name) && Enum.IsDefined(value.DeviceType) &&
        ValidString(value.TlsCertFingerprint, 1, EndpointRpcLimits.MaximumFingerprintLength) &&
        Enum.IsDefined(value.SyncCompatibility) &&
        ValidUtc(value.LastSync) && ValidUtc(value.LastSeen) && ValidUtc(value.LastLoginDate) &&
        ValidUtc(value.PreviousLoginDate) && (!value.BlockedAt.HasValue || value.BlockedAt.Value.Offset == TimeSpan.Zero) &&
        value.InvalidSyncAttemptCount >= 0 && value.LinkedAt.Offset == TimeSpan.Zero &&
        (!value.DeletedAt.HasValue || value.DeletedAt.Value.Offset == TimeSpan.Zero) &&
        (value.BlockedReason is null || value.BlockedReason.Length <= EndpointRpcLimits.MaximumSafeErrorMessageLength);


    private static bool ValidRemovalResult(DeviceRemovalResultResponse? value) =>
        value is not null && value.ResultingMembershipEpoch >= 0 &&
        value.Message is not null && value.Message.Length <= EndpointRpcLimits.MaximumSafeErrorMessageLength &&
        (!value.OperationId.HasValue || value.OperationId.Value != Guid.Empty);


    private static bool ValidEnrollmentCode(DeviceEnrollmentCodeResponse? value) =>
        value is not null && ValidString(value.Code, 1, EndpointRpcLimits.MaximumEnrollmentCodeLength) &&
        value.ExpiresAt.Offset == TimeSpan.Zero &&
        ValidEnrollmentStatus(value.InitialStatus) &&
        value.InitialStatus.ExpiresAt == value.ExpiresAt;


    private static bool ValidEnrollmentStatus(DeviceEnrollmentStatusResponse? value) =>
        value is not null && Enum.IsDefined(value.State) && Enum.IsDefined(value.ErrorCode) &&
        (value.ErrorMessage is null || value.ErrorMessage.Length <= EndpointRpcLimits.MaximumSafeErrorMessageLength) &&
        (!value.ExpiresAt.HasValue || value.ExpiresAt.Value.Offset == TimeSpan.Zero);


    private static bool ValidSavedPasswords(SavedPasswordsResponse? value) =>
        value is not null &&
        value.Passwords is not null && value.Passwords.Count <= EndpointRpcLimits.MaximumCollectionItems &&
        value.Passwords.All(ValidPasswordInfo) &&
        value.Passwords.Select(password => password.Id).Distinct().Count() == value.Passwords.Count &&
        value.CustomColors is not null && value.CustomColors.Count <= EndpointRpcLimits.MaximumCollectionItems &&
        value.CustomColors.All(ValidColorInfo) &&
        value.CustomColors.Select(color => color.Id).Distinct().Count() == value.CustomColors.Count &&
        value.Tags is not null && value.Tags.Count <= EndpointRpcLimits.MaximumCollectionItems &&
        value.Tags.All(ValidTagInfo) &&
        value.Tags.Select(tag => tag.Id).Distinct().Count() == value.Tags.Count;


    private static bool ValidPasswordInfo(PasswordInfoResponse value) =>
        value is not null && ValidGuid(value.Id) && value.Name is not null && value.Description is not null &&
        value.Color is not null && DataValidation.IsValidPasswordName(value.Name) &&
        DataValidation.IsValidDescription(value.Description) && DataValidation.IsValidARGBColor(value.Color) &&
        ValidIds(value.TagIds, requireNonEmpty: false) && value.CreatedAt.Kind == DateTimeKind.Utc &&
        value.LastUpdatedAt.Kind == DateTimeKind.Utc;


    private static bool ValidColorInfo(CustomUserColorInfoResponse value) =>
        value is not null && ValidGuid(value.Id) && value.ColorCode is not null &&
        DataValidation.IsValidCustomUserColorName(value.ColorName) &&
        DataValidation.IsValidARGBColor(value.ColorCode) && value.LastUpdatedAt.Kind == DateTimeKind.Utc;


    private static bool ValidTagInfo(PasswordTagInfoResponse value) =>
        value is not null && ValidGuid(value.Id) && value.Name is not null && value.Color is not null &&
        DataValidation.IsValidPasswordTagName(value.Name) &&
        DataValidation.IsValidARGBColor(value.Color) && value.LastUpdatedAt.Kind == DateTimeKind.Utc;


    private static bool ValidUtc(DateTime? value) => !value.HasValue || value.Value.Kind == DateTimeKind.Utc;
}
