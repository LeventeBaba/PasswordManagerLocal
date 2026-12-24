using Android.App;
using Android.Hardware.Biometrics;
using Android.OS;
using Javax.Crypto;
using PasswordManagerLocal.Common.Backend.Models;

namespace PasswordManagerLocal.Android.Backend;

public sealed class AndroidRememberMePrompt
{
    internal const int BiometricStrong = 0x000F;
    internal const int DeviceCredential = 0x8000;

    private readonly object _gate = new();
    private Activity? _activity;
    private Func<string, string>? _translate;
    private Action? _reportDisabled;
    private bool _canPrompt;
    private CancellationToken _activityLifetime;


    public void Resume(
        Activity activity, Func<string, string> translate, Action reportDisabled, CancellationToken lifetime)
    {
        lock (_gate)
        {
            _activity = activity;
            _translate = translate;
            _reportDisabled = reportDisabled;
            _activityLifetime = lifetime;
            _canPrompt = true;
        }
    }


    public void Pause(Activity activity)
    {
        lock (_gate)
        {
            if (_activity == activity)
                _canPrompt = false;
        }
    }


    public void Detach(Activity activity)
    {
        lock (_gate)
        {
            if (_activity != activity)
                return;

            _activity = null;
            _translate = null;
            _reportDisabled = null;
            _activityLifetime = default;
            _canPrompt = false;
        }
    }


    internal async Task<bool> AuthorizeAsync(Cipher cipher, RememberedKeyMode mode, CancellationToken ct)
    {
        Activity? activity;
        CancellationToken lifetime;
        lock (_gate)
        {
            activity = _canPrompt ? _activity : null;
            lifetime = _activityLifetime;
        }
        if (activity is null)
            return false;

        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(ct, lifetime);
        var completion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var signal = new CancellationSignal();
        using var callback = new RememberMeAuthenticationCallback(completion);
        using var operation = new BiometricPrompt.CryptoObject(cipher);
        using var registration = cancellation.Token.Register(() =>
        {
            signal.Cancel();
            completion.TrySetResult(false);
        });

        // Complete the launch before releasing the Java handles, even if cancellation
        // raced with the callback queued for the main thread.
        var launched = new TaskCompletionSource<BiometricPrompt?>(TaskCreationOptions.RunContinuationsAsynchronously);
        activity.RunOnUiThread(() =>
        {
            BiometricPrompt? prompt = null;
            try
            {
                Func<string, string>? translate;
                lock (_gate)
                    translate = _canPrompt && _activity == activity ? _translate : null;

                if (cancellation.IsCancellationRequested || translate is null || activity.IsFinishing || activity.IsDestroyed ||
                    activity.MainExecutor is not { } executor)
                {
                    completion.TrySetResult(false);
                    return;
                }

                using var builder = new BiometricPrompt.Builder(activity);
                builder.SetTitle(translate("Shell_RememberMePrompt"));
                if (OperatingSystem.IsAndroidVersionAtLeast(30))
                {
                    builder.SetAllowedAuthenticators(mode == RememberedKeyMode.Biometric
                        ? BiometricStrong : DeviceCredential);
                }

                if (mode == RememberedKeyMode.Biometric)
                {
                    builder.SetNegativeButton(translate("Common_Cancel"), executor, callback);
                }

                prompt = builder.Build();
                prompt?.Authenticate(operation, signal, executor, callback);
                if (prompt is null)
                    completion.TrySetResult(false);
            }
            catch (Exception ex) when (ex is Java.Lang.Exception or InvalidOperationException)
            {
                completion.TrySetResult(false);
            }
            finally
            {
                launched.TrySetResult(prompt);
            }
        });

        using var activePrompt = await launched.Task;
        var authorized = await completion.Task;
        ct.ThrowIfCancellationRequested();
        lock (_gate)
            return authorized && _activity == activity && !lifetime.IsCancellationRequested;
    }


    internal void ReportDisabled()
    {
        Activity? activity;
        lock (_gate)
            activity = _canPrompt ? _activity : null;

        activity?.RunOnUiThread(() =>
        {
            Action? report;
            lock (_gate)
                report = _canPrompt && _activity == activity ? _reportDisabled : null;
            report?.Invoke();
        });
    }
}
