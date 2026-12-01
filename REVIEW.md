# Revue — agent/coupure — 2026-12-01
Verdict : À CORRIGER
verify : vert (`powershell -NoProfile -File scripts\verify.ps1`, code de sortie 0 — « 148 réussis, 0 échec, 12 sauté(s) » ; les tests [Device], dont `EngineTests.IdleCutReleasesAndReopensRender`, sont sautés)

## Problèmes (du plus grave au moins grave)

1. [À CORRIGER] src/Audio/Supervisor.cs:56-62 + src/Audio/AudioEngine.cs:673 — Pause active, prothèses Bluetooth qui se reconnectent : Windows en fait souvent la sortie par défaut. `RestoreDefault` devient `HoldPaused`, donc personne ne remet les haut-parleurs. Tout le son du PC (Teams, notifications) part alors **directement** vers les prothèses par Windows, sans limiteur −1 dBFS ni rampe. L'app affiche pourtant « En pause : rien n'est envoyé aux prothèses », en gris, sans bandeau ni bulle. Avant cette branche, la remise auto corrigeait la situation en moins d'une seconde. La pause désactive donc la protection contre ce cas et en masque le symptôme. La consigne « ne pas toucher à la sortie par défaut » mérite d'être confirmée par Jean-Luc pour ce cas précis : remettre les haut-parleurs va dans le sens de « rien vers les prothèses ». À défaut, il faut au moins un état ou un bandeau distinct (« les prothèses sont la sortie par défaut de Windows »).

2. [À CORRIGER] src/Audio/AudioEngine.cs:742 et 815-833 — `outputIsHandsFree` n'est publié que dans `Reopen`. Quand `Reopen` a lieu en veille (attach = false), `s.HandsFree` vaut faux et c'est cette valeur qui est publiée. Au réveil, `LinkRender` → `ActivateRender` recalcule `s.HandsFree` sans le publier. Scénario courant : les prothèses se reconnectent pendant un silence (WaitForDevice → StartOrRestart → Reopen en veille). Teams les a fait passer en mains libres. Le son revient, mais le bandeau « mode mains libres » (MainForm.cs:596) n'apparaît jamais tant qu'il n'y a pas de nouveau Reopen. C'est une régression sur une alerte existante.

3. [À CORRIGER] src/Ui/TrayController.cs:92-101 — `VolumeAlertStep` remet `warned` à faux dès que l'état n'est plus Running, donc aussi en Idle. Si la sortie des prothèses est coupée ou à 0 dans Windows, chaque cycle veille → réveil (toutes les quelques secondes pendant un appel avec des silences de plus de 3 s) relance la bulle « Sortie coupée dans Windows ». Le bandeau de la fenêtre clignote de la même façon (MainForm.cs:589-595). Le test `TrayTextsForPauseAndIdle` part de `w = false` et ne vérifie que des retours nuls : il ne peut pas voir ce cas.

4. [À CORRIGER] tests/ — Toute la machine d'état du fil audio n'a aucun test exécuté par `verify` sans -Device : `UpdateRenderLink`, `LinkRender`, `DetachRender`, `Reopen` avec la porte, le délai de 150 ms, le fondu interrompu, la publication de HandsFree et RenderOpen, l'état après Reopen en veille. Seul le test matériel `IdleCutReleasesAndReopensRender` les touche, et il est sauté. Les tests ajoutés portent sur des fonctions pures (`SilenceGate`, `WhilePaused`, la chaîne, le tampon) et sur `FakeEngine`. Or FakeEngine passe en `Paused` de façon synchrone, alors que le vrai moteur reste Running environ 150 ms. Les points 2 et 3 sont passés à travers pour cette raison.

5. [SUGGESTION] src/Audio/AudioEngine.cs:745 — `Reopen` lance `FadeInFromSilence()` même quand le rendu n'est pas ouvert. Cas concerné : changement de sortie par défaut ou de sortie choisie pendant une pause manuelle avec du son. Le gain de fondu remonte à 1, puis le vu-mètre de sortie, le spectre et `lifetimeOutPeak` affichent le signal traité alors que rien n'est envoyé. La spec dit le contraire (« tombent à zéro »). Ce n'est pas audible, puisque `LinkRender` refait un fondu depuis 0.

6. [SUGGESTION] src/Audio/Supervisor.cs:56-62 — `HoldPaused` appelle `CloseStream()`, ce qui ferme aussi la capture. Cela arrive pendant une pause quand les prothèses sont absentes ou quand elles sont la sortie par défaut. Dans ces deux cas, l'affirmation de la spec et du commentaire « la capture continue en pause » est fausse : le vu-mètre d'entrée tombe à zéro. Rien ne reste bloqué : à la fin de la pause, l'action réelle est réévaluée.

7. [SUGGESTION] Durée par défaut de 3 s (AppSettings.cs:763, SilenceGate.DefaultHoldSeconds). Pendant un appel Teams, un silence de plus de 3 s entre deux interlocuteurs est courant. À chaque reprise, le début de phrase est perdu (environ 0,5 à 2 s, limite documentée). Pour un malentendant, c'est la fonction principale qui se dégrade par défaut. Une valeur par défaut plus longue serait plus sûre, en attendant la mesure prévue dans `docs\recette.md`.

8. [SUGGESTION] tests/EngineTests.cs:87-151 — Le test [Device] fait jouer le « Ding » de Windows à volume normal sur la sortie par défaut, celle qui est captée. Il n'y a pas de larsen, puisque l'app envoie à −100 dB, mais le test est audible. Il est aussi fragile : il échoue si une autre lecture empêche la veille. Il faut s'assurer que cela respecte la règle « jamais de test audible sur la sortie captée ».

## Non vérifié
- Les tests [Device] (`-Device` non lancé, comme demandé) : libération et réouverture réelles du client de rendu, réveil par le son, compteurs gelés.
- Le comportement Bluetooth réel : retour des prothèses en mode normal après la libération, délai de reconnexion, prothèses qui se déconnectent complètement en veille (cela donnerait WaitingForDevice avec une bulle à chaque veille), Windows qui bascule la sortie par défaut sur les prothèses à la reconnexion (point 1). Impossible à vérifier sur le PC de dev, qui n'a qu'une sortie.
- L'absence de clic à la libération : par le calcul, 30 ms de fondu + ≤ 50 ms de tampon de latence + ≤ 50 ms de réserve de rendu tiennent dans 150 ms, mais rien n'a été mesuré.
- Le niveau du loopback par rapport au volume Windows, et le bruit de confort de Teams par rapport au seuil de −60 dBFS (veille jamais atteinte, ou atteinte trop souvent).


---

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
