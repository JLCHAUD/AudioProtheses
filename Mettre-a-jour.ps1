# Met à jour AudioProtheses depuis GitHub (dépôt public JLCHAUD/AudioProtheses, branche main).
# Lancé par Mettre-a-jour.bat (raccourci Bureau « Mettre à jour AudioProtheses »).
#
# Ordre voulu : tout ce qui peut échouer (réseau, archive, compilation) se fait AVANT de fermer l'app ;
# en cas d'échec, l'app installée reste intacte. La copie garde une sauvegarde et se défait si elle échoue.
# Jamais touché : %APPDATA%\AudioProtheses (réglages, préréglages), les fichiers locaux en trop.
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
# Dossiers et fichiers de l'archive inutiles à l'exécution, jamais copiés (racine de l'archive seulement).
# .claude\ et .vscode\ : un hook ou une tâche glissés là ne doivent pas arriver sur le PC.
$dossiersExclus = @('spike', 'docs', 'dist', '.git', '.github', '.claude', '.vscode', '.superpowers')
$fichiersExclus = @('.gitattributes', '.gitignore', 'version.txt')
$nomMutex = 'Local\AudioProtheses.SingleInstance'
$nomQuitter = 'Local\AudioProtheses.Quit'   # = SingleInstance.QuitName (src\Ui\SingleInstance.cs)

if (-not $DossierApp) { $DossierApp = $PSScriptRoot }
$DossierApp = [IO.Path]::GetFullPath($DossierApp)
$fichierVersion = Join-Path $DossierApp 'version.txt'

function Write-Etape([string]$texte) { Write-Host $texte -ForegroundColor Cyan }

# ------------------------------------------------------------------ l'app qui tourne

