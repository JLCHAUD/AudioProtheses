# L'examen unique : BOM des .ps1, compilation (src + tests), exécution des tests.
param(
    [string]$Filter = '',
    [switch]$Device,
    [switch]$Inner
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

if (-not $Inner) {
    # 1. Le BOM de chaque .ps1 (hors spike\ et .superpowers\).
    $bad = @()
    Get-ChildItem -LiteralPath $root -Recurse -Filter '*.ps1' -File | ForEach-Object {
        $rel = $_.FullName.Substring($root.Length).TrimStart('\')
        if ($rel -like 'spike\*' -or $rel -like '.superpowers\*' -or $rel -like '.git\*') { return }
        $b = [IO.File]::ReadAllBytes($_.FullName)
        if ($b.Length -lt 3 -or $b[0] -ne 0xEF -or $b[1] -ne 0xBB -or $b[2] -ne 0xBF) { $bad += $rel }
    }
    if ($bad.Count -gt 0) {
        Write-Host 'ÉCHEC : BOM UTF-8 manquant dans :'
        $bad | ForEach-Object { Write-Host "  $_" }
        exit 1
    }

    # 2. Session neuve.
    $argList = @('-NoProfile', '-File', $PSCommandPath, '-Inner')
    if ($Filter) { $argList += @('-Filter', $Filter) }
    if ($Device) { $argList += '-Device' }
    & powershell.exe @argList
    exit $LASTEXITCODE
}

# 3. Mode interne : compiler puis exécuter.
# Les tests qui lancent des scripts (UpdateTests) trouvent le dépôt par cette variable.
$env:AUDIOPROTHESES_ROOT = $root
. (Join-Path $PSScriptRoot 'Import-Sources.ps1')
try {
    Import-Sources -Root $root -Tests
} catch {
    Write-Host 'ÉCHEC : la compilation a échoué.'
    # Add-Type détaille les erreurs dans l'enregistrement d'erreur.
    $_ | Out-String | Write-Host
    exit 1
}

$failures = [AudioProtheses.Tests.TestRunner]::Run($Filter, [bool]$Device, [Console]::Out)
if ($failures -gt 0) { exit 1 }
exit 0
