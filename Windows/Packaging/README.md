# Windows.Packaging

Windows.Packaging is the developer console tool used by the Windows publisher to inspect staged output, merge the managed Frontend and Agent product, and write file and size reports. Start with [ProgramEntry.cs](ProgramEntry.cs) for the publisher's command entry point.

## Where to look

| Location | Responsibility |
| --- | --- |
| [Analysis](Analysis/) | Baseline size analysis and staged file collision analysis. |
| [Manifests](Manifests/) | Dependency manifest asset inventory and staged DLL pruning. |
| [Merging](Merging/) | Deterministic directory merge, shared-file deduplication, and merge results. |
| [Product](Product/) | Packaging options, packaging orchestration, and validation of staged and final product layouts. |
| [Reporting](Reporting/) | File classification, JSON and text reports, and report refresh after signing. |
| [SharedRuntimeTrimming.targets](SharedRuntimeTrimming.targets) | Trimming settings imported by the Windows Frontend and Agent projects. |

## Adding code

- Put new code with the packaging step that owns it. Keep the command names and arguments in sync with the [Windows publisher](../../Tools/Windows/PublishWindowsProduct.ps1) and the [packaging tests](../../Common/Tests/Packaging/).
- Give each handwritten class, interface, record, struct, enum, or named delegate a matching filename. Keep at least two project files in each source folder.
- Use two empty lines between adjacent methods and four between an adjacent ordinary constructor and method. The [shared source architecture tests](../../Common/Tests/Architecture/CommonSourceArchitectureTests.cs) check the layout and spacing.

## Build prerequisites

| Tool | Use |
| --- | --- |
| .NET SDK accepted by [global.json](../../global.json) | The projects target .NET 10. The `major` roll-forward setting permits newer installed SDKs when required |
| Inkscape 1.4 or newer | SVG-to-ICO rendering |
| WiX SDK/extensions pinned in the project | MSI build and UI integration |
| Visual Studio C++ build tools and Windows SDK | Native AOT publishing |

[GenerateWindowsIcon.ps1](../../Tools/Windows/GenerateWindowsIcon.ps1) renders [PasswordManagerLocal.svg](../../PasswordManagerLocal.svg) into the shared multi-resolution `artifacts\branding\PasswordManagerLocal.ico`. The frontend, Agent, and MSI consume that output. Inkscape resolves through `PATH`, its standard installation directory, or `PML_INKSCAPE_PATH`. Generation is incremental, serialized, and atomic. It runs before Avalonia resource packaging in ordinary and design-time builds.

Set up [WiX EULA acceptance](../Installer/README.md#wix-setup) under the account that builds the MSI.

## Publish modes and outputs

Commands run from the repository root on Windows x64.

| Command | Output root under `artifacts\publish` | Executable layout |
| --- | --- | --- |
| `publish.cmd -W` | `PasswordManagerLocal.Windows` | Managed UI and Agent executables |
| `publish.cmd -W -ReadyToRun` | `PasswordManagerLocal.Windows-ReadyToRun` | ReadyToRun UI and Agent executables |
| `publish.cmd -W -NativeAOT` | `PasswordManagerLocal.Windows-NativeAot\win-x64` | One executable with separate UI and Agent process roles |

Managed and ReadyToRun builds compile the Windows backend adapters into `PasswordManagerLocal.Windows.Agent.dll`. The Agent still uses the shared `PasswordManagerLocal.Common.Backend.dll`. Native AOT builds link the Agent into the unified executable. See the [Microsoft Store publishing guide](../MicrosoftStore/README.md) for MSIX configuration, outputs, and local test signing.

Each `-W` output root uses this layout.

| Path | Contents |
| --- | --- |
| `product\PasswordManagerLocal` | Verified executable/native-library product layout |
| `PasswordManagerLocal-win-x64.zip` | Product files, `LICENSE.txt`, `NOTICE.txt`, and `THIRD_PARTY_NOTICES.md` |
| `PasswordManagerLocal.msi` | Installer built from the verified product, license, attribution, and integration inputs |
| `reports` | Packaging, installer, and signing diagnostics |

Standalone project publishing is rejected by the build targets. [PublishWindowsProduct.ps1](../../Tools/Windows/PublishWindowsProduct.ps1) stages, verifies, optionally signs, archives, and packages the product. `-SignWindows` enables [Authenticode](../../Docs/RELEASE_SIGNING.md#windows-authenticode); default Windows output is unsigned.

## Native AOT entry points

The unified executable remains beside its native DLLs. No arguments starts the UI. The UI starts the Agent role with `--agent --ui-requested`; sign-in background startup uses `--agent --background`. Roles retain separate process/instance ownership and communicate over IPC. See [Windows runtime](../../Docs/Architecture/APPLICATION.md#windows-runtime).
