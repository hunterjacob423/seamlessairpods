<#
.SYNOPSIS
  Adds "Seamless AirPods" shortcuts to the desktop and the Start menu (which makes it searchable).

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\create-shortcuts.ps1
#>
param(
    [string]$ExePath = (Join-Path $PSScriptRoot '..\AirPodsTray\bin\Debug\net8.0-windows10.0.19041.0\AirPodsTray.exe')
)

$ErrorActionPreference = 'Stop'
$ExePath = [System.IO.Path]::GetFullPath($ExePath)
if (-not (Test-Path -LiteralPath $ExePath)) {
    throw "App not found at $ExePath. Build it first: dotnet build AirPodsTray"
}

$shell = New-Object -ComObject WScript.Shell
foreach ($folder in 'Desktop', 'Programs') {
    $path = Join-Path ([Environment]::GetFolderPath($folder)) 'Seamless AirPods.lnk'
    $shortcut = $shell.CreateShortcut($path)
    $shortcut.TargetPath = $ExePath
    $shortcut.WorkingDirectory = Split-Path $ExePath
    $shortcut.IconLocation = "$ExePath,0"
    $shortcut.Description = 'AirPods battery and connection'
    $shortcut.Save()
    Write-Output "Created $path"
}
