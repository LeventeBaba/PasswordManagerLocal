# Password Manager Local

Password Manager Local is an open-source password manager for Windows and Android. Each installation keeps an encrypted vault on the device and works offline. When synchronization is enabled, enrolled devices exchange encrypted updates directly over the local network, including in the background if configured.

## Downloads and source code

Both store listings distribute **Password Manager Local Demo**. The Demo limits the number of saved passwords, tags, custom colors, local profiles, and linked devices.

<p>
  <a href="https://apps.microsoft.com/store/detail/9PHD2PXVG4GN?cid=DevShareMCLPCS"><img src="https://get.microsoft.com/images/en-us%20dark.svg" height="44" align="middle" alt="Get Password Manager Local Demo from the Microsoft Store"></a>
  <a href="https://play.google.com/store/apps/details?id=com.leventebaba.passwordmanagerlocal.demo"><img src="https://play.google.com/intl/en_us/badges/static/images/badges/en_badge_web_generic.png" height="66" align="middle" alt="Get Password Manager Local Demo on Google Play"></a>
</p>

| Branch | Edition |
| --- | --- |
| [`master`](https://github.com/LeventeBaba/PasswordManagerLocal/tree/master) | Full edition, available to build from public source. |
| [`Demo`](https://github.com/LeventeBaba/PasswordManagerLocal/tree/Demo) | Source for the edition distributed through the Microsoft Store and Google Play. |

## What the app does

- Manage multiple local profiles. Generate passwords, organize entries with tags and custom colors, and find them with search and sorting.
- Link a new device using an enrollment code or QR code from the app. Each enrolled device keeps its own copy of the profile.
- Read bundled help and versioned release notes in English or Hungarian. Find release notes under **Settings → About**.

Profile and vault data live in an encrypted SQLite database. The database key is protected by Windows DPAPI or Android Keystore. Use in-app enrollment to bring a profile to another device while you still have access, and keep your username and master password stored securely. [English privacy policy](https://leventebaba.github.io/PasswordManagerLocal/privacy-policy.en.html) · [Hungarian privacy policy](https://leventebaba.github.io/PasswordManagerLocal/privacy-policy.hu.html)

## Build and test

The solution is written in C# and targets .NET 10, with a shared Avalonia UI. Install the SDK selected in `global.json`. [SDK configuration](global.json)

Run these commands to clone the full edition and run the shared tests on Windows or Linux.

```sh
git clone --branch master https://github.com/LeventeBaba/PasswordManagerLocal.git
cd PasswordManagerLocal
dotnet test Common/Tests/PasswordManagerLocal.Common.Tests.csproj -c Release
```

### Windows development build

Install Inkscape 1.4 or newer for icon generation. Build the Windows frontend and its dependencies from PowerShell. For a runnable ZIP or MSI with the UI and background Agent together, use the publishing command below. [Windows build prerequisites](Windows/Packaging/README.md#build-prerequisites)

```powershell
dotnet build .\Windows\Frontend\PasswordManagerLocal.Windows.Frontend.csproj -c Debug
```

### Android debug APK

Install JDK 21, Android SDK Platform 36 and Build Tools 36.0.0, then restore the .NET Android workload. The commands below use Bash to build an ARM64 debug APK. [Android package workflow](.github/workflows/android-package-check.yml)

```sh
project=Android/Frontend/PasswordManagerLocal.Android.Frontend.csproj
dotnet workload restore "$project"
dotnet build "$project" -c Debug -r android-arm64 -t:SignAndroidPackage \
  -p:AndroidPackageFormats=apk -p:EmbedAssembliesIntoApk=true
```

### Release packages

Run the publisher from the repository root on Windows. Store identity configuration and release signing keys are managed locally outside Git.

| Package | Command | Setup |
| --- | --- | --- |
| Windows x64 ZIP and MSI | `publish.cmd -W` | [Windows publishing](Windows/Packaging/README.md#publish-modes-and-outputs) and [MSI setup](Windows/Installer/README.md) |
| Microsoft Store MSIX for x64 and ARM64 | `publish.cmd -M` | [Microsoft Store packaging](Windows/MicrosoftStore/README.md) |
| Android ARM64 APK | `publish.cmd -A` | [Android APK signing](Docs/RELEASE_SIGNING.md#android-apk-output) |
| Google Play App Bundle | `publish.cmd -G` | [Bundle signing](Docs/RELEASE_SIGNING.md#google-play-app-bundle) |

## Project layout

| Path | Responsibility |
| --- | --- |
| [`Common/Frontend`](Common/Frontend) | Shared Avalonia views, view models, themes, and localization. |
| [`Common/Backend`](Common/Backend) | Vault persistence, account and device lifecycle, encryption, and synchronization. |
| [`Common/Core`](Common/Core) | Shared interfaces and data types, plus local app preference storage. |
| [`Windows`](Windows) | Windows frontend, background Agent, named-pipe communication, and packaging. |
| [`Android`](Android) | Android activity, background service, and platform integration. |
| [`Common/Tests`](Common/Tests) and [`Common/Profiling`](Common/Profiling) | Shared test suite and repeatable backend profiling workloads. |

The developer docs cover the architecture, synchronization, recovery, and multi-device testing. [Developer documentation](Docs/INDEX.md)

## Project history and contact

I started Password Manager Local as part of my university thesis and have continued developing it since graduating.

Created and maintained by **Levente Baba**. For feedback or bug reports, include the app version, platform, and steps to reproduce the issue. Keep passwords, usernames, and pairing codes private. [Email](mailto:leventebaba.dev@gmail.com) · [GitHub profile](https://github.com/LeventeBaba)

## License

Copyright 2026 Levente Baba

Licensed under the Apache License, Version 2.0. [License](LICENSE.txt) · [Project notice](NOTICE.txt) · [Third-party notices](Docs/THIRD_PARTY_NOTICES.md)
