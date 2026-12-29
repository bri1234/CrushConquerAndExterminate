[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$PackageDirectory
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$resolvedPackageDirectory = [IO.Path]::GetFullPath($PackageDirectory)
if (-not (Test-Path -LiteralPath $resolvedPackageDirectory -PathType Container)) {
    throw "Package directory not found: $resolvedPackageDirectory"
}

$blockedExtensions = @('.bpk', '.spk', '.lpk', '.lpm', '.lps', '.pal', '.ccs', '.cco', '.cce')
$blockedPaths = [Collections.Generic.List[string]]::new()

foreach ($file in Get-ChildItem -LiteralPath $resolvedPackageDirectory -Recurse -File -Force) {
    if ($blockedExtensions -contains $file.Extension.ToLowerInvariant()) {
        $blockedPaths.Add($file.FullName)
    }
}

foreach ($directory in Get-ChildItem -LiteralPath $resolvedPackageDirectory -Recurse -Directory -Force) {
    if ($directory.Name -in @('assets', 'imported')) {
        $blockedPaths.Add($directory.FullName)
    }
}

if ($blockedPaths.Count -ne 0) {
    $formattedPaths = $blockedPaths | Sort-Object | ForEach-Object { "  $_" }
    throw "Prohibited original-data or map assets found in package:`n$($formattedPaths -join "`n")"
}

Write-Host 'Verified that the package contains no prohibited KKND2 or CCS/CCE asset files.'
