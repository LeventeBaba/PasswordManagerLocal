using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Accounts;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Authentication;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Devices;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Passwords;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Recovery;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Accounts;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Authentication;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Devices;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.LargeTransfer;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Passwords;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Responses.Recovery;
using PasswordManagerLocal.Common.Core.Requests.Accounts;
using PasswordManagerLocal.Common.Core.Responses;
using PasswordManagerLocal.Common.Core.Responses.Devices;
using PasswordManagerLocal.Common.Core.Responses.Vault;
using PasswordManagerLocal.Common.Core.Models.Security;
using PasswordManagerLocal.Common.Core.Models;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Serialization;
using PasswordManagerLocal.Windows.EndpointRpc.Contracts.Validation;
using PasswordManagerLocal.Windows.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Windows.Tests.EndpointRpc.Protocol;

[TestClass]
[DoNotParallelize]
public sealed class EndpointRpcValidationTests
{
    private readonly EndpointRpcContractValidator _validator = new();

    [TestMethod]
    public void RecoveryConfirmationRequiresAValidPlanAndRejectsInconsistentOffers()
    {
        var request = new ConfirmSelfDiagnosticsRepairEndpointRequest
        {
            Token = EndpointRpcTestData.Token, PlanId = new string('A', 64), MasterPassword = [1]
        };
        _validator.ValidateRequest(EndpointOperationId.ConfirmSelfDiagnosticsRepair, request);
        request.PlanId = string.Empty;
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.ValidateRequest(EndpointOperationId.ConfirmSelfDiagnosticsRepair, request));
        request.PlanId = new string('Z', 64);
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.ValidateRequest(EndpointOperationId.ConfirmSelfDiagnosticsRepair, request));
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() => _validator.ValidateResponse(
            EndpointOperationId.RunSelfDiagnosticsAndRepair, new RunSelfDiagnosticsAndRepairEndpointResponse
            {
                Result = new SelfDiagnosticsResultResponse { Healthy = true, RecoveryPlanId = new string('A', 64) }
            }));
    }


    [TestMethod]
    public void ProfileResponse_AllowsEmptyOptionalFieldsAndValidatesProvidedValues()
    {
        var response = new GetUserProfileInfoEndpointResponse
        {
            Profile = new UserProfileInfoResponse
            {
                UId = EndpointRpcTestData.ItemId,
                Username = "ValidUser1",
                FirstName = "Alice",
                RegistrationDate = DateTime.UnixEpoch,
                RegistrationTimeZoneId = "UTC",
                RegistrationDeviceType = DeviceType.WindowsPc
            }
        };
        var serializer = new EndpointRpcSerializer();
        var typeInfo = EndpointRpcJsonContext.Default.GetUserProfileInfoEndpointResponse;
        var decoded = serializer.Deserialize(serializer.Serialize(response, typeInfo), typeInfo);

        _validator.ValidateResponse(EndpointOperationId.GetUserProfileInfo, decoded);
        Assert.AreEqual(string.Empty, decoded.Profile.LastName);
        Assert.AreEqual(string.Empty, decoded.Profile.Email);

        decoded.Profile.Email = "invalid-address";
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.ValidateResponse(EndpointOperationId.GetUserProfileInfo, decoded));
    }


    [TestMethod]
    public void ProfileUpdateRequest_RetainsTheDifferenceBetweenClearedAndOmittedFields()
    {
        var request = new UpdateUserProfileInfoEndpointRequest
        {
            Request = new UpdateUserProfileRequest
            {
                Token = EndpointRpcTestData.Token,
                NewEamil = string.Empty
            }
        };
        var serializer = new EndpointRpcSerializer();
        var typeInfo = EndpointRpcJsonContext.Default.UpdateUserProfileInfoEndpointRequest;
        var decoded = serializer.Deserialize(serializer.Serialize(request, typeInfo), typeInfo);

        _validator.ValidateRequest(EndpointOperationId.UpdateUserProfileInfo, decoded);
        Assert.AreEqual(string.Empty, decoded.Request.NewEamil);
        Assert.IsNull(decoded.Request.NewLastName);
    }


    [TestMethod]
    public void MissingIdentifierIsRejectedBeforeDispatch()
    {
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.ValidateRequest(
                EndpointOperationId.GetSavedPasswords,
                new GetSavedPasswordsEndpointRequest()));
    }


    [TestMethod]
    public void OversizedSensitiveBinaryValueIsRejectedWithoutEchoingIt()
    {
        var secret = Enumerable.Repeat((byte)0x53, EndpointRpcLimits.MaximumSensitiveBinaryFieldSize + 1).ToArray();
        var exception = Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.ValidateRequest(
                EndpointOperationId.DeleteUserAccount,
                new DeleteUserAccountEndpointRequest
                {
                    Token = EndpointRpcTestData.Token,
                    Password = secret
                }));
        Assert.IsFalse(exception.Message.Contains(Convert.ToBase64String(secret), StringComparison.Ordinal));
    }


    [TestMethod]
    public void OversizedAndDuplicateCollectionsAreRejected()
    {
        var oversized = Enumerable.Range(0, EndpointRpcLimits.MaximumCollectionItems + 1)
            .Select(_ => Guid.NewGuid())
            .ToArray();
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.ValidateRequest(
                EndpointOperationId.RemovePasswords,
                new RemovePasswordsEndpointRequest
                {
                    Token = EndpointRpcTestData.Token,
                    PasswordIds = oversized
                }));
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.ValidateRequest(
                EndpointOperationId.RemovePasswords,
                new RemovePasswordsEndpointRequest
                {
                    Token = EndpointRpcTestData.Token,
                    PasswordIds = [EndpointRpcTestData.ItemId, EndpointRpcTestData.ItemId]
                }));
    }


    [TestMethod]
    public void UndefinedEnumAndNonUtcTimestampAreRejected()
    {
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.ValidateResponse(
                EndpointOperationId.GetAuthSessionStatus,
                new GetAuthSessionStatusEndpointResponse
                {
                    Status = new AuthSessionStatusResponse
                    {
                        InvalidationReason = (AuthSessionInvalidationReason)int.MaxValue
                    }
                }));
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.ValidateResponse(
                EndpointOperationId.GetLocalDeviceInfo,
                new GetLocalDeviceInfoEndpointResponse
                {
                    Device = new LocalDeviceInfoResponse
                    {
                        DeviceId = EndpointRpcTestData.ItemId,
                        TlsCertFingerprint = "fingerprint",
                        DeviceType = DeviceType.WindowsPc,
                        CreatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.FromHours(1))
                    }
                }));
    }


    [TestMethod]
    public void MalformedNestedContractsAreRejectedAsPayloadErrors()
    {
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.ValidateRequest(
                EndpointOperationId.Login,
                new LoginEndpointRequest { Request = null! }));
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.ValidateResponse(
                EndpointOperationId.GetSavedPasswords,
                new GetSavedPasswordsEndpointResponse
                {
                    Passwords = new SavedPasswordsResponse
                    {
                        Passwords =
                        [
                            new PasswordInfoResponse
                            {
                                Id = EndpointRpcTestData.ItemId,
                                Name = null!,
                                Description = string.Empty,
                                Color = "#FF14B8A6",
                                CreatedAt = DateTime.UtcNow,
                                LastUpdatedAt = DateTime.UtcNow
                            }
                        ]
                    }
                }));
    }


    [TestMethod]
    public void DuplicateResponseIdentifiersAreRejected()
    {
        var duplicate = new UserDeviceInfoResponse
        {
            DeviceId = EndpointRpcTestData.ItemId,
            Name = "Desktop",
            DeviceType = DeviceType.WindowsPc,
            TlsCertFingerprint = "fingerprint",
            LinkedAt = DateTimeOffset.UtcNow
        };
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.ValidateResponse(
                EndpointOperationId.GetUserDevices,
                new GetUserDevicesEndpointResponse
                {
                    Devices = [duplicate, duplicate]
                }));
    }


    [TestMethod]
    public void ErrorCodeFailureKindMismatchAndInvalidRestartFlagAreRejected()
    {
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.Validate(new EndpointRpcErrorResponse(
                EndpointRpcErrorCode.AuthenticationFailed,
                EndpointFailureKind.Generic,
                "Authentication failed.",
                false,
                EndpointMutationOutcome.NotApplicable)));
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.Validate(new EndpointRpcErrorResponse(
                EndpointRpcErrorCode.BackendFailure,
                EndpointFailureKind.Generic,
                "The endpoint operation failed.",
                true,
                EndpointMutationOutcome.NotApplicable)));
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.Validate(new EndpointRpcErrorResponse(
                EndpointRpcErrorCode.ValidationFailed,
                EndpointFailureKind.InvalidInput,
                "The endpoint input is invalid.",
                true,
                EndpointMutationOutcome.NotApplicable)));
    }


    [TestMethod]
    public void ErrorPayloadCannotClaimFullCommitSuccess()
    {
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.Validate(EndpointOperationId.UpdatePassword, new EndpointRpcErrorResponse(
                EndpointRpcErrorCode.BackendFailure,
                EndpointFailureKind.Generic,
                "The endpoint operation failed.",
                RequiresProcessRestart: false,
                EndpointMutationOutcome.Committed)));
    }


    [TestMethod]
    public void OperationOutcomeUnknownAllowsEitherRestartValue()
    {
        foreach (var requiresProcessRestart in new[] { false, true })
        {
            _validator.Validate(new EndpointRpcErrorResponse(
                EndpointRpcErrorCode.OperationOutcomeUnknown,
                EndpointFailureKind.Generic,
                "The endpoint operation may have executed, but its outcome could not be confirmed.",
                requiresProcessRestart,
                EndpointMutationOutcome.OutcomeUnknown));
        }
    }


    [TestMethod]
    public void CorrelationMismatchErrorCannotRequireRestart()
    {
        _validator.Validate(new EndpointRpcErrorResponse(
            EndpointRpcErrorCode.EndpointCorrelationMismatch,
            EndpointFailureKind.Generic,
            "The endpoint response correlation does not match the request.",
            false,
            EndpointMutationOutcome.NotApplicable));

        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.Validate(new EndpointRpcErrorResponse(
                EndpointRpcErrorCode.EndpointCorrelationMismatch,
                EndpointFailureKind.Generic,
                "The endpoint response correlation does not match the request.",
                true,
                EndpointMutationOutcome.NotApplicable)));
    }


    [TestMethod]
    public void UndefinedEndpointErrorCodeIsRejected()
    {
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.Validate(new EndpointRpcErrorResponse(
                (EndpointRpcErrorCode)int.MaxValue,
                EndpointFailureKind.Generic,
                "The endpoint operation failed.",
                false,
                EndpointMutationOutcome.NotApplicable)));
    }


    [TestMethod]
    public void FailureKindAndEnrollmentCodeMustFormAnAllowedPair()
    {
        var enrollmentError = new EndpointRpcErrorResponse(
            EndpointRpcErrorCode.OperationRejected,
            EndpointFailureKind.DeviceEnrollment,
            "The device enrollment operation failed.",
            RequiresProcessRestart: false,
            EndpointMutationOutcome.NotApplicable,
            DeviceEnrollmentErrorCode.InvalidCode);
        _validator.Validate(enrollmentError);

        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.Validate(enrollmentError with
            {
                FailureKind = EndpointFailureKind.Generic
            }));
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.Validate(enrollmentError with
            {
                EnrollmentErrorCode = null
            }));
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.Validate(enrollmentError with
            {
                EnrollmentErrorCode = (DeviceEnrollmentErrorCode)int.MaxValue
            }));
    }


    [TestMethod]
    public void PartialCommitUsesCommitModelAndRetainsEnrollmentCodeWithoutRecoveryIdentifiers()
    {
        var enrollmentError = new EndpointRpcErrorResponse(
            EndpointRpcErrorCode.OperationPartiallyCommitted,
            EndpointFailureKind.DeviceEnrollment,
            "The device addition was committed, but enrollment recovery is required.",
            RequiresProcessRestart: true,
            EndpointMutationOutcome.PartiallyCommittedRecoveryRequired,
            DeviceEnrollmentErrorCode.NewDeviceConnectionFailed);
        var genericError = enrollmentError with
        {
            FailureKind = EndpointFailureKind.Generic,
            EnrollmentErrorCode = null
        };

        _validator.Validate(EndpointOperationId.AddDeviceByCode, enrollmentError);
        _validator.Validate(EndpointOperationId.ChangeMasterPassword, genericError);
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.Validate(EndpointOperationId.DisconnectUserDevice, genericError));
    }


    [TestMethod]
    public void InvalidFieldCombinationAndOverlongStringAreRejected()
    {
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.ValidateRequest(
                EndpointOperationId.UpdatePassword,
                new UpdatePasswordEndpointRequest
                {
                    Token = EndpointRpcTestData.Token,
                    Request = new() { Id = EndpointRpcTestData.ItemId }
                }));
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() =>
            _validator.ValidateRequest(
                EndpointOperationId.AddDeviceByCode,
                new AddDeviceByCodeEndpointRequest
                {
                    Token = EndpointRpcTestData.Token,
                    Code = new string('A', EndpointRpcLimits.MaximumEnrollmentCodeLength + 1)
                }));
    }


    [TestMethod]
    public void LargeTransferDescriptorAndChunkBoundsAreValidated()
    {
        var validator = new EndpointLargeResultContractValidator();
        var descriptor = new EndpointLargeResultDescriptorResponse
        {
            TransferId = Guid.NewGuid(),
            OriginalCorrelationId = 10,
            DeclaredTotalLength = EndpointRpcLimits.MaximumLargeResultTotalBytes,
            DeclaredChunkCount = EndpointRpcLimits.MaximumLargeResultChunkCount,
            ChunkSize = EndpointRpcLimits.MaximumLargeResultChunkBytes,
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddMinutes(1)
        };
        validator.Validate(descriptor);

        descriptor.DeclaredTotalLength++;
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() => validator.Validate(descriptor));
        descriptor.DeclaredTotalLength = EndpointRpcLimits.MaximumLargeResultTotalBytes;

        var response = new GetEndpointLargeResultChunkResponse
        {
            TransferId = descriptor.TransferId,
            OriginalCorrelationId = descriptor.OriginalCorrelationId,
            ChunkIndex = 0,
            IsFinal = false,
            DeclaredTotalLength = descriptor.DeclaredTotalLength,
            DeclaredChunkCount = descriptor.DeclaredChunkCount,
            ChunkPayload = new byte[EndpointRpcLimits.MaximumLargeResultChunkBytes + 1]
        };
        Assert.ThrowsExactly<EndpointRpcPayloadException>(() => validator.Validate(response));
    }

}
