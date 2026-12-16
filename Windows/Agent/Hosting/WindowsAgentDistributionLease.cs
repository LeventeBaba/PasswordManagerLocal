using System.Security.Cryptography;
using System.Text;

namespace PasswordManagerLocal.Windows.Agent.Hosting;

/// <summary>Prevents the updated Store and MSI channels from running two network Agents for one Windows user.</summary>
public sealed class WindowsAgentDistributionLease : IDisposable
{
    private readonly Mutex _mutex;
    private bool _isOwner;
    private int _disposed;

    private WindowsAgentDistributionLease(Mutex mutex) => _mutex = mutex;




    public static WindowsAgentDistributionLease Acquire()
    {
        var sid = new WindowsUserIdentityProvider().GetStableUserIdentifier();
        var suffix = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sid)))[..32];
        var lease = new WindowsAgentDistributionLease(new Mutex(false, @"Global\PasswordManagerLocal.AgentDistribution." + suffix));
        try
        {
            try { lease._isOwner = lease._mutex.WaitOne(0); }
            catch (AbandonedMutexException) { lease._isOwner = true; }
            if (!lease._isOwner)
                throw new WindowsAgentDistributionConflictException();

            if (WindowsPackageContext.IsStoreBuild)
            {
                // Older MSI releases do not participate in the distribution mutex.
                // Probe their existing lock read-only; never open or migrate a vault.
                var legacyRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PasswordManagerLocal");
                var legacyNames = new WindowsInstanceNameProvider("PasswordManagerLocal", legacyRoot,
                    new WindowsUserIdentityProvider(), usePackageIdentity: false).GetNames();
                if (new FileProcessInstanceLockProbe(legacyNames.AgentLockFilePath).Probe() != ProcessInstanceLockProbeResult.Free)
                    throw new WindowsAgentDistributionConflictException();
            }
            return lease;
        }
        catch { lease.Dispose(); throw; }
    }


    public void Dispose()
    {
        // Acquired and disposed by the Agent's synchronous STA composition root.
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;
        try
        {
            if (_isOwner)
            {
                _mutex.ReleaseMutex();
                _isOwner = false;
            }
        }
        finally
        {
            _mutex.Dispose();
            GC.SuppressFinalize(this);
        }
    }
}
