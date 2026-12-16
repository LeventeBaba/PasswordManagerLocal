# Windows.Frontend

Windows.Frontend is the Windows entry point for the shared Avalonia UI. [Program.cs](Program.cs) handles Windows startup and single-instance activation, starts or connects to the Agent, and builds the UI session with Windows platform services. Application screens, view models, and shared UI behavior live in [Common.Frontend](../../Common/Frontend/README.md).

## Where to look

| Location | Responsibility |
| --- | --- |
| [Abstractions](Abstractions/) | Contracts for window activation, Agent connections and process launching, and firewall policy access. |
| [Activation](Activation/) | Avalonia window activation and shutdown bridges, UI dispatcher, and the activation IPC listener. |
| [AgentConnection](AgentConnection/) | Agent launch, control pipe registration, connection lifecycle, and change notification delivery. |
| [Firewall](Firewall/) | Live firewall checks, the scoped desktop setup entry point, Store-managed rule checks, and native policy access. |
| [Installation](Installation/) | Interactive uninstall and lock-checked local data removal. |
| [Lifecycle](Lifecycle/) | Frontend shutdown and process exit coordination. |
| [Platform](Platform/) | Windows clipboard access and startup error dialogs. |
| [Settings](Settings/) | Agent-backed background sync settings and preference reload notifications. |
| [SingleInstance](SingleInstance/) | Primary UI instance ownership and activation of an existing instance. |
| [app.manifest](app.manifest) | The Windows executable manifest. |

## Adding code

- Put interfaces in `Abstractions` and keep each implementation with the area it serves.
- Keep at least two project files in each source folder. Give each C# type a file with the same name.
- Use two empty lines between adjacent methods and four between an adjacent constructor and method. The [source architecture tests](../../Common/Tests/Architecture/CommonSourceArchitectureTests.cs) check the layout, filenames, and spacing.

## Testing and publishing

The [Windows test suite](../Tests/README.md) covers activation, shutdown, Agent connectivity, firewall policy, and process ownership. The managed frontend connects to the separate [Windows Agent](../Agent/README.md) over named pipes. Native AOT and Store builds use one executable with separate UI and Agent process roles. [Windows packaging](../Packaging/README.md) · [Microsoft Store publishing](../MicrosoftStore/README.md)
