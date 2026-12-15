#Requires -Version 5.1
[CmdletBinding()]
param(
    [string]$IdentityPath,
    [switch]$StoreTest
)
$ErrorActionPreference = 'Stop'
if ($StoreTest -and $PSBoundParameters.ContainsKey('IdentityPath')) {
    throw '-StoreTest uses a local test identity and cannot be combined with -IdentityPath.'
}
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) { throw 'Publish Microsoft Store Native AOT MSIX packages on Windows x64.' }
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
. (Join-Path $PSScriptRoot 'WindowsStore.Common.ps1')

# Resolve the identity and prerequisites before replacing the output.
$product = Get-WindowsStoreProduct -RepositoryRoot $repositoryRoot
if ($StoreTest) {
    $identity = Get-WindowsStoreTestIdentity -Product $product
    $outputChannel = 'MicrosoftStoreTest'
    $packageSuffix = '.local-test.msix'
    $signingMode = 'LocalTestUnsigned'
}
else {
    $identity = Get-WindowsStoreIdentity -RepositoryRoot $repositoryRoot -Product $product -IdentityPath $IdentityPath
    $outputChannel = 'MicrosoftStore'
    $packageSuffix = '.msix'
    $signingMode = 'StoreSubmissionUnsigned'
}
$version = Get-WindowsStoreVersion -RepositoryRoot $repositoryRoot
$sdk = Find-WindowsStoreSdk
$inkscape = Find-WindowsStoreInkscape
$null = Get-WindowsStorePorts -RepositoryRoot $repositoryRoot
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'The .NET SDK selected by global.json must be installed.' }

foreach ($architecture in @('x64', 'arm64')) {
    $runtimeIdentifier = "win-$architecture"
    $outputRoot = Join-Path $repositoryRoot "artifacts\publish\$outputChannel.$($identity.ProductKey)\$runtimeIdentifier"

    & (Join-Path $PSScriptRoot 'PublishWindowsProduct.ps1') -RuntimeIdentifier $runtimeIdentifier -NativeAOT -MicrosoftStore -ProductOnly -OutputRoot $outputRoot
    $productDirectory = Join-Path $outputRoot 'product\PasswordManagerLocal'
    $stage = Join-Path $outputRoot 'msix-staging'
    $reports = Join-Path $outputRoot 'reports'
    New-Item -ItemType Directory -Path $stage -Force | Out-Null
    Get-ChildItem -LiteralPath $productDirectory -File | Copy-Item -Destination $stage
    Copy-Item -LiteralPath (Join-Path $repositoryRoot 'LICENSE.txt') -Destination $stage
    Copy-Item -LiteralPath (Join-Path $repositoryRoot 'NOTICE.txt') -Destination $stage
    Copy-Item -LiteralPath (Join-Path $repositoryRoot 'Docs\THIRD_PARTY_NOTICES.md') -Destination $stage
    $manifestPath = Join-Path $stage 'AppxManifest.xml'
    New-WindowsStoreManifest -RepositoryRoot $repositoryRoot -Identity $identity -PackageVersion $version -Architecture $architecture -Destination $manifestPath
    & (Join-Path $PSScriptRoot 'GenerateWindowsStoreAssets.ps1') -SvgPath (Join-Path $repositoryRoot 'PasswordManagerLocal.svg') -OutputDirectory (Join-Path $stage 'Assets') -InkscapePath $inkscape

    $priConfig = Join-Path $reports 'priconfig.xml'
    & $sdk.MakePri createconfig /cf $priConfig /dq lang-en-US_scale-100 /o | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'MakePri could not create the resource configuration.' }
    & $sdk.MakePri new /pr $stage /cf $priConfig /mn $manifestPath /of (Join-Path $stage 'resources.pri') /o | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'MakePri could not index the MSIX resources.' }

    $filename = "$($identity.ProductKey)_${version}_$architecture$packageSuffix"
    $temporaryPackage = Join-Path $outputRoot ('pending-' + $filename)
    $finalPackage = Join-Path $outputRoot $filename
    & $sdk.MakeAppx pack /d $stage /p $temporaryPackage /h SHA256 /o | Out-Host
    if ($LASTEXITCODE -ne 0) { throw 'MakeAppx failed. Review its schema/semantic validation errors.' }
    & (Join-Path $PSScriptRoot 'VerifyWindowsStorePackage.ps1') -PackagePath $temporaryPackage -StagingDirectory $stage -RepositoryRoot $repositoryRoot -ExpectedIdentity $identity -ExpectedVersion $version -ExpectedArchitecture $architecture
    Move-Item -LiteralPath $temporaryPackage -Destination $finalPackage -Force

    $report = [ordered]@{
        Distribution = $outputChannel; Compilation = 'UnifiedNativeAOT'; Architecture = $architecture
        ProductKey = $identity.ProductKey; DisplayName = $identity.DisplayName
        PackageName = $identity.PackageName; Publisher = $identity.Publisher; PublisherDisplayName = $identity.PublisherDisplayName
        PackageVersion = $version; WindowsSdk = $sdk.Version; Signing = $signingMode
        Storage = 'Package LocalCacheFolder; no automatic migration or enrollment'
        Package = $filename; Sha256 = (Get-FileHash -LiteralPath $finalPackage -Algorithm SHA256).Hash
        DynamicValidation = 'Not run by publish; install, test, and run WACK separately.'
    }
    [IO.File]::WriteAllText((Join-Path $reports 'store-package-report.json'), ($report | ConvertTo-Json -Depth 4), [Text.UTF8Encoding]::new($false))
    if ($StoreTest) {
        Write-Host "Local test MSIX: $finalPackage"
        Write-Host "Test publisher: $($identity.Publisher)"
        Write-Host 'This identity is for local testing only. Follow Windows\MicrosoftStore\README.md to sign and install the package on a test PC.'
    }
    else {
        Write-Host "Microsoft Store MSIX: $finalPackage"
        Write-Host 'The Store submission package is unsigned. Use a separate signed copy for local installation. See Windows\MicrosoftStore\README.md.'
    }
    Write-Host "Reports: $reports"
}
