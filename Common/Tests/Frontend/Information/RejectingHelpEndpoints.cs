using System.Reflection;

namespace PasswordManagerLocal.Common.Tests.Frontend.Information;

public class RejectingHelpEndpoints : DispatchProxy
{
    public int Calls { get; private set; }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        Calls++;
        throw new InvalidOperationException($"Offline help called the backend endpoint {targetMethod?.Name}.");
    }
}
