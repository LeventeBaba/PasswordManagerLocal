using PasswordManagerLocal.Common.Backend.Models;

namespace PasswordManagerLocal.Common.Backend.Abstractions.Services.Recovery;

public interface IUserDataRecoveryScheduler
{
    void Schedule(Guid userId, UserDataRecoveryTrigger trigger);
}
