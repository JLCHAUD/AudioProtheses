# Revue — agent/etape1 — 2026-12-01
Verdict : À CORRIGER
verify : vert — `powershell -NoProfile -File scripts/verify.ps1 -Device` → code de sortie 0 (`$?` vrai) ; « 125 réussis, 0 échec », aucun test sauté (base b0525fc, tête c134cdf).

Aucun chemin trouvé qui envoie plus de −1 dBFS, ni de saut de gain réglable non rampé, ni de larsen. Les trois points À CORRIGER concernent la mise en route sur le PC pro.

## Problèmes (du plus grave au moins grave)

1. [À CORRIGER] src/Audio/Supervisor.cs:32-37 et :47-53 (appelés depuis src/Audio/AudioEngine.cs:587-596) — La spec § 5.1 prévoit un repli : remettre en sortie par défaut la dernière sortie qui n'était pas les prothèses, « à défaut, la première sortie active qui n'est pas les prothèses ». Ce repli n'existe pas : la règle 3 exige un candidat mémorisé non vide et différent des prothèses, sinon c'est `PreventLoop`. Scénario concret, au premier lancement sur le PC pro :
   - les prothèses sont déjà la sortie par défaut, ce que Windows fait souvent à la connexion Bluetooth ;
   - `Install.ps1` lance l'app avant que Jean-Luc ait lu le « montage » ;
   - aucune sortie n'est encore choisie (`OutputId` vide), donc `NextRestoreCandidate` mémorise l'ID par défaut, c'est-à-dire **celui des prothèses**, et `FlushSave` l'enregistre ;
   - Jean-Luc choisit les prothèses ; candidat = sortie choisie → `PreventLoop`, état « Larsen évité » alors que l'option « Remettre automatiquement… » est cochée.

   Deux autres cas mènent au même refus :
   - le candidat mémorisé est un périphérique absent (haut-parleurs de la station d'accueil hors du bureau) : `TrySetDefaultOutput` échoue et l'app reste en « Larsen évité » au lieu de prendre les haut-parleurs du portable ;
   - le candidat peut être l'autre sortie des prothèses (« mains libres »), car il n'est filtré ni par nom ni par état.

   Aucun test ne couvre ce repli. Correction : choisir le candidat parmi les sorties actives, sans les prothèses ni « Hands-Free », avec repli sur la première sortie qui convient ; plus un test dans `SupervisorTests`.

2. [À CORRIGER] LISEZMOI.md:57 et docs/recette.md:30 contre src/Audio/AudioEngine.cs:360-366 — Les deux documents annoncent « Rouge — Erreur » quand les prothèses refusent le format. Le code (Ruling T10 #3) met l'état `WaitingForDevice`, en orange, et réessaie toutes les 2 s. À la recette, Jean-Luc verra de l'orange et cochera la case « l'état rouge affiche un message précis » comme ratée, ou suivra la mauvaise ligne du tableau. Les deux lignes de documentation sont à aligner sur le code.

3. [À CORRIGER] LISEZMOI.md:5-23 (avec AudioProtheses.ps1:19 et src/Ui/StartupShortcut.cs:50-51) — Aucune procédure de mise à jour. Or un second zip arrivera forcément : les valeurs des préréglages sont à affiner après la recette. Scénario :
   - Jean-Luc extrait le nouveau zip par-dessus l'ancien dossier ; les fichiers reprennent la marque « venu d'Internet » ;
   - à l'ouverture de session suivante, le raccourci Démarrage lance `AudioProtheses.ps1`, bloqué par RemoteSigned, dans une console cachée ;
   - PowerShell refuse le script **avant** le `try` : pas de boîte d'erreur, pas d'`erreur.log`, pas d'icône.

   Le son est perdu sans le savoir, ce que la spec § 3 classe comme anti-but. Il suffit d'ajouter une section « Mettre à jour » : Quitter, extraire, `Get-ChildItem -Recurse | Unblock-File`, relancer `Install.ps1`.

4. [MINEUR] src/Ui/App.cs:39, src/Settings/IniFile.cs:49-60, src/Ui/MainForm.cs:431-437 et :612 — Si `settings.ini` existe mais ne se lit pas (verrou passager, ce que `SettingsTests.LockedFileGivesDefaults` couvre), l'app démarre avec les valeurs par défaut. Conséquences :
   - plus de sortie choisie ;
   - volume à 0 dB, éventuellement au-dessus du dernier réglage : le limiteur et le fondu d'entrée protègent ;
   - au premier `FlushSave` (Quitter, fermeture de session, ou candidat de restauration qui change), le vrai fichier est **écrasé** par ces défauts.

   Peu probable, car rien d'autre que l'app n'ouvre ce fichier. Correction possible : ne pas enregistrer si le fichier existait et n'a pas pu être lu. Plus tard.

5. [MINEUR] src/Ui/TrayController.cs:91-106 et :133-138, avec src/Audio/AudioEngine.cs:1037 — L'infobulle de l'icône n'est rafraîchie qu'au changement d'**état**. Elle reste fausse dans deux cas :
   - changement de sortie en marche : Running « Envoi vers A » → Running « Envoi vers B » ;
   - « format refusé » après « Prothèses absentes », les deux en WaitingForDevice.

   La fenêtre, elle, se met à jour par son minuteur de 40 ms. Plus tard.

## Mineurs du registre : tri

| Mineur (tâche) | Décision | Raison |
|---|---|---|
| T1 Check.Near ne détecte pas expected NaN / inf−inf | plus tard | outil de test, aucun test actuel n'attend NaN |
| T1 pas de garde contre un test qui bloque / Environment.Exit | plus tard | verify seulement |
| T1 accents illisibles en sortie redirigée | plus tard | confort |
| T2 GainRamp non thread-safe | plus tard (résolu) | les rampes ne sont touchées que sur le fil audio (ProcessingChain.cs:7-8) |
| T2 Process offset≠0 / rampe montante / Jump non testés | plus tard | code simple, vérifié à la lecture |
| T2 Peaking sans garde f ≥ fs/2 | plus tard | GraphicEq.IsActive saute ces bandes |
| T3 bande réactivée partant d'un état nul | plus tard | la rampe EQ démarre à 1/23 du gain cible : transitoire négligeable |
| T3 BandsAboveNyquistIgnored faible, diaphonie non testée, SetGains sans validation, chemins non testés, Recompute sous verrou, dénormaux, rapport | plus tard | appelants internes conformes, dénormaux forcés à 0 dans BiquadCoeffs |
| T4 compresseur off laisse passer NaN | plus tard | la chaîne assainit l'entrée, le limiteur assainit la sortie |
| T4 trame partielle jamais limitée | plus tard (résolu) | ProcessingChain met la fin à 0 (ligne 146), testé |
| T4 hardRun déborde après ~12 h de limitation continue | plus tard | n'affecte que le voyant « travaille » |
| T4 réduction = dernière trame ; tests faibles ; Configure(null) | plus tard | affichage et tests ; Clamp garantit un Compressor non nul |
| T5 rampe EQ raccourcie pour blocs < 64 trames | plus tard | WASAPI livre ~480 trames : ~29 ms au lieu de 30 |
| T5 deux Apply concurrents | plus tard | l'interface n'a qu'un fil |
| T5 énorme fini × pré-gain → Inf ; code mort `len == wet.Length` | plus tard | Inf assaini par le compresseur et le limiteur |
| T5 Process ne valide pas sampleCount / channels | plus tard | le moteur garantit les bornes (AudioEngine.cs:834-844) |
| T5 FadeInFromSilence coupe net | plus tard | appelé seulement à l'ouverture du flux (AudioEngine.cs:671) |
| T5 pas de test « rampe du pré-gain », SixChannels muet tardif | plus tard | même GainRamp que le volume, testé (VolumeRamped) ; un test serait bon marché |
| T6 SampleRing count négatif ; sampleRate ≤ 0 ; bandes 20–40 Hz sous-estimées ; tests manquants | plus tard | affichage seulement |
| T7 TrySave hors chemin FindEntry ; nom avec \n ; TryRename muet si Delete échoue ; Cleanup ; tests | plus tard | la saisie se fait par une TextBox d'une ligne ; cas de copie manuelle |
| T8 tests LatencyBuffer / priorités / casse | plus tard | logique relue, conforme |
| T9 GetGroupingParam / GetProcessingPeriod mal dimensionnés | plus tard | jamais appelés, ordre de la vtable juste |
| T9 TrySetDefaultOutput partiel ; pas de contrôle « sortie » | **avant fusion, avec le point 1** | même correctif : choisir un candidat valide |
| T9 ListOutputs aucune/échec ; IsHandsFreeName public ; accents | plus tard | confort |
| T10 ProbeOpenRefusedAsLoop en prod ; 0x88890008 non testé ; ID vide | plus tard | `internal`, inatteignable ; format à la recette |
| T10 coupure sèche à Stop/SetOutputDevice/PreventLoop/RestoreDefault (pas de fondu de sortie) | plus tard | voir ci-dessous |
| T10 Start silencieux si l'ancien fil vit ; sortie d'Error ; message sans StateChanged | plus tard | Start appelé une fois ; la fenêtre relit le message ; infobulle : point 5 |
| T10 ManualResetEvent jamais fermé ; GetService null non relâché ; Reopen sans try ; test dupliqué | plus tard | un handle par vie d'app ; Open ferme tout en cas d'échec |
| T10 tests bruyants / à l'aveugle / remplissage non extrait | plus tard (en partie résolu) | PlanRenderFill est extrait et testé (RenderFillPlan) |
| T11 _wheelAcc ; Handled ; _hover ; TabStop | plus tard | MainForm met TabStop=false |
| T11 LevelMeter −60 → barre pleine ; NaN → réduction max | plus tard | MainForm initialise à 0 ; GetStats renvoie des valeurs finies |
| T11 courbe collée au bord au-delà de ±15 dB ; Response avalée | plus tard | cosmétique (le préréglage Teams descend sous −15 dB) |
| T11 ParamSlider clic libellé / clavier / ordre Min-Max | plus tard (ordre résolu) | MainForm.MakeParam pose Min et Max avant Value |
| T11 BandSliders clic sans décalage, double-clic transitoire, Labels courts, SpectrumDb par référence | plus tard | la valeur transitoire est rampée côté son |
| T12 minuteur 40 ms actif fenêtre réduite (MainForm.cs:461-466) | plus tard | FFT 4096 ×25/s sur le fil UI : ~1 % de CPU, aucun effet sur l'audio (piloté par événement) ; une ligne à ajouter (`&& WindowState != Minimized`, plus OnResize) |
| T12 HiddenFormStopsTimer tautologique ; SetAutoRestore / FlushSave / erreur d'écriture non testés | plus tard | le test vérifie UpdateTimerState, pas le branchement sur OnVisibleChanged |
| T12 polices de SettingsDialog non libérées | plus tard | 2 polices par ouverture de la boîte, récupérées par le GC |
| T12 re-choisir le préréglage courant ne le recharge pas | plus tard | contournement réel : menu de l'icône ▸ Préréglages appelle SelectPreset directement |
| T12 nom vide sans message ; état en anglais au diagnostic ; tu/vous mélangés ; champ public | plus tard | textes ; PresetStore vouvoie, l'interface tutoie |
| T13 « activé : » double deux-points ; BeginInvoke(quit) sur fenêtre détruite | plus tard | cosmétique ; improbable |
| T13 test raccourci partiel ; case autostart revient à !on ; DropDownItems.Clear sans Dispose ; survol anglais ; disque flou | plus tard | éléments de menu sans ressource GDI ; flou visible à la recette |
| T13 → revue finale : pas de fondu de sortie à Stop | plus tard | voir ci-dessous |

**Fondu de sortie (T10/T13).** Je ne le mets pas avant la fusion :
- ce qui part ne dépasse jamais −1 dBFS ;
- la coupure s'entend comme la pause d'un lecteur, sans éclat au-dessus du signal ;
- dans les cas fréquents (sortie par défaut basculée, prothèses perdues), Windows a déjà coupé le son capté ou le périphérique a disparu : un fondu n'y changerait rien.

Il ne servirait qu'à Quitter et au changement manuel de sortie, deux gestes rares. Ajouter à la recette : « Quitter pendant une vidéo : le clic est-il gênant ? ».

**Rulings.** Je n'en contredis aucune.
- Ruling T10 #3 : juste, mais la documentation ne la suit pas (point 2).
- Ruling T12 « minuteur actif seulement fenêtre visible » : appliquée à moitié, car une fenêtre réduite reste `Visible` (mineur trié ci-dessus).

**Courbe « Graves + » (±2 dB d'ondulation, ~+12 dB pour des curseurs à +8).** C'est une amélioration future, pas un défaut de l'étape 1.
- La spec § 5.2 demande d'afficher la réponse réelle, « les bandes voisines se cumulent » : c'est ce qui est fait.
- Une compensation des interactions entre bandes, résolue par moindres carrés, relève d'une étape ultérieure.
- La spec (§ 2) dit que les graves sous 250 Hz passent mal dans les prothèses ; or une hausse de +12 dB à 80–125 Hz consomme de la marge et fait travailler le compresseur et le limiteur sur tout le signal, voix comprise.
- À la recette, essayer donc des valeurs plus basses (par exemple +4 / +6 au lieu de +6 / +8, PresetStore.cs:172-175), puisque ces valeurs sont « à affiner avec Jean-Luc ».

## Mis de côté
- **Clics de recentrage** : à chaque saut de dérive (−38 ms) ou silence comblé (~19 ms), le signal est raccordé sans fondu enchaîné. C'est l'algorithme de la spec § 5.1 et du Ruling T10 #4. Les valeurs restent sorties du limiteur : pas de dépassement. La fréquence réelle en Bluetooth ne se mesure qu'à la recette (compteurs du diagnostic).
- **Montée de gain plus rapide que 30 ms** : quand un réglage du compresseur change (seuil, préréglage), la réduction se relâche au rythme du relâchement choisi, qui peut descendre à 20 ms. C'est un paramètre de l'utilisateur, dans les bornes de la spec ; ce n'est pas une rampe de réglage.
- **Dépassement par la conversion de Windows** (AUTOCONVERTPCM, rééchantillonnage, mélange de 5.1 vers stéréo) : exclu explicitement par la spec § 3.
- **Prothèses en deux sorties (A2DP et mains libres)** : pas de boucle numérique possible. Le loopback capte un point de sortie précis, et la garde compare l'ID réel capté à l'ID rendu (AudioEngine.cs:695). La mauvaise désignation du candidat est traitée au point 1.
- **Sortie par défaut multimédia ou communications = prothèses** (seul le rôle console est suivi) : le montage (Teams sur le PC) couvre le cas, sans risque de larsen.
- **Erreurs COM non-`COMException`** (E_ACCESSDENIED → UnauthorizedAccessException, E_INVALIDARG) : elles verrouillent l'état Erreur sans réessai automatique. Jean-Luc est prévenu (rouge et bulle), donc il ne perd pas le son sans le savoir.
- **Quitter pendant une boîte modale** (Paramètres, Enregistrer sous) : peut-être une exception attrapée par ThreadException, cas marginal.
- **`docs/recette.md` absent du zip** : exclusion voulue par le plan. Envoyer la liste à part.
- **`timeBeginPeriod(1)` tenu toute la session** : exigé par la spec et le plan.
- **Diff** : `spike/` intact, aucun secret, aucun `.env`, aucun hook `.claude/settings*.json`. `.claude/launch.json` est hors du diff (serveur http local du spike).

## Non vérifié
- **Tout ce qui demande le PC pro** : Bluetooth réel, dérive d'horloge (SilenceFills/Drops), format refusé (0x88890008), deux sorties A2DP et mains libres, `SetDuckingPreference` pendant un vrai appel Teams, veille et Modern Standby, démarrage après redémarrage, RemoteSigned réel. Le PC de dev n'a qu'une sortie : `TrySetDefaultOutput` n'est testé que sur la sortie déjà par défaut.
- **Icône, menu, bulles et fenêtre à l'écran** : je n'ai pas lancé l'app (consigne). Le rendu à 125–150 % n'a pas été vu : powershell.exe n'étant probablement pas « DPI-aware », la fenêtre sera sans doute floue mais bien disposée.
- **`Install.ps1` et `Package.ps1`** : non exécutés (consigne). Contenu du zip et raccourcis vérifiés à la lecture et par `ShellTests` seulement. BOM des `.ps1` contrôlé par verify (vert).
- **Chiffres de la courbe « Graves + »** : repris du registre, non recalculés.

## Suites (2026-12-01)
- Points 1 à 3 et la ligne T9 « avant fusion » corrigés : `fd42d41` (repli de la remise des haut-parleurs, `Supervisor.ChooseRestoreTarget`, garde de `TrySetDefaultOutput`) et `7c308da` (notice : format refusé en orange, section « Mettre à jour » ; recette complétée).
- Relecture ciblée de ces corrections : tout est corrigé, rien de critique ni d'important en plus. Deux mineurs restent mis de côté : la remise peut viser la sortie stéréo des prothèses si la sortie choisie est « mains libres » (cas d'erreur de configuration, avec un bandeau d'avertissement) ; `ListOutputs` tourne chaque seconde en « Larsen évité » quand il n'y a pas de cible.
- verify -Device : code de sortie 0, 132 réussis, 0 échec (tête 7c308da).
