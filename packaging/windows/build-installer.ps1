#Requires -Version 7.0
param(
    [Parameter(Mandatory = $true)]
    [string] $BundleDirectory,

    [string] $Version,

    [ValidateSet('x64', 'arm64')]
    [string] $Architecture = 'x64',

    [string] $OutputDirectory = 'artifacts/installers',

    # Optional Inno Setup sign command, for example:
    #   'signtool.exe sign /fd SHA256 /tr http://timestamp.digicert.com /td SHA256 /a $f'
    [string] $SignCommand
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)

function Get-PeMachine {
    param(
        [Parameter(Mandatory = $true)]
        [string] $LiteralPath
    )

    $bytes = [System.IO.File]::ReadAllBytes($LiteralPath)
    if ($bytes.Length -lt 0x40) {
        throw "'$LiteralPath' is too small to be a PE file."
    }

    $peOffset = [BitConverter]::ToInt32($bytes, 0x3c)
    if ($peOffset -lt 0 -or ($peOffset + 6) -gt $bytes.Length) {
        throw "'$LiteralPath' has an invalid PE header offset."
    }

    return [BitConverter]::ToUInt16($bytes, $peOffset + 4)
}

$bundle = (Resolve-Path -LiteralPath $BundleDirectory).Path
$expectedMachine = if ($Architecture -eq 'arm64') { 0xAA64 } else { 0x8664 }
$requiredPeFiles = if ($Architecture -eq 'arm64') {
    @(
        'FiveDo.exe',
        'FiveDo.Cli.exe',
        'OpenAL32.dll',
        'soft_oal.dll',
        'vcruntime140.dll',
        'msvcp140.dll',
        'av_libglesv2.dll',
        'libSkiaSharp.dll',
        'libHarfBuzzSharp.dll'
    )
}
else {
    @(
        'FiveDo.exe',
        'FiveDo.Cli.exe',
        'OpenAL32.dll',
        'soft_oal.dll',
        'vcruntime140.dll',
        'vcruntime140_1.dll',
        'msvcp140.dll',
        'av_libglesv2.dll',
        'libSkiaSharp.dll',
        'libHarfBuzzSharp.dll'
    )
}

foreach ($name in $requiredPeFiles) {
    $path = Join-Path $bundle $name
    if (-not (Test-Path -LiteralPath $path)) {
        throw "Bundle is missing $name`: $bundle"
    }

    $machine = Get-PeMachine $path
    if ($machine -ne $expectedMachine) {
        throw ("Bundle file '$name' has PE machine 0x$($machine.ToString('X4')); " +
            "win-$Architecture requires 0x$($expectedMachine.ToString('X4')).")
    }
}

$explicitVersion = -not [string]::IsNullOrWhiteSpace($Version)
$packagePath = Join-Path $bundle 'PACKAGE.txt'
if (-not (Test-Path -LiteralPath $packagePath)) {
    throw "Bundle is missing PACKAGE.txt: $bundle"
}

$package = Get-Content -LiteralPath $packagePath -Raw
if ($package -notmatch '(?m)^rid:\s*(\S+)') {
    throw "Bundle PACKAGE.txt is missing the rid: $packagePath"
}

$packageRid = $Matches[1]
if ($packageRid -ne "win-$Architecture") {
    throw "Bundle PACKAGE.txt reports '$packageRid' but win-$Architecture was requested."
}

if ($package -notmatch '(?m)^version:\s*(\S+)') {
    throw "Bundle PACKAGE.txt is missing the version: $packagePath"
}

$packageVersion = ($Matches[1].Trim() -replace '^[vV]', '')
if ($explicitVersion) {
    $Version = ($Version.Trim() -replace '^[vV]', '')
    if ($Version -ne $packageVersion) {
        throw "Bundle PACKAGE.txt reports version '$packageVersion' but $Version was requested."
    }
}
else {
    $Version = $packageVersion
}

if ([string]::IsNullOrWhiteSpace($Version)) {
    throw "Could not determine the bundle version from PACKAGE.txt: $packagePath"
}

# Inno Setup's VersionInfoVersion requires numeric components (not a pre-release suffix).
$versionCore = ($Version -split '-', 2)[0]
$versionParts = @($versionCore.Split('.'))
if ($versionParts.Count -gt 4) {
    $versionParts = $versionParts[0..3]
}

while ($versionParts.Count -lt 4) {
    $versionParts += '0'
}

$numericParts = @($versionParts | ForEach-Object {
    if ($_ -match '^\d+$') { $_ } else { '0' }
})
$versionInfoVersion = $numericParts -join '.'

$iscc = Get-Command 'iscc.exe' -ErrorAction SilentlyContinue
if ($null -eq $iscc) {
    $candidates = [System.Collections.Generic.List[string]]::new()
    if (-not [string]::IsNullOrWhiteSpace(${env:ProgramFiles(x86)})) {
        $candidates.Add((Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'))
    }

    if (-not [string]::IsNullOrWhiteSpace($env:ProgramFiles)) {
        $candidates.Add((Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'))
    }

    if (-not [string]::IsNullOrWhiteSpace($env:LOCALAPPDATA)) {
        $candidates.Add((Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'))
    }

    $existing = @($candidates | Where-Object { Test-Path -LiteralPath $_ })
    if ($existing.Count -gt 0) {
        $isccPath = $existing[0]
    }
    else {
        throw 'Inno Setup 6.3 or newer (ISCC.exe) is required. Install it from https://jrsoftware.org/isinfo.php.'
    }
}
else {
    $isccPath = $iscc.Source
}

$output = if ([System.IO.Path]::IsPathRooted($OutputDirectory)) {
    [System.IO.Path]::GetFullPath($OutputDirectory)
}
else {
    [System.IO.Path]::GetFullPath((Join-Path $repoRoot $OutputDirectory))
}
New-Item -ItemType Directory -Path $output -Force | Out-Null

$architecturesAllowed = if ($Architecture -eq 'arm64') { 'arm64' } else { 'x64compatible' }
$arguments = @(
    "/DBundleDir=$bundle",
    "/DAppVersion=$Version",
    "/DVersionInfoVersion=$versionInfoVersion",
    "/DArchitecture=$Architecture",
    "/DArchitecturesAllowed=$architecturesAllowed",
    "/DArchitecturesInstallIn64BitMode=$architecturesAllowed",
    "/O$output"
)
if (-not [string]::IsNullOrWhiteSpace($SignCommand)) {
    $arguments += @('/S5doSign=' + $SignCommand, '/DSignToolName=5doSign')
}

$script = Join-Path $PSScriptRoot '5do.iss'
& $isccPath @arguments $script
if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup failed with exit code $LASTEXITCODE."
}

$installerPath = Join-Path $output "5do-$Version-win-$Architecture-setup.exe"
if (-not (Test-Path -LiteralPath $installerPath)) {
    throw "Expected installer was not produced: $installerPath"
}

$installer = Get-Item -LiteralPath $installerPath
$hash = (Get-FileHash -LiteralPath $installer.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
$checksumPath = "$($installer.FullName).sha256"
Set-Content -LiteralPath $checksumPath -Value "$hash  $($installer.Name)" -Encoding utf8NoBOM

Write-Host "Built $($installer.FullName)"
Write-Host "SHA256 $hash"
