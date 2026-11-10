#Requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory = $true)][string]$PackagePath,
      [Parameter(Mandatory = $true)][string]$StagingDirectory,
      [Parameter(Mandatory = $true)][string]$RepositoryRoot,
      [Parameter(Mandatory = $true)][object]$ExpectedIdentity,
      [Parameter(Mandatory = $true)][string]$ExpectedVersion,
      [Parameter(Mandatory = $true)][ValidateSet('x64', 'arm64')][string]$ExpectedArchitecture)
$ErrorActionPreference = 'Stop'
$expectedMachine = @{ x64 = 0x8664; arm64 = 0xAA64 }[$ExpectedArchitecture]
$executable = 'PasswordManagerLocalDemo.exe'
. (Join-Path $PSScriptRoot 'WindowsStore.Common.ps1')
Add-Type -AssemblyName System.IO.Compression.FileSystem
$stage = [IO.Path]::GetFullPath($StagingDirectory).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
$files = @(Get-ChildItem -LiteralPath $stage -File -Recurse)
$expected = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($file in $files) {
    if (($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw "Package staging contains a link: $($file.FullName)" }
    $relative = $file.FullName.Substring($stage.Length).Replace('\', '/')
    $expected.Add($relative, $file.FullName)
}
$package = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $PackagePath).ProviderPath)
try {
    $entries = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::OrdinalIgnoreCase)
    $generated = @('[Content_Types].xml', 'AppxBlockMap.xml', 'AppxMetadata/CodeIntegrity.cat')
    foreach ($entry in $package.Entries) {
        if ($entry.FullName.EndsWith('/')) { continue }
        $name = $entry.FullName.Replace('\', '/')
        if ($name.StartsWith('/') -or $name -match '(^|/)\.\.(/|$)' -or $name.Contains(':')) { throw "Unsafe package path: $name" }
        if ($entries.ContainsKey($name)) { throw "Duplicate package entry: $name" }
        $entries.Add($name, $entry)
        if (-not $expected.ContainsKey($name) -and $name -notin $generated) { throw "Unexpected package entry: $name" }
        if ($name -match '\.(pdb|pfx|jks|key|ps1|bat|cmd|binlog|db|sqlite)$') { throw "Private/build/runtime-data file in MSIX: $name" }
    }
    foreach ($required in @($executable, 'av_libglesv2.dll', 'libHarfBuzzSharp.dll', 'libSkiaSharp.dll',
                           'libsodium.dll', 'sqlite3mc.dll', 'LICENSE.txt', 'THIRD_PARTY_NOTICES.md',
                           'AppxManifest.xml', 'resources.pri', 'Assets/Square44x44Logo.png',
                           'Assets/Square150x150Logo.png', 'Assets/StoreLogo.png', 'AppxBlockMap.xml', '[Content_Types].xml')) {
        if (-not $entries.ContainsKey($required)) { throw "Missing MSIX entry: $required" }
    }
    foreach ($name in $expected.Keys) {
        if (-not $entries.ContainsKey($name)) { throw "Staging file missing from MSIX: $name" }
        $entry = $entries[$name]
        $source = Get-Item -LiteralPath $expected[$name]
        if ($entry.Length -ne $source.Length) { throw "Packaged file length mismatch: $name" }
        $stream = $entry.Open()
        $sha = [Security.Cryptography.SHA256]::Create()
        try { $hash = [BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-', '') }
        finally { $sha.Dispose(); $stream.Dispose() }
        if ($hash -ne (Get-FileHash -LiteralPath $source.FullName -Algorithm SHA256).Hash) { throw "Packaged file hash mismatch: $name" }
    }
    $stream = $entries['AppxManifest.xml'].Open()
    $reader = [IO.StreamReader]::new($stream, [Text.Encoding]::UTF8)
    try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
    $ns = [Xml.XmlNamespaceManager]::new($manifest.NameTable)
    $ns.AddNamespace('p', 'http://schemas.microsoft.com/appx/manifest/foundation/windows10')
    $ns.AddNamespace('uap', 'http://schemas.microsoft.com/appx/manifest/uap/windows10')
    $ns.AddNamespace('desktop', 'http://schemas.microsoft.com/appx/manifest/desktop/windows10')
    $ns.AddNamespace('desktop2', 'http://schemas.microsoft.com/appx/manifest/desktop/windows10/2')
    $ns.AddNamespace('rescap', 'http://schemas.microsoft.com/appx/manifest/foundation/windows10/restrictedcapabilities')
    $identity = $manifest.SelectSingleNode('/p:Package/p:Identity', $ns)
    if ($identity.GetAttribute('Name') -cne $ExpectedIdentity.PackageName -or
        $identity.GetAttribute('Publisher') -cne $ExpectedIdentity.Publisher -or
        $identity.GetAttribute('Version') -cne $ExpectedVersion -or
        $identity.GetAttribute('ProcessorArchitecture') -cne $ExpectedArchitecture) { throw 'MSIX identity/version/architecture mismatch.' }
    $publisherName = $manifest.SelectSingleNode('/p:Package/p:Properties/p:PublisherDisplayName', $ns).InnerText
    if ($publisherName -cne $ExpectedIdentity.PublisherDisplayName) { throw 'PublisherDisplayName mismatch.' }
    $displayName = $manifest.SelectSingleNode('/p:Package/p:Properties/p:DisplayName', $ns).InnerText
    $application = $manifest.SelectSingleNode('/p:Package/p:Applications/p:Application', $ns)
    $uap10 = 'http://schemas.microsoft.com/appx/manifest/uap/windows10/10'
    if ($application.GetAttribute('Executable') -cne $executable -or
        $application.GetAttribute('RuntimeBehavior', $uap10) -cne 'packagedClassicApp' -or
        $application.GetAttribute('TrustLevel', $uap10) -cne 'mediumIL') { throw 'MSIX desktop application configuration mismatch.' }
    $capabilities = @($manifest.SelectNodes('//rescap:Capability', $ns))
    if ($capabilities.Count -ne 1 -or $capabilities[0].GetAttribute('Name') -cne 'runFullTrust') { throw 'Unexpected restricted capabilities.' }
    $startup = $manifest.SelectSingleNode('//desktop:StartupTask', $ns)
    $visual = $application.SelectSingleNode('uap:VisualElements', $ns)
    if ($displayName -cne $ExpectedIdentity.DisplayName -or
        $visual.GetAttribute('DisplayName') -cne $ExpectedIdentity.DisplayName -or
        $startup.GetAttribute('DisplayName') -cne $ExpectedIdentity.DisplayName) { throw 'MSIX product display name mismatch.' }
    if ($startup.GetAttribute('TaskId') -cne 'PasswordManagerLocalBackgroundSync' -or $startup.GetAttribute('Enabled') -cne 'false' -or
        $startup.ParentNode.GetAttribute('Executable') -cne $executable -or
        $startup.ParentNode.GetAttribute('Parameters', $uap10) -cne '--agent --background') { throw 'MSIX startup task configuration mismatch.' }
    $ports = Get-WindowsStorePorts -RepositoryRoot $RepositoryRoot
    $firewall = $manifest.SelectSingleNode('//desktop2:FirewallRules', $ns)
    if ($firewall.GetAttribute('Executable') -cne $executable) { throw 'MSIX firewall executable mismatch.' }
    $rules = @($firewall.SelectNodes('desktop2:Rule', $ns))
    if ($rules.Count -ne 4) { throw 'Expected four application-specific firewall rules.' }
    foreach ($rule in $rules) {
        $port = if ($rule.GetAttribute('IPProtocol') -eq 'TCP') { $ports.TcpPort } else { $ports.DiscoveryUdpPort }
        foreach ($attribute in @('LocalPortMin', 'LocalPortMax', 'RemotePortMin', 'RemotePortMax')) {
            if ($rule.HasAttribute($attribute) -and [int]$rule.GetAttribute($attribute) -ne $port) { throw 'Firewall ports differ from SyncProtocolDefaults.' }
        }
    }
    foreach ($file in ($files | Where-Object { $_.Extension -in @('.exe', '.dll') })) {
        $binary = [IO.BinaryReader]::new([IO.File]::OpenRead($file.FullName))
        try {
            if ($binary.ReadUInt16() -ne 0x5A4D) { throw "Not a Windows PE file: $($file.Name)" }
            $binary.BaseStream.Position = 0x3C
            $offset = $binary.ReadUInt32()
            if ($offset -gt $binary.BaseStream.Length - 6) { throw "Invalid PE header: $($file.Name)" }
            $binary.BaseStream.Position = $offset
            if ($binary.ReadUInt32() -ne 0x4550 -or $binary.ReadUInt16() -ne $expectedMachine) {
                throw "Not a $ExpectedArchitecture PE file: $($file.Name)"
            }
        }
        finally { $binary.Dispose() }
    }
    Write-Host "Verified MSIX identity, startup, firewall ports, payload hashes, licenses and $ExpectedArchitecture PE headers: $($entries.Count) files."
}
finally { $package.Dispose() }
