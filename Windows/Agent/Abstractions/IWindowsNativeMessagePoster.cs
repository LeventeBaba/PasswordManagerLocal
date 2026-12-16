namespace PasswordManagerLocal.Windows.Agent.Abstractions;

internal interface IWindowsNativeMessagePoster
{
    bool TryPostMessage(uint message, nuint wParam = 0, nint lParam = 0);
}
