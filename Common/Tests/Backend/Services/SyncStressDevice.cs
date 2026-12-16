using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Security.Cryptography;
using System.Text;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

public sealed class SyncStressDevice(ProductionSyncTestHost host)
{
    public ProductionSyncTestHost Host { get; set; } = host;
    public Guid Token { get; set; }
}
