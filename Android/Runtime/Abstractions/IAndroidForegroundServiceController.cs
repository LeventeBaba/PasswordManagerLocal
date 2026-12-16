using PasswordManagerLocal.Android.Runtime.ForegroundService;

namespace PasswordManagerLocal.Android.Runtime.Abstractions;

public interface IAndroidForegroundServiceController
{
    void EnsureServiceStarted();


    AndroidForegroundEntryResult EnterForeground(AndroidForegroundNotificationState state);


    void ExitForeground();


    void RequestStop();


    void RequestProcessTermination();
}
