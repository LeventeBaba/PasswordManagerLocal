# Common.Tests

Common.Tests is the platform-independent MSTest project. It covers shared backend and frontend behavior, Android runtime coordination, and Windows packaging tools that can be tested without launching a platform app. The repository's Ubuntu CI runs this project. The [Windows.Tests project](../../Windows/Tests/README.md) covers Windows IPC, Endpoint RPC, and platform integrations.

## Where to look

| Location | Responsibility |
| --- | --- |
| [Architecture](Architecture/) | Dependency, source layout, platform boundary, and configuration guards. |
| [Backend](Backend/) | Vault and account services, encrypted storage and migration, peer synchronization, recovery, and backend lifetime. |
| [Frontend](Frontend/) | View models, UI services, help, settings, localization, and presentation. |
| [AndroidRuntime](AndroidRuntime/) | Service ownership, attachment authority, background restoration, database reset, and change delivery. |
| [Preferences](Preferences/) | Application preference defaults and file storage. |
| [Packaging](Packaging/) | Windows staging, collision analysis, and package layout validation. |
| [Fakes](Fakes/) | Reusable test doubles grouped by subsystem. Synchronization doubles have separate folders for control, delivery, recovery, runtime, snapshots, and state. |
| [TestInfrastructure](TestInfrastructure/) | Shared fixtures, assertions, test runners, and storage and synchronization helpers. |

## Adding tests

- Put tests with the behavior they exercise. Keep a fixture beside its tests when it has a single owner and use `TestInfrastructure` for fixtures shared across suites.
- Put shared fakes in their owning subsystem under `Fakes`. Keep at least two direct project entries in each folder, counting files and subfolders.
- Give each test and helper type its own file with a matching name. Use namespaces that match the project and source folders.
- Keep an embedded fixture's project path aligned with its file location. For migration fixtures, retain the logical resource name used by the reader.

## Source architecture guards

[CommonSourceArchitectureTests.cs](Architecture/CommonSourceArchitectureTests.cs) runs one solution-wide check per shared rule. It discovers C# sources, project directories, and linked source files in the repository. Shared checks cover matching type names and filenames, folder namespaces, folder size, interface placement, and member spacing. Failures report repository-relative paths.

- Count direct files and subfolders toward the two-entry minimum. Android frontend manifest and resource directories follow Android's required layout.
- Project-specific tests cover backend service, repository, utility, and hosted-worker roles and the request and response conventions of the individual contract projects.
- Prefer English for new source comments.

Run the common suite from the repository root.

```powershell
dotnet test .\Common\Tests\PasswordManagerLocal.Common.Tests.csproj
```

See the [developer documentation index](../../Docs/INDEX.md) and [multi-device sync testing guide](../../Docs/Testing/MULTI_DEVICE_SYNC_STRESS.md).
