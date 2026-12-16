using PasswordManagerLocal.Windows.Agent.Preferences;

namespace PasswordManagerLocal.Windows.Agent.Abstractions.Preferences;

public interface IApplicationPreferencesFileStampProvider
{
    ApplicationPreferencesFileStamp GetStamp();
}
