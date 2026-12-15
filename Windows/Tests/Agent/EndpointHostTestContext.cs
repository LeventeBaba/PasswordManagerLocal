using PasswordManagerLocal.Windows.Agent.Endpoint;
using PasswordManagerLocal.Windows.Tests.IPC.Infrastructure;

namespace PasswordManagerLocal.Windows.Tests.IPC.Agent;

internal sealed record EndpointHostTestContext(
    WindowsAgentEndpointHost Host,
    AgentInteractiveEndpointAdapter Adapter,
    FakeEndpointRpcServerSessionFactory SessionFactory,
    FakeWindowsIpcServerHost ServerHost);
