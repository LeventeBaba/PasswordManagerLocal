# Microsoft Store publishing (MSIX)

Run from the repository root on Windows x64:

```powershell
.\publish.cmd -M
```

This selects the unified Windows Native AOT product and packages it as an MSIX. It does not create an MSI, require WiX, invoke Authenticode signing, install the app, or submit a release. Windows ZIP/MSI publishing remains available through `-W`.

## Build an MSIX before reserving a Store product

```powershell
.\publish.cmd -M -StoreTest
```

This builds the same Windows x64 Native AOT executable and runs the same MSIX packaging and verification steps using a generated local test identity. It works without a Partner Center listing or a local identity file. Signing is a separate step if you want to install the result.

The main branch writes the package to `artifacts\publish\MicrosoftStoreTest.PasswordManagerLocal\win-x64`. At product version 1.0.0 the package is `PasswordManagerLocal_1.0.0.0_x64.local-test.msix`. The output also includes `msix-staging\AppxManifest.xml` and `reports\store-package-report.json`, with the latter marked `LocalTestUnsigned`. Keep the test package for local use. Use plain `publish -M` with the actual Partner Center identity when preparing a submission.

The test package family is stable for the current product key. Windows shows the packaged app as **Password Manager Local (MSIX Test)** and gives it its own package-local data. Running the app still uses the usual Agent lifecycle and synchronization ports. Exit the other installation from its tray before launching this one.

## Product and Store identity

[StoreProduct.json](../Windows/MicrosoftStore/StoreProduct.json) is committed with the source. It defines a stable `ProductKey`, the Store display name and the package description. The main branch uses `PasswordManagerLocal` and **Password Manager Local**.

The local identity file belongs to this product. Reserve the corresponding app in Partner Center and copy the values from **Product management → Product identity**:

| Local JSON field | Partner Center value |
| --- | --- |
| `PackageName` | Package/Identity/Name |
| `Publisher` | Package/Identity/Publisher |
| `PublisherDisplayName` | Package/Properties/PublisherDisplayName |

`Publisher` is the certificate subject shown by Partner Center. The three fields are package metadata that ships in the manifest. Keep them in an ignored file by repository convention. Keep signing keys, password-protected key files, their passwords, and Partner Center credentials out of Git.

On the first invocation, `publish -M` creates `Windows/MicrosoftStore/StoreIdentity.PasswordManagerLocal.local.json` from [StoreIdentity.example.json](../Windows/MicrosoftStore/StoreIdentity.example.json) and stops before invoking .NET or deleting output. The template fills in `ProductKey` and leaves the three Partner Center fields empty. Fill them in once the full app has been reserved. Copy the exact values, omitting any whitespace added by formatting around them.

To select a JSON file outside the repository, pass its path explicitly:

```powershell
.\publish.cmd -M -StoreIdentityPath C:\Packaging\StoreIdentity.PasswordManagerLocal.local.json
```

Both paths require a matching `ProductKey`. This catches the common case of selecting another product's local configuration. Partner Center validates the actual identity on upload. If you have an older unscoped `StoreIdentity.local.json`, use the new template and copy only values that belong to this product. The old file remains ignored.

For branches that publish a separate Store product, commit that product's key and display name in `StoreProduct.json` on its own branch. Rebase that commit onto main along with the rest of the product's changes. Then generate a fresh local identity file and fill it in from the corresponding Partner Center listing. Each key selects its own identity file and output directory, including when switching branches in the same checkout. Keep the product key stable once chosen. Store pricing is configured in Partner Center for each listing.

`DisplayName` in the tracked file must match your reserved product name. `MinVersion` and `MaxVersionTested` default to `10.0.19041.0`. Choose the published support range after testing it. The package version comes from `Directory.Build.props`. For example, product version `1.0.0` produces `1.0.0.0`. Increase the product version for an update and keep the Store revision at zero.

## Build prerequisites

- The .NET SDK selected by global.json and Visual Studio C++ Native AOT build tools.
- Windows SDK 10.0.19041.0 or newer, including x64 MakeAppx.exe and MakePri.exe. The script selects the newest complete installed SDK.
- Inkscape 1.4 or newer, as for the existing Windows icon build. `PML_INKSCAPE_PATH` can select its executable.

