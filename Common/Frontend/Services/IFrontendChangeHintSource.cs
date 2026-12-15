using PasswordManagerLocal.Common.Contracts.Models.Runtime;
using PasswordManagerLocal.Common.Contracts.Models.Notifications;

namespace PasswordManagerLocal.Common.Frontend.Services;

public interface IFrontendChangeHintSource
{
    event Action<FrontendChangeStreamDelivery>? ChangeHintReceived;
}
