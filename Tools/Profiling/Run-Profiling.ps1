[CmdletBinding()]
param(
    [ValidateSet('Inventory', 'SnapshotInventory', 'ControlInventory', IgnoreCase = $false)]
    [string]$Scenario = 'Inventory',

    [ValidateSet('Typical', 'HistoryHeavy', IgnoreCase = $false)]
    [string]$Dataset = 'Typical',

    [ValidateSet('Managed', 'NativeAot', IgnoreCase = $false)]
    [string]$Mode = 'Managed',

    [ValidateRange(0, 10000)]
    [int]$Warmup = 10,

    [ValidateRange(1, 10000)]
    [int]$Iterations = 30,

    [switch]$Trace
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$isWindowsHost = [Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT
if (($Mode -eq 'NativeAot' -or $Trace) -and -not $isWindowsHost) {
    throw 'NativeAot publishing and WPR traces require Windows.'
}

if ($Trace) {
    $wpr = (Get-Command wpr.exe -CommandType Application).Source
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    try {
        $principal = [Security.Principal.WindowsPrincipal]::new($identity)
        if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
            throw 'Open PowerShell as Administrator to record a WPR trace.'
        }
    }
    finally {
        $identity.Dispose()
    }
}

$dotnet = (Get-Command dotnet -CommandType Application).Source
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
$assemblyName = 'PasswordManagerLocal.Common.Profiling'
$project = Join-Path $repoRoot "Common/Profiling/$assemblyName.csproj"
$artifactRoot = Join-Path $repoRoot 'artifacts/profiling'
$cacheDirectory = Join-Path $artifactRoot "build/$Mode"
$runId = [Guid]::NewGuid().ToString('N')
$runName = '{0:yyyyMMdd-HHmmss}-{1}-{2}' -f [DateTime]::UtcNow, $Mode, $runId.Substring(0, 8)
$runDirectory = Join-Path $artifactRoot "runs/$runName"
$binaryDirectory = Join-Path $runDirectory 'bin'
$report = Join-Path $runDirectory 'results.json'

$publishArguments = @(
    'publish', $project, '-c', 'Release', '--output', $binaryDirectory,
    '--artifacts-path', $cacheDirectory, '-p:DebugSymbols=true', '-p:DebugType=portable'
)
if ($Mode -eq 'NativeAot') {
    $publishArguments += @('-r', 'win-x64', '-p:PublishAot=true', '-p:TrimmerRemoveSymbols=false')
}
else {
    $publishArguments += @('--self-contained', 'false')
}

Push-Location -LiteralPath $repoRoot
try {
    & $dotnet @publishArguments
    if ($LASTEXITCODE -ne 0) {
        throw "Profiling publish failed with exit code $LASTEXITCODE."
    }

    $runArguments = @(
        '--scenario', $Scenario, '--dataset', $Dataset, '--warmup', $Warmup, '--iterations', $Iterations,
        '--output', $report, '--traced', $Trace.IsPresent.ToString()
    )
    if ($Mode -eq 'NativeAot') {
        $executable = Join-Path $binaryDirectory "$assemblyName.exe"
        $symbols = Join-Path $binaryDirectory "$assemblyName.pdb"
        if (-not (Test-Path -LiteralPath $symbols -PathType Leaf)) {
            throw "Native symbols are missing from $symbols."
        }
    }
    else {
        $executable = $dotnet
        $runArguments = @((Join-Path $binaryDirectory "$assemblyName.dll")) + $runArguments
    }

    if ($Trace) {
        $tracePath = Join-Path $runDirectory 'cpu.etl'
        $traceSession = "PmlProfiling-$runId"
        & $wpr -start CPU -filemode -instancename $traceSession
        if ($LASTEXITCODE -ne 0) {
            throw "WPR could not start the CPU recording. Exit code $LASTEXITCODE."
        }
    }

    try {
        & $executable @runArguments
        if ($LASTEXITCODE -ne 0) {
            throw "Profiling exited with code $LASTEXITCODE."
        }
    }
    finally {
        if ($Trace) {
            & $wpr -stop $tracePath -instancename $traceSession
            if ($LASTEXITCODE -ne 0) {
                $stopExitCode = $LASTEXITCODE
                & $wpr -cancel -instancename $traceSession
                throw "WPR could not save the CPU recording. Exit code $stopExitCode."
            }
            Write-Host "CPU trace saved to $tracePath"
        }
    }

    Write-Host "Profiling artifacts are in $runDirectory"
}
finally {
    Pop-Location
}
