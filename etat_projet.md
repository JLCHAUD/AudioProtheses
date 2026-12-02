# État du projet — AudioProtheses

*Dernière mise à jour : 2026-12-02*

## Phase en cours
**Étape 1** (spec § 3 à § 7) : moteur robuste, égaliseur 31/10 bandes, compresseur, limiteur, préréglages, spectre, icône près de l'horloge, démarrage automatique, reprise Bluetooth, anti-larsen. Le réglage par application est l'étape 2 : ne pas le coder.

## Fait
- [x] Faisabilité sur le PC pro (prototypes `spike\`) : la page web est abandonnée (micro bloqué par l'entreprise dans Chrome et Edge) ; `passe-son.ps1` fonctionne.
- [x] Spec de l'étape 1 validée par Jean-Luc (2026-11-30) ; plan : `docs\superpowers\plans\2026-11-30-etape1.md` (13 tâches), branche `agent/etape1`.
- [x] Moteur, traitement du son, réglages et préréglages, contrôles et fenêtre principale (tâches 1 à 12), testés par `scripts\verify.ps1`.
- [x] Tâche 13 : icône près de l'horloge (`TrayController`), instance unique (`SingleInstance`), raccourcis Démarrage et Bureau (`StartupShortcut`), point d'entrée `App.Run`, lanceur `AudioProtheses.ps1`, installeur `Install.ps1`, paquet `scripts\Package.ps1` (zip dans `dist\`), mode d'emploi `LISEZMOI.md`, liste de recette `docs\recette.md`. Tests : `ShellTests.StartupShortcutCreateAndRemove`, `ShellTests.DesktopShortcutHasNoMinimized`, `ShellTests.SingleInstanceIsExclusive`.
- [x] Égaliseur adouci (branche `agent/egaliseur-doux`) : Q 4,32 → 2, correction d'interaction entre bandes (`src\Dsp\EqCorrection.cs`) ; plateau sans bosses, réponse aux centres = curseurs. Tests : `tests\EqCorrectionTests.cs`.

- [x] Pause et veille des prothèses (branche `agent/coupure`) : bouton « Prothèses : actives / en pause » + menu de l'icône ; veille automatique après 3 s sous −60 dBFS crête (réglable 1–60 s, `settings.ini`) ; le client de rendu WASAPI est libéré (pas seulement du silence), la capture continue. Logique pure `SilenceGate`, testée ; test matériel `EngineTests.IdleCutReleasesAndReopensRender` (−100 dB, PC de dev : réveil en ~0,3 s, aucun saut compté).

- [x] Mise à jour en un double-clic (branche `agent/mise-a-jour`) : `Mettre-a-jour.ps1` + `.bat` télécharge `main` depuis GitHub (TLS 1.2, proxy système), vérifie la compilation avant de fermer l'app, ferme l'app par l'événement `Local\AudioProtheses.Quit` (sinon `Stop-Process` du seul lanceur de ce dossier), copie la liste blanche de `Package.ps1` et aligne `src\` (fichiers en trop dans `sauvegardes-maj\`), défait la copie en cas d'échec (sauvegarde gardée si la remise en place est incomplète), version lue par `info/refs` ou le commentaire du zip (API en secours), écrit `version.txt`, relance toujours l'app. Relecture : BLOQUANT corrigé (`REVIEW.md`). Raccourci Bureau par `Install.ps1`, `.bat.txt` dans le paquet mail. Tests : `UpdateTests.*`, `ShellTests.UpdaterShortcutPointsToBat`, `ShellTests.SingleInstanceQuitSignalCallsQuit`.

- [x] Graphe du compresseur (branche `agent/graphe-compression`) : `src\Ui\CompressorGraph.cs` — courbe de transfert (entrée du compresseur → sortie avec compensation et volume, −60 à 0 dB, genou, seuil, plafond du limiteur −1 dBFS, point en direct) et historique de la réduction de gain sur 5 s (remplace le compteur « Réduction »). Mesure `EngineStats.CompressorInputDb` (crête après pré-gain et égaliseur). Panneau du bas à 250 px, fenêtre par défaut 1100 × 760, minimum 960 × 640. Tests : `tests\CompressorGraphTests.cs`, `MainFormTests.CompressorGraph*`, `ChainTests.CompressorInputPeakIsMeasuredAfterPreGain`, `CompressorGraphTests.CurveMatchesProcessingChain` (courbe = chaîne réelle, bout en bout). Relecture (`REVIEW.md`) corrigée : en Brut le point suit l’entrée brute et l’historique est grisé, fenêtre et minimum bornés à la zone de travail de l’écran, seule la zone du point est redessinée, état « limité » accessible (description, cercle et libellé).

## Reste à faire
- [ ] Recette sur le PC pro : lisibilité du graphe du compresseur à 125–150 % (la fenêtre tient dans l'écran, rien ne se chevauche, axes lisibles) et compréhension du graphe — `docs\recette.md`, section Son.
- [x] Égaliseur adouci, pause/veille des prothèses et mise à jour par GitHub : relus, corrigés, fusionnés dans `main` (2026-12-01), publiés sur https://github.com/JLCHAUD/AudioProtheses.
- [ ] Recette sur le PC pro : écouter l'égaliseur adouci (bandes larges Q = 2 + correction d'interaction entre bandes) et vérifier les préréglages existants (Plat, Graves +, Voix claire, Teams, préréglages personnels) — `docs\recette.md`, section Son.
- [ ] Recette sur le PC pro : charge processeur de l'égaliseur adouci. Dès qu'un curseur n'est pas à 0, la correction donne un gain interne (parfois minuscule) à presque toutes les bandes : les 31 filtres tournent pour chaque échantillon et chaque canal. Mesurer dans le Gestionnaire des tâches (processus `powershell` d'AudioProtheses), avec un préréglage actif, surtout si la sortie est en 6 ou 8 canaux. Si c'est trop, piste : mettre à 0 les gains internes inférieurs à ~1e-3 dB.
- [ ] Recette pause/veille des prothèses (`docs\recette.md`, section dédiée) : vérifier que **les prothèses repassent bien en mode normal** quand l'envoi s'arrête (pause et veille), **mesurer le délai de reprise et le début de son perdu**, et voir si les silences d'un appel Teams déclenchent la veille. Sur le PC de dev, seule la libération/réouverture du client de rendu (Realtek, −100 dB) a été vérifiée, pas le comportement Bluetooth.
- [ ] Transition : envoyer à Jean-Luc une dernière version mail (`scripts\Package.ps1 -PourMail`, après fusion et publication sur GitHub) ; elle apporte `Mettre-a-jour.bat` et son raccourci.
- [ ] Recette sur le PC pro : `docs\recette.md`, dont la mise à jour par GitHub derrière le réseau de l'entreprise (proxy, TLS, `api.github.com` peut-être bloqué), et la fermeture forcée de l'ancienne version (sans canal « quitter ») lors de la première mise à jour (icône, menu, bulles, fenêtre ramenée au premier plan, vrai appel Teams, Bluetooth, démarrage après redémarrage, veille). Rien de cela n'a pu être constaté sur le PC de dev.

## Points ouverts
- Captures d'écran de l'app du Store « Equalizer & Surround SoundFx » attendues de Jean-Luc pour la mise en page.
- Valeurs des préréglages fournis à affiner avec Jean-Luc.

**REPRENDRE ICI →** recette sur le PC pro après la dernière version mail : première mise à jour par le raccourci « Mettre à jour AudioProtheses », pause/veille des prothèses, égaliseur adouci (`docs\recette.md`).
