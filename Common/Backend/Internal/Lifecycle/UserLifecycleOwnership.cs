namespace PasswordManagerLocal.Common.Backend.Internal.Lifecycle;

internal sealed class UserLifecycleOwnership
{
    public volatile bool Active = true;
    public bool Control { get; init; }
}
