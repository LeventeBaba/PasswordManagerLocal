namespace PasswordManagerLocal.Windows.IPC.Client.Activation;

public sealed record UiActivationResult(
    UiActivationResultKind Kind,
    string SafeMessage)
{
    public bool IsActivated => Kind == UiActivationResultKind.Activated;
}
