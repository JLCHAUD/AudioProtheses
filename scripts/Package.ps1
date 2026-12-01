# Produit dist\AudioProtheses-<aaaa-mm-jj>.zip : le lanceur, l'installeur, la mise à jour (Mettre-a-jour.ps1/.bat),
# le mode d'emploi, la compilation commune et src\. Sans tests\, spike\, docs\ ni .git.
# -PourMail : produit dist\AudioProtheses-<aaaa-mm-jj>-mail.zip, où chaque .ps1 est renommé en .ps1.txt et chaque .bat
# en .bat.txt (Gmail et les messageries d'entreprise les refusent, même dans un zip). Voir LISEZMOI.md, « Version mail ».
param(
    [switch]$PourMail,
    [Parameter(DontShow)][string]$DossierSortie = ''   # tests : un dossier de sortie autre que dist
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not $DossierSortie) { $DossierSortie = Join-Path $root 'dist' }

$stage = Join-Path $env:TEMP ('AudioProtheses-paquet-' + [Guid]::NewGuid().ToString('N'))
try {
    # Même liste blanche que Mettre-a-jour.ps1 ($fichiersApp + les .cs de src\) : test UpdateInstallsExactlyWhatPackageShips.
    New-Item -ItemType Directory -Path (Join-Path $stage 'scripts') -Force | Out-Null
    foreach ($f in 'AudioProtheses.ps1', 'Install.ps1', 'Mettre-a-jour.ps1', 'Mettre-a-jour.bat', 'LISEZMOI.md') {
        Copy-Item -LiteralPath (Join-Path $root $f) -Destination $stage
    }
    Copy-Item -LiteralPath (Join-Path $root 'scripts\Import-Sources.ps1') -Destination (Join-Path $stage 'scripts')
    $srcRoot = Join-Path $root 'src'
    Get-ChildItem -LiteralPath $srcRoot -Recurse -File -Filter '*.cs' | ForEach-Object {
        $dest = Join-Path (Join-Path $stage 'src') $_.FullName.Substring($srcRoot.Length).TrimStart('\')
        New-Item -ItemType Directory -Path (Split-Path -Parent $dest) -Force | Out-Null
        Copy-Item -LiteralPath $_.FullName -Destination $dest
    }

    $dist = $DossierSortie
    New-Item -ItemType Directory -Path $dist -Force | Out-Null
    $suffix = ''
    if ($PourMail) { $suffix = '-mail' }
    $zip = Join-Path $dist ('AudioProtheses-' + (Get-Date -Format 'yyyy-MM-dd') + $suffix + '.zip')
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    # Pas de Compress-Archive : sous PowerShell 5.1 il écrit des entrées avec « \ », contraire à la norme ZIP.
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $archive = [IO.Compression.ZipFile]::Open($zip, [IO.Compression.ZipArchiveMode]::Create)
    try {
        Get-ChildItem -LiteralPath $stage -Recurse -File | Sort-Object FullName | ForEach-Object {
            $entry = $_.FullName.Substring($stage.Length).TrimStart('\', '/').Replace('\', '/')
            if ($PourMail -and ($entry.EndsWith('.ps1', [StringComparison]::OrdinalIgnoreCase) -or
                                $entry.EndsWith('.bat', [StringComparison]::OrdinalIgnoreCase))) { $entry += '.txt' }
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $_.FullName, $entry, [IO.Compression.CompressionLevel]::Optimal)
        }
    } finally {
        $archive.Dispose()
    }
    Write-Host ('Paquet créé : ' + $zip)
    if ($PourMail) {
        Write-Host 'Version mail : après extraction, remettre les noms .ps1 et .bat puis lancer Install.ps1 (voir LISEZMOI.md, « Version mail »).'
    } else {
        Write-Host 'Rappel : après extraction, lancer Install.ps1 (voir LISEZMOI.md).'
    }
} finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}
