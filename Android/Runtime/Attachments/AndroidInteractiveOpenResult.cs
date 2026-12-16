namespace PasswordManagerLocal.Android.Runtime.Attachments;

internal sealed record AndroidInteractiveOpenResult(
    bool IsConnected,
    bool IsRuntimeSafe,
    Exception? Failure);
