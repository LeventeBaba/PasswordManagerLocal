using System.Security.Cryptography;
using System.Text;

namespace PasswordManagerLocal.Windows.Ipc.Coordination.InstanceNaming;

public sealed class WindowsInstanceNameProvider
{

    private readonly string _applicationIdentifier;
    private readonly string _applicationDataDirectory;
    private readonly IWindowsUserIdentityProvider _userIdentityProvider;
    private readonly bool _usePackageIdentity;

    public WindowsInstanceNameProvider(
        string applicationIdentifier,
        string applicationDataDirectory,
        IWindowsUserIdentityProvider userIdentityProvider,
        bool usePackageIdentity = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationIdentifier);
        ArgumentException.ThrowIfNullOrWhiteSpace(applicationDataDirectory);
        if (!Path.IsPathFullyQualified(applicationDataDirectory))
        {
            throw new ArgumentException(
                "The application data directory must be absolute.",
                nameof(applicationDataDirectory));
        }

        _applicationIdentifier = applicationIdentifier;
        _applicationDataDirectory = Path.GetFullPath(applicationDataDirectory);
        _userIdentityProvider = userIdentityProvider
            ?? throw new ArgumentNullException(nameof(userIdentityProvider));
        _usePackageIdentity = usePackageIdentity;
    }

    public WindowsInstanceNames GetNames(string? pipeApplicationIdentifier = null)
    {
        var userIdentifier = _userIdentityProvider.GetStableUserIdentifier();
        ArgumentException.ThrowIfNullOrWhiteSpace(userIdentifier);

        // The unpackaged editions share vault ownership and use separate pipes.
        // Packaged instances scope both identifiers to their package family.
        var lockSuffix = GetSuffix(ScopeApplicationIdentifier(_applicationIdentifier), userIdentifier);
        var pipeSuffix = pipeApplicationIdentifier is null
            ? lockSuffix
            : GetSuffix(ScopeApplicationIdentifier(pipeApplicationIdentifier), userIdentifier);
        var lockDirectory = Path.Combine(
            _applicationDataDirectory,
            CoordinationConstants.WindowsInstanceNameProviderInstanceLocksDirectoryName);

        return new WindowsInstanceNames(
            Path.Combine(lockDirectory, $"agent.{lockSuffix}.lock"),
            Path.Combine(lockDirectory, $"ui.{lockSuffix}.lock"),
            $"PasswordManagerLocal.Control.{pipeSuffix}",
            $"PasswordManagerLocal.UiActivation.{pipeSuffix}",
            $"PasswordManagerLocal.Endpoints.{pipeSuffix}");
    }

    private string ScopeApplicationIdentifier(string applicationIdentifier) =>
        _usePackageIdentity
            ? WindowsPackageContext.GetApplicationIdentifier(applicationIdentifier)
            : applicationIdentifier;

    private static string GetSuffix(string applicationIdentifier, string userIdentifier)
    {
        var material = Encoding.UTF8.GetBytes($"{applicationIdentifier}\n{userIdentifier}");
        return Convert.ToHexString(SHA256.HashData(material))[..32].ToLowerInvariant();
    }
}
