# Common.Core

Common.Core defines the platform-neutral contracts shared by the frontend, backend, and Windows and Android adapters. It also owns application preference storage so the frontend and Windows Agent can read the same settings. It targets .NET 10 using the standard library.

## Where to look

Start with the kind of contract you need. Feature subfolders group related files within that category.

| Folder | Responsibility |
| --- | --- |
| [Abstractions](Abstractions/) | Interfaces for background sync settings, endpoints and operation outcomes, notifications, runtime clients, and application preference storage. |
| [Requests](Requests/) | Endpoint inputs, grouped by accounts, authentication, colors, passwords, and tags. The standalone enrollment request is at the folder root. |
| [Responses](Responses/) | Endpoint outputs, grouped by devices, enrollment, and vault. Session status, profile, and self-diagnostics responses are at the folder root. |
| [Exceptions](Exceptions/) | Shared contract exceptions. Use the database, devices, colors, passwords, and tags subfolders for their respective failures. |
| [Models](Models/) | Shared state, settings, event data, and classification values. |
| [Preferences](Preferences/) | File-backed application preferences, defaults, JSON serialization, locking, and diagnostics. |
| [Constants](Constants/) | Shared application identity, filenames, limits, and synchronization port defaults. |
| [Validation](Validation/) | Common request validation rules, patterns, and registration error keys. |

[EndpointContractsJsonContext.cs](EndpointContractsJsonContext.cs) provides shared endpoint JSON metadata across features.

## Shared models

| Folder | Responsibility |
| --- | --- |
| [BackgroundSync](Models/BackgroundSync/) | Background synchronization settings, client state, and change outcomes. |
| [Devices](Models/Devices/) | Device type and peer compatibility values. |
| [Enrollment](Models/Enrollment/) | Device enrollment status and error codes. |
| [Notifications](Models/Notifications/) | Frontend invalidation metadata, scopes, stream events, and subscription watermarks. |
| [Preferences](Models/Preferences/) | Shared preference data, language identifiers, and theme identifiers. |
| [Runtime](Models/Runtime/) | Backend lifetime, startup state, reset, and runtime failure classification. The classification extensions live alongside their enum. |
| [Security](Models/Security/) | Authentication session invalidation and platform key-protection failure reasons. |

The shared [EndpointFailureKind](Models/EndpointFailureKind.cs) enum lives directly under `Models`.

## Application preferences

The shared preference model and its language and theme identifiers are in [Models/Preferences](Models/Preferences/). The store, file-system, and diagnostics interfaces are in [Abstractions/Preferences](Abstractions/Preferences/). The implementations in [Preferences](Preferences/) read and write `config.json` for presentation settings. Background sync settings and vault storage are owned by Common.Backend.

## Adding a contract

- Add application operations to [IEndpoints](Abstractions/Endpoints/IEndpoints.cs). Put inputs under `Requests`, outputs under `Responses`, and exception types under `Exceptions`. Use a feature subfolder when it has at least two related files. Register shared JSON metadata where consumers need it. Keep Windows transport envelopes and operation IDs with the Windows Endpoint RPC project.
- Put interfaces under the owning group in `Abstractions`. Keep shared lifecycle state in `Models/Runtime` and invalidation data in `Models/Notifications`. Preserve the existing attachment, scope, and reconciliation semantics when evolving notifications.
- Keep one handwritten C# type or named delegate per matching filename, with a namespace that follows the folder path. Use folders with clear ownership and at least two substantive project files. Use two empty lines between methods and four between an adjacent ordinary constructor and method. Preserve existing comments and prefer English for new ones.
- Treat endpoint signatures, JSON keys, enum values, optional values, and validation error keys as compatibility requirements. For a namespace change, update consumers together and verify the corresponding architecture and serialization tests.

See the [application architecture](../../Docs/Architecture/APPLICATION.md), [synchronization architecture](../../Docs/Architecture/SYNCHRONIZATION.md), and [developer documentation index](../../Docs/INDEX.md).
