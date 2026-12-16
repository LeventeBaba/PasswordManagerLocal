# Common.Frontend

Common.Frontend provides the shared Avalonia UI for Windows and Android. It owns the app shell, view models, UI session lifetime, language and theme selection, and frontend services. It calls backend operations through the platform clients and the contracts in [Common.Core](../Core/README.md).

[App.cs](App.cs) initializes the shared application and resources. [FrontendApplicationContext.cs](FrontendApplicationContext.cs) supplies the platform clients and settings for a UI session. [FrontendUiSession.cs](FrontendUiSession.cs) manages presentation startup, backend connection, and session cleanup.

## Where to look

| Location | Responsibility |
| --- | --- |
| [Abstractions](Abstractions/) | Frontend interfaces for platform adapters, refresh, preferences, localization, theming, and sessions. |
| [Services](Services/) | Session lifecycle, scheduling, platform bridges, QR codes, firewall configuration, data refresh, and preference workflows. |
| [Information](Information/) | About and release information, offline help and search, information navigation, privacy, and third-party notices. |
| [Localization](Localization/) and [Theming](Theming/) | Load and validate language and theme resources and apply changes to the current UI session. |
| [Security](Security/) | Password generation, password strength, and transformations used by the UI. |
| [ViewModels](ViewModels/) | Shell, auth, settings, and information view models. [Pages](ViewModels/Pages/) groups password, profile, and device state and pane transitions by feature. |
| [Views](Views/) | Avalonia markup and handwritten companions, controls, behaviors, and styles. |
| [Assets](Assets/) | Bundled localized content, theme dictionaries, shared styles, and icon geometry. |

## Adding code

- Put commands and presentation state in the owning view model. Keep each view's AXAML and its matching C# companion together, and update `x:Class`, `x:DataType`, and CLR namespace aliases when moving bound types.
- Put shared frontend behavior in the owning service group and frontend interfaces under `Abstractions`. Keep OS-specific implementations in the Windows or Android host project.
- Give each handwritten class, interface, record, struct, enum, or named delegate its own matching filename. Use `ViewName.cs` for a handwritten AXAML companion and keep type-free imports in `GlobalUsings.Contracts.cs`.
- Group files by responsibility and keep at least two project files per source folder. Use two empty lines between adjacent methods and four between an adjacent ordinary constructor and method. Prefer English for new source comments.
- Keep resource keys and embedded resource names aligned with their loaders. Verify compiled bindings, resource loading, and both platform startup paths after moving UI code.

See the [application architecture](../../Docs/Architecture/APPLICATION.md), [Common.Tests project guide](../Tests/README.md), and [developer documentation index](../../Docs/INDEX.md).
