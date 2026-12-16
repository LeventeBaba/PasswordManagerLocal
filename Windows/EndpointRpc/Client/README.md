# Windows.EndpointRpc.Client

Windows.EndpointRpc.Client takes shared endpoint calls from the Windows frontend to the Agent over named pipes. [WindowsNamedPipeFrontendBackendClient.cs](Lifecycle/WindowsNamedPipeFrontendBackendClient.cs) manages the backend connection. [NamedPipeEndpointsProxy.cs](Invocation/NamedPipeEndpointsProxy.cs) implements the shared `IEndpoints` contract and maps endpoint calls to RPC requests and responses.

## Where to look

| Location | Responsibility |
| --- | --- |
| [Abstractions](Abstractions/) | Agent connection, client connector, transport, and intentional shutdown contracts. |
| [Invocation](Invocation/) | Typed endpoint proxy, request admission, client options, response mapping, and retrieval of large results. |
| [Lifecycle](Lifecycle/) | Agent health checks, connection and recovery state, observer tasks, and shutdown coordination. |
| [Transport](Transport/) | Named-pipe connection and handshake, request transmission, and translation of IPC errors. |
| [Exceptions](Exceptions/) | Disconnection, transport and remote failures, partial commits, and unknown operation outcomes. |

## Adding code

- Put interfaces in `Abstractions` and implementation files with the responsibility they serve. Use `PasswordManagerLocal.Windows.EndpointRpc.Client` as the root namespace and append the source folder name.
- Give each C# type a file with the same name. Keep at least two project files in each source folder.
- Use two empty lines between adjacent methods and four between an adjacent constructor and method. The [source architecture tests](../../../Common/Tests/Architecture/CommonSourceArchitectureTests.cs) check the layout, filenames, and spacing.
- Put shared operation metadata and payloads in [Endpoint RPC Contracts](../Contracts/). Put Windows pipe framing and connection primitives in [Windows.IPC](../../IPC/README.md).

The [Windows test suite](../../Tests/README.md) covers client admission, proxy mapping, transport failures, and recovery. The [Windows runtime architecture](../../../Docs/Architecture/APPLICATION.md#windows-runtime) describes the Agent and frontend boundary.
