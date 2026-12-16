using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Accounts;
using PasswordManagerLocal.Common.Backend.Internal.Serialization;
using PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Runtime;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

internal sealed class LifecycleProbe(IUserLifecycleCoordinator inner) : IUserLifecycleCoordinator
{
    public bool IsControlOperation(Guid userId) => inner.IsControlOperation(userId);


    public Task<T> ExecuteControlAsync<T>(Guid userId, Func<CancellationToken, Task<T>> action, CancellationToken ct = default) =>
        inner.ExecuteControlAsync(userId, action, ct);
    public bool IsExecuting { get; private set; }
    public Task ExecuteAsync(Guid userId, Func<CancellationToken, Task> action, CancellationToken ct = default) =>
        ExecuteAsync<object?>(userId, async token => { await action(token); return null; }, ct);


    public Task<T> ExecuteAsync<T>(Guid userId, Func<CancellationToken, Task<T>> action, CancellationToken ct = default) =>
        inner.ExecuteAsync(userId, async token =>
        {
            IsExecuting = true;
            try { return await action(token); }
            finally { IsExecuting = false; }
        }, ct);
}
