# Common.Backend

Common.Backend implements the shared password manager backend for Windows and Android. It manages account and vault workflows, encrypted SQLite storage, device enrollment and synchronization, recovery, and the lifetime of backend workers. Platform-neutral request and response types live in [Common.Contracts](../Contracts/).

Start with [Endpoints.cs](Endpoints.cs) for application operations. It implements the shared `IEndpoints` contract and opens an application service scope per operation. [Hosting](Hosting/) binds those calls to the current interactive session. Windows Agent RPC and Android runtime attachment code provide their platform-specific admission and transport.

## Where to look

| Location | Responsibility |
| --- | --- |
| [Abstractions](Abstractions/) | Backend interfaces for hosting, notifications, persistence, repositories, security, services, and sync. Service interfaces are grouped by feature. |
| [Services](Services/) | Account, authentication, device, enrollment, recovery, synchronization, and vault workflows. [Hosted](Services/Hosted/) contains workers and passive ingress owned by the core, interactive session, or sync runtime lifecycle. |
| [Repositories](Repositories/) | Instance-based repository implementations for SQLite reads, writes, and projections. |
| [Persistence](Persistence/) | SQLite provider, unit of work, query and row helpers, account storage, capacity limits, VFS, schema initialization, and versioned migrations. |
| [Models](Models/) | Persisted rows and shared backend data. [Encrypted](Models/Encrypted/) holds the encrypted-model graph and encoded bundle. [Runtime](Models/Runtime/) contains runtime and session data types. |
| [Security](Security/) | Cryptographic operations, key and integrity helpers, and protected database configuration. |
| [Sync](Sync/) | LAN discovery and presence, TCP protocol and framing, enrollment payloads, signed control operations and snapshots, tombstone evidence, and compatibility. |
| [Hosting](Hosting/) | Backend composition, runtime and session lifetime, execution profiles, and guarded endpoint access. |
| [Notifications](Notifications/) | Backend change publication, delivery records, subscription state, and authoritative-refresh markers. |
| [Configuration](Configuration/) | Installation paths, file locking, and background sync settings storage. |
| [Constants](Constants/) | Shared format markers, limits, and policy values. Keep values specific to one query, format reader, or implementation with their owner. |
| [Diagnostics](Diagnostics/) | Bounded development logging. Vault health and repair workflows live in [Services/Recovery](Services/Recovery/). |
| [Exceptions](Exceptions/) | Backend errors and their classification. A subsystem can own errors specific to its storage or protocol. |
| [Internal](Internal/) | Feature-owned implementation details, transient state, validated data, and serialization infrastructure. |
| [Utils](Utils/) | Reusable static utility classes. |

[BackendServiceCollectionExtensions.cs](BackendServiceCollectionExtensions.cs) wires service registrations. [EndpointResponseMapper.cs](EndpointResponseMapper.cs) maps selected vault and profile objects to application responses.

## Adding code

- Give each handwritten class, interface, record, struct, enum, or named delegate a file with the same name. Use a namespace that follows the file’s folder path. Put each interface in its owning group under `Abstractions`.
- Use folders for clear ownership boundaries with at least two source or project asset files. Use the `Service` and `Repository` suffixes in their respective folders and put reusable static helpers with their owning subsystem. In `Utils`, use `Util` for general-purpose helpers and keep descriptive names for specific roles.
- Use two empty lines between adjacent methods and four between an adjacent standalone constructor and method. Keep existing comments and write comments in English.
- Add application operations through `Endpoints.cs` and the shared contract. Follow the platform session adapter and contract parity checks for endpoint changes.
- For a hosted worker, choose the runtime owner first and wire start, stop, and failure cleanup through that owner.

## Database migrations

[DatabaseSchemaMigrator.cs](Persistence/Migrations/DatabaseSchemaMigrator.cs) runs the registered schema upgrades before ordinary repository access. A versioned step implements [IDatabaseSchemaMigration](Abstractions/Persistence/IDatabaseSchemaMigration.cs) and keeps its SQL resource with the step under [Persistence/Migrations](Persistence/Migrations/). Register the step explicitly and review both the supported source versions and the fresh schema in [InitialSchema.sql](Persistence/InitialSchema.sql). Keep the migration script’s physical path and manifest resource name aligned with its reader. Cover fresh creation, upgrades from supported older versions, and interruption recovery before shipping a schema change.

See the [application architecture](../../Docs/Architecture/APPLICATION.md), [synchronization](../../Docs/Architecture/SYNCHRONIZATION.md), [account lifecycle](../../Docs/Architecture/ACCOUNT_LIFECYCLE.md), [recovery](../../Docs/Architecture/RECOVERY.md), and [testing notes](../../Docs/Testing/MULTI_DEVICE_SYNC_STRESS.md).
