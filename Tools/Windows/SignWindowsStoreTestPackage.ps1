#Requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory = $true)][string]$PackagePath,
      [Parameter(Mandatory = $true)][ValidatePattern('^[0-9A-Fa-f]{40}$')][string]$CertificateThumbprint)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'WindowsStore.Common.ps1')
$sdk = Find-WindowsStoreSdk
$signTool = Join-Path $sdk.Directory 'signtool.exe'
if (-not (Test-Path -LiteralPath $signTool -PathType Leaf)) { throw 'SignTool.exe is required for local MSIX test signing.' }
$source = (Resolve-Path -LiteralPath $PackagePath).ProviderPath
if ([IO.Path]::GetExtension($source) -ine '.msix') { throw 'Select an unsigned .msix created by publish -M or publish -M -StoreTest.' }
$certificate = Get-Item -LiteralPath ('Cert:\CurrentUser\My\' + $CertificateThumbprint)
if (-not $certificate.HasPrivateKey) { throw 'The selected current-user certificate has no private key.' }
if ($certificate.NotAfter -le (Get-Date) -or $certificate.NotBefore -gt (Get-Date)) { throw 'The test certificate is outside its validity period.' }
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($source)
try {
    if ($null -ne $archive.GetEntry('AppxSignature.p7x')) { throw 'Select the original unsigned MSIX.' }
    $entry = $archive.GetEntry('AppxManifest.xml')
    if ($null -eq $entry) { throw 'The file is missing AppxManifest.xml.' }
    $reader = [IO.StreamReader]::new($entry.Open())
    try { [xml]$manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
    if ($certificate.Subject -cne $manifest.Package.Identity.Publisher) {
        throw 'The certificate Subject must exactly match the manifest Publisher. No files were modified.'
    }
}
finally { $archive.Dispose() }
$directory = [IO.Path]::GetDirectoryName($source)
$destination = Join-Path $directory ([IO.Path]::GetFileNameWithoutExtension($source) + '.test-signed.msix')
$temporaryPackage = Join-Path $directory ("pending-sign-" + [Guid]::NewGuid().ToString('N') + '.msix')
try {
    Copy-Item -LiteralPath $source -Destination $temporaryPackage
    & $signTool sign /fd SHA256 /sha1 $CertificateThumbprint $temporaryPackage | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'MSIX test signing failed.' }
    Move-Item -LiteralPath $temporaryPackage -Destination $destination -Force
}
finally {
    if (Test-Path -LiteralPath $temporaryPackage) { Remove-Item -LiteralPath $temporaryPackage -Force }
}
Write-Host "Local test package: $destination"
Write-Host 'This helper does not install a certificate, change trust, install the app, or submit anything to the Store.'
