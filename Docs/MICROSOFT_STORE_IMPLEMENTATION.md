# Microsoft Store implementation handoff

Date: 2026-11-25. Baseline: PasswordManagerLocal(5).zip, SHA-256 `37611d368ed61ac744e4716d2e0cb362c27ab369acbd9a71408db398bd646676`.

Implemented `publish -M`, shared Native AOT product-only staging, MSIX manifest/identity configuration, SVG-derived logos/PRI, package verifier, local test-signing helper, package-local storage, package-family IPC isolation, distribution ownership, manifest StartupTask adapter and read-only package firewall checks. Added regression tests without executing them. Updated offline privacy resources and regenerated their documentation.

The main branch tracks the full product's display name and key in `StoreProduct.json`. Its Partner Center identity is supplied through `StoreIdentity.PasswordManagerLocal.local.json`. The app has not yet been reserved, so the template leaves `PackageName`, `Publisher` and `PublisherDisplayName` empty. `publish -M` requires the matching product key and the completed identity before starting the build or clearing its output.

`publish -M -StoreTest` runs the same build and packaging steps with a local test identity. It writes a `.local-test.msix` to the product's `MicrosoftStoreTest` output directory. The regular submission path rejects the test identity. See [MICROSOFT_STORE.md](MICROSOFT_STORE.md) for signing and installation on a test PC.

The code refines the original plan by using LocalCacheFolder instead of LocalFolder, which is eligible for Windows app-data cloud backup. There is no automatic import/migration or enrollment. MSIX uninstall/reset deletes the Store installation's local data.

No .NET restore, build, publish, tests, Windows installation, application launch or dynamic verification was performed. Only source/text/XML/JSON inspection was performed. Native AOT publication, Windows Runtime projections, installed firewall-rule visibility, native DLL prerequisites, startup activation, upgrade behavior and WACK remain to be verified by the developer.

Follow [MICROSOFT_STORE.md](MICROSOFT_STORE.md) for identity, outputs, signing and validation. Verify the normal build/tests first; then publish/install the Store version in a test profile/VM. Explicit local MSI→MSIX vault migration and automated Store submission are separate follow-up features.
