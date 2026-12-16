# Windows.EndpointRpc.Contracts

Windows.EndpointRpc.Contracts is shared by the Windows endpoint client and server. It defines operation IDs, request and response payloads, and the encoding and validation used to carry them over Windows IPC. Start with [EndpointOperationManifest.cs](Metadata/EndpointOperationManifest.cs) for the mapping from operations to payload types and mutation commit models.

## Where to look

| Location | Responsibility |
| --- | --- |
| [Requests](Requests/) | Endpoint request payloads grouped by feature, plus the shared empty request and decoded request envelope. |
| [Responses](Responses/) | Endpoint response payloads grouped by feature, plus the shared empty response, error response, and transport response envelope. |
| [Metadata](Metadata/) | Operation manifest, operation descriptors, and request and response kind discriminators. |
| [Serialization](Serialization/) | JSON source generation, endpoint message encoding, and helpers for copying and clearing sensitive payload data. |
| [Validation](Validation/) | Validation of endpoint payloads and large-result descriptors and chunks. |
| [EndpointOperationId.cs](EndpointOperationId.cs) and [EndpointRpcLimits.cs](EndpointRpcLimits.cs) | Shared operation identifiers and protocol limits. |

## Payloads by feature

| Feature | Request folder | Response folder | Responsibility |
| --- | --- | --- | --- |
| Accounts | [Accounts](Requests/Accounts/) | [Accounts](Responses/Accounts/) | Registration, profiles, username changes, and account deletion. |
| Authentication | [Authentication](Requests/Authentication/) | [Authentication](Responses/Authentication/) | Login, logout, session renewal and status, remembered sessions, and master password changes. |
| Colors | [Colors](Requests/Colors/) | Shared empty response | Adding, updating, deleting, and exporting custom colors. |
| Devices | [Devices](Requests/Devices/) | [Devices](Responses/Devices/) | Device information, enrollment, naming, sync settings, and device disconnection and unblocking. |
| Large transfers | [LargeTransfer](Requests/LargeTransfer/) | [LargeTransfer](Responses/LargeTransfer/) | Large-result descriptors, chunk retrieval, and release. |
| Passwords | [Passwords](Requests/Passwords/) | [Passwords](Responses/Passwords/) | Reading, writing, removing, and exporting saved passwords. |
| Recovery | [Recovery](Requests/Recovery/) | [Recovery](Responses/Recovery/) | Running self-diagnostics and confirming repairs. |
| Tags | [Tags](Requests/Tags/) | Shared empty response | Adding, updating, deleting, and exporting password tags. |

## Adding code

- Put request and response types under `Requests` and `Responses`, using the corresponding `Request` or `Response` suffix. Keep feature-specific payloads together and shared payloads and envelopes at the corresponding root. Match each namespace to its folder path, such as `PasswordManagerLocal.Windows.EndpointRpc.Contracts.Requests.Devices`.
- Give each C# type a file with the same name. Put interfaces under `Abstractions` and keep at least two project files in each source folder.
- Use two empty lines between adjacent methods and four between an adjacent constructor and method. Write comments in English. The [source architecture tests](../../../Common/Tests/Architecture/CommonSourceArchitectureTests.cs) check the layout, filenames, spacing, and common non-English comment markers.
- When changing a payload or adding an operation, review the operation manifest, [JSON context](Serialization/EndpointRpcJsonContext.cs), validators, and the client and server mappings together.

The [Windows test suite](../../Tests/README.md) covers operation parity, serialization, validation, and large-result transfers. See the [Windows runtime architecture](../../../Docs/Architecture/APPLICATION.md#windows-runtime) for the process boundary.
