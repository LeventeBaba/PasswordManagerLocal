[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$documentationRoot = Join-Path $repositoryRoot 'Docs'

$requiredDocuments = @(
    'INDEX.md',
    'Architecture/APPLICATION.md'
)

if (-not (Test-Path -LiteralPath $documentationRoot -PathType Container)) {
    throw "Documentation directory not found: $documentationRoot"
}

$missingDocuments = @($requiredDocuments | Where-Object {
    -not (Test-Path -LiteralPath (Join-Path $documentationRoot $_) -PathType Leaf)
})
if ($missingDocuments.Count -gt 0) {
    throw "Required documentation is missing: $($missingDocuments -join ', ')"
}

$excludedDirectoryNames = @('.git', '.nuget', '.vs', 'artifacts', 'bin', 'obj', 'TestResults')
$repositoryFiles = @(Get-ChildItem -LiteralPath $repositoryRoot -Recurse -File -Force | Where-Object {
    $relativePath = [IO.Path]::GetRelativePath($repositoryRoot, $_.FullName)
    $segments = @($relativePath -split '[\\/]')
    -not ($segments | Where-Object { $excludedDirectoryNames -contains $_ })
})

$projectRoots = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
[void]$projectRoots.Add($repositoryRoot)
[void]$projectRoots.Add([IO.Path]::Combine($repositoryRoot, "Windows", "MicrosoftStore"))
foreach ($file in $repositoryFiles) {
    if ($file.Extension.EndsWith('proj', [StringComparison]::OrdinalIgnoreCase)) {
        [void]$projectRoots.Add($file.DirectoryName)
    }
}

$markdownFiles = @($repositoryFiles | Where-Object { $_.Extension -ieq '.md' })
$docsPrefix = "Docs$([IO.Path]::DirectorySeparatorChar)"
$outsideDocumentation = @($markdownFiles | Where-Object {
    $relativePath = [IO.Path]::GetRelativePath($repositoryRoot, $_.FullName)
    $isProjectReadme = $_.Name -ceq 'README.md' -and $projectRoots.Contains($_.DirectoryName)
    -not $relativePath.StartsWith($docsPrefix, [StringComparison]::Ordinal) -and -not $isProjectReadme
} | ForEach-Object {
    [IO.Path]::GetRelativePath($repositoryRoot, $_.FullName)
})

if ($outsideDocumentation.Count -gt 0) {
    throw "Markdown files must be under Docs or be README.md at the solution or project root: $($outsideDocumentation -join ', ')"
}

$duplicateNames = @($markdownFiles |
    Where-Object { -not ($_.Name -ceq 'README.md' -and $projectRoots.Contains($_.DirectoryName)) } |
    Group-Object Name |
    Where-Object Count -gt 1 |
    ForEach-Object Name)
if ($duplicateNames.Count -gt 0) {
    Write-Warning "Duplicate Markdown filenames were found in different directories: $($duplicateNames -join ', ')"
}

Write-Host "Documentation layout is valid. Required=$($requiredDocuments.Count); Markdown=$($markdownFiles.Count)."
