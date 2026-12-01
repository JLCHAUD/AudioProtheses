# Revue — agent/zip-mail — 2026-12-01
Verdict : À CORRIGER (rien de bloquant)
verify : vert (`powershell -NoProfile -File scripts/verify.ps1`, code de sortie 0 ; 124 réussis, 0 échec, 8 sautés)

## Problèmes (du plus grave au moins grave)
1. [À CORRIGER] LISEZMOI.md (étapes 3 et 4 de la mise à jour) — la commande de renommage utilise `Move-Item $_.FullName ...`, c'est-à-dire `-Path`, qui interprète les jokers. Si le dossier extrait contient `[` ou `]` (testé : `Dos [1] x`), les `.ps1.txt` ne sont pas renommés, et la commande n'affiche aucune erreur. Ensuite `Install.ps1` est introuvable. Peu probable, car Windows nomme les doublons « (1) » et non « [1] ». Le correctif coûte peu : `Move-Item -LiteralPath $_.FullName -Destination (...)`.
2. [À CORRIGER] scripts/Package.ps1:31 — aucun test ne couvre `-PourMail`. `verify.ps1` ne lance pas `Package.ps1`. Une régression (suffixe, extension, entrée oubliée) ne serait vue qu'à l'ouverture du zip. Au minimum, un test qui produit le zip mail et vérifie 3 entrées `.ps1.txt`, 0 `.ps1`, et que le zip normal garde 3 `.ps1` et 0 `.txt`.
3. [Mineur] LISEZMOI.md — `-Filter *.ps1.txt` suit les règles de correspondance avec les noms courts 8.3 du FS (cas `.txtx`). Aucun fichier du paquet n'est concerné. Pas d'action.

## Vérifié, sans défaut
- Zip normal : mêmes 37 entrées qu'avant (3 `.ps1`, aucun `.txt`), noms avec `/`. Le chemin de code sans `-PourMail` est inchangé : suffixe vide, message identique.
- Zip mail : `AudioProtheses.ps1.txt`, `Install.ps1.txt`, `scripts/Import-Sources.ps1.txt`, rien d'autre de renommé (`.cs` et `LISEZMOI.md` intacts).
- Commande de renommage, exécutée en PowerShell 5.1 :
  - chemin avec espaces : OK ;
  - par-dessus un `Install.ps1` existant : remplacé (`-Force`), contenu = le nouveau ;
  - rien d'autre n'est touché ;
  - renommer pendant l'énumération ne pose pas de problème.
- Ordre des étapes : installation 1 à 5, mise à jour 1 à 6, renvois « étape 3 », « étape 4 » et « étape 5 » cohérents. Le renommage vient avant `Unblock-File`, ce qui convient (le déplacement conserve la marque Zone.Identifier, et `Unblock-File` la retire ensuite).
- BOM de `scripts/Package.ps1` : EF BB BF présent, identique à `main`.
- Aucun secret ni fichier interdit dans le diff. Le worktree est propre après la génération des zips, car `dist\` est ignoré.

## Non vérifié
- Messagerie réelle (Gmail et messagerie de l'entreprise) : seule l'acceptation des `.ps1.txt` reste à constater sur le PC pro.
- Mise à jour réelle avec l'app installée (raccourcis, démarrage auto) : `Install.ps1` non lancé, comme demandé.
- Stratégie RemoteSigned du PC cible : non reproductible ici.

## Suites
- Point 1 corrigé : `Move-Item -LiteralPath … -Destination …` aux deux endroits du LISEZMOI.
- Point 2 laissé de côté : `verify.ps1` ne teste que le C# ; le contenu du zip mail a été vérifié à la main (0 `.ps1`, 3 `.ps1.txt`, renommage puis BOM conservé). À ajouter si `Package.ps1` évolue encore.
