#Requires -Version 5.1
# Helpers only: dot-sourcing this file never publishes, installs, signs, or changes trust.

function Get-WindowsStoreProduct {
    param([string]$RepositoryRoot)

    $path = Join-Path $RepositoryRoot 'Windows\MicrosoftStore\StoreProduct.json'
    $product = Get-Content -LiteralPath $path -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($product.ProductKey -isnot [string] -or $product.ProductKey -cnotmatch '\A[A-Za-z][A-Za-z0-9_-]{0,49}\z') {
        throw "StoreProduct.json requires a ProductKey starting with an ASCII letter, with up to 50 letters, digits, hyphens or underscores."
    }
    foreach ($name in @('DisplayName', 'Description')) {
        $value = $product.$name
        if ($value -isnot [string] -or [string]::IsNullOrWhiteSpace($value) -or
            $value.Length -gt 256 -or $value -cne $value.Trim() -or $value -match '[\x00-\x1f]') {
            throw "StoreProduct.json requires a valid '$name' of at most 256 characters."
        }
    }
    return $product
}

function Get-WindowsStoreIdentity {
    param([string]$RepositoryRoot, [object]$Product, [string]$IdentityPath)

    $storeDirectory = Join-Path $RepositoryRoot 'Windows\MicrosoftStore'
    $usesDefaultPath = [string]::IsNullOrWhiteSpace($IdentityPath)
    if ($usesDefaultPath) {
        $IdentityPath = Join-Path $storeDirectory "StoreIdentity.$($Product.ProductKey).local.json"
    }
    else {
        $IdentityPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($IdentityPath)
    }

    if (-not (Test-Path -LiteralPath $IdentityPath -PathType Leaf)) {
        if (-not $usesDefaultPath) { throw "Store identity file not found: '$IdentityPath'." }
        $example = Get-Content -LiteralPath (Join-Path $storeDirectory 'StoreIdentity.example.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        $example.ProductKey = $Product.ProductKey
        $stream = [IO.File]::Open($IdentityPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try {
            $json = ($example | ConvertTo-Json) + [Environment]::NewLine
            $bytes = [Text.Encoding]::UTF8.GetBytes($json)
            $stream.Write($bytes, 0, $bytes.Length)
        }
        finally { $stream.Dispose() }
        throw "Store identity for '$($Product.DisplayName)' is not configured. Set PackageName, Publisher and PublisherDisplayName from Product identity in Partner Center in '$IdentityPath'."
    }

    $identity = Get-Content -LiteralPath $IdentityPath -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($identity.ProductKey -isnot [string] -or $identity.ProductKey -cne $Product.ProductKey) {
        throw "Store identity file '$IdentityPath' must have ProductKey '$($Product.ProductKey)'. Use the identity file for this product."
    }
    foreach ($name in @('PackageName', 'Publisher', 'PublisherDisplayName', 'MinVersion', 'MaxVersionTested')) {
        $property = $identity.PSObject.Properties[$name]
        if ($null -eq $property -or $property.Value -isnot [string] -or [string]::IsNullOrWhiteSpace($property.Value)) {
            throw "Store identity '$IdentityPath' requires a non-empty string '$name'. Copy the exact identity from Partner Center > Product management > Product identity."
        }
        if ($property.Value -ne $property.Value.Trim() -or $property.Value -match '[\x00-\x1f]') {
            throw "Store identity field '$name' contains whitespace or control characters that must be corrected."
        }
    }
    if ($identity.PackageName.StartsWith('PmlLocalTest.', [StringComparison]::OrdinalIgnoreCase) -or
        $identity.Publisher.Equals('CN=Password Manager Local MSIX Test', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'This identity is reserved for local MSIX testing. Use publish -M -StoreTest to build that package.'
    }
    if ($identity.PackageName -notmatch '^[A-Za-z0-9.-]{3,50}$' -or $identity.PackageName -match 'CONFIGURATION_REQUIRED|REPLACE|YOUR[_-]') {
        throw 'PackageName must be the 3-50 character package identity assigned by Partner Center, not a display name or placeholder.'
    }
    if ($identity.Publisher -notmatch '^CN=.+$' -or $identity.Publisher -match 'CONFIGURATION_REQUIRED|REPLACE|YOUR[_-]') {
        throw 'Publisher must be the exact certificate subject shown by Partner Center (usually CN=<assigned identifier>).'
    }
    if ($identity.Publisher.Length -gt 8192 -or $identity.PublisherDisplayName.Length -gt 256) {
        throw 'Publisher or PublisherDisplayName exceeds its manifest size limit.'
    }
    foreach ($name in @('MinVersion', 'MaxVersionTested')) {
        $text = $identity.$name
        if ($text -notmatch '^\d+\.\d+\.\d+\.\d+$') { throw "$name must contain four numeric components." }
        $parsed = [version]$text
        foreach ($component in @($parsed.Major, $parsed.Minor, $parsed.Build, $parsed.Revision)) {
            if ($component -gt 65535) { throw "$name has a component above 65535." }
        }
    }
    if ([version]$identity.MinVersion -lt [version]'10.0.19041.0' -or
        [version]$identity.MaxVersionTested -lt [version]$identity.MinVersion) {
        throw 'The Store build requires MinVersion >= 10.0.19041.0 and MaxVersionTested >= MinVersion.'
    }
    return [PSCustomObject]@{
        ProductKey = $Product.ProductKey
        PackageName = $identity.PackageName
        Publisher = $identity.Publisher
        PublisherDisplayName = $identity.PublisherDisplayName
        DisplayName = $Product.DisplayName
        Description = $Product.Description
        MinVersion = $identity.MinVersion
        MaxVersionTested = $identity.MaxVersionTested
    }
}

function Get-WindowsStoreTestIdentity {
    param([object]$Product)

    # Keep one stable test package family per product. ProductKey can contain
    # underscores and be too long to use directly as an MSIX package name.
    $sha256 = [Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($Product.ProductKey.ToLowerInvariant())
        $hash = [BitConverter]::ToString($sha256.ComputeHash($bytes)).Replace('-', '').Substring(0, 24)
    }
    finally { $sha256.Dispose() }

    $suffix = ' (MSIX Test)'
    $displayName = $Product.DisplayName
    if ($displayName.Length + $suffix.Length -gt 256) { $displayName = $Product.ProductKey }

    return [PSCustomObject]@{
        ProductKey = $Product.ProductKey
        PackageName = 'PmlLocalTest.' + $hash
        Publisher = 'CN=Password Manager Local MSIX Test'
        PublisherDisplayName = 'Password Manager Local MSIX Test'
        DisplayName = $displayName + $suffix
        Description = $Product.Description
        MinVersion = '10.0.19041.0'
        MaxVersionTested = '10.0.19041.0'
    }
}

function Get-WindowsStoreVersion {
    param([string]$RepositoryRoot)
    [xml]$props = [IO.File]::ReadAllText((Join-Path $RepositoryRoot 'Directory.Build.props'))
    $versions = @($props.SelectNodes('/Project/PropertyGroup/Version'))
    if ($versions.Count -ne 1) { throw 'Directory.Build.props must declare one product Version.' }
    $versionText = $versions[0].InnerText
    if ($versionText -notmatch '^(\d+)\.(\d+)\.(\d+)$') {
        throw 'Store publishing requires a numeric Major.Minor.Build Version in Directory.Build.props.'
    }
    $version = [version]($versionText + '.0')
    if ($version.Major -lt 1 -or $version.Major -gt 65535 -or $version.Minor -gt 65535 -or $version.Build -gt 65535) {
        throw 'Store version components must be <= 65535, the major version must be > 0, and the fourth component is reserved as 0.'
    }
    return $version.ToString(4)
}

function Find-WindowsStoreSdk {
    $roots = @()
    if ($env:WindowsSdkDir) { $roots += $env:WindowsSdkDir }
    if (${env:ProgramFiles(x86)}) { $roots += (Join-Path ${env:ProgramFiles(x86)} 'Windows Kits\10') }
    $candidates = @()
    foreach ($root in ($roots | Select-Object -Unique)) {
        $bin = Join-Path $root 'bin'
        if (-not (Test-Path -LiteralPath $bin -PathType Container)) { continue }
        foreach ($folder in (Get-ChildItem -LiteralPath $bin -Directory)) {
            $version = $null
            if ([version]::TryParse($folder.Name, [ref]$version) -and $version -ge [version]'10.0.19041.0') {
                $candidates += [PSCustomObject]@{ Directory = $folder.FullName; Version = $version }
            }
        }
    }
    foreach ($candidate in ($candidates | Sort-Object Version -Descending)) {
        $directory = Join-Path $candidate.Directory 'x64'
        $makeAppx = Join-Path $directory 'makeappx.exe'
        $makePri = Join-Path $directory 'makepri.exe'
        if ((Test-Path -LiteralPath $makeAppx -PathType Leaf) -and (Test-Path -LiteralPath $makePri -PathType Leaf)) {
            return [PSCustomObject]@{ MakeAppx = $makeAppx; MakePri = $makePri; Directory = $directory; Version = $candidate.Version.ToString() }
        }
    }
    throw 'Install a Windows SDK >= 10.0.19041.0 with x64 MakeAppx.exe and MakePri.exe. Store publishing does not require WiX.'
}

function Find-WindowsStoreInkscape {
    if ($env:PML_INKSCAPE_PATH) {
        if (-not (Test-Path -LiteralPath $env:PML_INKSCAPE_PATH -PathType Leaf)) { throw 'PML_INKSCAPE_PATH must point to Inkscape.' }
        return $env:PML_INKSCAPE_PATH
    }
    $command = Get-Command 'inkscape.com', 'inkscape.exe', 'inkscape' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($command) { return $command.Source }
    foreach ($root in @($env:ProgramW6432, $env:ProgramFiles, ${env:ProgramFiles(x86)})) {
        if (-not $root) { continue }
        foreach ($name in @('inkscape.com', 'inkscape.exe')) {
            $candidate = Join-Path $root "Inkscape\bin\$name"
            if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
        }
    }
    throw 'Install Inkscape 1.4 or newer, or set PML_INKSCAPE_PATH, to generate the MSIX logos from PasswordManagerLocal.svg.'
}

function Get-WindowsStorePorts {
    param([string]$RepositoryRoot)
    $source = [IO.File]::ReadAllText((Join-Path $RepositoryRoot 'Common\Contracts\Sync\SyncProtocolDefaults.cs'))
    $ports = @{}
    foreach ($name in @('TcpPort', 'DiscoveryUdpPort')) {
        $match = [regex]::Match($source, '\bconst\s+int\s+' + $name + '\s*=\s*(\d+)\s*;')
        if (-not $match.Success) { throw "Cannot resolve $name from SyncProtocolDefaults.cs." }
        $port = [int]$match.Groups[1].Value
        if ($port -lt 1 -or $port -gt 65535) { throw "Invalid $name." }
        $ports[$name] = $port
    }
    return $ports
}

function New-WindowsStoreManifest {
    param([string]$RepositoryRoot, [object]$Identity, [string]$PackageVersion, [string]$Destination,
          [Parameter(Mandatory = $true)][ValidateSet('x64', 'arm64')][string]$Architecture)
    [xml]$document = [IO.File]::ReadAllText((Join-Path $RepositoryRoot 'Windows\MicrosoftStore\AppxManifest.template.xml'))
    $ns = [Xml.XmlNamespaceManager]::new($document.NameTable)
    $ns.AddNamespace('p', $document.DocumentElement.NamespaceURI)
    $ns.AddNamespace('uap', 'http://schemas.microsoft.com/appx/manifest/uap/windows10')
    $ns.AddNamespace('desktop', 'http://schemas.microsoft.com/appx/manifest/desktop/windows10')
    $ns.AddNamespace('desktop2', 'http://schemas.microsoft.com/appx/manifest/desktop/windows10/2')
    $element = $document.SelectSingleNode('/p:Package/p:Identity', $ns)
    $element.SetAttribute('Name', $Identity.PackageName)
    $element.SetAttribute('Publisher', $Identity.Publisher)
    $element.SetAttribute('Version', $PackageVersion)
    $element.SetAttribute('ProcessorArchitecture', $Architecture)
    foreach ($name in @('DisplayName', 'PublisherDisplayName', 'Description')) {
        $document.SelectSingleNode('/p:Package/p:Properties/p:' + $name, $ns).InnerText = $Identity.$name
    }
    $target = $document.SelectSingleNode('/p:Package/p:Dependencies/p:TargetDeviceFamily', $ns)
    $target.SetAttribute('MinVersion', $Identity.MinVersion)
    $target.SetAttribute('MaxVersionTested', $Identity.MaxVersionTested)
    $visual = $document.SelectSingleNode('//uap:VisualElements', $ns)
    $visual.SetAttribute('DisplayName', $Identity.DisplayName)
    $visual.SetAttribute('Description', $Identity.Description)
    $document.SelectSingleNode('//desktop:StartupTask', $ns).SetAttribute('DisplayName', $Identity.DisplayName)
    $ports = Get-WindowsStorePorts -RepositoryRoot $RepositoryRoot
    foreach ($rule in $document.SelectNodes('//desktop2:Rule', $ns)) {
        $port = if ($rule.GetAttribute('IPProtocol') -eq 'TCP') { $ports.TcpPort } else { $ports.DiscoveryUdpPort }
        foreach ($attribute in @('LocalPortMin', 'LocalPortMax', 'RemotePortMin', 'RemotePortMax')) {
            if ($rule.HasAttribute($attribute)) { $rule.SetAttribute($attribute, [string]$port) }
        }
    }
    $settings = [Xml.XmlWriterSettings]::new()
    $settings.Encoding = [Text.UTF8Encoding]::new($false)
    $settings.Indent = $true
    $writer = [Xml.XmlWriter]::Create($Destination, $settings)
    try { $document.Save($writer) } finally { $writer.Dispose() }
}
