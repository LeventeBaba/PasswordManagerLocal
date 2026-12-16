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

namespace PasswordManagerLocal.Windows.EndpointRpc.Contracts.Metadata;

public static class EndpointOperationManifest
{
    private static readonly IReadOnlyList<EndpointOperationDescriptor> Descriptors =
    [
        new(EndpointOperationId.Register, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.RegisterAsync), typeof(RegisterEndpointRequest), typeof(RegisterEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.Login, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.LoginAsync), typeof(LoginEndpointRequest), typeof(LoginEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.RenewAuthSession, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.RenewAuthSessionAsync), typeof(RenewAuthSessionEndpointRequest), typeof(RenewAuthSessionEndpointResponse), EndpointMutationCommitModel.ExternallyObservableSideEffect, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.Logout, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.LogoutAsync), typeof(LogoutEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.ExternallyObservableSideEffect, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.GetAuthSessionStatus, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.GetAuthSessionStatusAsync), typeof(GetAuthSessionStatusEndpointRequest), typeof(GetAuthSessionStatusEndpointResponse), EndpointMutationCommitModel.NoDurableMutation, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.ChangeMasterPassword, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.ChangeMasterPasswordAsync), typeof(ChangeMasterPasswordEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.GetUserProfileInfo, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.GetUserProfileInfoAsync), typeof(GetUserProfileInfoEndpointRequest), typeof(GetUserProfileInfoEndpointResponse), EndpointMutationCommitModel.NoDurableMutation, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.DeleteUserAccount, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.DeleteUserAccountAsync), typeof(DeleteUserAccountEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.ChangeUsername, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.ChangeUsernameAsync), typeof(ChangeUsernameEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.SingleAtomicCommit, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.UpdateUserProfileInfo, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.UpdateUserProfileInfoAsync), typeof(UpdateUserProfileInfoEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.GetLocalDeviceInfo, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.GetLocalDeviceInfoAsync), typeof(EmptyEndpointRequest), typeof(GetLocalDeviceInfoEndpointResponse), EndpointMutationCommitModel.NoDurableMutation, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.GetLocalUserSyncOn, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.GetLocalUserSyncOnAsync), typeof(GetLocalUserSyncOnEndpointRequest), typeof(GetLocalUserSyncOnEndpointResponse), EndpointMutationCommitModel.NoDurableMutation, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.SetLocalUserSyncOn, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.SetLocalUserSyncOnAsync), typeof(SetLocalUserSyncOnEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.SetLocalDeviceName, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.SetLocalDeviceNameAsync), typeof(SetLocalDeviceNameEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.GetUserDevices, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.GetUserDevicesAsync), typeof(GetUserDevicesEndpointRequest), typeof(GetUserDevicesEndpointResponse), EndpointMutationCommitModel.NoDurableMutation, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumCollectionResponsePayloadSize),
        new(EndpointOperationId.SetUserDeviceName, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.SetUserDeviceNameAsync), typeof(SetUserDeviceNameEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.SetUserDeviceSyncOn, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.SetUserDeviceSyncOnAsync), typeof(SetUserDeviceSyncOnEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.UnblockUserDevice, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.UnblockUserDeviceAsync), typeof(UnblockUserDeviceEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.SingleAtomicCommit, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.DisconnectUserDevice, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.DisconnectUserDeviceAsync), typeof(DisconnectUserDeviceEndpointRequest), typeof(DisconnectUserDeviceEndpointResponse), EndpointMutationCommitModel.SingleAtomicCommit, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.StartDeviceEnrollment, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.StartDeviceEnrollmentAsync), typeof(EmptyEndpointRequest), typeof(StartDeviceEnrollmentEndpointResponse), EndpointMutationCommitModel.ExternallyObservableSideEffect, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.GetDeviceEnrollmentStatus, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.GetDeviceEnrollmentStatusAsync), typeof(EmptyEndpointRequest), typeof(GetDeviceEnrollmentStatusEndpointResponse), EndpointMutationCommitModel.NoDurableMutation, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.CancelDeviceEnrollment, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.CancelDeviceEnrollmentAsync), typeof(EmptyEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.ExternallyObservableSideEffect, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.AddDeviceByCode, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.AddDeviceByCodeAsync), typeof(AddDeviceByCodeEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.MultiStageRecoverableCommit, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.RestoreRememberedSessions, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.RestoreRememberedSessionsAsync), typeof(EmptyEndpointRequest), typeof(RestoreRememberedSessionsEndpointResponse), EndpointMutationCommitModel.MultiStageRecoverableCommit, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.InitializeRememberMeSession, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.InitializeRememberMeSessionAsync), typeof(InitializeRememberMeSessionEndpointRequest), typeof(InitializeRememberMeSessionEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.SetRememberMe, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.SetRememberMeAsync), typeof(SetRememberMeEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.SingleAtomicCommit, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.GetSavedPasswords, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.GetSavedPasswordsAsync), typeof(GetSavedPasswordsEndpointRequest), typeof(GetSavedPasswordsEndpointResponse), EndpointMutationCommitModel.NoDurableMutation, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumResponsePayloadSize, EndpointRpcLimits.MaximumLargeResultTotalBytes),
        new(EndpointOperationId.AddNewPassword, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.AddNewPasswordAsync), typeof(AddNewPasswordEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.RemovePasswords, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.RemovePasswordsAsync), typeof(RemovePasswordsEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumBulkRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.GetUnsecurePassword, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.GetUnsecurePasswordAsync), typeof(GetUnsecurePasswordEndpointRequest), typeof(GetUnsecurePasswordEndpointResponse), EndpointMutationCommitModel.NoDurableMutation, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.UpdatePassword, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.UpdatePasswordAsync), typeof(UpdatePasswordEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.ExportPasswordsToUser, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.ExportPasswordsToUserAsync), typeof(ExportPasswordsToUserEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.MultiStageRecoverableCommit, EndpointRpcLimits.MaximumBulkRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.AddCustomUserColors, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.AddCustomUserColorsAsync), typeof(AddCustomUserColorsEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumBulkRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.DeleteCustomUserColors, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.DeleteCustomUserColorsAsync), typeof(DeleteCustomUserColorsEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumBulkRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.ExportCustomUserColorsToUser, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.ExportCustomUserColorsToUserAsync), typeof(ExportCustomUserColorsToUserEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.MultiStageRecoverableCommit, EndpointRpcLimits.MaximumBulkRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.UpdateCustomUserColor, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.UpdateCustomUserColorAsync), typeof(UpdateCustomUserColorEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.AddPasswordTag, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.AddPasswordTagAsync), typeof(AddPasswordTagEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.DeletePasswordTag, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.DeletePasswordTagAsync), typeof(DeletePasswordTagEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.ExportPasswordTagsToUser, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.ExportPasswordTagsToUserAsync), typeof(ExportPasswordTagsToUserEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.MultiStageRecoverableCommit, EndpointRpcLimits.MaximumBulkRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.UpdatePasswordTag, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.UpdatePasswordTagAsync), typeof(UpdatePasswordTagEndpointRequest), typeof(EmptyEndpointResponse), EndpointMutationCommitModel.CommitThenFollowUp, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.RunSelfDiagnosticsAndRepair, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.RunSelfDiagnosticsAndRepairAsync), typeof(RunSelfDiagnosticsAndRepairEndpointRequest), typeof(RunSelfDiagnosticsAndRepairEndpointResponse), EndpointMutationCommitModel.MultiStageRecoverableCommit, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
        new(EndpointOperationId.ConfirmSelfDiagnosticsRepair, nameof(PasswordManagerLocal.Common.Core.Abstractions.Endpoints.IEndpoints.ConfirmSelfDiagnosticsRepairAsync), typeof(ConfirmSelfDiagnosticsRepairEndpointRequest), typeof(ConfirmSelfDiagnosticsRepairEndpointResponse), EndpointMutationCommitModel.MultiStageRecoverableCommit, EndpointRpcLimits.MaximumSmallRequestPayloadSize, EndpointRpcLimits.MaximumSmallResponsePayloadSize),
    ];

    public static IReadOnlyList<EndpointOperationDescriptor> All => Descriptors;

    public static EndpointOperationDescriptor Get(EndpointOperationId operationId) => operationId switch
    {
        EndpointOperationId.Register => Descriptors[0],
        EndpointOperationId.Login => Descriptors[1],
        EndpointOperationId.RenewAuthSession => Descriptors[2],
        EndpointOperationId.Logout => Descriptors[3],
        EndpointOperationId.GetAuthSessionStatus => Descriptors[4],
        EndpointOperationId.ChangeMasterPassword => Descriptors[5],
        EndpointOperationId.GetUserProfileInfo => Descriptors[6],
        EndpointOperationId.DeleteUserAccount => Descriptors[7],
        EndpointOperationId.ChangeUsername => Descriptors[8],
        EndpointOperationId.UpdateUserProfileInfo => Descriptors[9],
        EndpointOperationId.GetLocalDeviceInfo => Descriptors[10],
        EndpointOperationId.GetLocalUserSyncOn => Descriptors[11],
        EndpointOperationId.SetLocalUserSyncOn => Descriptors[12],
        EndpointOperationId.SetLocalDeviceName => Descriptors[13],
        EndpointOperationId.GetUserDevices => Descriptors[14],
        EndpointOperationId.SetUserDeviceName => Descriptors[15],
        EndpointOperationId.SetUserDeviceSyncOn => Descriptors[16],
        EndpointOperationId.UnblockUserDevice => Descriptors[17],
        EndpointOperationId.DisconnectUserDevice => Descriptors[18],
        EndpointOperationId.StartDeviceEnrollment => Descriptors[19],
        EndpointOperationId.GetDeviceEnrollmentStatus => Descriptors[20],
        EndpointOperationId.CancelDeviceEnrollment => Descriptors[21],
        EndpointOperationId.AddDeviceByCode => Descriptors[22],
        EndpointOperationId.RestoreRememberedSessions => Descriptors[23],
        EndpointOperationId.InitializeRememberMeSession => Descriptors[24],
        EndpointOperationId.SetRememberMe => Descriptors[25],
        EndpointOperationId.GetSavedPasswords => Descriptors[26],
        EndpointOperationId.AddNewPassword => Descriptors[27],
        EndpointOperationId.RemovePasswords => Descriptors[28],
        EndpointOperationId.GetUnsecurePassword => Descriptors[29],
        EndpointOperationId.UpdatePassword => Descriptors[30],
        EndpointOperationId.ExportPasswordsToUser => Descriptors[31],
        EndpointOperationId.AddCustomUserColors => Descriptors[32],
        EndpointOperationId.DeleteCustomUserColors => Descriptors[33],
        EndpointOperationId.ExportCustomUserColorsToUser => Descriptors[34],
        EndpointOperationId.UpdateCustomUserColor => Descriptors[35],
        EndpointOperationId.AddPasswordTag => Descriptors[36],
        EndpointOperationId.DeletePasswordTag => Descriptors[37],
        EndpointOperationId.ExportPasswordTagsToUser => Descriptors[38],
        EndpointOperationId.UpdatePasswordTag => Descriptors[39],
        EndpointOperationId.RunSelfDiagnosticsAndRepair => Descriptors[40],
        EndpointOperationId.ConfirmSelfDiagnosticsRepair => Descriptors[41],
        _ => throw new ArgumentOutOfRangeException(nameof(operationId))
    };
}
