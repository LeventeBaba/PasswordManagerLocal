namespace PasswordManagerLocal.Windows.Tests.EndpointRpc.Client;

internal sealed record EndpointProxyInvocation(string MethodName, Func<Task> Invoke);