Store builds pass `PmlWindowsStore=true` alongside `PmlWindowsUnifiedNativeAot=true`. The Windows project graph then targets `net10.0-windows10.0.19041.0`, using the .NET SDK's Windows Runtime projections and C#/WinRT AOT optimizer. Ordinary Windows builds keep `net10.0-windows`. Shared and Android projects retain their frameworks.

## Output and package checks

Output is under `artifacts\publish\MicrosoftStore.PasswordManagerLocal\win-x64` for the main branch:

| Path | Contents |
| --- | --- |
| `product\PasswordManagerLocal` | Verified six-file Native AOT payload |
| `msix-staging` | Payload, manifest, generated PNGs/PRI and license notices |
| `PasswordManagerLocal_<version>_x64.msix` | Unsigned Microsoft Store submission package |
| `reports` | Native publish log, package identity/hash and resource configuration |

MakeAppx schema/semantic validation stays enabled. The package verifier compares staged and packaged bytes, checks x64 PE headers, validates identity/startup and checks firewall ports against SyncProtocolDefaults.cs. These checks do not replace runtime tests or certification.

Logos are rendered from PasswordManagerLocal.svg at base, 200% and 400% scales and indexed with MakePri. LICENSE.txt and THIRD_PARTY_NOTICES.md are included separately from the six-file product payload.

## Package behavior and local data

The app runs as a `packagedClassicApp` at `mediumIL` with `runFullTrust`, retaining separate UI and Agent processes. This does not request administrator privileges. The Store build requires package identity: install/register the MSIX before launching it. Its loose EXE is deliberately rejected before opening a vault.

Store data is under `Windows.Storage.ApplicationData.Current.LocalCacheFolder` in a PasswordManagerLocal subfolder. UI/background preferences, DB, DPAPI-protected key/config, SQLite sidecars and locks use one resolved root. Windows app-data backup/restore excludes LocalCacheFolder; LocalFolder is eligible for cloud app-data backup.

**Normal MSIX uninstall and Windows app-data reset remove package-local data, including the local vault and key material.** The MSI keep-data uninstall behavior is not available in this channel. Local uninstall does not revoke devices or delete their copies.

There is no automatic MSI/ZIP import, database cloning, enrollment or re-enrollment. Use explicit enrollment from another authorized device. If the only usable vault is in the old Windows installation, keep it until a deliberate migration/recovery route is available. The current in-app Export is cross-profile export, not a general file backup.

The backend factory receives the Agent's resolved root. Its parameterless Store fallback fails closed instead of opening the unpackaged vault.

## Startup and background synchronization

The manifest declares `PasswordManagerLocalBackgroundSync`, initially disabled, with `--agent --background` arguments. An explicit in-app background-sync enable action requests startup activation.

During initialization the Store adapter only reads startup state and never enables a disabled task. A Windows user/policy disable produces localized status; retry does not override it. Undo a user disable in Windows Settings → Apps → Startup, then retry the in-app setting. A declared-but-disabled task is not a stale registry entry. The ordinary registry adapter retains the old channel's repair behavior. Existing account/device background-sync eligibility and enrollment authorization are retained.

## Firewall and concurrent installations

The package declares executable-scoped inbound TCP 26688 and UDP 26689 rules, plus outbound TCP to 26688 and UDP 26689→26689. The publisher reads the common protocol constants. Store checks use effective filters rather than MSI rule names and never elevate to rewrite policy. Policy/block-rule denials still require administrator action.

Installed rule visibility must be checked on Windows. If the firewall API does not expose the generated rules as expected, the app reports that it cannot verify them. Inspect installed rules and traffic before changing this behavior.

The package family is included in Store pipe/instance names; versions keep the same scope and remain separate from unpackaged instances. A per-user distribution lease prevents two updated Agents from running concurrently across channels/sessions. Store startup also probes the old unpackaged Agent lock read-only.

Exit the other installation completely from its tray before switching channels. Older binaries cannot honor the new lease if launched after the Store Agent; do not run them concurrently. Other users/applications can still occupy the fixed ports.

## Local installation and test signing

The Store signs the submission package. For local installation, sign the MSIX with a test certificate whose Subject matches the manifest Publisher and trust the certificate on the test device.

For the package built with `-StoreTest`, create a test certificate once in PowerShell on the test machine:

