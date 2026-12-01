# Met à jour AudioProtheses depuis GitHub (dépôt public JLCHAUD/AudioProtheses, branche main).
# Lancé par Mettre-a-jour.bat (raccourci Bureau « Mettre à jour AudioProtheses »).
#
# Ordre voulu : tout ce qui peut échouer (réseau, archive, compilation) se fait AVANT de fermer l'app.
# La copie garde une sauvegarde (dossier sauvegardes-maj\ de l'app) et se défait si elle échoue.
# Liste blanche : seuls les fichiers que livre scripts\Package.ps1 sont copiés ; le reste de l'archive est ignoré,
# et rien hors de cette liste n'est touché dans le dossier de l'app. src\ appartient à l'app : il est aligné sur
# l'archive (un .cs retiré ou renommé casserait la compilation) ; les fichiers en trop vont dans la sauvegarde.
# Jamais touché : %APPDATA%\AudioProtheses (réglages, préréglages).
# Toujours fait à la fin (sauf -SansAppli) : relancer l'app réduite près de l'horloge, comme au démarrage de session.
#
# Ce script peut se remplacer lui-même pendant la copie : sans danger, PowerShell a lu et analysé
# tout le fichier avant d'exécuter la première ligne.
param(
    [switch]$Force,                                       # mettre à jour même si version.txt dit « déjà à jour »
    [Parameter(DontShow)][string]$SourceZip = '',         # tests : zip local au lieu de GitHub (aucun accès réseau)
    [Parameter(DontShow)][string]$DossierApp = '',        # tests : dossier à mettre à jour (défaut : celui du script)
    [Parameter(DontShow)][switch]$SansAppli               # tests : ne ferme ni ne relance l'app
)

$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'   # la barre de progression d'Invoke-WebRequest ralentit énormément PowerShell 5.1

$depot = 'JLCHAUD/AudioProtheses'
$branche = 'main'
# Liste blanche = ce que livre scripts\Package.ps1 (test UpdateTests.UpdateInstallsExactlyWhatPackageShips).
$fichiersApp = @('AudioProtheses.ps1', 'Install.ps1', 'Mettre-a-jour.ps1', 'Mettre-a-jour.bat', 'LISEZMOI.md', 'scripts\Import-Sources.ps1')
$dossierCode = 'src'            # possédé par l'app : aligné sur l'archive ; seuls les .cs en sont copiés
$nomSauvegardes = 'sauvegardes-maj'
$garderSauvegardes = 3
$nomMutex = 'Local\AudioProtheses.SingleInstance'
$nomQuitter = 'Local\AudioProtheses.Quit'   # = SingleInstance.QuitName (src\Ui\SingleInstance.cs)

if (-not $DossierApp) { $DossierApp = $PSScriptRoot }
$DossierApp = [IO.Path]::GetFullPath($DossierApp)
$fichierVersion = Join-Path $DossierApp 'version.txt'
$lanceurApp = Join-Path $DossierApp 'AudioProtheses.ps1'

function Write-Etape([string]$texte) { Write-Host $texte -ForegroundColor Cyan }

# ------------------------------------------------------------------ l'app qui tourne

# Seulement les powershell qui exécutent le lanceur de CE dossier (chemin complet dans la ligne de commande).
function Get-ProcessusApp {
    try {
        @(Get-CimInstance -ClassName Win32_Process -Filter "Name='powershell.exe'" | Where-Object {
            $_.ProcessId -ne $PID -and $_.CommandLine -and
            $_.CommandLine.IndexOf($lanceurApp, [StringComparison]::OrdinalIgnoreCase) -ge 0
        })
    } catch { @() }
}

function Test-AppLancee {
    try {
        $m = [Threading.Mutex]::OpenExisting($nomMutex)
        $m.Dispose()
        return $true
    } catch { }
    return ((Get-ProcessusApp).Count -gt 0)
}

function Wait-AppFermee([int]$secondes) {
    $fin = (Get-Date).AddSeconds($secondes)
    while ((Get-Date) -lt $fin) {
        if (-not (Test-AppLancee)) { return $true }
        Start-Sleep -Milliseconds 300
    }
    return (-not (Test-AppLancee))
}

