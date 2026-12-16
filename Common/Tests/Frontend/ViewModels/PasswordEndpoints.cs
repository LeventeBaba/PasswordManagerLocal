using System.Reflection;
using System.Windows.Input;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Core.Requests.Passwords;
using PasswordManagerLocal.Common.Core.Responses.Vault;
using PasswordManagerLocal.Common.Core.Abstractions.Endpoints;
using PasswordManagerLocal.Common.Frontend.Localization;
using PasswordManagerLocal.Common.Frontend.Services.Preferences;
using PasswordManagerLocal.Common.Frontend.ViewModels.Pages.Passwords;

namespace PasswordManagerLocal.Common.Tests.Frontend.ViewModels;

public class PasswordEndpoints : DispatchProxy
{
    private readonly SavedPasswordsResponse _passwords = new()
    {
        Passwords = [new PasswordInfoResponse { Name = "Email" }, new PasswordInfoResponse { Name = "Bank" }]
    };

    public Exception? SaveFailure { get; set; }
    public int SaveCalls { get; private set; }
    public string? LastSavedName { get; private set; }

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (method?.Name == nameof(IEndpoints.GetSavedPasswordsAsync))
            return Task.FromResult(_passwords);
        if (method?.Name is nameof(IEndpoints.AddNewPasswordAsync) or nameof(IEndpoints.UpdatePasswordAsync))
        {
            SaveCalls++;
            var savedRequest = args![1];
            LastSavedName = savedRequest switch
            {
                NewPasswordRequest request => request.Name,
                UpdatePasswordRequest request => request.Name,
                _ => throw new InvalidOperationException("Unexpected password request.")
            };
            if (SaveFailure is { } failure)
                return Task.FromException(failure);

            // Return the saved state on refresh, as the real endpoints do.
            if (savedRequest is NewPasswordRequest added)
            {
                _passwords.Passwords = [.. _passwords.Passwords, new PasswordInfoResponse { Name = added.Name }];
            }
            else if (savedRequest is UpdatePasswordRequest updated)
            {
                var saved = _passwords.Passwords.Single(item => item.Id == updated.Id);
                saved.Name = updated.Name ?? saved.Name;
            }

            return Task.CompletedTask;
        }
        throw new NotSupportedException($"Unexpected endpoint call: {method?.Name}.");
    }
}
