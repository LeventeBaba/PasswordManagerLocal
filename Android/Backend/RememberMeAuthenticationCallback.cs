using Android.Content;
using Android.Hardware.Biometrics;

namespace PasswordManagerLocal.Android.Backend;

internal sealed class RememberMeAuthenticationCallback(TaskCompletionSource<bool> completion)
    : BiometricPrompt.AuthenticationCallback, IDialogInterfaceOnClickListener
{
    public override void OnAuthenticationSucceeded(BiometricPrompt.AuthenticationResult? result) =>
        completion.TrySetResult(result?.CryptoObject?.Cipher is not null);


    public override void OnAuthenticationError(BiometricErrorCode errorCode, Java.Lang.ICharSequence? errString) =>
        completion.TrySetResult(false);


    public void OnClick(IDialogInterface? dialog, int which) =>
        completion.TrySetResult(false);
}
