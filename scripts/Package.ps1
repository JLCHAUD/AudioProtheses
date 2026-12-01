# Produit dist\AudioProtheses-<aaaa-mm-jj>.zip : le lanceur, l'installeur, le mode d'emploi, la compilation commune et src\.
# Sans tests\, spike\, docs\ ni .git.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot

$stage = Join-Path $env:TEMP ('AudioProtheses-paquet-' + [Guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path (Join-Path $stage 'scripts') -Force | Out-Null
    foreach ($f in 'AudioProtheses.ps1', 'Install.ps1', 'LISEZMOI.md') {
        Copy-Item -LiteralPath (Join-Path $root $f) -Destination $stage
    }
    Copy-Item -LiteralPath (Join-Path $root 'scripts\Import-Sources.ps1') -Destination (Join-Path $stage 'scripts')
    Copy-Item -LiteralPath (Join-Path $root 'src') -Destination (Join-Path $stage 'src') -Recurse

    $dist = Join-Path $root 'dist'
    New-Item -ItemType Directory -Path $dist -Force | Out-Null
    $zip = Join-Path $dist ('AudioProtheses-' + (Get-Date -Format 'yyyy-MM-dd') + '.zip')
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    # Pas de Compress-Archive : sous PowerShell 5.1 il écrit des entrées avec « \ », contraire à la norme ZIP.
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::Open($zip, [IO.Compression.ZipArchiveMode]::Create)
    try {
        Get-ChildItem -LiteralPath $stage -Recurse -File | Sort-Object FullName | ForEach-Object {
            $entry = $_.FullName.Substring($stage.Length).TrimStart('\', '/').Replace('\', '/')
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_.FullName, $entry, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally {
        $archive.Dispose()
    }
    Write-Host ('Paquet créé : ' + $zip)
    Write-Host 'Rappel : après extraction, lancer Install.ps1 (voir LISEZMOI.md).'
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
