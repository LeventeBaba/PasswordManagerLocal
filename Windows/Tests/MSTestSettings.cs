using Microsoft.VisualStudio.TestTools.UnitTesting;

[assembly: Parallelize(Scope = ExecutionScope.MethodLevel)]

namespace PasswordManagerLocal.Windows.Tests;

internal static class MSTestSettings
{
}
