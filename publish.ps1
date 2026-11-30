# Builds File Converter (.NET 10 app + .NET Framework 4.8 shell extension) into one folder.
# Usage: ./publish.ps1 [-Output C:\Warez\FileConverter]
param([string]$Output = (Join-Path $PSScriptRoot 'publish'))
$ErrorActionPreference = 'Stop'

dotnet publish (Join-Path $PSScriptRoot 'Application\FileConverter\FileConverter.csproj') -c Release -o $Output
if ($LASTEXITCODE) { throw "dotnet publish failed ($LASTEXITCODE)" }

# The Explorer extension stays .NET Framework (SharpShell, loaded in-process by Explorer).
$extOut = Join-Path $PSScriptRoot 'Application\FileConverterExtension\bin\Release\net48'
dotnet build (Join-Path $PSScriptRoot 'Application\FileConverterExtension\FileConverterExtension.csproj') -c Release
if ($LASTEXITCODE) { throw "extension build failed ($LASTEXITCODE)" }
Copy-Item (Join-Path $extOut 'FileConverterExtension.dll'), (Join-Path $extOut 'SharpShell.dll') $Output -Force

Copy-Item (Join-Path $PSScriptRoot 'CHANGELOG.md'), (Join-Path $PSScriptRoot 'LICENSE.md'), (Join-Path $PSScriptRoot 'README.md') $Output -Force
Write-Host "Published to $Output"
