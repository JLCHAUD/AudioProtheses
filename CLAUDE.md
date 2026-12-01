# AudioProtheses — égaliseur et compresseur du son du PC pro vers les prothèses auditives Bluetooth de Jean-Luc

Pas de contrat de type importé : aucun type du socle ne couvre une app de poste PowerShell + C# (`dev-app` = PWA + Supabase). Voir `retours.md`.

Spec : `docs\superpowers\specs\2026-11-30-audioprotheses-design.md` (la lire avant toute décision d'architecture). Plans : `docs\superpowers\plans\`. État : `etat_projet.md`.

## Stack
- Windows PowerShell **5.1** (`powershell.exe`, jamais `pwsh`) + C# compilé au lancement par `Add-Type`.
- Audio : WASAPI par interop COM écrite à la main (capture loopback de la sortie par défaut → sortie prothèses).
- Interface : WinForms + System.Drawing, contrôles dessinés à la main, thème sombre.
- Méthode : superpowers (spec → plan → implémentation par tâches relues → fusion).

## Règles absolues (propres à ce projet)
- **Aucune dépendance externe** : pas de NuGet, pas de DLL tierce, pas de module PowerShell à installer. Tout est dans .NET Framework 4.x et Windows.
- **Rien qui demande des droits administrateur** : le PC cible (PC pro) n'en a pas. Pas de pilote, pas d'écriture hors `%APPDATA%\AudioProtheses`, du dossier de l'app et des dossiers Démarrage/Bureau de l'utilisateur.
- **Sécurité auditive** : le signal envoyé ne dépasse jamais −1 dBFS ; tout changement de gain est rampé. Un test le prouve.
- **Étape en cours seulement** (`etat_projet.md`) : le réglage par application est l'étape 2.

## Zones interdites (en plus du socle)
- `spike\` : prototypes jetables, référence seulement. Ne pas les modifier, ne pas en importer de code.

## Structure
| Dossier | Rôle |
|---|---|
| `AudioProtheses.ps1` | Lanceur : compile `src\*.cs`, instance unique, lance l'app |
| `Install.ps1` | Débloque les fichiers, raccourcis Bureau (app + « Mettre à jour AudioProtheses ») et Démarrage |
| `Mettre-a-jour.ps1` / `.bat` | Mise à jour depuis GitHub (`JLCHAUD/AudioProtheses`, `main`) : version par `info/refs` git ou commentaire du zip (API en secours), compile à blanc, ferme l'app (événement `Local\AudioProtheses.Quit`, sinon `Stop-Process` du seul lanceur de ce dossier), copie la **liste blanche de `Package.ps1`**, aligne `src\` (fichiers en trop → `sauvegardes-maj\`), retour arrière si échec, `version.txt`, relance |
| `src\` | Code C# : `Interop\`, `Audio\`, `Dsp\`, `Settings\`, `Ui\` |
| `tests\` | Exécuteur de tests maison et tests (compilés seulement par `verify.ps1`) |
| `scripts\` | `Import-Sources.ps1` (compilation commune), `verify.ps1` (examen), `Package.ps1` (zip), `New-Task.ps1` (worktree) |
| `docs\superpowers\` | Spec et plans |
| `spike\` | Prototypes jetables (HTML, `passe-son.ps1`) |

## Commandes
```powershell
scripts\verify.ps1                       # l'examen unique — obligatoire avant tout rendu
conhost.exe powershell.exe -NoProfile -WindowStyle Hidden -File .\AudioProtheses.ps1 -Minimized   # lancer l'app comme en production (icône seule)
powershell -NoProfile -File .\AudioProtheses.ps1   # lancer l'app, fenêtre ouverte, console visible (débogage)
powershell -NoProfile -File .\Install.ps1          # installer : déblocage, raccourcis Bureau + Démarrage (-SansDemarrageAuto)
powershell -NoProfile -File scripts\Package.ps1    # produit dist\AudioProtheses-<date>.zip (-PourMail : .ps1/.bat renommés en .ps1.txt/.bat.txt, envoi par Gmail)
powershell -NoProfile -File .\Mettre-a-jour.ps1   # mise à jour depuis GitHub (-Force : même si déjà à jour) ; tests : -SourceZip -DossierApp -SansAppli
powershell -NoProfile -File scripts\verify.ps1 -Filter Shell   # un seul groupe de tests (-Device : avec le matériel audio)
powershell -NoProfile -Command ". .\scripts\Import-Sources.ps1; Import-Sources -Root .; [AudioProtheses.Ui.Preview]::Show()"   # aperçu de la fenêtre, moteur factice
scripts\New-Task.ps1 <nom>               # nouvelle tâche dans un worktree
```

## Conventions (propres à ce projet)
- Identifiants en anglais, textes de l'interface et messages en français.
- `.ps1` en UTF-8 **avec BOM** (sinon les accents cassent sous PowerShell 5.1) ; `.cs` en UTF-8.

## Pièges connus
1. **C# 5 seulement** (`Add-Type` de PowerShell 5.1) → pas de `$"..."`, `?.`, `nameof`, membres `=>`, `out var`, tuples. Tester avec `scripts\verify.ps1`, qui compile comme le lanceur.
2. **`Add-Type` deux fois dans la même session PowerShell** → « le type existe déjà ». Garder la garde `-as [type]` ; relancer un nouveau `powershell` après modification du C#.
3. **Le PC de dev n'a qu'une sortie audio (Realtek)** → impossible d'y tester l'envoi vers un autre périphérique. Mode test : même sortie à −100 dB ou signal jeté. Jamais de test qui renvoie vers la sortie captée à volume normal (larsen).
4. **Windows 11 ignore `timeBeginPeriod` pour une app réduite** → la boucle audio est pilotée par événement, pas par `Thread.Sleep`.
5. **PC pro en `RemoteSigned` (stratégie machine)** → les fichiers copiés depuis un mail ou OneDrive se débloquent avec `Unblock-File` ; `-ExecutionPolicy Bypass` est ignoré. La messagerie bloque les `.ps1` : livrer en `.zip`.
6. **Windows Terminal comme terminal par défaut** → `-WindowStyle Hidden` ne cache pas la console ; lancer via `conhost.exe powershell.exe ...`.
7. **`Mettre-a-jour.bat` est relu par cmd pendant qu'il tourne** et le script le réécrit : toutes ses commandes tiennent sur UNE ligne finie par `exit /b` (test `BatOnlyLaunchesScriptOnOneLine`). Ne jamais l'étaler sur plusieurs lignes ni y mettre d'accent.
8. **Ne jamais lancer `Mettre-a-jour.ps1` ni `Install.ps1` sans paramètres sur le PC de dev** : ils ferment/relancent l'app et écrivent sur le vrai Bureau. Tester avec `-SourceZip -DossierApp -SansAppli` (resp. `-DossierBureau -DossierDemarrage`).
9. **Liste blanche en double** : `Package.ps1` et `$fichiersApp` de `Mettre-a-jour.ps1` doivent livrer les mêmes fichiers (test `UpdateInstallsExactlyWhatPackageShips`). Tout nouveau fichier nécessaire à l'exécution s'ajoute aux deux.

## Barre de qualité avant de livrer une modif
- [ ] `scripts\verify.ps1` sort avec le code 0.
- [ ] Toute modification du traitement du son a un test dans `tests\`.
- [ ] Ce qui ne peut être vérifié que sur le PC pro est listé dans `etat_projet.md` (recette).
