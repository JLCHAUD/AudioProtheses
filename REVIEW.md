# Revue — agent/graphe-compression — 2026-12-02
Verdict : À CORRIGER
verify : vert (`powershell -NoProfile -File scripts\verify.ps1` → code de sortie 0 ; « 202 réussis, 0 échec, 12 sauté(s) », sautés = tests matériel)

## Problèmes (du plus grave au moins grave)

1. [À CORRIGER] src/Ui/CompressorGraph.cs:31 et :62 (bypass → sortie = entrée), src/Ui/MainForm.cs:569-572 — **mode Brut : le point en direct et l'historique mentent.**
   En Brut, ProcessingChain.ProcessChunk calcule toujours le chemin traité (pré-gain → égaliseur → compresseur) et la sortie vient du chemin *sec* (`buf`, avant pré-gain et égaliseur). Or l'axe X du graphe est `CompressorInputDb`, mesuré après pré-gain + égaliseur, et la courbe Brut trace y = x.
   Scénario : pré-gain +6 dB, égaliseur +12 dB dans les aigus, Brut activé, capture à −16 dBFS. Le point s'affiche à x ≈ −0 dB, y ≈ −0, **en rouge « limité »**, alors que ce qui sort réellement est à −16 dBFS. Inversement, pré-gain −24 dB : le point montre −40 dB pour un son qui sort à −16.
   De même `compHistory.Push(st.CompressorReductionDb)` (MainForm.cs:572) continue d'afficher la réduction du compresseur en Brut (le compresseur tourne sur le chemin traité jeté), et la valeur « −x,x dB » en orange laisse croire qu'il agit.
   Correctif attendu : en Brut, placer le point sur `InPeakDb` (entrée brute) ou le cacher, et pousser 0 dans l'historique ; ajouter un test MainForm qui le vérifie.

2. [À CORRIGER] tests/CompressorGraphTests.cs:71-84 — **les tests de la courbe sont auto-référents ; rien ne prouve que la courbe correspond à ce que fait la chaîne.**
   `CurveAddsMakeupAndVolumeLikeTheChain` compare `CompressorCurve.OutputDb` à `x + Compressor.StaticGainDb(x, c) + makeup + volume` — c'est la formule même de l'implémentation (CompressorGraph.cs:39). Si demain l'ordre de la chaîne change (volume avant compresseur, compensation déplacée, compensation appliquée même désactivé…), ce test reste vert.
   Manque un test de bout en bout : sinus stable (ou mieux, signal carré/DC pour éviter l'écart crête/lissage) à quelques niveaux à travers `ProcessingChain` avec seuil/taux/genou/compensation/volume donnés, attendre la fin de l'attaque, et vérifier que la crête de sortie ≈ `Displayed(OutputDb(CompressorInputPeak))` à ~0,5 dB près — y compris compresseur désactivé (compensation ignorée) et zone plafonnée à −1 dBFS.

3. [À CORRIGER] src/Ui/MainForm.cs:283 et :761 — **fenêtre plus haute que l'écran sur petit écran.**
   `h = Math.Min(760, wa.Height)` mais `MinimumSize.Height = 640` impose le minimum par-dessus. L'app n'est pas DPI-aware (`AutoScaleMode.None`, pas de manifeste) : sur un portable 1366×768 à 125 %, la zone de travail logique fait ~1093×583 → la fenêtre fait 640 px et le bas du panneau compresseur/niveaux (curseurs Volume, historique) passe sous la barre des tâches. C'était déjà vrai à 600, l'agrandissement du minimum à 640 l'aggrave de 40 px. Idem `InitialBounds` (ligne 754) qui accepte une fenêtre mémorisée plus haute que tout écran tant qu'elle en touche 120×60.
   À vérifier sur le PC pro (résolution et échelle réelles) ; à défaut, borner `MinimumSize.Height` par `wa.Height`.

4. [SUGGESTION] src/Ui/CompressorGraph.cs:250 (setter `LiveInputDb`) — le point bouge de ≥ 0,05 dB presque à chaque tour de 40 ms, donc **invalidation complète du contrôle à 25 Hz** : grille, 241 points anticrénelés en 2,5 px, jusqu'à 2×240 `DrawLine` supplémentaires quand la courbe est plafonnée (compensation/volume forts), textes. Pas de fuite GDI (tous les Pen/Brush sont dans des `using`, polices statiques du thème), mais c'est du CPU UI en continu. Invalider seulement le rectangle de l'ancien et du nouveau point, ou mettre la courbe fixe en bitmap en cache.

5. [SUGGESTION] src/Ui/CompressorGraph.cs:394-410 — accessibilité : l'état « limité » du point en direct n'est rendu que par la couleur (rouge vs blanc), et ni le point ni l'état limité ne figurent dans `AccessibleDescription` ; les deux graphes ont `TabStop = false`, donc inatteignables au clavier par un lecteur d'écran. Pas de régression par rapport à l'ancien compteur, mais le compteur « Réduction » retiré était au moins lisible numériquement ; la valeur reste dans la description de l'historique (arrondie au 0,5 dB), c'est acceptable.

## Points vérifiés sans problème
- `CompressorSettings.Clamped()` reprend exactement l'ancien `Compressor.Clamp` (mêmes bornes, NaN → borne basse, ±∞ bornés) : aucun changement audio.
- Fil audio : boucle de crête sans allocation ni verrou ajouté dans `ProcessChunk` ; `CompressorInputPeak` remis à 0 en tête de `Process`, lu sur le même fil juste après, publié via `localCompIn` sous le verrou existant de `PublishLocals` et lu sous ce verrou dans `GetStats` : pas de course. NaN ignoré, +∞ ramené à `float.MaxValue`.
- Ordre de la chaîne cohérent avec la courbe hors mode Brut : pré-gain → EQ → compresseur (+ compensation, ignorée si désactivé) → volume → mélange/fondu → limiteur −1 dBFS.
- Mise en page à 960×640 (client ≈ 944×601) : égaliseur 105 px (63 px avec bannière), curseurs du compresseur 173 px de large, courbe 206×206, historique 358×74, panneau niveaux 274 px : rien ne se chevauche.
- Nouveau fichier `src\Ui\CompressorGraph.cs` livré par la liste blanche (glob `src\*.cs` de Package.ps1 / Mettre-a-jour.ps1, test `UpdateInstallsExactlyWhatPackageShips` vert).
- Pas de syntaxe C# > 5, pas de dépendance, pas de secret dans le diff.

## Non vérifié
- Comportement réel sur le moteur WASAPI (tests matériel sautés) : publication de `CompressorInputDb` pendant la lecture, charge CPU du rafraîchissement à 25 Hz.
- Rendu visuel à 125–150 % et sur le PC pro (résolution réelle inconnue) : calculs de mise en page faits à la main, pas d'affichage lancé.
- Lecteur d'écran (Narrateur) sur les deux graphes.
