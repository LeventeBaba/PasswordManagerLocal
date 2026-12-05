#Requires -Version 5.1
[CmdletBinding()]
param([Parameter(Mandatory = $true)][string]$SvgPath,
      [Parameter(Mandatory = $true)][string]$OutputDirectory,
      [Parameter(Mandatory = $true)][string]$InkscapePath)
$ErrorActionPreference = 'Stop'
$svg = (Resolve-Path -LiteralPath $SvgPath).ProviderPath
$output = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $output -Force | Out-Null
foreach ($asset in @(@{ Name = 'Square44x44Logo'; Size = 44 }, @{ Name = 'Square150x150Logo'; Size = 150 }, @{ Name = 'StoreLogo'; Size = 50 })) {
    foreach ($scale in @(100, 200, 400)) {
        $size = [int]($asset.Size * $scale / 100)
        $name = if ($scale -eq 100) { $asset.Name + '.png' } else { $asset.Name + '.scale-' + $scale + '.png' }
        $path = Join-Path $output $name
        & $InkscapePath $svg '--export-area-page' '--export-type=png' '--export-png-color-mode=RGBA_8' "--export-width=$size" "--export-height=$size" "--export-filename=$path" | Out-Host
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Inkscape could not generate $name." }
    }
}
