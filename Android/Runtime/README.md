# Android.Runtime

Android.Runtime coordinates the shared backend lifecycle for the Android app. It owns the backend composition and its interactive and background leases, manages attachment authority, and reports service readiness. It targets `net10.0`. [Android.Frontend](../Frontend/README.md) supplies the Android service and OS-specific adapters.

## Where to look

| Location | Responsibility |
| --- | --- |
| [Hosting](Hosting/) | [AndroidRuntimeServiceHost.cs](Hosting/AndroidRuntimeServiceHost.cs) owns the composition, leases, and lifecycle transitions. [AndroidRuntimeServiceSnapshot.cs](Hosting/AndroidRuntimeServiceSnapshot.cs) reports runtime state to the service. |
| [Attachments](Attachments/) | The interactive service client, endpoint authorization, change notification subscriptions, and attachment state and cleanup results. |
| [BackgroundSync](BackgroundSync/) | Background restoration policy for boot, package replacement, or service restart, plus background sync operational state and failures. |
| [ForegroundService](ForegroundService/) | Service startup transitions, foreground entry results, and notification state and availability. |
| [Abstractions](Abstractions/) | Interfaces for creating the backend composition, controlling the foreground service, and checking secure-storage availability. |
| Project root | Project definition, package lock, friend assembly declarations, and shared contract imports. |

## Adding code

Keep cross-cutting lifecycle transitions in the host, attachment-specific behavior under `Attachments`, and restoration and foreground concerns with their owning folders. Android framework integration belongs in the Android frontend or backend adapter project. When changing endpoint or notification delivery, preserve the current attachment generation checks. Keep release and cleanup paths aligned with their lease owner.

Give each handwritten type its own matching file and use namespaces that follow the folders. Put interfaces under `Abstractions`, and keep at least two files per source folder. Prefer English for new comments. Use two empty lines between adjacent methods and four between an adjacent constructor and method.

See the [Android backend guide](../Backend/README.md), [application architecture](../../Docs/Architecture/APPLICATION.md#android-runtime), and [Android runtime tests](../../Common/Tests/AndroidRuntime/).