```powershell
$certificate = New-SelfSignedCertificate -Type Custom -KeyUsage DigitalSignature `
    -CertStoreLocation 'Cert:\CurrentUser\My' -KeyExportPolicy NonExportable `
    -TextExtension @('2.5.29.37={text}1.3.6.1.5.5.7.3.3', '2.5.29.19={text}') `
    -Subject 'CN=Password Manager Local MSIX Test'
Export-Certificate -Cert $certificate -FilePath "$env:TEMP\PasswordManagerLocal-MsixTest.cer"
```

On the test machine, import the public certificate in an elevated PowerShell session:

```powershell
Import-Certificate -FilePath "$env:TEMP\PasswordManagerLocal-MsixTest.cer" `
    -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople'
```

Run the signing helper from the repo root as the Windows user who created the certificate. Adjust the filename if you built a different product version:

```powershell
$package = '.\artifacts\publish\MicrosoftStoreTest.PasswordManagerLocal\win-x64\PasswordManagerLocal_1.0.0.0_x64.local-test.msix'
.\Tools\Windows\SignWindowsStoreTestPackage.ps1 -PackagePath $package -CertificateThumbprint $certificate.Thumbprint
Add-AppxPackage -Path ($package -replace '\.msix$', '.test-signed.msix')
```

Run the signing command in the PowerShell session where you defined `$certificate`, or supply its thumbprint directly. The helper also accepts a production-identity MSIX if you provide a test certificate for that package's actual Publisher:

```powershell
.\Tools\Windows\SignWindowsStoreTestPackage.ps1 `
    -PackagePath .\artifacts\publish\MicrosoftStore.PasswordManagerLocal\win-x64\PasswordManagerLocal_1.0.0.0_x64.msix `
    -CertificateThumbprint YOUR_40_HEX_CHARACTER_TEST_CERTIFICATE_THUMBPRINT
```

The signing helper creates a `.test-signed.msix` copy. Keep the original unsigned package. Use a Windows test VM or test profile and test vault data. For an update test, increase the package version before rebuilding. See [certificate creation](https://learn.microsoft.com/en-us/windows/msix/package/create-certificate-package-signing) and [SignTool](https://learn.microsoft.com/en-us/windows/msix/package/sign-app-package-using-signtool).

## Validation before submitting

This implementation was prepared statically. Builds, tests and runtime validation are left to the developer.

1. Run the normal solution build and existing/new tests, including Windows.Tests.IPC. Ubuntu CI does not cover MSIX.
2. Run `publish -M -StoreTest` to validate packaging before reserving the app. Resolve any AOT or Windows projection diagnostics.
3. Install a test-signed MSIX on clean Windows without developer runtimes. Check native DLL dependencies, profile creation, DPAPI persistence, tray and IPC.
4. Enable/disable background sync, sign out/in, and test Windows Startup user/policy states.
5. Test Windows–Windows and Windows–Android enrollment/sync, network profiles and outbound-block policy.
6. Install a higher-version update while UI/Agent run and after clean exit. Verify vault/keys, firewall rules, task arguments and new executable path.
7. Check uninstall/reset using disposable test data; the legacy vault and remote accounts must remain unaffected.
8. Configure the actual Store identity, run `publish -M` and check its package with Windows App Certification Kit. Then test a Store-signed private release.

Keep identity stable across updates. No self-updater or Partner Center publishing API is introduced. Direct local MSI→MSIX vault migration remains a separate feature.

## References

- [Product identity](https://learn.microsoft.com/en-us/windows/apps/publish/view-app-identity-details)
- [MSIX requirements/versioning](https://learn.microsoft.com/en-us/windows/apps/publish/publish-your-app/msix/app-package-requirements)
- [MakeAppx](https://learn.microsoft.com/en-us/windows/msix/package/create-app-package-with-makeappx-tool), [MakePri](https://learn.microsoft.com/en-us/windows/uwp/app-resources/makepri-exe-command-options)
- [StartupTask](https://learn.microsoft.com/en-us/uwp/api/windows.applicationmodel.startuptask)
- [Desktop extensions](https://learn.microsoft.com/en-us/windows/apps/desktop/modernize/desktop-to-uwp-extensions)
- [LocalCacheFolder](https://learn.microsoft.com/en-us/uwp/api/windows.storage.applicationdata.localcachefolder)
- [C#/WinRT Native AOT](https://github.com/microsoft/CsWinRT/blob/master/docs/aot-trimming.md)
- [Store readiness](https://learn.microsoft.com/en-us/windows/apps/publish/store-readiness-checklist)
