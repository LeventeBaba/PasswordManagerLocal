using PasswordManagerLocal.Common.Backend.Configuration;
using PasswordManagerLocal.Common.Backend.Constants;
using PasswordManagerLocal.Common.Backend.Hosting;
using PasswordManagerLocal.Windows.Backend.Security;
using System.Runtime.Versioning;

namespace PasswordManagerLocal.Windows.Backend;

[SupportedOSPlatform("windows")]
public static class WindowsBackendRuntimeFactory
{
    public static BackendRuntimeComposition Create()
    {
#if PML_WINDOWS_STORE
        // The Agent owns package identity and supplies the same resolved root as
        // the UI/preferences/locks. Never fall back to the legacy vault location.
        throw new InvalidOperationException("The Store backend requires an explicit package-local storage root.");
#else
        var localApplicationData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create);

        if (string.IsNullOrWhiteSpace(localApplicationData))
            throw new InvalidOperationException("The Windows local application-data directory is unavailable.");

        return Create(Path.Combine(localApplicationData, ApplicationFileNames.AppFolderName));
#endif
    }

    public static BackendRuntimeComposition Create(string applicationDataDirectory)
    {
        var storagePaths = new BackendStoragePaths(applicationDataDirectory);
        return BackendRuntimeFactory.Create(
            storagePaths,
            static () => new DpapiKeyProtector(),
            static () => new WindowsLocalDiscoveryNetworkLease());
    }
}
