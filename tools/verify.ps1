# One-shot verification: builds the game and runs the core tests with the installed .NET SDK 11.
# Usage: powershell -ExecutionPolicy Bypass -File .\tools\verify.ps1
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dotnet = 'C:\Program Files\dotnet\dotnet.exe'

Write-Host '== dotnet build (Godot project) =='
& $dotnet build (Join-Path $root 'ArannaLike.csproj') -nologo --verbosity quiet
if ($LASTEXITCODE -ne 0) { throw 'Game build failed.' }

Write-Host '== core tests =='
& $dotnet run --project (Join-Path $root '..\tests\Core.Tests\Core.Tests.csproj') --nologo
if ($LASTEXITCODE -ne 0) { throw 'Core tests failed.' }

Write-Host 'OK'
