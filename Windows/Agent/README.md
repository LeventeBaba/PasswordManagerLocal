# Windows.Agent

Windows.Agent owns the shared backend runtime on Windows, including the vault, peer synchronization, and endpoint hosting. The frontend connects over named pipes through [Windows.IPC](../IPC/README.md) and Endpoint RPC. [Program.cs](Program.cs) is the composition root. It opens the Agent's instance and distribution locks, resolves application data paths, and wires the backend, IPC listeners, and native tray shell.

## Where to look

| Location | Responsibility |
| --- | --- |
| [Abstractions](Abstractions/) | Agent interfaces grouped by feature, with individual contracts kept at the Abstractions root. |
| [Backend](Backend/) | Windows runtime composition, DPAPI key protection, local discovery integration, and interactive and background backend ownership. |
| [Background](Background/) | Background synchronization settings, leases, and Windows sign-in registration for desktop and Store builds. |
| [DatabaseReset](DatabaseReset/) | Coordinates database reset, stops the runtime, and returns the outcome through IPC. |
| [Endpoint](Endpoint/) | Endpoint RPC hosting, admission, and binding to the active interactive backend session. |
| [Hosting](Hosting/) | Agent startup and shutdown, distribution ownership, admission gates, and control request handlers. |
| [Hosting/Reporting](Hosting/Reporting/) | Agent and backend status responses and the backend change stream for the registered UI. |
| [Lifecycle](Lifecycle/) | Serializes transitions that acquire, release, or reset backend ownership. |
| [Localization](Localization/) | English and Hungarian Agent resources, parsing, and embedded resource loading. |
| [Native](Native/) | Win32 message loop, window and tray interop, and dispatch onto the shell thread. |
| [Preferences](Preferences/) | Reads preferences and reloads the Agent language after frontend changes. |
| [Tray](Tray/) | Notification area icon, localized menu, and tray actions. |
| [Ui](Ui/) | Starts and activates the Windows frontend and coordinates closing it. |

## Adding code

- Put shared vault and sync behavior in [Common.Backend](../../Common/Backend/README.md). Keep Windows runtime wiring, process ownership, and OS adapters in the Agent.
- Put interfaces under Abstractions and match their namespaces to their folders. Give each C# type, including native structs and delegates, a file with the same name. Keep at least two direct project entries in each folder, counting both files and subfolders.
- Use two empty lines between adjacent methods and four between an adjacent constructor and method. The [source architecture tests](../../Common/Tests/Architecture/CommonSourceArchitectureTests.cs) check the layout, filenames, and spacing.
- Keep localization resources in `Localization` and their embedded names aligned with [EmbeddedAgentLocalizationResourceLoader.cs](Localization/EmbeddedAgentLocalizationResourceLoader.cs).

## Testing and publishing

Run the [Windows test suite](../Tests/README.md) for backend ownership, endpoint admission, background sync, tray behavior, and process integration. Managed and ReadyToRun builds ship a separate Agent executable. Native AOT and Store builds use one executable with separate UI and Agent process roles. [Windows packaging](../Packaging/README.md) · [Microsoft Store publishing](../MicrosoftStore/README.md)
