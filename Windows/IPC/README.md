# Windows.IPC

Windows.IPC contains the Windows named-pipe transport and control protocol shared by the frontend and Agent. It handles process coordination, connection lifetime, status queries, UI activation, and frontend change notifications. [Windows.EndpointRpc](../EndpointRpc/) supplies the endpoint calls that use this transport.

## Where to look

| Location | Responsibility |
| --- | --- |
| [Abstractions](Abstractions/) | Interfaces for coordination, connection lifetime, transport, and server handling. |
| [Authorization](Authorization/) | Authorization decisions for control operations and UI activation. |
| [Client](Client/) | IPC client, control requests, UI activation client, and request tracking. |
| [Constants](Constants/) | Protocol, serialization, transport, launch, and coordination constants. |
| [Contracts](Contracts/) | Request and response envelopes, handshake and status models, error data, and [contract validation](Contracts/WindowsIpcContractValidator.cs). |
| [Coordination](Coordination/) | Instance names, process locks, user identity, and application data paths. |
| [Lifecycle](Lifecycle/) | Connection state, UI registration, and lifecycle notifications. |
| [Protocol](Protocol/) | Operation identifiers, capabilities, framing, and protocol errors. |
| [Serialization](Serialization/) | Frame payload encoding and decoding, JSON metadata, and serialization errors. |
| [Server](Server/) | Hosting, request dispatch, handlers, and per-connection sessions. |
| [Transport](Transport/) | Named-pipe endpoints, frame connections, and the change notification queue. |

## Adding code

- Put an interface under its owning group in `Abstractions`. Keep IPC-specific contract types under `Contracts` and platform-neutral application contracts in [Common.Core](../../Common/Core/README.md).
- Give each handwritten class, interface, record, struct, enum, or named delegate its own matching filename. `IpcOrganization.GlobalUsings.cs` holds shared imports. Use `PasswordManagerLocal.Windows.IPC` as the root namespace and append the source folder path. Keep at least two project files in each source folder.
- Use two empty lines between adjacent methods and four between an adjacent ordinary constructor and method. The [shared source architecture tests](../../Common/Tests/Architecture/CommonSourceArchitectureTests.cs) check the layout and spacing.
- Review existing operation identifiers, frame limits, and serialized fields when changing a control request. Keep its handler and [Windows IPC tests](../Tests/IPC/) aligned with the contract.

See the [application architecture](../../Docs/Architecture/APPLICATION.md#ipc-and-commit-outcomes) and [developer documentation index](../../Docs/INDEX.md).
