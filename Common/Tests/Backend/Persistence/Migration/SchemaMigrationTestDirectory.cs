using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PasswordManagerLocal.Common.Backend.Persistence;
using PasswordManagerLocal.Common.Backend.Security;
using PasswordManagerLocal.Common.Tests.TestInfrastructure;

namespace PasswordManagerLocal.Common.Tests.Backend.Persistence.Migration;

internal sealed class SchemaMigrationTestDirectory : IDisposable
{
    private readonly DirectoryInfo _directory =
        Directory.CreateTempSubdirectory("PasswordManagerLocal.SchemaMigrationTests-");

    public string Path => _directory.FullName;

    public void Dispose() => _directory.Delete(recursive: true);
}
