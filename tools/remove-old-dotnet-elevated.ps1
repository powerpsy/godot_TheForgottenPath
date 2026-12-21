$ErrorActionPreference = 'Stop'

# Self-elevating launcher: prompts UAC once, then runs remove-old-dotnet.ps1 elevated.
$script = Join-Path $PSScriptRoot 'remove-old-dotnet.ps1'
$id = [Security.Principal.WindowsIdentity]::GetCurrent()
$isAdmin = ([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)

if (-not $isAdmin) {
    Write-Host 'Demande d elevation (UAC) pour supprimer les anciens .NET SDK...' -ForegroundColor Cyan
    $extra = ''
    if ($args -contains '-Preview') { $extra = ' -Preview' }
    $arguments = "-NoProfile -ExecutionPolicy Bypass -File `"$script`"$extra"
    Start-Process -FilePath 'powershell.exe' -Verb RunAs -ArgumentList $arguments
    exit
}

& $script
if ($args -notcontains '-Preview') {
    Read-Host 'Appuie sur Entree pour fermer'
}