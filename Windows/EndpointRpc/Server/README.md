# Windows.EndpointRpc.Server

Windows.EndpointRpc.Server receives endpoint requests from the Windows frontend over the Agent's named-pipe connection. It authorizes calls, dispatches validated requests through the Agent's endpoint adapter, and returns endpoint responses. Start with [EndpointRpcServerSessionFactory.cs](Transport/EndpointRpcServerSessionFactory.cs) for the wiring and [EndpointRpcDispatcher.cs](Dispatch/EndpointRpcDispatcher.cs) for the mapping from operation IDs to backend calls.

## Where to look

| Location | Responsibility |
| --- | --- |
| [Abstractions](Abstractions/) | Contracts for endpoint invocation, request admission, UI registration lookup, restart notification, session readiness, and session creation. |
| [Authorization](Authorization/) | Connection authorization and per-operation authorization for the registered UI. |
| [Dispatch](Dispatch/) | Typed endpoint calls, request context, invocation tracking, result creation, and mapping backend failures to RPC errors. |
| [LargeTransfer](LargeTransfer/) | Temporary storage and lifecycle of large results, including chunk reads, release, and capacity limits. |
| [Transport](Transport/) | IPC session composition, endpoint request handling, and session-readiness replies. |

## Adding code

- Put interfaces in `Abstractions` and implementations in the folder responsible for their work. Match the namespace to the folder under `PasswordManagerLocal.Windows.EndpointRpc.Server`.
- Give each C# type a file with the same name and keep at least two files in every source folder. The project root contains the project file and shared using directives.
- Use two empty lines between adjacent methods and four between an adjacent constructor and method. Prefer English for new comments. The [source architecture tests](../../../Common/Tests/Architecture/CommonSourceArchitectureTests.cs) check the layout, filenames, namespaces, and spacing.
- Add shared operation metadata and payloads to [Endpoint RPC Contracts](../Contracts/README.md). Place reusable named-pipe framing and connection primitives in [Windows.IPC](../../IPC/README.md). Agent runtime wiring and the endpoint adapter live in [Windows.Agent](../../Agent/README.md).

The [Windows test suite](../../Tests/README.md) covers authorization, dispatch, failure outcomes, large-result transfers, and named-pipe integration. See the [Windows runtime architecture](../../../Docs/Architecture/APPLICATION.md#windows-runtime) for the process boundary.
