using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Abstractions.Repositories;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Authentication;
using PasswordManagerLocal.Common.Core.Abstractions.Preferences;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

[TestClass]
public sealed class SingleUserLoginIntegrationTests
{
    [TestMethod]
    [TestCategory("Integration")]
    public async Task OnlyTheEnabledSoleAccountCanSignInWithoutAUsername()
    {
        await using var host = await ProductionSyncTestHost.CreateAsync();
        var store = host.Services.GetRequiredService<ISingleUserModePreferenceStore>();
        var tokens = host.Services.GetRequiredService<ITokenService>();
        var login = host.CreateLoginRequest(string.Empty);
        login.UseSingleUserMode = true;

        await store.WriteAsync(true);
        var empty = await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => host.Endpoints.LoginAsync(login));

        var first = await host.Endpoints.RegisterAsync(host.CreateRegistrationRequest("single-mode-first"));
        var firstUser = tokens.GetUidOrThrow(first);
        await host.Endpoints.LogoutAsync(first);

        await store.WriteAsync(false);
        var disabled = await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => host.Endpoints.LoginAsync(login));
        await store.WriteAsync(true);
        var wrongPassword = host.CreateLoginRequest(string.Empty);
        wrongPassword.UseSingleUserMode = true;
        wrongPassword.Password = System.Text.Encoding.UTF8.GetBytes("Wrong master password");
        var wrong = await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => host.Endpoints.LoginAsync(wrongPassword));
        Assert.IsEmpty(tokens.ListTokensByUid(firstUser));

        var signedIn = await host.Endpoints.LoginAsync(login);
        Assert.AreEqual(firstUser, tokens.GetUidOrThrow(signedIn));
        await host.Endpoints.LogoutAsync(signedIn);

        var second = await host.Endpoints.RegisterAsync(host.CreateRegistrationRequest("single-mode-second"));
        Assert.IsTrue(tokens.Validate(second));
        Assert.IsTrue(await store.ReadAsync());
        var multiple = await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => host.Endpoints.LoginAsync(login));

        Assert.AreEqual("Authentication failed.", empty.Message);
        Assert.AreEqual(empty.Message, disabled.Message);
        Assert.AreEqual(empty.Message, wrong.Message);
        Assert.AreEqual(empty.Message, multiple.Message);
        Assert.IsEmpty(tokens.ListTokensByUid(firstUser));

        await store.WriteAsync(false);
        var named = await host.Endpoints.LoginAsync(host.CreateLoginRequest("single-mode-first"));
        Assert.AreEqual(firstUser, tokens.GetUidOrThrow(named));
    }


    [TestMethod]
    [TestCategory("Integration")]
    public async Task RegistrationBeforeFinalAdmissionRejectsPasswordOnlyLogin()
    {
        var gate = new FinalLoginPreferenceReadGate();
        await using var host = await ProductionSyncTestHost.CreateAsync(
            configureServices: services => services.AddSingleton<ISingleUserModePreferenceStore>(gate));
        var tokens = host.Services.GetRequiredService<ITokenService>();
        var first = await host.Endpoints.RegisterAsync(host.CreateRegistrationRequest("single-mode-first"));
        var firstUser = tokens.GetUidOrThrow(first);
        await host.Endpoints.LogoutAsync(first);

        var request = host.CreateLoginRequest(string.Empty);
        request.UseSingleUserMode = true;
        request.RememberMe = true;
        using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var login = host.Endpoints.LoginAsync(request, cancellation.Token);
        try
        {
            await gate.FinalRead.WaitAsync(cancellation.Token);
            var second = await host.Endpoints.RegisterAsync(host.CreateRegistrationRequest("single-mode-second"));
            Assert.IsTrue(tokens.Validate(second));
        }
        finally
        {
            gate.Release();
        }

        var failure = await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => login);
        Assert.AreEqual("Authentication failed.", failure.Message);
        Assert.IsEmpty(tokens.ListTokensByUid(firstUser));
        using var scope = host.Services.CreateScope();
        var user = await scope.ServiceProvider
            .GetRequiredService<IUserRepository>()
            .GetDetachedByIdAsync(firstUser);
        Assert.IsNotNull(user);
        Assert.IsNull(user.SavedKey);
    }
}
