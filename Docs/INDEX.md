# Developer documentation

## Architecture

| Document | Scope |
| --- | --- |
| [Common.Backend project guide](../Common/Backend/README.md) | Backend folder layout and where to add operations, hosted workers, and migrations |
| [Common.Core project guide](../Common/Core/README.md) | Shared endpoints, models, validation, and application preference storage |
| Android project guides for [Backend](../Android/Backend/README.md), [Frontend](../Android/Frontend/README.md), and [Runtime](../Android/Runtime/README.md) | Android adapters, app integration, and runtime folder layout |
| [Common.Tests project guide](../Common/Tests/README.md) | Test suites, shared fakes, fixtures, and source architecture checks |
| Windows test guides for [Windows.Tests](../Windows/Tests/README.md) and [Windows.Tests.Host](../Windows/Tests.Host/README.md) | Windows IPC, Endpoint RPC, and cross-process integration tests |
| [Common.Profiling project guide](../Common/Profiling/README.md) | Backend inventory workloads, synthetic fixtures, and result reporting |
| [Common.Frontend project guide](../Common/Frontend/README.md) | Shared Avalonia UI, view models, and frontend services |
| [Windows.Frontend project guide](../Windows/Frontend/README.md) | Desktop startup, activation, Agent connections, and Windows platform services |
| [Windows.Agent project guide](../Windows/Agent/README.md) | Windows runtime ownership, IPC hosting, background sync, and tray integration |
| [Windows Endpoint RPC client guide](../Windows/EndpointRpc/Client/README.md) | Endpoint invocation, transport, connection lifecycle, and error mapping |
| [Windows Endpoint RPC contracts guide](../Windows/EndpointRpc/Contracts/README.md) | Operation metadata, payloads, message encoding, and validation |
| [Windows Endpoint RPC server guide](../Windows/EndpointRpc/Server/README.md) | Request authorization, dispatch, result transfers, and IPC session wiring |
| [Windows IPC project guide](../Windows/IPC/README.md) | Named-pipe transport, control messages, and Windows process coordination |
| Windows project guides for [Packaging](../Windows/Packaging/README.md), [Installer](../Windows/Installer/README.md), and [Microsoft Store](../Windows/MicrosoftStore/README.md) | Windows product layout, WiX installer, and Store package inputs |
| [Application architecture](Architecture/APPLICATION.md) | Project boundaries, backend ownership, Windows IPC, Android service hosting, persistence, and frontend state |
| [Synchronization](Architecture/SYNCHRONIZATION.md) | Eligibility, runtime supervision, discovery, transport, snapshot relay/merge, and causal tombstone collection |
| [Account and device lifecycle](Architecture/ACCOUNT_LIFECYCLE.md) | Enrollment, removal, key rotation, login projection, account deletion, and authenticated revocation delivery |
| [Integrity and recovery](Architecture/RECOVERY.md) | Canonical checkpoints, fault isolation, automatic reconstruction, and confirmed device-history repair |
| [Storage limits and recovery](Architecture/APPLICATION.md#storage-admission-and-limits) | Logical budgets, SQLite file limits, evidence retention, and schema recovery |
| [Interactive project map](SOLUTION_PROJECT_ARCHITECTURE.html) | Default project-reference graph and platform process boundaries |

## Build and test

The full solution targets .NET 10 and includes Windows and Android projects. [global.json](../global.json) selects SDK 10.0.100 with `major` roll-forward; a newer installed SDK can be selected when the requested SDK range is unavailable. Android builds require compatible Android workloads. [Directory.Packages.props](../Directory.Packages.props) owns NuGet versions; project references omit inline package versions.

Commands below use PowerShell from the repository root on Windows. [Windows prerequisites](../Windows/Packaging/README.md#build-prerequisites) cover icon rendering, packaging, and Native AOT tooling.

```powershell
dotnet restore .\PasswordManagerLocal.sln
dotnet build .\PasswordManagerLocal.sln -c Debug --no-restore
dotnet test .\PasswordManagerLocal.sln -c Debug --no-build --no-restore --filter 'TestCategory!=SyncStress&TestCategory!=SyncStressExtended'
```

[Synchronization testing](Testing/MULTI_DEVICE_SYNC_STRESS.md) documents opt-in multi-device scenarios, focused regression filters, storage measurements, fixture ownership, and physical-device coverage.

[Backend profiling](Testing/PROFILING.md) covers repeatable managed and Windows Native AOT workloads and CPU traces.

## Publishing and maintenance

| Document | Scope |
| --- | --- |
| [Windows publishing](../Windows/Packaging/README.md#publish-modes-and-outputs) and [installer](../Windows/Installer/README.md#installation-and-upgrades) | Managed, ReadyToRun, and Native AOT output, SVG-derived branding, MSI integration, upgrades, uninstall, and diagnostics |
| [Microsoft Store / MSIX](../Windows/MicrosoftStore/README.md) | `publish -M`, package identity and behavior, local test signing, and validation. |
| [Release signing](RELEASE_SIGNING.md) | Android APK/App Bundle signing and optional Windows Authenticode |
| [Third-party notices](THIRD_PARTY_NOTICES.md) | Dependency attribution shipped with the Windows installer |

[PasswordManagerLocal.svg](../PasswordManagerLocal.svg) is the branding source. Windows generates the ICO through [GenerateWindowsIcon.ps1](../Tools/Windows/GenerateWindowsIcon.ps1). Android's [GenerateAdaptiveIcon.xslt](../Tools/Android/GenerateAdaptiveIcon.xslt) uses the SVG's vault group and case colors to generate the adaptive icon shared by the launcher and splash screen. The common frontend generates its About icon through [GenerateAboutIcon.xslt](../Tools/Branding/GenerateAboutIcon.xslt).

Protocol bounds and versions are defined in [SyncConstants](../Common/Backend/Constants/SyncConstants.cs), port defaults in [SyncProtocolDefaults](../Common/Core/Constants/SyncProtocolDefaults.cs), database compatibility in [DatabaseConstants](../Common/Backend/Constants/DatabaseConstants.cs), and tombstone/evidence limits in [TombstoneConstants](../Common/Backend/Constants/TombstoneConstants.cs).

## Privacy documents

- [English privacy policy](Privacy/PrivacyPolicy.en.md)
- [Hungarian privacy policy](Privacy/PrivacyPolicy.hu.md)
- [Published policy and account-deletion pages](Privacy/Public/index.html)
- [Hosted privacy and account-deletion pages](https://leventebaba.github.io/PasswordManagerLocal/) · [English privacy policy](https://leventebaba.github.io/PasswordManagerLocal/privacy-policy.en.html) · [Hungarian privacy policy](https://leventebaba.github.io/PasswordManagerLocal/privacy-policy.hu.html)
