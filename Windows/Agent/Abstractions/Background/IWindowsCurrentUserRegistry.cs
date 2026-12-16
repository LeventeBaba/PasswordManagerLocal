using PasswordManagerLocal.Windows.Agent.Background;

namespace PasswordManagerLocal.Windows.Agent.Abstractions.Background;

public interface IWindowsCurrentUserRegistry
{
    WindowsCurrentUserRegistryValue ReadValue(string keyPath, string valueName);


    void WriteString(string keyPath, string valueName, string value);


    void DeleteValue(string keyPath, string valueName);
}
