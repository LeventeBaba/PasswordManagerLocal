# Android.Backend

Android.Backend adapts the shared backend to Android storage, key protection, and LAN discovery. The Android foreground service uses the runtime factory here to create its backend composition. [Common.Backend](../../Common/Backend/README.md) owns the shared vault, persistence, synchronization, and endpoint implementations.

## Where to look

| File | Responsibility |
| --- | --- |
| [AndroidBackendRuntimeFactory.cs](AndroidBackendRuntimeFactory.cs) | Finds the app-private data directory and supplies the Android adapters to the shared backend factory. |
| [AndroidKeyProtector.cs](AndroidKeyProtector.cs) | Protects installation-bound key material, including the SQLCipher key, through Android Keystore. |
| [AndroidRememberedKeyProtection.cs](AndroidRememberedKeyProtection.cs) | Uses a dedicated Keystore key for Remember Me and authorizes each wrap or unwrap through the foreground [system prompt](AndroidRememberMePrompt.cs). |
| [AndroidLocalDiscoveryNetworkLease.cs](AndroidLocalDiscoveryNetworkLease.cs) | Acquires and releases the Android Wi-Fi multicast lock used during LAN discovery. |
| [GlobalUsings.Contracts.cs](GlobalUsings.Contracts.cs) | Imports shared contracts used by the adapters. |

## Adding code

Keep Android platform adapters here and put shared backend behavior in Common.Backend. Wire adapters through the runtime factory so the Android service remains the backend composition owner. Give each handwritten type its own matching file. Put interfaces under `Abstractions` and group related files when a folder has at least two members. Prefer English for new comments. Use two empty lines between adjacent methods and four between an adjacent constructor and method.

See the [Android frontend guide](../Frontend/README.md), [Android runtime guide](../Runtime/README.md), and [application architecture](../../Docs/Architecture/APPLICATION.md#android-runtime).
