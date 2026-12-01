# Installation d'AudioProtheses : débloque les fichiers, vérifie la compilation,
# crée les raccourcis du Bureau (l'app, et « Mettre à jour AudioProtheses ») et (sauf -SansDemarrageAuto)
# celui du démarrage automatique.
# Aucun droit administrateur : seuls le Bureau et le dossier Démarrage de l'utilisateur sont touchés.
param(
    [switch]$SansDemarrageAuto,
    [Parameter(DontShow)][string]$DossierBureau = [Environment]::GetFolderPath('Desktop'),
    [Parameter(DontShow)][string]$DossierDemarrage = [Environment]::GetFolderPath('Startup')
)

$ErrorActionPreference = 'Stop'
$appDir = $PSScriptRoot

Write-Host ''
Write-Host 'Installation d''AudioProtheses'
Write-Host '-----------------------------'

try {
    # 1. Déblocage (fichiers venus d'un mail, d'OneDrive ou d'un zip).
    Get-ChildItem -LiteralPath $appDir -Recurse -File | Unblock-File
    Write-Host '[1/3] Fichiers débloqués.'

    # 2. Compilation de contrôle : on voit tout de suite si quelque chose ne va pas.
    . (Join-Path $appDir 'scripts\Import-Sources.ps1')
    Import-Sources -Root $appDir
    Write-Host '[2/3] Le programme se compile correctement.'

    # 3. Raccourcis.
    [AudioProtheses.Ui.StartupShortcut]::CreateDesktop($appDir, $DossierBureau)
    Write-Host ('[3/3] Raccourci créé sur le Bureau : ' + (Join-Path $DossierBureau 'AudioProtheses.lnk'))
    if (Test-Path -LiteralPath (Join-Path $appDir 'Mettre-a-jour.bat')) {
        [AudioProtheses.Ui.StartupShortcut]::CreateUpdater($appDir, $DossierBureau)
        Write-Host ('      Raccourci de mise à jour : ' + (Join-Path $DossierBureau ([AudioProtheses.Ui.StartupShortcut]::UpdaterFileName)))
    } else {
        Write-Host '      Raccourci de mise à jour NON créé : Mettre-a-jour.bat est absent de ce dossier.' -ForegroundColor Yellow
        if (Test-Path -LiteralPath (Join-Path $appDir 'Mettre-a-jour.bat.txt')) {
            Write-Host '      Version mail : remets d''abord les vrais noms des .ps1.txt et .bat.txt (LISEZMOI.md, étape 3), puis relance Install.ps1.' -ForegroundColor Yellow
        }
    }
    [AudioProtheses.Ui.StartupShortcut]::Set((-not $SansDemarrageAuto), $appDir, $DossierDemarrage)
    if ($SansDemarrageAuto) {
        Write-Host '      Démarrage automatique : désactivé (raccourci retiré s''il existait).'
    } else {
        Write-Host ('      Démarrage automatique : activé : ' + (Join-Path $DossierDemarrage 'AudioProtheses.lnk'))
        Write-Host '      (Tu peux le désactiver dans la fenêtre, bouton des paramètres.)'
    }
} catch {
    Write-Host ''
    Write-Host ('ÉCHEC de l''installation : ' + $_.Exception.Message) -ForegroundColor Red
    Write-Host ($_ | Out-String)
    Read-Host 'Appuie sur Entrée pour fermer'
    exit 1
}

Write-Host ''
$r = Read-Host 'Lancer AudioProtheses maintenant ? (O/N)'
if ($r -match '^\s*[oOyY]') {
    $ps1 = Join-Path $appDir 'AudioProtheses.ps1'
    $conhost = Join-Path ([Environment]::GetFolderPath('System')) 'conhost.exe'
    Start-Process -FilePath $conhost -WorkingDirectory $appDir `
        -ArgumentList ('powershell.exe -NoProfile -WindowStyle Hidden -File "' + $ps1 + '"')
    Write-Host 'AudioProtheses démarre : cherche l''icône ronde près de l''horloge.'
} else {
    Write-Host 'D''accord. Pour lancer plus tard : double-clique sur le raccourci AudioProtheses du Bureau.'
}
