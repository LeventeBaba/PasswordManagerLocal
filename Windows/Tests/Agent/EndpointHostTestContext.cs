using PasswordManagerLocal.Windows.Agent.Endpoint;
using PasswordManagerLocal.Windows.Tests.Fakes.Agent;
using PasswordManagerLocal.Windows.Tests.Fakes.IPC;

namespace PasswordManagerLocal.Windows.Tests.Agent;

internal sealed record EndpointHostTestContext(
    WindowsAgentEndpointHost Host,
    AgentInteractiveEndpointAdapter Adapter,
    FakeEndpointRpcServerSessionFactory SessionFactory,
    FakeWindowsIpcServerHost ServerHost);
