# Uninstall every .NET SDK/runtime older than .NET 11 (6.x, 9.x, 10.x), keeping 11.x.
# Run from an elevated PowerShell:
#   powershell -ExecutionPolicy Bypass -File .\tools\remove-old-dotnet.ps1 -Preview   # preview
#   powershell -ExecutionPolicy Bypass -File .\tools\remove-old-dotnet.ps1          # do it
# The script asks for a confirmation before uninstalling anything.

[CmdletBinding()]
param(
    [switch]$Preview
)

$ErrorActionPreference = 'Stop'

function Test-Admin {
    $id = [Security.Principal.WindowsIdentity]::GetCurrent()
    return ([Security.Principal.WindowsPrincipal]$id).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
}

if (-not (Test-Admin)) {
    Write-Host 'Ce script doit etre lance en administrateur (clic droit > Executer en tant qu administrateur).' -ForegroundColor Red
    exit 2
}

$keepMajor = 11

# Only entries whose version number is the "Microsoft .NET ... - X.Y.Z" style count.
# Workload manifests such as "Microsoft.NET.Workload.Mono.Toolchain.net9.Manifest-11.0.100"
# carry the owning SDK version (11.x) and must be kept.
$patterns = @(
    '^Microsoft \.NET SDK (\d+\.\d+\.\d+)',
    '^Microsoft \.NET Runtime - (\d+\.\d+\.\d+)',
    '^Microsoft \.NET Host - (\d+\.\d+\.\d+)',
    '^Microsoft \.NET Host FX Resolver - (\d+\.\d+\.\d+)',
    '^Microsoft \.NET AppHost Pack - (\d+\.\d+\.\d+)',
    '^Microsoft \.NET Targeting Pack - (\d+\.\d+\.\d+)',
    '^Microsoft \.NET Standard Targeting Pack - (\d+\.\d+\.\d+)',
    '^Microsoft \.NET (\d+\.\d+) Templates (\d+\.\d+\.\d+)',
    '^Microsoft \.NET Toolset (\d+\.\d+\.\d+)',
    '^Microsoft ASP\.NET Core Runtime - (\d+\.\d+\.\d+)',
    '^Microsoft ASP\.NET Core Targeting Pack - (\d+\.\d+\.\d+)',
    '^Microsoft ASP\.NET Core (\d+\.\d+\.\d+) Shared Framework',
    '^Microsoft ASP\.NET Core (\d+\.\d+\.\d+) Targeting Pack'
)

$products = Get-ItemProperty 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\*', `
    'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\*' -ErrorAction SilentlyContinue

$toRemove = @()
foreach ($p in $products) {
    if (-not $p.DisplayName) { continue }
    foreach ($pattern in $patterns) {
        if ($p.DisplayName -match $pattern) {
            $version = if ($Matches.Count -gt 1) { $Matches[1] } else { $null }
            # For "Microsoft .NET 9.0 Templates 9.0.319" the version is the 2nd group.
            if ($p.DisplayName -match 'Templates' -and $Matches.Count -gt 2) { $version = $Matches[2] }
            if ($version -and ([int]($version.Split('.')[0])) -lt $keepMajor) {
                $toRemove += $p
            }
            break
        }
    }
}

if ($toRemove.Count -eq 0) {
    Write-Host 'Aucun produit .NET < 11 trouve.' -ForegroundColor Yellow
    exit 0
}

Write-Host ("Produits .NET a desinstaller ({0}) :" -f $toRemove.Count) -ForegroundColor Cyan
foreach ($p in ($toRemove | Sort-Object DisplayName -Unique)) {
    Write-Host ("  - {0}" -f $p.DisplayName)
}

if ($Preview) {
    Write-Host 'Mode -Preview : aucune desinstallation effectuee.' -ForegroundColor Yellow
    exit 0
}

$confirm = Read-Host 'Confirmer la desinstallation de ces produits ? (oui/non)'
if ($confirm -ne 'oui') {
    Write-Host 'Annule.' -ForegroundColor Yellow
    exit 0
}

$seen = @{}
foreach ($p in ($toRemove | Sort-Object DisplayName)) {
    $key = $p.DisplayName + '|' + $p.UninstallString
    if ($seen.ContainsKey($key)) { continue }
    $seen[$key] = $true

    Write-Host ("Desinstallation : {0}" -f $p.DisplayName) -ForegroundColor Cyan
    $cmd = $p.UninstallString

    if ($cmd -match 'MsiExec\.exe\s+/[XI](\{[0-9A-Fa-f-]+\})') {
        Start-Process -FilePath 'msiexec.exe' -ArgumentList ("/x {0} /qn /norestart" -f $Matches[1]) -Wait -NoNewWindow
        continue
    }

    # dotnet-sdk-*.exe / dotnet-runtime-*.exe / dotnet-host-*.exe style uninstallers.
    if ($cmd -match '^"([^"]+)"\s*(.*)$') {
        $exe = $Matches[1]; $rest = $Matches[2]
    } else {
        $parts = $cmd -split '\s+', 2
        $exe = $parts[0]; $rest = if ($parts.Count -gt 1) { $parts[1] } else { '' }
    }
    if ($rest -notmatch '/uninstall') { $rest = ($rest + ' /uninstall').Trim() }
    if ($rest -notmatch '/quiet|/qn') { $rest += ' /quiet /norestart' }
    Start-Process -FilePath $exe -ArgumentList $rest -Wait -NoNewWindow
}

Write-Host ''
Write-Host 'Verification finale :' -ForegroundColor Cyan
& 'C:\Program Files\dotnet\dotnet.exe' --list-sdks
& 'C:\Program Files\dotnet\dotnet.exe' --list-runtimes
Write-Host 'Termine. Le SDK 11 est conserve.'
