param(
    [string] $MamePath = 'D:\Emulators\MAME\mame.exe',
    [string] $RomPath = 'G:\MAME\MAME Roms;G:\MAME\MAME CHDs;G:\MAME\MAME Bios Devices',
    [string] $OutputDirectory = (Join-Path $PSScriptRoot '..\..\artifacts\m2-oracle\polystar'),
    [string] $Debugger = 'windows'
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $MamePath)) {
    throw "MAME executable not found: $MamePath"
}

$output = [System.IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $output -Force | Out-Null

$scriptPath = Join-Path $output 'capture_m0.txt'
$trace1 = Join-Path $output 'polystar_ppc1_boot.tr'
$trace2 = Join-Path $output 'polystar_ppc2_boot.tr'
$lines = @(
    "trace $trace1,ppc1,noloop"
    "trace $trace2,ppc2,noloop"
    'gtime #10'
    'trace off,ppc1'
    'trace off,ppc2'
    'traceflush'
    'gtime #990'
    'snap polystar_1s'
    'gtime #2000'
    'snap polystar_3s'
    'gtime #2000'
    'snap polystar_5s'
    'quit'
)
Set-Content -LiteralPath $scriptPath -Value $lines -Encoding ASCII

$startInfo = [System.Diagnostics.ProcessStartInfo]::new()
$startInfo.FileName = $MamePath
$startInfo.WorkingDirectory = $output
$startInfo.UseShellExecute = $false
$startInfo.RedirectStandardOutput = $true
$startInfo.RedirectStandardError = $true
foreach ($argument in @(
    'polystar'
    '-rompath', $RomPath
    '-debug'
    '-debugger', $Debugger
    '-debugscript', $scriptPath
    '-sound', 'none'
    '-nothrottle'
    '-snapshot_directory', $output
    '-skip_gameinfo'
    '-debuglog'
    '-log'
)) {
    [void] $startInfo.ArgumentList.Add($argument)
}

$process = [System.Diagnostics.Process]::Start($startInfo)
$stdout = $process.StandardOutput.ReadToEndAsync()
$stderr = $process.StandardError.ReadToEndAsync()
if (-not $process.WaitForExit(180000)) {
    $process.Kill()
    throw 'MAME capture timed out after 180 seconds.'
}

if ($process.ExitCode -ne 0) {
    throw "MAME exited with code $($process.ExitCode).`n$($stderr.Result)`n$($stdout.Result)"
}

$expected = @(
    $trace1
    $trace2
    (Join-Path $output 'polystar_1s.png')
    (Join-Path $output 'polystar_3s.png')
    (Join-Path $output 'polystar_5s.png')
)
foreach ($file in $expected) {
    if (-not (Test-Path -LiteralPath $file) -or (Get-Item -LiteralPath $file).Length -eq 0) {
        throw "Expected capture output is missing or empty: $file"
    }
}

Write-Host "MAME capture complete: $output"
