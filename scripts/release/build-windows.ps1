[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [string]$Version
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

function Get-ReleaseVersion {
    param(
        [string]$RequestedVersion,
        [string]$RepositoryRoot
    )

    if (-not [string]::IsNullOrWhiteSpace($RequestedVersion)) {
        $candidate = $RequestedVersion
    }
    elseif (-not [string]::IsNullOrWhiteSpace($env:RELEASE_VERSION)) {
        $candidate = $env:RELEASE_VERSION
    }
    else {
        $candidate = git -C $RepositoryRoot describe --tags --match 'v[0-9]*' --abbrev=0 2>$null
        if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace($candidate)) {
            $candidate = '0.1.0'
        }
    }

    $candidate = $candidate.Trim().TrimStart('v').Split('-', 2)[0]
    if ($candidate -notmatch '^\d+\.\d+\.\d+(\.\d+)?$') {
        throw "Version '$candidate' is not a valid numeric MSI version."
    }

    return $candidate
}

$scriptDirectory = $PSScriptRoot
$repositoryRoot = [IO.Path]::GetFullPath((Join-Path $scriptDirectory '..\..'))
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repositoryRoot 'artifacts\release'
}

$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
$projectFile = Join-Path $repositoryRoot 'src\GameApp\GameApp.csproj'
$packageSource = Join-Path $scriptDirectory 'windows\Package.wxs'
$packageVerifier = Join-Path $scriptDirectory 'Verify-PackageContent.ps1'
$iconFile = Join-Path $repositoryRoot 'assets\graphics\ui\icons\Icon.ico'
$zipName = 'CrushConquerAndExterminate-Windows-x64.zip'
$msiName = 'CrushConquerAndExterminate-Windows-x64.msi'
$packageName = 'CrushConquerAndExterminate'
$releaseVersion = Get-ReleaseVersion -RequestedVersion $Version -RepositoryRoot $repositoryRoot

foreach ($requiredFile in @(
    $projectFile,
    $packageSource,
    $packageVerifier,
    $iconFile,
    (Join-Path $repositoryRoot 'LICENSE'),
    (Join-Path $repositoryRoot 'README.md')
)) {
    if (-not (Test-Path -LiteralPath $requiredFile -PathType Leaf)) {
        throw "Required file not found: $requiredFile"
    }
}

New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
$temporaryRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
$workDirectory = Join-Path $temporaryRoot ('cce-release-windows-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $workDirectory | Out-Null

try {
    $publishDirectory = Join-Path $workDirectory 'publish'
    $packageDirectory = Join-Path (Join-Path $workDirectory 'package') $packageName
    $temporaryZip = Join-Path $workDirectory $zipName
    $temporaryMsi = Join-Path $workDirectory $msiName

    dotnet publish $projectFile `
        --disable-build-servers `
        --configuration Release `
        --runtime win-x64 `
        --self-contained true `
        --output $publishDirectory `
        -p:PublishTrimmed=false `
        -p:PublishSingleFile=false `
        -p:DebugSymbols=false `
        -p:DebugType=None
    if ($LASTEXITCODE -ne 0) {
        throw 'dotnet publish failed.'
    }

    $gameExecutable = Join-Path $publishDirectory 'GameApp.exe'
    if (-not (Test-Path -LiteralPath $gameExecutable -PathType Leaf)) {
        throw "Published executable not found: $gameExecutable"
    }
    & $packageVerifier -PackageDirectory $publishDirectory

    New-Item -ItemType Directory -Path $packageDirectory -Force | Out-Null
    Copy-Item -Path (Join-Path $publishDirectory '*') -Destination $packageDirectory -Recurse
    Copy-Item -LiteralPath (Join-Path $repositoryRoot 'LICENSE') -Destination $packageDirectory
    Copy-Item -LiteralPath (Join-Path $repositoryRoot 'README.md') -Destination $packageDirectory

    Compress-Archive -Path $packageDirectory -DestinationPath $temporaryZip -CompressionLevel Optimal

    Push-Location $repositoryRoot
    try {
        dotnet tool restore
        if ($LASTEXITCODE -ne 0) {
            throw 'Restoring the repository-local WiX tool failed.'
        }

        dotnet tool run wix build `
            -arch x64 `
            -d "PublishDirectory=$packageDirectory" `
            -d "ProductVersion=$releaseVersion" `
            -d "IconPath=$iconFile" `
            -o $temporaryMsi `
            $packageSource
        if ($LASTEXITCODE -ne 0) {
            throw 'WiX MSI creation failed.'
        }
    }
    finally {
        Pop-Location
    }
    if (-not (Test-Path -LiteralPath $temporaryMsi -PathType Leaf)) {
        throw "MSI was not created: $temporaryMsi"
    }

    Copy-Item -LiteralPath $temporaryZip -Destination (Join-Path $OutputDirectory $zipName) -Force
    Copy-Item -LiteralPath $temporaryMsi -Destination (Join-Path $OutputDirectory $msiName) -Force

    Write-Host 'Created:'
    Write-Host "  $(Join-Path $OutputDirectory $zipName)"
    Write-Host "  $(Join-Path $OutputDirectory $msiName)"
}
finally {
    $resolvedWorkDirectory = [IO.Path]::GetFullPath($workDirectory)
    if ($resolvedWorkDirectory.StartsWith($temporaryRoot, [StringComparison]::OrdinalIgnoreCase) -and
        (Split-Path -Leaf $resolvedWorkDirectory).StartsWith('cce-release-windows-')) {
        Remove-Item -LiteralPath $resolvedWorkDirectory -Recurse -Force -ErrorAction SilentlyContinue
    }
}
