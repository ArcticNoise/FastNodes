<#
.SYNOPSIS
  Builds the FastNodes Playground sample and launches it.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\run-playground.ps1
#>
[CmdletBinding()]
param(
    [ValidateSet('Release', 'Debug')]
    [string]$Configuration = 'Release'
)
Set-StrictMode -Version 2.0
$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'samples\FastNodes.Playground\FastNodes.Playground.csproj'

& dotnet build $project -c $Configuration
if ($LASTEXITCODE -ne 0) { throw "dotnet build failed (exit $LASTEXITCODE)" }

$exe = Get-ChildItem -Path (Join-Path $root "samples\FastNodes.Playground\bin\$Configuration") -Recurse -Filter 'FastNodes.Playground.exe' |
    Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (-not $exe) { throw 'FastNodes.Playground.exe not found after the build.' }

Write-Host "Starting $($exe.FullName)"
Start-Process -FilePath $exe.FullName -WorkingDirectory $exe.DirectoryName
