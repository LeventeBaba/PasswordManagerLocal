# Android.Frontend

Android.Frontend is the Android app entry point. It hosts the shared Avalonia UI, attaches each activity to the private Android service, and provides Android-specific UI and service integration. [Android.Runtime](../Runtime/README.md) coordinates the backend and attachment lifetimes behind that service.

## Where to look

| Location | Responsibility |
| --- | --- |
| [PasswordManagerLocalApplication.cs](PasswordManagerLocalApplication.cs) and [MainActivity.cs](MainActivity.cs) | Set up the Avalonia app and create and dispose the UI session for each activity. |
| [Runtime](Runtime/) | Android service, binder, activity attachment, frontend clients, foreground notifications, and device-unlock checks. Start with [PasswordManagerBackgroundService.cs](Runtime/PasswordManagerBackgroundService.cs). |
| [Background](Background/) | Receivers for restoring eligible background sync and resuming work after device unlock. |
| [Properties](Properties/) | Android manifest, permissions, service and receiver declarations, and backup policy references. |
| [Resources](Resources/) | Drawables, styles, colors, and app XML configuration. |
| [AndroidClipboardWriter.cs](AndroidClipboardWriter.cs), [AndroidQrCodeCameraScanner.cs](AndroidQrCodeCameraScanner.cs), and [EnrollmentQrScannerActivity.cs](EnrollmentQrScannerActivity.cs) | Android clipboard and enrollment QR scanning integration. |

## Adding code

Put shared UI behavior in [Common.Frontend](../../Common/Frontend/) and Android activity, service, or OS integrations here. Route backend operations through the service attachment so each UI session uses the current backend authority. Give each handwritten type its own matching file. Put interfaces under `Abstractions`. Keep at least two files in a source folder. The manifest in `Properties` and the Android `Resources` hierarchy follow Android's layout conventions and can contain single-file folders. Prefer English for new comments. Use two empty lines between adjacent methods and four between an adjacent constructor and method.

See the [application architecture](../../Docs/Architecture/APPLICATION.md#android-runtime) and [Android release signing](../../Docs/RELEASE_SIGNING.md).