# Lève une erreur si l'app refuse de se fermer (rien n'a encore été copié).
function Close-App {
    if (-not (Test-AppLancee)) {
        Write-Host '      AudioProtheses n''était pas lancée.'
        return
    }
    # 1. Sortie propre : même chemin que « Quitter » (réglages enregistrés, son arrêté sans clic).
    $signale = $false
    try {
        $ev = [Threading.EventWaitHandle]::OpenExisting($nomQuitter)
        [void]$ev.Set()
        $ev.Dispose()
        $signale = $true
    } catch { }
    if ($signale) {
        Write-Host '      Demande de fermeture envoyée à AudioProtheses…'
        if (Wait-AppFermee 15) { Write-Host '      AudioProtheses est fermée.'; return }
    }
    # 2. Dernier recours (version d'avant ce script, sans canal « quitter », ou app bloquée).
    Write-Host '      Fermeture forcée d''AudioProtheses…'
    Get-ProcessusApp | ForEach-Object {
        try { Stop-Process -Id $_.ProcessId -Force -ErrorAction Stop } catch { }
    }
    if (Wait-AppFermee 10) { Write-Host '      AudioProtheses est fermée.'; return }
    throw 'AudioProtheses refuse de se fermer. Quitte-la toi-même (clic droit sur l''icône près de l''horloge → Quitter), puis relance la mise à jour.'
}

