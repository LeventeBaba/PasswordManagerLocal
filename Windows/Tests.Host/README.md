# Windows.Tests.Host

Windows.Tests.Host is the console executable that [Windows.Tests](../Tests/README.md) launches to exercise Windows process locks across real process boundaries. The test project builds it and copies the executable and its dependencies to `TestHosts/ProcessLockHost` in the test output.

## Where to look

| File | Responsibility |
| --- | --- |
| [Program.cs](Program.cs) | Starts the child process in normal lock mode or simulated disposal-failure mode and reports lock ownership over standard output. |
| [RetainingThrowingLockFileOpener.cs](RetainingThrowingLockFileOpener.cs) | Opens an exclusive lock file and wraps the file stream for disposal-failure scenarios. |
| [RetainingThrowingStream.cs](RetainingThrowingStream.cs) | Simulates failure during disposal while retaining the lock handle until the child exits. |

## How tests use the host

[WindowsProcessOwnershipIntegrationTests.cs](../Tests/Integration/WindowsProcessOwnershipIntegrationTests.cs) uses [ProcessTestHostClient.cs](../Tests/TestInfrastructure/ProcessTestHostClient.cs) to launch the executable with a mode and an absolute lock-file path. Both modes report `READY` or `NOT_OWNER`. In `hold-lock` mode, sending `exit` releases ownership through normal process shutdown. In `failed-dispose-lock` mode, sending `dispose` returns `DISPOSE_FAILED` while the process still owns the handle. The tests check that another process can acquire the lock after the child exits.

## Adding test host code

- Keep the command and output protocol aligned with the test client and process-ownership tests.
- Give each C# type its own matching file. Keep at least two direct project entries in each folder, counting both files and subfolders.
- Use two empty lines between adjacent methods and four between an adjacent constructor and method. The [source architecture tests](../../Common/Tests/Architecture/CommonSourceArchitectureTests.cs) check both Windows test projects.
