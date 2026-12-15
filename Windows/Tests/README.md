# Windows.Tests

Windows.Tests is the Windows-only MSTest project. It covers named-pipe IPC, Endpoint RPC, Agent and frontend coordination, and Windows-specific integration. [Common.Tests](../../Common/Tests/README.md) covers shared code and runs on Ubuntu CI.

## Where to look

| Location | Responsibility |
| --- | --- |
| [Agent](Agent/) | Agent hosting, runtime ownership, background sync, preferences, and localization. |
| [Architecture](Architecture/) | Windows runtime dependencies, firewall tooling, and Agent localization checks. |
| [EndpointRpc](EndpointRpc/) | Client and server behavior, in-memory round trips, payloads, and security. |
| [Frontend](Frontend/) | Activation, shell and process lifecycle, Agent clients, and [headless UI refresh](Frontend/Refresh/). |
| [IPC](IPC/) | Control operations, authorization, protocol encoding, connections, and transport. |
| [Integration](Integration/) | Named-pipe round trips and separate-process ownership tests. |
| [Platform](Platform/) | Windows firewall configuration, process locks and instance names, and local-data removal. |
| [Fakes](Fakes/) | Test doubles grouped by subsystem. |
| [TestInfrastructure](TestInfrastructure/) | Fixtures, assertions, the child-process client, and shared source links used by the UI and architecture tests. |

## Running tests

Run from the repository root on Windows.

```powershell
dotnet test .\Windows\Tests\PasswordManagerLocal.Windows.Tests.csproj
```

The project builds the [process test host](../Tests.Host/README.md) and copies it into `TestHosts/ProcessLockHost` under the test output. The host is launched by process-ownership tests. Existing fully qualified test names still work in test filters. IPC tests retain method-level parallelism where enabled, and tests from the former Endpoint RPC suite continue to run serially.

## Adding tests

- Put new tests and single-suite fixtures with the behavior they exercise. Use `Fakes` for reusable doubles and `TestInfrastructure` for shared fixtures, assertions, and test runners.
- Keep at least two direct project entries in each folder. Files and subfolders both count.
- Give each C# type its own file with a matching name, including fixtures extracted from test classes. Keep the existing test class namespaces so fully qualified filters still work.
- Use two empty lines between adjacent methods and four between an adjacent constructor and method. The [source architecture tests](../../Common/Tests/Architecture/CommonSourceArchitectureTests.cs) check the layout, filenames, and spacing.
