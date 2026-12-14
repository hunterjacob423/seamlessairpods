<#
  Installs, runs, updates and uninstalls the app, and fails if anything is wrong.
  Meant for a throwaway machine (GitHub Actions): it removes the app at the end.
#>
param([string]$Setup = (Join-Path $PSScriptRoot '..\dist\SeamlessAirPods-Setup.exe'))

$ErrorActionPreference = 'Stop'
$Setup = [System.IO.Path]::GetFullPath($Setup)
$dir = Join-Path $env:LOCALAPPDATA 'Programs\SeamlessAirPods'
$exe = Join-Path $dir 'AirPodsTray.exe'
$desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'Seamless AirPods.lnk'
$startMenu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Seamless AirPods.lnk'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'

function Assert([bool]$condition, [string]$what) {
    if (-not $condition) { throw "FAILED: $what" }
    Write-Output "ok: $what"
}
function Get-StartupEntry { (Get-ItemProperty $runKey -ErrorAction SilentlyContinue).SeamlessAirPods }
function Invoke-Setup([string]$path) {
    $p = Start-Process $path -ArgumentList '/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART' -Wait -PassThru
    Assert ($p.ExitCode -eq 0) "$(Split-Path $path -Leaf) exit code 0"
}

Write-Output '--- first install'
Invoke-Setup $Setup
Assert (Test-Path $exe) 'app installed'
Assert (Test-Path $desktop) 'desktop icon'
Assert (Test-Path $startMenu) 'Start menu entry'
Assert ((Get-StartupEntry) -eq "`"$exe`" --background") 'starts with Windows'

Write-Output '--- run without an installed .NET'
$env:DOTNET_ROOT = 'C:\does-not-exist'
$env:DOTNET_MULTILEVEL_LOOKUP = '0'
$app = Start-Process $exe -ArgumentList '--background' -PassThru
Start-Sleep 10
Assert (-not $app.HasExited) 'app keeps running'

Write-Output '--- update while running, with startup switched off by the user'
Start-Process $exe -ArgumentList '--autostart', 'off' -Wait
Assert (-not (Get-StartupEntry)) 'startup switched off'
Invoke-Setup $Setup
Assert $app.HasExited 'old copy closed'
Assert (Test-Path $exe) 'app still installed'
Assert (Test-Path $desktop) 'desktop icon kept'
Assert (-not (Get-StartupEntry)) 'startup stays off after update'

Write-Output '--- uninstall'
Start-Process $exe -ArgumentList '--autostart', 'on' -Wait
Start-Process $exe -ArgumentList '--background'
Start-Sleep 3
Invoke-Setup (Join-Path $dir 'unins000.exe')
Start-Sleep 3
Assert (-not (Test-Path $exe)) 'app removed'
Assert (-not (Test-Path $desktop)) 'desktop icon removed'
Assert (-not (Test-Path $startMenu)) 'Start menu entry removed'
Assert (-not (Get-StartupEntry)) 'startup entry removed'
Write-Output 'All installer checks passed.'
