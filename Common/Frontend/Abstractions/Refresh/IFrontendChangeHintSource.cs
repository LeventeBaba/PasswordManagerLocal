using PasswordManagerLocal.Common.Core.Models.Runtime;
using PasswordManagerLocal.Common.Core.Models.Notifications;

namespace PasswordManagerLocal.Common.Frontend.Abstractions.Refresh;

public interface IFrontendChangeHintSource
{
    event Action<FrontendChangeStreamDelivery>? ChangeHintReceived;
}
