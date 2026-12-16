using PasswordManagerLocal.Common.Backend.Abstractions.Services;
using PasswordManagerLocal.Common.Backend.Models;
using PasswordManagerLocal.Common.Backend.Abstractions.Services.Recovery;

namespace PasswordManagerLocal.Common.Tests.Fakes.Synchronization.Recovery;

public sealed class FakeUserDataRecoveryScheduler : IUserDataRecoveryScheduler
{
    public List<(Guid UserId, UserDataRecoveryTrigger Trigger)> Calls { get; } = [];

    public void Schedule(Guid userId, UserDataRecoveryTrigger trigger) =>
        Calls.Add((userId, trigger));
}
