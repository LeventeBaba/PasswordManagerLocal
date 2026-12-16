using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;
using System.Security.Cryptography;
using System.Text;

namespace PasswordManagerLocal.Common.Tests.Backend.Services;

public sealed record SyncStressLogicalState(
    string[] Lines,
    HashSet<Guid> PasswordIds,
    HashSet<string> PasswordNames,
    HashSet<string> TagNames,
    HashSet<string> ColorNames);
