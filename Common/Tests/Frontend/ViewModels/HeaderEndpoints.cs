using System.Reflection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Responses;
using PasswordManagerLocal.Common.Core.Responses.Vault;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.ViewModels;
using PasswordManagerLocal.Common.Frontend.ViewModels.Shell;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

public class HeaderEndpoints : DispatchProxy
{
    private readonly Guid _token = Guid.NewGuid();
    public UserProfileInfoResponse Profile { get; } = new()
    {
        UId = Guid.NewGuid(), Username = "private-login-name", Email = "private-email@example.test",
        FirstName = "Example", LastName = "Person", IsRememberMeEnabled = true
    };

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod?.Name switch
    {
        nameof(IEndpoints.RestoreRememberedSessionsAsync) => Task.FromResult<IReadOnlyList<Guid>>([_token]),
        nameof(IEndpoints.GetAuthSessionStatusAsync) => Task.FromResult(new AuthSessionStatusResponse { IsAuthenticated = true }),
        nameof(IEndpoints.GetUserProfileInfoAsync) => Task.FromResult(Profile),
        nameof(IEndpoints.GetSavedPasswordsAsync) => Task.FromResult(new SavedPasswordsResponse()),
        nameof(IEndpoints.SetRememberMeAsync) => Task.FromException(new InvalidOperationException()),
        nameof(IEndpoints.LogoutAsync) => Task.CompletedTask,
        _ => throw new InvalidOperationException($"Unexpected endpoint: {targetMethod?.Name}")
    };
}
