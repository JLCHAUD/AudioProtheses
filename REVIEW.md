# Revue — agent/mise-a-jour — 2026-12-01
Verdict : BLOQUANT
verify : vert (`powershell -NoProfile -File scripts\verify.ps1` → code de sortie 0 ; « 139 réussis, 0 échec, 11 sauté(s) », dont les 7 UpdateTests)

## Problèmes (du plus grave au moins grave)

1. [BLOQUANT] Mettre-a-jour.ps1:256-258 + Mettre-a-jour.ps1:146-183 (Copy-Version « sans rien supprimer ») + scripts/Import-Sources.ps1:18 —
   Scénario : une version future renomme ou supprime un `.cs` (ex. `src\Ui\Foo.cs` → `src\Ui\Bar.cs`, même classe ; ou une classe déplacée d'un fichier à l'autre).
   Le contrôle de compilation porte sur l'archive extraite seule : il passe. La copie ajoute `Bar.cs` et garde l'ancien `Foo.cs` dans `src\`.
   `Import-Sources` compile `src\**\*.cs` en récursif : au lancement, « le type existe déjà » → l'app ne démarre plus (boîte d'erreur, pas de son dans les prothèses),
   alors que le script a affiché « Mise à jour terminée ». Aucune mise à jour suivante ne répare (le fichier périmé n'est jamais retiré) ; seule une suppression à la main le fait.
   Le test `UpdateFromLocalZipCopiesAndKeepsLocalFiles` (tests/UpdateTests.cs:194, « ancien .cs local conservé ») consacre ce comportement au lieu de le détecter.
   Correction attendue : soit retirer (avec sauvegarde/restauration) les `.cs` de `src\` absents de la nouvelle version, soit compiler à blanc l'ensemble fusionné (`src\` installé + nouveau) avant de fermer l'app ; et un test avec deux fichiers définissant le même type.

2. [À CORRIGER] Mettre-a-jour.ps1:172-180 et :300 — restauration non garantie et sauvegarde détruite.
   Scénario : la copie échoue (fichier verrouillé par l'antivirus, disque plein) et une restauration `[IO.File]::Copy(sauvegarde → app)` échoue à son tour : l'erreur est avalée (`catch { }`),
   le message dit « l'ancienne version a été remise en place », puis le `finally` supprime `$travail`, donc `ancien\` — la seule copie des fichiers d'origine. Installation mélangée, sans retour possible.
   Il faut compter les échecs de restauration, ne pas supprimer `$travail` dans ce cas et afficher son chemin.

3. [À CORRIGER] Mettre-a-jour.ps1:278-282 puis :292 — message « Ton application installée est restée intacte » faux après la copie.
   Scénario : `Unblock-File` (fichier en lecture seule ou verrouillé, ErrorActionPreference=Stop) ou l'écriture de `version.txt` lève après une copie réussie : la nouvelle version est installée, sans rollback,
   et l'utilisateur lit « intacte ». Le message doit dépendre de l'étape atteinte (avant copie / copie restaurée / après copie).

4. [À CORRIGER] Mettre-a-jour.ps1:258 — compilation à blanc via `powershell.exe -EncodedCommand`.
   Sur un PC d'entreprise, `-EncodedCommand` est un marqueur classique d'attaque : Defender for Endpoint / règle ASR « scripts potentiellement obscurcis » ou l'EDR peuvent bloquer l'étape 3 (mise à jour toujours refusée) ou lever une alerte chez le service informatique.
   Passer par `-File` sur un petit script (ou `-Command` avec arguments) donne le même isolement sans ce signal.

5. [À CORRIGER] Mettre-a-jour.ps1:25 et :134-139 — liste d'exclusion au lieu d'une liste blanche.
   Tout ce qui apparaîtra à la racine du dépôt est copié dans le dossier de l'app : aujourd'hui `CLAUDE.md`, `etat_projet.md`, `tests\`, `scripts\verify.ps1`, `scripts\New-Task.ps1` ;
   demain un `.mcp.json`, `AGENTS.md`, `.cursor\`, `.idea\`… (même vecteur de persistance que `.claude\`/`.vscode\`, que le socle demande de traiter comme alerte). Exclusion seulement au premier niveau : un `src\.vscode\` passerait.
   `Package.ps1` utilise déjà une liste blanche (lanceur, installeur, Mettre-a-jour.*, LISEZMOI.md, scripts\Import-Sources.ps1, src\) : la même liste ici supprime la classe de problème.

6. [À CORRIGER] Mettre-a-jour.ps1:38-45 — fermeture forcée trop large.
   Le repli `Stop-Process` vise tout `powershell.exe` dont la ligne de commande contient `AudioProtheses.ps1`, quel que soit le dossier : une instance lancée depuis un autre dossier/worktree,
   ou une console dont la commande mentionne simplement ce nom (ex. `-Command "... AudioProtheses.ps1 ..."`), est tuée sans avertissement. Filtrer sur le chemin complet `Join-Path $DossierApp 'AudioProtheses.ps1'`.

7. [À CORRIGER] tests/UpdateTests.cs — chemins critiques non testés ou tests complaisants.
   - Aucun test du rollback de `Copy-Version` (cœur de la promesse « restaure en cas d'échec ») : par ex. un fichier de destination verrouillé (`FileShare.None`) pendant l'exécution → vérifier snapshot identique et code ≠ 0.
   - `UpdateRefusesVersionThatDoesNotCompile` (l.230) et `UpdateRefusesArchiveWithoutLauncher` (l.252) ne vérifient que « code ≠ 0 + app intacte » : ils passent aussi si le script échoue pour une tout autre raison (extraction, paramètre). Vérifier le message attendu.
   - `RunScript` (l.74-75) : `ReadToEnd()` bloque jusqu'à la fin du processus, donc `WaitForExit(180000)` ne protège de rien ; un script qui attend (ex. invite) bloque verify.ps1 indéfiniment.

8. [SUGGESTION] Install.ps1:31 / src/Ui/StartupShortcut.cs:47-52 — `CreateUpdater` crée le raccourci même si `Mettre-a-jour.bat` est absent (version mail dont l'étape 3 de renommage a été sautée) : raccourci mort sans message. Tester l'existence et prévenir.

9. [SUGGESTION] Mettre-a-jour.ps1:111-121 et :210-215 — API GitHub non authentifiée limitée à 60 requêtes/h par IP : derrière le NAT de l'entreprise, souvent épuisée → `version.txt` = « inconnue », « déjà à jour » ne fonctionne jamais et chaque clic retélécharge/ferme l'app.
   Le SHA du commit est dans le commentaire du zip produit par GitHub (`ZipArchive` ne l'expose pas, mais `git archive` l'écrit en fin de fichier) ou dans le nom du dossier racine quand on télécharge par SHA : repli possible sans l'API.

10. [SUGGESTION] Mettre-a-jour.ps1:276 — fermeture de la console (croix) ou Ctrl+C pendant la copie : pas de rollback (le `catch` ne tourne pas), app à moitié mise à jour. Fenêtre courte, mais à signaler dans LISEZMOI (« ne ferme pas la fenêtre avant "terminée" »).

## Non vérifié
- Téléchargement réel depuis GitHub, proxy d'entreprise avec authentification, inspection TLS : pas d'accès au réseau du PC pro (et consigne de ne pas lancer le script hors `-SourceZip`).
- Fermeture par le signal `Local\AudioProtheses.Quit` sur une app réelle, repli `Stop-Process`, relance par conhost, et comportement si la console de mise à jour est hébergée par Windows Terminal : non exécutés (consigne de ne pas toucher l'app qui tourne). Lecture du code : `form.Handle` est forcé (App.cs:51), donc `IsHandleCreated` est vrai même réduite ; pas de deuxième instance trouvée à la lecture.
- Fins de ligne de l'archive GitHub : `.gitattributes` force `eol=crlf` sur `.ps1`/`.bat`, donc le `.bat` devrait être identique et non réécrit ; non confirmé sur une vraie archive GitHub. La ligne unique du `.bat` protège de toute façon.
- `Start-Process -WorkingDirectory` avec un dossier d'app contenant `[` `]` (Mettre-a-jour.ps1:95) : non testé ; en cas d'échec, l'erreur est attrapée et l'app n'est simplement pas relancée.
- Réaction réelle de l'EDR/Defender du PC pro à `-EncodedCommand` (point 4) : supposée, non observée.