function Get-ProcessusApp {
    try {
        @(Get-CimInstance -ClassName Win32_Process -Filter "Name='powershell.exe'" | Where-Object {
            $_.ProcessId -ne $PID -and $_.CommandLine -and
            $_.CommandLine -like '*AudioProtheses.ps1*' -and $_.CommandLine -notlike '*Mettre-a-jour*'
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

# Renvoie $true si l'app tournait. Lève une erreur si elle refuse de se fermer (rien n'a encore été copié).
function Close-App {
    if (-not (Test-AppLancee)) {
        Write-Host '      AudioProtheses n''était pas lancée.'
        return $false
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
        if (Wait-AppFermee 15) { Write-Host '      AudioProtheses est fermée.'; return $true }
    }
    # 2. Dernier recours (version d'avant ce script, sans canal « quitter », ou app bloquée).
    Write-Host '      Fermeture forcée d''AudioProtheses…'
    Get-ProcessusApp | ForEach-Object {
        try { Stop-Process -Id $_.ProcessId -Force -ErrorAction Stop } catch { }
    }
    if (Wait-AppFermee 10) { Write-Host '      AudioProtheses est fermée.'; return $true }
    throw 'AudioProtheses refuse de se fermer. Quitte-la toi-même (clic droit sur l''icône près de l''horloge → Quitter), puis relance la mise à jour.'
}

function Start-App {
    $ps1 = Join-Path $DossierApp 'AudioProtheses.ps1'
    $conhost = Join-Path ([Environment]::GetFolderPath('System')) 'conhost.exe'
    Start-Process -FilePath $conhost -WorkingDirectory $DossierApp `
        -ArgumentList ('powershell.exe -NoProfile -WindowStyle Hidden -File "' + $ps1 + '" -Minimized')
    Write-Host '      AudioProtheses redémarre : son icône revient près de l''horloge dans quelques secondes.'
}

# ------------------------------------------------------------------ réseau

function Initialize-Reseau {
    # GitHub n'accepte que TLS 1.2+ ; PowerShell 5.1 ne l'active pas toujours seul.
    [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12
    # Réseau d'entreprise : proxy système, avec les identifiants Windows de la session.
    $proxy = [Net.WebRequest]::GetSystemWebProxy()
    $proxy.Credentials = [Net.CredentialCache]::DefaultNetworkCredentials
    [Net.WebRequest]::DefaultWebProxy = $proxy
}

function Get-DernierCommit {
    try {
        $r = Invoke-RestMethod -UseBasicParsing -Uri ('https://api.github.com/repos/' + $depot + '/commits/' + $branche) `
            -Headers @{ 'User-Agent' = 'AudioProtheses-MiseAJour'; 'Accept' = 'application/vnd.github+json' } -TimeoutSec 30
        $sha = [string]$r.sha
        if ($sha -match '^[0-9a-f]{40}$') { return $sha }
    } catch {
        Write-Host ('      (Numéro de version indisponible : ' + $_.Exception.Message + ' — on télécharge quand même.)')
    }
    return ''
}

function Get-VersionInstallee {
    if (-not (Test-Path -LiteralPath $fichierVersion)) { return '' }
    try { return ([IO.File]::ReadAllLines($fichierVersion)[0]).Trim() } catch { return '' }
}

# ------------------------------------------------------------------ copie

function Get-Relatif([string]$base, [string]$plein) {
    return $plein.Substring($base.Length).TrimStart('\', '/')
}

function Test-Exclu([string]$relatif) {
    $parts = @($relatif -split '[\\/]')
    if ($parts.Count -gt 1 -and ($dossiersExclus -contains $parts[0])) { return $true }
    if ($parts.Count -eq 1 -and ($fichiersExclus -contains $parts[0])) { return $true }
    return $false
}

function Test-MemeContenu([string]$a, [string]$b) {
    if ((Get-Item -LiteralPath $a).Length -ne (Get-Item -LiteralPath $b).Length) { return $false }
    return ((Get-FileHash -LiteralPath $a -Algorithm SHA256).Hash -eq (Get-FileHash -LiteralPath $b -Algorithm SHA256).Hash)
}

# Copie source → $DossierApp en écrasant, sans rien supprimer. Échec : remet les anciens fichiers et relève l'erreur.
function Copy-Version([string]$source, [string]$sauvegarde) {
    $remplaces = New-Object System.Collections.ArrayList
    $nouveaux = New-Object System.Collections.ArrayList
    $n = 0
    try {
        foreach ($f in (Get-ChildItem -LiteralPath $source -Recurse -File -Force)) {
            $rel = Get-Relatif $source $f.FullName
            if (Test-Exclu $rel) { continue }
            $dest = Join-Path $DossierApp $rel
            if (Test-Path -LiteralPath $dest) {
                # Fichier identique (le .bat en particulier, que cmd relit pendant qu'il tourne) : on n'y touche pas.
                if (Test-MemeContenu $f.FullName $dest) { continue }
                $sv = Join-Path $sauvegarde $rel
                [void](New-Item -ItemType Directory -Path (Split-Path -Parent $sv) -Force)
                [IO.File]::Copy($dest, $sv, $true)
                [void]$remplaces.Add($rel)
                $item = Get-Item -LiteralPath $dest -Force
                if ($item.IsReadOnly) { $item.IsReadOnly = $false }
            } else {
                [void](New-Item -ItemType Directory -Path (Split-Path -Parent $dest) -Force)
                [void]$nouveaux.Add($rel)
            }
            [IO.File]::Copy($f.FullName, $dest, $true)
            $n++
        }
    } catch {
        $err = $_
        foreach ($rel in $remplaces) {
            try { [IO.File]::Copy((Join-Path $sauvegarde $rel), (Join-Path $DossierApp $rel), $true) } catch { }
        }
        foreach ($rel in $nouveaux) {
            try { [IO.File]::Delete((Join-Path $DossierApp $rel)) } catch { }
        }
        throw ('La copie a échoué (' + $err.Exception.Message + ') ; l''ancienne version a été remise en place.')
    }
    return $n
}

# ------------------------------------------------------------------ déroulé

Write-Host ''
Write-Host 'Mise à jour d''AudioProtheses'
Write-Host '----------------------------'
Write-Host ('Dossier de l''app : ' + $DossierApp)

$travail = Join-Path $env:TEMP ('AudioProtheses-maj-' + [Guid]::NewGuid().ToString('N'))
$relancer = $false   # vrai dès l'étape 4 : l'app est (re)lancée à la fin, quoi qu'il arrive ensuite
$code = 0
try {
    if (-not (Test-Path -LiteralPath (Join-Path $DossierApp 'AudioProtheses.ps1'))) {
        throw ('Ce dossier ne contient pas AudioProtheses.ps1 : ' + $DossierApp + '. Lance la mise à jour depuis le dossier de l''app.')
    }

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
            if (-not $Force -and $sha -eq (Get-VersionInstallee)) {
                Write-Host ''
                Write-Host 'AudioProtheses est déjà à jour. Rien à faire.' -ForegroundColor Green
                Write-Host '(Pour réinstaller quand même : powershell -NoProfile -File .\Mettre-a-jour.ps1 -Force)'
                exit 0
            }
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
        $ref = $branche
        if ($sha) { $ref = $sha }   # la version annoncée, et pas une plus récente publiée entre-temps
        $url = 'https://github.com/' + $depot + '/archive/' + $ref + '.zip'
        if (-not $sha) { $url = 'https://github.com/' + $depot + '/archive/refs/heads/' + $branche + '.zip' }
        try {
            Invoke-WebRequest -UseBasicParsing -Uri $url -OutFile $zip -TimeoutSec 120 `
                -Headers @{ 'User-Agent' = 'AudioProtheses-MiseAJour' }
        } catch {
            throw ('Impossible de télécharger depuis GitHub (réseau, proxy de l''entreprise ou GitHub inaccessible) : ' + $_.Exception.Message)
        }
        $origine = $url
        Write-Host ('      Téléchargé : ' + [Math]::Round((Get-Item -LiteralPath $zip).Length / 1KB) + ' Ko')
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
    $commande = "`$ProgressPreference = 'SilentlyContinue'; try { . '" + (Join-Path $source 'scripts\Import-Sources.ps1').Replace("'", "''") + "'; Import-Sources -Root '" +
        $source.Replace("'", "''") + "'; exit 0 } catch { Write-Host (`$_ | Out-String); exit 1 }"
    $sortie = & powershell.exe -NoProfile -NonInteractive -EncodedCommand ([Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($commande)))
    if ($LASTEXITCODE -ne 0) {
        $sortie | ForEach-Object { Write-Host ('      ' + $_) }
        throw 'La nouvelle version ne se compile pas : elle n''est pas installée.'
    }
    Write-Host '      La nouvelle version se compile correctement.'

    # 4. Fermeture de l'app.
    Write-Etape '[4/5] Fermeture d''AudioProtheses…'
    if ($SansAppli) {
        Write-Host '      (-SansAppli : l''app n''est ni fermée ni relancée.)'
    } else {
        [void](Close-App)
        $relancer = $true
    }

    # 5. Copie, déblocage, version.
    Write-Etape '[5/5] Installation des nouveaux fichiers…'
    $n = Copy-Version $source (Join-Path $travail 'ancien')
    Write-Host ('      ' + $n + ' fichier(s) remplacé(s) ou ajouté(s) ; tes fichiers en plus et tes réglages sont conservés.')
    Get-ChildItem -LiteralPath $DossierApp -Recurse -File | Unblock-File
    $version = $sha
    if (-not $version) { $version = 'inconnue' }
    $date = (Get-Date).ToString('yyyy-MM-dd HH:mm:ss', [Globalization.CultureInfo]::InvariantCulture)
    [IO.File]::WriteAllText($fichierVersion, ($version + "`r`n" + $date + "`r`n" + $origine + "`r`n"), (New-Object Text.UTF8Encoding $false))

    Write-Host ''
    $affiche = $version
    if ($sha) { $affiche = $sha.Substring(0, 7) }
    Write-Host ('Mise à jour terminée (version ' + $affiche + ').') -ForegroundColor Green
} catch {
    $code = 1
    Write-Host ''
    Write-Host ('La mise à jour n''a pas abouti : ' + $_.Exception.Message) -ForegroundColor Red
    Write-Host 'Ton application installée est restée intacte.' -ForegroundColor Yellow
    Write-Host 'Si le problème vient du réseau, réessaie plus tard, ou demande le zip par mail (LISEZMOI.md, « Mettre à jour »).'
} finally {
    # Relance toujours, même si l'app n'était pas lancée : à la fin d'une mise à jour, le son doit passer.
    # Nouvelle version si tout s'est bien passé, ancienne (remise en place) sinon.
    if ($relancer) {
        try { Start-App } catch { Write-Host ('Relance impossible : ' + $_.Exception.Message + '. Double-clique sur le raccourci AudioProtheses.') -ForegroundColor Red }
    }
    if (Test-Path -LiteralPath $travail) { Remove-Item -LiteralPath $travail -Recurse -Force -ErrorAction SilentlyContinue }
}

exit $code
