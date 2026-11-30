# État du projet — AudioProtheses

*Dernière mise à jour : 2026-11-30*

## Phase en cours
**Étape 1** (spec § 3 à § 7) : moteur robuste, égaliseur 31/10 bandes, compresseur, limiteur, préréglages, spectre, icône près de l'horloge, démarrage automatique, reprise Bluetooth, anti-larsen. Le réglage par application est l'étape 2 : ne pas le coder.

## Fait
- [x] Faisabilité sur le PC pro (prototypes `spike\`) : la page web est abandonnée (micro bloqué par l'entreprise dans Chrome et Edge) ; `passe-son.ps1` fonctionne (capture de la sortie par défaut même son coupé, envoi vers les prothèses Bluetooth, graves et volume réglables, pas de décalage image/son gênant).
- [x] Spec de l'étape 1 validée par Jean-Luc (2026-11-30).

## Reste à faire
- [x] Plan d'implémentation de l'étape 1 : `docs\superpowers\plans\2026-11-30-etape1.md` (13 tâches), branche `agent/etape1`.
- [ ] Implémentation, `scripts\verify.ps1`, relecture, fusion.
- [ ] Recette sur le PC pro (liste dans la spec § 6).

## Points ouverts
- Captures d'écran de l'app du Store « Equalizer & Surround SoundFx » attendues de Jean-Luc pour la mise en page.
- Valeurs des préréglages fournis à affiner avec Jean-Luc.

**REPRENDRE ICI →** exécuter le plan à partir de la Tâche 1, dans le worktree `..\AudioProtheses-wt\etape1`.
