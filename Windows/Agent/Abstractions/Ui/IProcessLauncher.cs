using System.Diagnostics;

namespace PasswordManagerLocal.Windows.Agent.Abstractions.Ui;

public interface IProcessLauncher
{
    bool TryStart(ProcessStartInfo startInfo);
}
