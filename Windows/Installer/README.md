# Windows.Installer

Windows.Installer builds the localized x64 WiX MSI from the verified Windows product produced by the publish workflow. [Windows.Packaging](../Packaging/README.md) provides the managed product staging and validation tools used by that workflow.

## Where to look

| File | Responsibility |
| --- | --- |
| [PasswordManagerLocal.Windows.Installer.wixproj](PasswordManagerLocal.Windows.Installer.wixproj) | WiX project, culture list, bind paths, and installer input checks. |
| [Package.wxs](Package.wxs) | MSI product definition, installed files, upgrade behavior, and custom action wiring. |
| [SetupUi.wxs](SetupUi.wxs), [SetupUi.en-us.wxl](SetupUi.en-us.wxl), and [SetupUi.hu-hu.wxl](SetupUi.hu-hu.wxl) | Installer dialog flow and English and Hungarian UI text. |
| [PrepareWindowsInstallation.js](PrepareWindowsInstallation.js) and [CompleteWindowsInstallation.ps1](CompleteWindowsInstallation.ps1) | Maintenance actions used during installation, upgrades, and removal. |

## Publishing

Use `publish.cmd -W` from the repository root to build the product and prepare the installer inputs. Keep product definitions and their corresponding localization files together when changing the setup flow. See the [Windows prerequisites](../Packaging/README.md#build-prerequisites) and [publish modes and outputs](../Packaging/README.md#publish-modes-and-outputs).

## WiX setup

Accept the WiX EULA under the build account.

```powershell
dotnet build .\Windows\Installer\PasswordManagerLocal.Windows.Installer.wixproj -t:AcceptEula -p:EulaId=wix7
```

[EULA reference](https://docs.firegiant.com/wix/osmf/).

[Directory.Build.props](../../Directory.Build.props) supplies the product version. MSI version validation requires three numeric fields within `255.255.65535`.

## Installation and upgrades

The MSI installs per machine under `%ProgramFiles%\PasswordManagerLocal` by default. First installation accepts a protected custom folder on a fixed NTFS drive. User-writable paths, junctions, and symbolic links are rejected. Vault/preferences remain in the user's Local AppData outside program files.

Setup creates Start menu shortcuts and an optional desktop shortcut selected by default. Interactive setup offers an unchecked launch option for the desktop user. Setup skips launch when a restart is required.

English is the default installer language. The same MSI embeds Hungarian dialogs and shortcut labels independently of the app language. Use the Hungarian transform when installing from PowerShell.

```powershell
msiexec.exe /i ".\PasswordManagerLocal.msi" TRANSFORMS=:1038
```

Managed, ReadyToRun, and Native AOT modes share one installed product. Same/newer-version installation replaces product files in the installed folder. Moving the folder requires uninstall/reinstall while retaining local data. Restart Manager tracks both executable paths. Successful upgrade updates matching sign-in entries and removes app-owned firewall rules for obsolete executable paths.

## Uninstall

| Entry point | Local-data behavior |
| --- | --- |
| Windows Installed apps | Removes product/shortcuts and retains local data |
| Start menu uninstall shortcut | Offers current-user local-data deletion; keeping data is the default |

Post-commit uninstall cleanup removes matching startup entries from loaded user hives and known app-owned firewall rules for the installation. Optional data deletion removes `%LOCALAPPDATA%\PasswordManagerLocal` before MSI uninstall opens. Canceling the later MSI dialog does not restore that data. Active instance locks or links in the data tree block deletion.

## Diagnostics

`reports\installer-build.binlog` records installer compilation. Native AOT also produces `publish.binlog`; signing status is recorded in `windows-signing-report.json`.

```powershell
msiexec.exe /i ".\PasswordManagerLocal.msi" /L*V install.log
msiexec.exe /x ".\PasswordManagerLocal.msi" /L*V uninstall.log
```

For silent first install, `INSTALLFOLDER` selects a protected custom directory and `REMOVE=DesktopShortcut` excludes that shortcut.