function Start-App {
    $conhost = Join-Path ([Environment]::GetFolderPath('System')) 'conhost.exe'
    Start-Process -FilePath $conhost -WorkingDirectory $DossierApp `
        -ArgumentList ('powershell.exe -NoProfile -WindowStyle Hidden -File "' + $lanceurApp + '" -Minimized')
    Write-Host '      AudioProtheses redémarre : son icône revient près de l''horloge dans quelques secondes.'
}

# ------------------------------------------------------------------ version

function Initialize-Reseau {
    # GitHub n'accepte que TLS 1.2+ ; PowerShell 5.1 ne l'active pas toujours seul.
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    # Réseau d'entreprise : proxy système, avec les identifiants Windows de la session.
    $proxy = [Net.WebRequest]::GetSystemWebProxy()
    $proxy.Credentials = [Net.CredentialCache]::DefaultNetworkCredentials
    [Net.WebRequest]::DefaultWebProxy = $proxy
}

# Numéro (SHA) du dernier commit de main. D'abord par le protocole git (info/refs, pas de quota),
# puis par l'API (60 appels/h par adresse IP : souvent épuisée derrière le réseau d'une entreprise).
function Get-DernierCommit {
    try {
        $r = Invoke-WebRequest -UseBasicParsing -TimeoutSec 30 -Headers @{ 'User-Agent' = 'AudioProtheses-MiseAJour' } `
            -Uri ('https://github.com/' + $depot + '.git/info/refs?service=git-upload-pack')
        $c = $r.Content
        if ($c -is [byte[]]) { $c = [Text.Encoding]::ASCII.GetString($c) }
        $m = [regex]::Match([string]$c, '([0-9a-f]{40}) refs/heads/' + $branche + '(?=\s|\x00|$)')
        if ($m.Success) { return $m.Groups[1].Value }
    } catch { }
    try {
        $r = Invoke-RestMethod -UseBasicParsing -TimeoutSec 30 -Uri ('https://api.github.com/repos/' + $depot + '/commits/' + $branche) `
            -Headers @{ 'User-Agent' = 'AudioProtheses-MiseAJour'; 'Accept' = 'application/vnd.github+json' }
        $sha = [string]$r.sha
        if ($sha -match '^[0-9a-f]{40}$') { return $sha }
    } catch { }
    Write-Host '      (Numéro de version indisponible pour l''instant : on le lira dans l''archive.)'
    return ''
}

# GitHub (git archive) écrit le SHA du commit en commentaire de fin du zip.
function Get-ShaDuZip([string]$zip) {
    $fs = [IO.File]::OpenRead($zip)
    try {
        $n = [int][Math]::Min($fs.Length, 65557)
        [void]$fs.Seek(-$n, [IO.SeekOrigin]::End)
        $buf = New-Object byte[] $n
        $lu = 0
        while ($lu -lt $n) { $k = $fs.Read($buf, $lu, $n - $lu); if ($k -le 0) { break }; $lu += $k }
        for ($i = $n - 22; $i -ge 0; $i--) {
            if ($buf[$i] -eq 0x50 -and $buf[$i + 1] -eq 0x4B -and $buf[$i + 2] -eq 5 -and $buf[$i + 3] -eq 6) {
                $len = [int]$buf[$i + 20] + 256 * [int]$buf[$i + 21]
                if ($len -gt 0 -and $i + 22 + $len -le $n) {
                    $c = [Text.Encoding]::ASCII.GetString($buf, $i + 22, $len).Trim()
                    if ($c -match '^[0-9a-f]{40}$') { return $c }
                }
                return ''
            }
        }
    } finally { $fs.Dispose() }
    return ''
}

function Get-VersionInstallee {
    if (-not (Test-Path -LiteralPath $fichierVersion)) { return '' }
    try { return ([IO.File]::ReadAllLines($fichierVersion)[0]).Trim() } catch { return '' }
}

function Exit-DejaAJour {
    Write-Host ''
    Write-Host 'AudioProtheses est déjà à jour. Rien à faire.' -ForegroundColor Green
    Write-Host '(Pour réinstaller quand même : powershell -NoProfile -File .\Mettre-a-jour.ps1 -Force)'
}

# ------------------------------------------------------------------ copie

function Get-Relatif([string]$base, [string]$plein) {
    return $plein.Substring($base.Length).TrimStart('\', '/')
}

function Test-MemeContenu([string]$a, [string]$b) {
    if ((Get-Item -LiteralPath $a -Force).Length -ne (Get-Item -LiteralPath $b -Force).Length) { return $false }
    return ((Get-FileHash -LiteralPath $a -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $b -Algorithm SHA256).Hash)
}

# Ce que la mise à jour va faire : fichiers à copier (absents ou différents), fichiers de src\ à retirer.
function Get-Plan([string]$source) {
    $livres = New-Object System.Collections.ArrayList
    foreach ($rel in $fichiersApp) {
        if (Test-Path -LiteralPath (Join-Path $source $rel) -PathType Leaf) { [void]$livres.Add($rel) }
    }
    $srcNeuf = Join-Path $source $dossierCode
    if (Test-Path -LiteralPath $srcNeuf) {
        Get-ChildItem -LiteralPath $srcNeuf -Recurse -File -Filter '*.cs' -Force | Sort-Object FullName | ForEach-Object {
            [void]$livres.Add((Get-Relatif $source $_.FullName))
        }
    }
    $copier = New-Object System.Collections.ArrayList
    foreach ($rel in $livres) {
        $dest = Join-Path $DossierApp $rel
        # Fichier identique (le .bat en particulier, que cmd relit pendant qu'il tourne) : on n'y touche pas.
        if ((Test-Path -LiteralPath $dest -PathType Leaf) -and (Test-MemeContenu (Join-Path $source $rel) $dest)) { continue }
        [void]$copier.Add($rel)
    }
    $retirer = New-Object System.Collections.ArrayList
    $srcApp = Join-Path $DossierApp $dossierCode
    if (Test-Path -LiteralPath $srcApp) {
        $garde = @{}
        foreach ($rel in $livres) { $garde[$rel.ToLowerInvariant()] = $true }
        Get-ChildItem -LiteralPath $srcApp -Recurse -File -Force | Sort-Object FullName | ForEach-Object {
            $rel = Get-Relatif $DossierApp $_.FullName
            if (-not $garde.ContainsKey($rel.ToLowerInvariant())) { [void]$retirer.Add($rel) }
        }
    }
    return New-Object PSObject -Property @{ Copier = $copier; Retirer = $retirer }
}

# Défait ce qui a été fait (dans l'ordre inverse). Renvoie la liste des fichiers qui n'ont pas pu être remis.
function Undo-Copie($faits, [string]$sauvegarde) {
    $echecs = New-Object System.Collections.ArrayList
    for ($i = $faits.Count - 1; $i -ge 0; $i--) {
        $f = $faits[$i]
        $dest = Join-Path $DossierApp $f.Rel
        $sv = Join-Path $sauvegarde $f.Rel
        try {
            switch ($f.Type) {
                'remplace' {
                    # Déjà identique (la copie a échoué avant d'écrire, ex. fichier verrouillé) : rien à remettre.
                    $identique = $false
                    try { $identique = Test-MemeContenu $sv $dest } catch { }
                    if (-not $identique) { [IO.File]::Copy($sv, $dest, $true) }
                }
                'nouveau'  { if ([IO.File]::Exists($dest)) { [IO.File]::Delete($dest) } }
                'retire'   { [IO.File]::Move($sv, $dest) }
            }
        } catch {
            [void]$echecs.Add($f.Rel + ' (' + $_.Exception.Message + ')')
        }
    }
    return ,$echecs
}

# Applique le plan. En cas d'échec : défait tout, puis lève une erreur ; $script:etat dit si la remise en place est complète.
function Invoke-Plan($plan, [string]$source, [string]$sauvegarde) {
    $faits = New-Object System.Collections.ArrayList
    try {
        # 1. src\ : les fichiers en trop partent dans la sauvegarde (restaurables, jamais effacés).
        foreach ($rel in $plan.Retirer) {
            $sv = Join-Path $sauvegarde $rel
            [void](New-Item -ItemType Directory -Path (Split-Path -Parent $sv) -Force)
            [IO.File]::Move((Join-Path $DossierApp $rel), $sv)
            [void]$faits.Add(@{ Type = 'retire'; Rel = $rel })
        }
        # 2. Copie des fichiers livrés, l'ancien contenu d'abord mis en sauvegarde.
        foreach ($rel in $plan.Copier) {
            $dest = Join-Path $DossierApp $rel
            if (Test-Path -LiteralPath $dest -PathType Leaf) {
                $sv = Join-Path $sauvegarde $rel
                [void](New-Item -ItemType Directory -Path (Split-Path -Parent $sv) -Force)
                [IO.File]::Copy($dest, $sv, $true)
                [void]$faits.Add(@{ Type = 'remplace'; Rel = $rel })
                $item = Get-Item -LiteralPath $dest -Force
                if ($item.IsReadOnly) { $item.IsReadOnly = $false }
            } else {
                [void](New-Item -ItemType Directory -Path (Split-Path -Parent $dest) -Force)
                [void]$faits.Add(@{ Type = 'nouveau'; Rel = $rel })
            }
            [IO.File]::Copy((Join-Path $source $rel), $dest, $true)
        }
    } catch {
        $cause = $_.Exception.Message
        $echecs = Undo-Copie $faits $sauvegarde
        if ($echecs.Count -eq 0) {
            $script:etat = 'restauree'
            throw ('La copie a échoué (' + $cause + ').')
        }
        $script:etat = 'incomplete'
        $script:echecsRestauration = $echecs
        throw ('La copie a échoué (' + $cause + '), et ' + $echecs.Count + ' fichier(s) n''ont pas pu être remis en place.')
    }
}

function Remove-SauvegardesAnciennes {
    $racine = Join-Path $DossierApp $nomSauvegardes
    if (-not (Test-Path -LiteralPath $racine)) { return }
    $dossiers = @(Get-ChildItem -LiteralPath $racine -Directory | Sort-Object Name -Descending)
    for ($i = $garderSauvegardes; $i -lt $dossiers.Count; $i++) {
        Remove-Item -LiteralPath $dossiers[$i].FullName -Recurse -Force -ErrorAction SilentlyContinue
    }
}

function Remove-DossierSiVide([string]$d) {
    if ((Test-Path -LiteralPath $d) -and -not (Get-ChildItem -LiteralPath $d -Recurse -File -Force)) {
        Remove-Item -LiteralPath $d -Recurse -Force -ErrorAction SilentlyContinue
    }
}

# ------------------------------------------------------------------ déroulé

Write-Host ''
Write-Host 'Mise à jour d''AudioProtheses'
Write-Host '----------------------------'
Write-Host ('Dossier de l''app : ' + $DossierApp)
Write-Host 'Ne ferme pas cette fenêtre avant le message de fin.'

$travail = Join-Path $env:TEMP ('AudioProtheses-maj-' + [Guid]::NewGuid().ToString('N'))
$sauvegarde = Join-Path (Join-Path $DossierApp $nomSauvegardes) ((Get-Date).ToString('yyyy-MM-dd_HHmmss', [Globalization.CultureInfo]::InvariantCulture))
$etat = 'rien'                 # rien | restauree | incomplete | installee
$etapeEnCours = ''
$echecsRestauration = @()
$relancer = $false             # vrai dès la fermeture de l'app : elle est (re)lancée à la fin
$code = 0
try {
    if (-not (Test-Path -LiteralPath $lanceurApp)) {
        throw ('Ce dossier ne contient pas AudioProtheses.ps1 : ' + $DossierApp + '. Lance la mise à jour depuis le dossier de l''app.')
    }
    $installee = Get-VersionInstallee

    # 1. Quelle version ?
    $sha = ''
    if ($SourceZip) {
        Write-Etape '[1/5] Archive locale (pas de GitHub).'
    } else {
        Write-Etape '[1/5] Recherche de la dernière version sur GitHub…'
        Initialize-Reseau
        $sha = Get-DernierCommit
        if ($sha) {
            Write-Host ('      Dernière version : ' + $sha.Substring(0, 7))
            if (-not $Force -and $sha -eq $installee) { Exit-DejaAJour; exit 0 }
        }
    }

    # 2. Téléchargement (dans un dossier neuf sous TEMP).
    New-Item -ItemType Directory -Path $travail -Force | Out-Null
    $zip = Join-Path $travail 'AudioProtheses.zip'
    if ($SourceZip) {
        Write-Etape '[2/5] Lecture de l''archive locale…'
        if (-not (Test-Path -LiteralPath $SourceZip -PathType Leaf)) { throw ('Archive introuvable : ' + $SourceZip) }
        Copy-Item -LiteralPath $SourceZip -Destination $zip
        $origine = 'zip local'
    } else {
        Write-Etape '[2/5] Téléchargement depuis GitHub…'
        # Par SHA quand on le connaît : la version annoncée, et pas une plus récente publiée entre-temps.
        $url = 'https://github.com/' + $depot + '/archive/refs/heads/' + $branche + '.zip'
        if ($sha) { $url = 'https://github.com/' + $depot + '/archive/' + $sha + '.zip' }
        try {
            Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $zip -TimeoutSec 120 `
                -Headers @{ 'User-Agent' = 'AudioProtheses-MiseAJour' }
        } catch {
            throw ('Impossible de télécharger depuis GitHub (réseau, proxy de l''entreprise ou GitHub inaccessible) : ' + $_.Exception.Message)
        }
        $origine = $url
        Write-Host ('      Téléchargé : ' + [Math]::Round((Get-Item -LiteralPath $zip).Length / 1KB) + ' Ko')
    }
    $shaZip = Get-ShaDuZip $zip
    if ($shaZip) {
        if (-not $sha) {
            Write-Host ('      Version de l''archive : ' + $shaZip.Substring(0, 7))
            if (-not $Force -and $shaZip -eq $installee) { Exit-DejaAJour; exit 0 }
        }
        $sha = $shaZip
    }

    # 3. Extraction et contrôle : la nouvelle version doit se compiler avant qu'on touche à quoi que ce soit.
    Write-Etape '[3/5] Vérification de la nouvelle version…'
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $extrait = Join-Path $travail 'extrait'
    try { [IO.Compression.ZipFile]::ExtractToDirectory($zip, $extrait) }
    catch { throw ('L''archive est illisible : ' + $_.Exception.Message) }
    $source = $extrait
    $racine = @(Get-ChildItem -LiteralPath $extrait -Force)
    if ($racine.Count -eq 1 -and $racine[0].PSIsContainer) { $source = $racine[0].FullName }   # dossier « AudioProtheses-main »
    if (-not (Test-Path -LiteralPath (Join-Path $source 'AudioProtheses.ps1')) -or
        -not (Test-Path -LiteralPath (Join-Path $source 'scripts\Import-Sources.ps1'))) {
        throw 'L''archive ne contient pas AudioProtheses (AudioProtheses.ps1 ou scripts\Import-Sources.ps1 manquant).'
    }
    # Compilation dans un powershell séparé (Add-Type ne se refait pas dans une même session), par un petit
    # script local : -File plutôt que -EncodedCommand, que les antivirus d'entreprise prennent pour une attaque.
    $verif = Join-Path $travail 'verifier-compilation.ps1'
    $texteVerif = "param([string]`$Racine)`r`n`$ProgressPreference = 'SilentlyContinue'`r`n" +
        "try { . (Join-Path `$Racine 'scripts\Import-Sources.ps1'); Import-Sources -Root `$Racine; exit 0 }`r`n" +
        "catch { Write-Host (`$_ | Out-String); exit 1 }`r`n"
    [IO.File]::WriteAllText($verif, $texteVerif, (New-Object Text.UTF8Encoding $true))
    $sortie = & powershell.exe -NoProfile -NonInteractive -File $verif -Racine $source
    if ($LASTEXITCODE -ne 0) {
        $sortie | ForEach-Object { Write-Host ('      ' + $_) }
        throw 'La nouvelle version ne se compile pas : elle n''est pas installée.'
    }
    Write-Host '      La nouvelle version se compile correctement.'
    $plan = Get-Plan $source

    # 4. Fermeture de l'app.
    Write-Etape '[4/5] Fermeture d''AudioProtheses…'
    if ($SansAppli) {
        Write-Host '      (-SansAppli : l''app n''est ni fermée ni relancée.)'
    } else {
        Close-App
        $relancer = $true
    }

    # 5. Copie (avec sauvegarde), puis déblocage et version.
    Write-Etape '[5/5] Installation des nouveaux fichiers…'
    Invoke-Plan $plan $source $sauvegarde
    $etat = 'installee'
    Write-Host ('      ' + $plan.Copier.Count + ' fichier(s) remplacé(s) ou ajouté(s), ' + $plan.Retirer.Count +
        ' ancien(s) fichier(s) de src\ mis de côté ; tes réglages ne sont pas touchés.')

    $etapeEnCours = 'déblocage des fichiers'
    $nonDebloques = 0
    foreach ($rel in $plan.Copier) {
        try { Unblock-File -LiteralPath (Join-Path $DossierApp $rel) -ErrorAction Stop } catch { $nonDebloques++ }
    }
    if ($nonDebloques -gt 0) {
        Write-Host ('      Attention : ' + $nonDebloques + ' fichier(s) n''ont pas pu être débloqués ; si l''app ne démarre pas, lance Install.ps1.') -ForegroundColor Yellow
    }

    $etapeEnCours = 'écriture de version.txt'
    $version = $sha
    if (-not $version) { $version = 'inconnue' }
    $date = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss', [Globalization.CultureInfo]::InvariantCulture)
    [IO.File]::WriteAllText($fichierVersion, ($version + "`r`n" + $date + "`r`n" + $origine + "`r`n"), (New-Object Text.UTF8Encoding $false))

    Remove-DossierSiVide $sauvegarde
    Remove-SauvegardesAnciennes
    Remove-DossierSiVide (Join-Path $DossierApp $nomSauvegardes)
    Write-Host ''
    $affiche = $version
    if ($sha) { $affiche = $sha.Substring(0, 7) }
    Write-Host ('Mise à jour terminée (version ' + $affiche + ').') -ForegroundColor Green
    if (Test-Path -LiteralPath $sauvegarde) { Write-Host ('Ancienne version sauvegardée dans : ' + $sauvegarde) }
} catch {
    $code = 1
    Write-Host ''
    Write-Host ('La mise à jour n''a pas abouti : ' + $_.Exception.Message) -ForegroundColor Red
    switch ($etat) {
        'rien' {
            Write-Host 'Rien n''a été touché : ton application installée est restée intacte.' -ForegroundColor Yellow
            Write-Host 'Si le problème vient du réseau, réessaie plus tard, ou demande le zip par mail (LISEZMOI.md, « Mettre à jour »).'
        }
        'restauree' {
            Write-Host 'L''ancienne version a été remise en place.' -ForegroundColor Yellow
            Remove-DossierSiVide $sauvegarde
            if (Test-Path -LiteralPath $sauvegarde) { Remove-Item -LiteralPath $sauvegarde -Recurse -Force -ErrorAction SilentlyContinue }
            Remove-DossierSiVide (Join-Path $DossierApp $nomSauvegardes)
        }
        'incomplete' {
            $relancer = $false   # installation mélangée : ne pas lancer une app qui risque de ne pas compiler
            Write-Host 'ATTENTION : l''ancienne version n''a pas pu être entièrement remise en place. Fichiers concernés :' -ForegroundColor Red
            $echecsRestauration | ForEach-Object { Write-Host ('   - ' + $_) -ForegroundColor Red }
            Write-Host ('La sauvegarde est conservée ici : ' + $sauvegarde) -ForegroundColor Yellow
            Write-Host ('Que faire : redémarre le PC puis relance la mise à jour. Si ça échoue encore, copie le contenu de ce dossier dans ' +
                $DossierApp + ' en acceptant de remplacer les fichiers.') -ForegroundColor Yellow
        }
        'installee' {
            Write-Host ('La nouvelle version est installée, mais l''étape « ' + $etapeEnCours + ' » a échoué.') -ForegroundColor Yellow
            Write-Host 'L''app devrait fonctionner ; relance la mise à jour plus tard pour terminer.'
        }
    }
} finally {
    # Relance même si l'app n'était pas lancée : à la fin d'une mise à jour, le son doit passer.
    if ($relancer) {
        try { Start-App } catch { Write-Host ('Relance impossible : ' + $_.Exception.Message + '. Double-clique sur le raccourci AudioProtheses.') -ForegroundColor Red }
    }
    if (Test-Path -LiteralPath $travail) { Remove-Item -LiteralPath $travail -Recurse -Force -ErrorAction SilentlyContinue }
}
exit $code
