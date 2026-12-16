using System.Reflection;
using System.Windows.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Responses;
using PasswordManagerLocal.Common.Core.Responses.Vault;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Common.Frontend.Services.Refresh;
using PasswordManagerLocal.Common.Frontend.ViewModels.Shell;
using PasswordManagerLocal.Common.Frontend.ViewModels;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

public class StartupEndpoints : DispatchProxy
{
    public int RestoreCalls { get; private set; }
    public Task<IReadOnlyList<Guid>> RestoreResult { get; set; } =
        Task.FromResult<IReadOnlyList<Guid>>(Array.Empty<Guid>());
    public Task<SavedPasswordsResponse>? PasswordsResult { get; set; }
    public TaskCompletionSource PasswordsRequested { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly Dictionary<Guid, UserProfileInfoResponse> _profiles = new();

    public Guid AddProfile()
    {
        var token = Guid.NewGuid();
        _profiles.Add(token, new UserProfileInfoResponse
        {
            UId = Guid.NewGuid(), Username = "test-user", FirstName = "Test", IsRememberMeEnabled = true
        });
        return token;
    }


    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        switch (method?.Name)
        {
            case nameof(IEndpoints.RestoreRememberedSessionsAsync):
                RestoreCalls++;
                return RestoreResult;
            case nameof(IEndpoints.GetAuthSessionStatusAsync):
                return Task.FromResult(new AuthSessionStatusResponse { IsAuthenticated = true });
            case nameof(IEndpoints.GetUserProfileInfoAsync):
                return Task.FromResult(_profiles[(Guid)args![0]!]);
            case nameof(IEndpoints.GetSavedPasswordsAsync):
                PasswordsRequested.TrySetResult();
                return PasswordsResult ?? Task.FromResult(new SavedPasswordsResponse());
            case nameof(IEndpoints.LogoutAsync):
                return Task.CompletedTask;
            default:
                throw new InvalidOperationException($"Unexpected endpoint: {method?.Name}");
        }
    }
}
