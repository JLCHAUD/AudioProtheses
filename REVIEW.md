# Revue — agent/egaliseur-doux — 2026-12-01
Verdict : À CORRIGER
verify : vert (`powershell -NoProfile -File scripts\verify.ps1`, code de sortie 0 : « 141 réussis, 0 échec, 11 sauté(s) », les sautés sont les tests matériel)

Mesures faites à part (sonde C# compilée avec `src\Dsp\BiquadCoeffs.cs`, `EqCorrection.cs` et `GraphicEq.cs`, hors dépôt), à 8 / 16 / 32 / 44,1 / 48 / 96 kHz :
aucun NaN, gains internes ≤ 28,3 dB, Solve de 0,3 à 2 ms, erreur au centre ≤ 0,07 dB pour une bande seule à ±15,
dépassement maximal de la réponse au-dessus du curseur le plus haut : +0,95 dB, dépassement pendant une rampe par rapport aux deux extrémités : +0,42 dB.

## Problèmes (du plus grave au moins grave)

1. [À CORRIGER] src/Dsp/EqCorrection.cs:83-99 — la régularisation est globale (un seul λ pour les 31 bandes), alors qu'un seul endroit est irréalisable.
   Scénario (48 kHz) : pente d'audiogramme (0 jusqu'à 1 kHz, puis +3 dB par bande jusqu'à +15), graves coupés (31,5 et 40 Hz à −12), le reste à 0. Sans encoche : toutes les bandes exactes (erreur 0,00 dB).
   On ajoute une seule encoche à 8 kHz (−15 entre deux +15) → λ > 0 pour tout le vecteur, et des bandes à six octaves de là bougent :
   25 Hz −1,40 dB, 50 Hz −1,47 dB, 31,5/40 Hz −10,9 au lieu de −12, 3150 Hz 14,58 au lieu de 15, 5000 Hz 15,83 au lieu de 15.
   L'encoche elle-même tombe à −7,9 au lieu de −15, et ses voisines à +10,6 et +10,2 au lieu de +15 (attendu et documenté).
   Pourquoi ça casse : le réglage d'une zone change la réponse d'une autre zone sans rapport, et rien ne le signale (le curseur reste à sa valeur).
   Le commentaire de GraphicEq.cs:26-30 parle seulement de « réglages alternés irréalisables », alors qu'une encoche isolée de 30 dB suffit à déclencher la régularisation.
   Aucun test ne fixe le comportement en régime régularisé : il faudrait au moins « les bandes éloignées de la zone irréalisable gardent leur valeur ».

2. [À CORRIGER] src/Audio/AudioEngine.cs:185-189 (fichier non modifié, mais son coût change) — `ApplySettings` appelle `currentChain.Apply(c)` sous le verrou `sync` du moteur, et `Apply` lance maintenant `EqCorrection.Solve` (ProcessingChain.cs:95), soit 0,5 à 2 ms, plus la compilation JIT au premier appel.
   Le fil audio prend ce même verrou à chaque réveil (AudioEngine.cs:518) et dans `PublishLocals` (AudioEngine.cs:1019).
   Scénario : on glisse un curseur → plusieurs `ApplySettings` par seconde → le fil audio attend jusqu'à environ 2 ms à chaque fois.
   C'est loin de la latence visée (25 ms), donc pas de coupure aujourd'hui, mais le commentaire AudioEngine.cs:57-58 (« verrous courts ») n'est plus vrai, et l'objectif de la branche (« calcul hors fil audio ») n'est tenu qu'à moitié : le calcul n'a pas lieu sur le fil audio, mais il le bloque.
   Le premier `Apply` est lui aussi exécuté sur le fil audio, dans `Reopen` (AudioEngine.cs:681), avec la construction d'`EqCorrection` (ProcessingChain:50). Ça arrive une fois à l'ouverture, ce qui est acceptable.
   Correction possible : faire le calcul avant de prendre le verrou du moteur, par exemple en séparant le calcul et le dépôt dans `ProcessingChain`.

3. [À CORRIGER] tests/EqCorrectionTests.cs — des tests qui ne prouvent pas ce que leur nom annonce.
   - `ChainRampsTheCorrectedGains` (l. 217-238) ne vérifie que le régime établi à la fin. Un `ApplySettings` qui sauterait directement à la cible le passerait aussi. La rampe n'est couverte que par `ChainTests.EqChangeIsRamped`, avec une seule bande à +15.
     Il manque une rampe qui inverse le signe des gains internes, par exemple une bande seule de +15 à −15, où chaque gain interne bouge d'environ 55 dB en 30 ms.
   - `ExtremeAlternatingIsBoundedAndStable` (l. 163) : le contrôle « pôles stables » ne peut pas échouer. Un filtre en cloche RBJ dont l'alpha est positif et le gain fini est stable par construction.
   - Promesse non tenue par les tests : GraphicEq.cs:19 annonce « une ondulation < 0,1 dB », alors que le test (l. 90) accepte 1,0 dB et qu'au centre la tolérance est de 0,5 dB.
     Une régression de 0,1 à 0,9 dB passerait sans alerte.
   - Rien n'est testé à 96 kHz ni à 44,1 kHz avec une bande seule à ±15, le cas qui demande ±28 dB internes, proche de la borne de 30.
     Si on passait à Q = 1,8, la bande seule dépasserait ±30 dB internes, déclencherait la régularisation, et aucun test n'échouerait.

4. [SUGGESTION] src/Dsp/EqCorrection.cs:92 — `lo = hi / 4`. Si λ = 1e-3 suffit dès le premier essai, la dichotomie cherche entre 2,5e-4 et 1e-3 alors que le λ minimal peut être plus petit. On régularise alors plus que nécessaire, ce qui aggrave un peu le point 1. Mettre `lo = 0`, ou repartir de `hi / 4` seulement si la boucle a tourné.

5. [SUGGESTION] Le gain réel peut dépasser le curseur, mais sans danger. Mesures :
   - 15,95 dB à 24 Hz quand 20 et 25 Hz sont à +15 et le reste à −15 ;
   - 16,17 dB à 17,3 kHz à 96 kHz quand 16 et 20 kHz sont à +15 ;
   - 15,46 dB à 21 Hz quand tout est à +15 ;
   - pendant une rampe, jusqu'à +0,42 dB au-dessus des deux extrémités.
   Le limiteur à −1 dBFS couvre ces dépassements. Mais aucun test ne borne la réponse, par exemple à « ≤ curseur max + 1 dB » : une future valeur de Q ou une autre méthode de correction pourrait faire grandir ce dépassement sans qu'un test le voie.

6. [SUGGESTION] src/Ui/MainForm.cs:223 — `curveEq` est construit à 48 000 Hz quelle que soit la fréquence du périphérique.
   `ResponseDb` se présente maintenant comme la « réponse réelle » (GraphicEq.cs:155), mais à 44,1 ou 96 kHz la correction et la compensation près de Nyquist diffèrent au-dessus d'environ 12 kHz : la courbe affichée n'est pas exactement celle qu'on entend.

7. [SUGGESTION] src/Dsp/GraphicEq.cs:169-171 — dès qu'un curseur est différent de 0, la correction donne un gain interne non nul, parfois minuscule, à presque toutes les bandes. Les 31 biquads tournent alors en permanence pour chaque échantillon et chaque canal.
   À mesurer sur le PC pro en 6 ou 8 canaux. On peut mettre à zéro les gains internes de valeur absolue inférieure à environ 1e-3 dB.

## Non vérifié
- Écoute réelle et charge processeur sur le PC pro (pas de matériel ici, les tests marqués « matériel » sont sautés).
- La durée du premier `Solve`, compilation JIT comprise, quand il tourne sous le verrou du moteur pendant que le son passe. Les temps ci-dessus sont mesurés après ce premier appel.
- Les modifications de documentation (`docs/`, `etat_projet.md`) n'ont été lues que dans les statistiques du diff.
