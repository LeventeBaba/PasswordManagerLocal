namespace PasswordManagerLocal.Windows.Ipc.Coordination.UserContext;

public sealed class WindowsApplicationDataPathProvider
{
    private readonly string _applicationFolderName;

    public WindowsApplicationDataPathProvider(string applicationFolderName = "PasswordManagerLocal")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationFolderName);
        _applicationFolderName = applicationFolderName;
    }




    public string GetApplicationDataDirectory()
    {
#if PML_WINDOWS_STORE
        WindowsPackageContext.EnsurePackageIdentity();
        // LocalFolder participates in Windows app-data cloud backup. Vault and
        // device identity must stay on this installation, so use LocalCacheFolder.
        var packageData = global::Windows.Storage.ApplicationData.Current.LocalCacheFolder.Path;
        if (string.IsNullOrWhiteSpace(packageData) || !Path.IsPathFullyQualified(packageData))
            throw new InvalidOperationException("The package-local application-data directory is unavailable.");
        return Directory.CreateDirectory(Path.Combine(packageData, _applicationFolderName)).FullName;
#else
        var localApplicationData = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData,
            Environment.SpecialFolderOption.Create);
        if (string.IsNullOrWhiteSpace(localApplicationData))
            throw new InvalidOperationException("The Windows local application-data directory is unavailable.");

        return Directory.CreateDirectory(
            Path.Combine(localApplicationData, _applicationFolderName)).FullName;
#endif
    }
}
