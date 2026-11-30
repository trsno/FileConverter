# Registers a published File Converter folder (default: the folder of this script) for the current user:
# shell extension COM registration (needs admin), HKCU\Software\FileConverter\Path, and default presets refresh.
# Usage (elevated): ./install.ps1 [-Folder C:\Warez\FileConverter] [-Uninstall]
param([string]$Folder = $PSScriptRoot, [switch]$Uninstall)
$ErrorActionPreference = 'Stop'
$regasm = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe'
$ext = Join-Path $Folder 'FileConverterExtension.dll'
$exe = Join-Path $Folder 'FileConverter.exe'

if ($Uninstall) {
    & $regasm /u $ext
    Remove-ItemProperty -Path 'HKCU:\Software\FileConverter' -Name Path -ErrorAction SilentlyContinue
    Write-Host 'Shell extension unregistered. Restart Explorer to unload it.'
    return
}

if (-not (Test-Path $exe) -or -not (Test-Path $ext)) { throw "FileConverter.exe / FileConverterExtension.dll not found in $Folder" }
& $regasm /codebase $ext
if ($LASTEXITCODE) { throw "RegAsm failed ($LASTEXITCODE)" }
New-Item -Path 'HKCU:\Software\FileConverter' -Force | Out-Null
Set-ItemProperty -Path 'HKCU:\Software\FileConverter' -Name Path -Value $exe
Start-Process $exe -ArgumentList '--post-install-init' -Wait
Write-Host "File Converter registered from $Folder."
