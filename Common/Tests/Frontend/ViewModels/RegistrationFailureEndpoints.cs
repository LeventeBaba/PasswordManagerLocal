using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Exceptions;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Common.Core.Models;
using PasswordManagerLocal.Common.Frontend.Services.Preferences;
using PasswordManagerLocal.Common.Frontend.ViewModels;
using System.Reflection;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

public class RegistrationFailureEndpoints : DispatchProxy
{
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod?.Name == nameof(IEndpoints.RegisterAsync))
        {
            return Task.FromException<Guid>(new EndpointFailureException(
                EndpointFailureKind.RegistrationUsernameUnavailable,
                enrollmentErrorCode: null,
                innerException: new Exception("sensitive registration detail")));
        }

        throw new NotSupportedException($"Unexpected endpoint call: {targetMethod?.Name}.");
    }
}
