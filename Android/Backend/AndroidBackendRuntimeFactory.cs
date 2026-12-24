using Android.Content;
using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Hosting;

namespace PasswordManagerLocal.Android.Backend;

public static class AndroidBackendRuntimeFactory
{
    public static BackendRuntimeComposition Create(Context context, AndroidRememberMePrompt rememberMePrompt)
    {
        ArgumentNullException.ThrowIfNull(context);
        var applicationContext = context.ApplicationContext
            ?? throw new InvalidOperationException("The Android application context is unavailable.");
        var filesDirectory = applicationContext.FilesDir?.AbsolutePath;

        if (string.IsNullOrWhiteSpace(filesDirectory))
            throw new InvalidOperationException("The Android application-data directory is unavailable.");

        var storagePaths = new BackendStoragePaths(
            Path.Combine(filesDirectory, ApplicationFileNames.AppFolderName));
        return BackendRuntimeFactory.Create(
            storagePaths,
            static () => new AndroidKeyProtector(),
            () => new AndroidLocalDiscoveryNetworkLease(applicationContext),
            new AndroidRememberedKeyProtection(applicationContext, rememberMePrompt));
    }
}
