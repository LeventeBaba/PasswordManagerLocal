# Common.Tests

Common.Tests is the platform-independent MSTest project. It covers shared backend and frontend behavior, Android runtime coordination, and Windows packaging tools that can be tested without launching a platform app. The repository's Ubuntu CI runs this project. The [Windows.Tests project](../../Windows/Tests/README.md) covers Windows IPC, Endpoint RPC, and platform integrations.

## Where to look

| Location | Responsibility |
| --- | --- |
| [Architecture](Architecture/) | Dependency, source layout, platform boundary, and configuration guards. |
| [Backend](Backend/) | Vault and account services, encrypted storage and migration, peer synchronization, recovery, and backend lifetime. |
| [Frontend](Frontend/) | View models, UI services, help, settings, localization, and presentation. |
| [Android/Runtime](Android/Runtime/) | Service ownership, attachment authority, background restoration, database reset, and change delivery. |
| [Preferences](Preferences/) | Application preference defaults and file storage. |
| [Packaging](Packaging/) | Windows staging, collision analysis, and package layout validation. |
| [Fakes](Fakes/) | Reusable test doubles grouped by subsystem. Synchronization doubles have separate folders for control, delivery, recovery, runtime, snapshots, and state. |
| [TestInfrastructure](TestInfrastructure/) | Shared fixtures, assertions, test runners, and storage and synchronization helpers. |

## Adding tests

- Put tests with the behavior they exercise. Keep a fixture beside its tests when it has a single owner and use `TestInfrastructure` for fixtures shared across suites.
- Put shared fakes in their owning subsystem under `Fakes`. Keep at least two project files in each folder, counting the files in its subfolders.
- Give each top-level test and helper type a matching filename. Keep test class namespaces stable when moving files so existing fully qualified test filters still work.
- Keep an embedded fixture's project path aligned with its file location. For migration fixtures, retain the logical resource name used by the reader.

Run the common suite from the repository root.

```powershell
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj
```

See the [developer documentation index](../../Docs/INDEX.md) and [multi-device sync testing guide](../../Docs/Testing/MULTI_DEVICE_SYNC_STRESS.md).
