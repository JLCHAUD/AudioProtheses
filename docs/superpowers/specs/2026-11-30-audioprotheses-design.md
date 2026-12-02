# AudioProtheses — design (étape 1, cadrage de l'étape 2)

Date : 2026-11-30 · Statut : à valider par Jean-Luc

## 1. Intention

Jean-Luc porte des prothèses auditives reliées en **Bluetooth direct** à son **PC professionnel**. Le son qui leur arrive (Teams, vidéos, navigateur) manque de corps et n'est pas réglable. Il veut une application qui **capte tout le son du PC, le corrige (égaliseur complet, compression) et l'envoie vers les prothèses**, avec une interface agréable, inspirée de l'app du Microsoft Store « Equalizer & Surround SoundFx » (qu'il ne peut pas utiliser : elle repose sur le pilote Equalizer APO).

Le succès : il lance sa session, l'app est déjà là (icône près de l'horloge), il entend Teams mieux qu'avant et ajuste en deux clics.

## 2. Contraintes établies (vérifiées sur le PC pro)

| Fait | Conséquence |
|---|---|
| Pas de droits administrateur | Aucun pilote, aucun câble audio virtuel, aucune installation système |
| Micro bloqué dans Chrome **et** Edge par l'entreprise | Piste « page web » abandonnée (sans accès micro, le navigateur ne peut pas choisir la sortie) |
| PowerShell en `FullLanguage`, stratégie machine `RemoteSigned` | On livre des `.ps1` + du C# compilé au lancement par `Add-Type`. Les fichiers copiés depuis un mail / OneDrive doivent être débloqués (`Unblock-File`) |
| Prototype `spike/passe-son.ps1` testé sur le PC pro | La capture « loopback » WASAPI de la sortie par défaut **continue de fonctionner quand les haut-parleurs du PC sont coupés** ; l'envoi vers les prothèses Bluetooth marche ; graves et volume réagissent |
| Prothèses : petits transducteurs | Les graves sous ~250 Hz restent peu audibles quoi qu'on fasse ; l'égaliseur sert surtout entre 250 Hz et 4 kHz |
| Bluetooth : si Teams utilise le micro des prothèses, Windows passe en mode « mains libres » (son bande étroite) | Teams doit utiliser micro et haut-parleur **du PC** ; l'app le rappelle |

**Montage d'utilisation** (validé) : sortie par défaut de Windows = haut-parleurs du PC, **son coupé** ; Teams → haut-parleur et micro du PC ; l'app capte la sortie par défaut et joue vers les prothèses.

Contraintes techniques qui en découlent :
- **Windows PowerShell 5.1** (présent sur tout Windows 11) → `Add-Type` compile en **C# 5** : pas de `$"..."`, `?.`, `nameof`, membres `=>`, `out var`. API **.NET Framework 4.x** uniquement.
- **Aucune dépendance externe** (règle du socle) : pas de NuGet, pas de DLL tierce. WinForms, System.Drawing, WASAPI par interop COM, FFT écrite à la main.
- Scripts `.ps1` en UTF-8 **avec BOM**. Identifiants en anglais, textes de l'interface en français.

## 3. Buts, non-buts, anti-buts

**Buts (étape 1)**
1. Moteur audio robuste : capture loopback de la sortie par défaut → traitement → sortie prothèses choisie et mémorisée.
2. Égaliseur graphique **31 bandes** (tiers d'octave ISO, 20 Hz – 20 kHz) + **vue simplifiée 10 bandes** (une par octave).
3. **Compresseur** réglable + **limiteur** de sécurité toujours actif.
4. **Préréglages** : quelques préréglages fournis + préréglages personnels (enregistrer, renommer, supprimer).
5. **Spectre en direct** affiché derrière la courbe de l'égaliseur.
6. Bouton **son brut / traité** pour comparer.
7. **Icône près de l'horloge**, **démarrage automatique** à l'ouverture de session, fermer la fenêtre = réduire.
8. Reprise automatique après **coupure Bluetooth**, et **protection anti-larsen**.

**Non-buts** : surround / HRTF, correction de casque, traitement du micro, installeur, mise à jour automatique, signature de code. **Réglage par application = étape 2** (§ 8).

**Anti-buts** (même si « ça marche », c'est un échec) :
- **Un éclat sonore dans les prothèses.** Le signal **envoyé par l'app** ne dépasse jamais −1 dBFS (la conversion de format de Windows peut ajouter un léger dépassement, et le volume Windows de la sortie prothèses reste hors de notre contrôle) ; tout changement de gain (préréglage, volume, brut/traité, reprise après coupure) est rampé (≥ 30 ms) ; au démarrage, le volume part du dernier réglage, jamais d'un gain par défaut supérieur.
- **Perdre le son sans le savoir.** Si le moteur s'arrête ou attend les prothèses, l'icône et la fenêtre le montrent, avec une notification.
- **Un décalage gênant avec l'image** : latence ajoutée visée ≤ 60 ms, jamais plus de ~100 ms.
- Tout ce qui demanderait un droit administrateur ou une installation.

## 4. Approches envisagées (choix de Jean-Luc : A)

| | Approche | Pour | Contre |
|---|---|---|---|
| **A ✔** | Fenêtre **WinForms dessinée à la main** (thème sombre), moteur C# de `passe-son.ps1` | Une seule techno, icône de notification native, sûre sur le PC pro | Chaque élément visuel est à dessiner |
| B | Fenêtre WPF | Effets visuels plus simples | Plus lourd depuis PowerShell, WinForms quand même pour l'icône |
| C | Page HTML du premier prototype comme panneau de réglage, reliée au moteur en local | Réutilise l'existant | Onglet de navigateur ouvert en permanence, communication locale peut-être bloquée |

Écartés plus tôt : Equalizer APO / câble virtuel (pilote, admin), page web seule (micro bloqué), Python (installation).

## 5. Architecture

```
AudioProtheses/
  AudioProtheses.ps1        lanceur : compile src\*.cs (Add-Type -Path, réf. System.Windows.Forms, System.Drawing), instance unique, Application.Run
  Install.ps1               débloque les fichiers, crée/retire le raccourci de démarrage (dossier Startup de l'utilisateur) et un raccourci Bureau
  src/
    Interop/                interfaces COM WASAPI (reprises du spike)
    Audio/AudioEngine.cs    threads, capture, sortie, anneau, dérive d'horloge, surveillance des périphériques
    Dsp/                    Biquad, GraphicEq31, Compressor, Limiter, GainRamp, Fft, SpectrumTap
    Settings/               réglages et préréglages (fichiers texte)
    Ui/                     MainForm, contrôles dessinés (EqGraph, BandSlider, Knob/Slider, Meter), TrayIcon, Theme
    SelfTests.cs            tests sans matériel audio, appelés par scripts\verify.ps1
  scripts/verify.ps1        compile + lance SelfTests ; code de sortie ≠ 0 si échec
  spike/                    prototypes jetables (référence, pas de code partagé)
```

Lancement : `conhost.exe powershell.exe -NoProfile -WindowStyle Hidden -File AudioProtheses.ps1`. Passer par `conhost.exe` force la console classique : avec Windows Terminal comme terminal par défaut (cas courant sur Windows 11), `-WindowStyle Hidden` ne cache pas la fenêtre, et la fermer tuerait l'app. Le raccourci force `powershell.exe` (5.1), pas `pwsh`. (Décision du constructeur, suite relecture.)

### 5.1 Moteur audio

- **Capture** : `IAudioClient` en mode partagé, `AUDCLNT_STREAMFLAGS_LOOPBACK`, sur la sortie par défaut (rôle console), format de mixage (float 32 attendu ; autre format → erreur claire).
- **Sortie** : périphérique choisi par son **ID** (mémorisé avec son nom), `AUTOCONVERTPCM | SRC_DEFAULT_QUALITY` avec le format de la capture.
- **Boucle** : thread dédié priorité haute, **pilotée par événement** côté sortie (`AUDCLNT_STREAMFLAGS_EVENTCALLBACK` sur le client de sortie : Windows réveille le thread à chaque période, ~10 ms) ; à chaque réveil, on vide la capture puis on remplit la sortie. **Pas de sondage à 2 ms comme le spike** : Windows 11 cesse d'honorer `timeBeginPeriod` quand les fenêtres du processus sont réduites ou cachées, ce qui est le cas normal d'une app dans la zone de notification. Par sécurité, le processus demande aussi `PROCESS_POWER_THROTTLING_IGNORE_TIMER_RESOLUTION` (`SetProcessInformation`). Inscription MMCSS « Pro Audio » via `avrt.dll` si elle réussit (sans admin).
- **Atténuation pendant les appels** : par défaut, Windows baisse « les autres sons » de 80 % pendant un appel Teams, ce qui toucherait notre flux vers les prothèses (qui porte justement la voix de Teams). Le flux de sortie s'en exclut (`IAudioSessionControl2::SetDuckingPreference(true)`, documenté, sans admin).
- **Latence et dérive** (avec le spike, Jean-Luc n'a pas noté de décalage gênant image/son : on garde ces valeurs) : réserve visée 25 ms dans le tampon de sortie, anneau plafonné à 50 ms (au-delà : on saute vers 12 ms). Quand Windows n'envoie rien (silence), on comble par du silence. Compteurs exposés (sauts, silences comblés) pour le diagnostic.
- **Surveillance** (sondage toutes les 1 s, plus simple et plus robuste que les notifications COM) :
  - prothèses absentes ou `AUDCLNT_E_DEVICE_INVALIDATED` → état **« En attente des prothèses »**, nouvelle tentative toutes les 2 s, reprise avec rampe ;
  - sortie par défaut de Windows changée → la capture est rouverte sur la nouvelle sortie par défaut ;
  - **sortie par défaut = prothèses** (Windows le fait souvent à la connexion Bluetooth) → **pause immédiate**, puis, si l'option « Remettre automatiquement les haut-parleurs du PC en sortie par défaut » est cochée (**cochée par défaut**, choix de Jean-Luc), l'app remet en sortie par défaut la **dernière sortie par défaut qui n'était pas les prothèses** (mémorisée dans les réglages ; à défaut, la première sortie active qui n'est pas les prothèses), pour les rôles console, multimédia et communications, puis reprend. Cela passe par l'interface non documentée `IPolicyConfig::SetDefaultEndpoint` (sans admin, utilisée par des outils courants de bascule audio). Si l'option est décochée ou si l'appel échoue : état **« Larsen évité »**, notification et explication (« Mets les haut-parleurs du PC en sortie par défaut ») ;
  - nom de la sortie choisie contenant « Hands-Free » / « mains libres » → avertissement (mode Bluetooth téléphone). Sans effet si les prothèses n'exposent qu'une seule sortie (LE Audio) : le contrôle est sans risque et reste.
- **États** exposés à l'interface : `Running`, `WaitingForDevice`, `LoopPrevented`, `Error(message)`, `Stopped`, `Paused`, `Idle`.
- **Pause et veille des prothèses** (ajout du 2026-12-01) : tant qu'un flux leur arrive, les prothèses restent en mode « streaming » et amplifient fortement le bruit ambiant. Envoyer du silence ne suffit pas : il faut **libérer le client de rendu WASAPI** pour que le lien audio Bluetooth se ferme.
  - Décision dans une classe pure, `SilenceGate` (temps injecté) : **pause manuelle** (bouton « Prothèses : actives / en pause » et menu de l'icône, non mémorisée : actif au lancement) > **veille automatique** (case « Couper l'envoi quand il n'y a pas de son », cochée par défaut, durée 3 s bornée à 1…60 s, dans `settings.ini` : `idlecut`, `idlecut.seconds`).
  - Seuil : **−60 dBFS crête** sur le son capté **avant** la chaîne (indépendant des réglages). Le silence d'un loopback est fait de zéros exacts, de paquets marqués silencieux ou d'aucun paquet ; un contenu réel (voix, musique, même un passage doux) dépasse −60 dBFS crête presque tout le temps ; un bruit de fond d'enregistrement ou un bruit de confort reste en dessous. La décision ne dépend que du temps écoulé depuis la dernière crête au-dessus du seuil : paquets absents et paquets silencieux se traitent pareil. Hystérésis : réveil au premier morceau au-dessus du seuil, veille après la durée continue de silence.
  - La **capture continue** en pause et en veille (vu-mètre d'entrée, détection du réveil), y compris quand les prothèses sont absentes pendant la pause ; elle ne s'arrête que s'il n'y a plus de sortie par défaut. Le vu-mètre de sortie et le spectre (signal envoyé) tombent à zéro, ce qui est vrai : rien n'est envoyé. Un flux rouvert sans rendu (changement de sortie pendant une pause ou une veille) garde la chaîne muette, sans fondu entrant.
  - Machine d'état du rendu dans une classe pure, `RenderLink` (côté moteur injecté, `IRenderSide`). Fermeture : fondu de 30 ms dans la chaîne, puis libération du client de rendu 150 ms plus tard (la réserve de ≤ 100 ms s'est vidée) ; un réveil pendant ce délai annule le fondu (retour depuis le gain courant). Réouverture : nouveau client de rendu (même format), arriéré de capture jeté, tampon de latence vidé **sans compter de saut**, fondu depuis le silence (30 ms), puis publication de « mains libres » et du volume Windows de la sortie **à chaque ouverture effective**. Le compteur « silences comblés » n'avance pas pendant la veille.
  - Alerte « sortie coupée dans Windows » : la bulle ne se redéclenche que si la sortie a été vue **non coupée** entre-temps (ni la veille, ni la pause, ni un volume encore inconnu ne la réarment) ; en veille, le bandeau garde son état (ni apparition ni clignotement à chaque cycle veille → son) ; en pause, aucun bandeau.
  - **Limite** : le début du son qui réveille est perdu (le temps d'ouvrir le rendu, puis la reconnexion Bluetooth, ~0,5–2 s). On ne le garde pas : la latence plafond est de 50 ms, ce qui ne couvrirait qu'une fraction de la reconnexion, et rejouer du son en retard décalerait l'image et le son.
  - **Sons de Windows hors des prothèses** (ajout du 2026-12-02) : réglage persistant « Sons de Windows dans les prothèses » (`settings.ini` : `systemsounds`, **oui** par défaut = comportement inchangé), bouton « Sons Windows : entendus / coupés » dans la fenêtre, case dans le menu de l'icône et dans ⚙. Sur « non » :
    - **Détection** : session audio « Sons système » de la sortie **captée** (`IAudioSessionManager2` → `GetSessionEnumerator` → `IAudioSessionControl2::IsSystemSoundsSession() == S_OK`) ; on suit la session, pas un processus (son PID change : taskhostw puis 0). Rappel `IAudioSessionEvents::OnStateChanged` implémenté à la main (`SystemSoundSession`) : Windows l'appelle sur un fil MTA à lui, il n'écrit que des champs (état volatil, compteur d'activations par `Interlocked` : une activation brève entre deux tours n'est pas perdue). Compteur de crête de la session (`IAudioMeterInformation` par QueryInterface sur le contrôle), lu à chaque tour seulement quand la session est active. La session est ouverte par la supervision (chaque seconde, ou tout de suite après un changement de réglage ou une réouverture de la capture : nouvelle sortie par défaut → session retrouvée), réessayée chaque seconde si elle n'existe pas encore, rouverte si Windows la déconnecte, relue chaque seconde (rappel manqué), libérée sur « oui » et à la fermeture du flux. Écartée : la capture « process loopback » en exclusion (PID instable, risque de capter notre propre sortie → larsen).
    - **Mesures sur le PC de dev** (Hand, Asterisk, notification « toast ») : rappel « active » 28 à 45 ms avant le son dans la capture loopback (le rappel arrive ~8 ms avant un sondage de `GetState` à 2 ms) ; compteur de crête non nul 15 à 30 ms avant le son capté, éteint 100 à 160 ms **après** sa fin ; session inactive ~0,6 s après la fin du son.
    - **Décision** (`SystemSoundGate`, pure, temps injecté) : coupé dès l'activation ; coupé tant que la session est active et sonore ; reprise **150 ms** après le dernier son de la session (sans attendre l'inactivité : 0,6 s de voix gagnées) ; 300 ms laissées au son pour démarrer après l'activation. Pourquoi 150 ms : le compteur s'éteint déjà 100 à 160 ms après le son capté (la queue est couverte) ; les 150 ms couvrent la gigue des tours de pompe (10 ms), des rappels et les queues sous −60 dB. Plusieurs sons enchaînés pendant le maintien = une seule coupure.
    - **Coupure** : gain dédié à l'**entrée** de la chaîne (`ProcessingChain.SystemSoundCut`, avant pré-gain, égaliseur, compresseur et chemin brut) : silence en **5 ms** (rampe linéaire, sans clic), reprise en **30 ms** ; indépendant du fondu de pause/veille (les deux se multiplient). Le compresseur ne voit pas le son coupé (pas de pompage, graphe cohérent : le point tombe) ; le vu-mètre d'entrée montre le son du PC, celui de sortie et le spectre le silence envoyé. Le rendu **reste ouvert** : ce n'est ni la pause ni la veille, le Bluetooth ne se ferme pas. Ligne d'état « Son Windows coupé » pendant la coupure (l'état du moteur reste « actif ») ; diagnostic : session trouvée (rappel en place ou relevé), nombre de coupures, avance mesurée.
    - **Marge** : la coupure agit avant le tampon de latence (25 ms) ; ce qui compte est l'avance de l'activation sur la capture, moins l'attente du tour de pompe suivant (≤ 10 ms) et le fondu (5 ms). Le moteur mesure, au temps du fil audio, l'avance de la coupure sur le premier paquet capté au-dessus de −60 dBFS (seulement si la capture était silencieuse 100 ms avant) et compte les coupures « en retard » (son capté au même tour que la coupure : son début passe dans le fondu). PC de dev, test matériel répété : **10 à 33 ms**, aucune en retard. Marge positive mais d'un tour de pompe au pire ; si le PC pro montre des coupures en retard (diagnostic), option prévue : retarder de 10 à 20 ms l'entrée de la chaîne **seulement sur « non »** (latence ajoutée seulement dans ce mode). Non codée tant que la recette ne la demande pas.
    - **Veille** : pendant une coupure, le son capté n'est montré à `SilenceGate` que si l'envoi est déjà actif : un son de Windows seul ne réveille pas l'envoi (le Bluetooth ne s'ouvre pas pour du silence), et pendant l'envoi il compte comme du son (pas de mise en veille au milieu d'une phrase coupée par un bip). La pause manuelle l'emporte (rien n'est envoyé de toute façon).
    - **Limites** : tout l'envoi est coupé pendant le son de Windows, voix comprise (un bip ≈ 1,5 s, une notification ≈ 1,3 s, + 0,15 s) ; les sons joués par Teams, Outlook ou le navigateur eux-mêmes ne passent pas par cette session et ne sont pas concernés ; une bannière de notification qui sonne avec un son de Windows l'est. La première alerte après la création de la session (rare : elle existe d'ordinaire dès l'ouverture de session) peut passer, le temps de la retrouver (≤ 1 s).
  - **La pause n'ouvre ni ne ferme rien d'autre que le rendu ; la remise des haut-parleurs continue.** Si les prothèses redeviennent la sortie par défaut de Windows pendant une pause ou une veille, Windows leur enverrait directement le son du PC, sans limiteur : la remise automatique des haut-parleurs (et, si elle est décochée ou échoue, l'état « Larsen évité ») reste donc active. Seuls l'ouverture du rendu et l'attente des prothèses (message et bulle « en attente ») sont suspendus en pause (`Supervisor.WhilePaused`).
- **Prévoir l'étape 2** : la chaîne de traitement est une instance (`ProcessingChain`) ; le moteur doit pouvoir mélanger plusieurs couples « source + chaîne » plus tard sans tout réécrire.

### 5.2 Traitement (par canal, en double précision, lié en stéréo pour la dynamique)

Ordre : **pré-gain → égaliseur 31 bandes → compresseur → volume → limiteur**. « Son brut » court-circuite tout sauf le limiteur, avec rampe.

- **Égaliseur** : 31 filtres en cloche (RBJ « peaking »), centres ISO 1/3 d'octave (20, 25, 31.5, 40, 50, 63, 80, 100, 125, 160, 200, 250, 315, 400, 500, 630, 800, 1k, 1.25k, 1.6k, 2k, 2.5k, 3.15k, 4k, 5k, 6.3k, 8k, 10k, 12.5k, 16k, 20k), gain −15 … +15 dB par curseur. Bandes ≥ fréquence de Nyquist ignorées. La courbe affichée est la **réponse réelle** calculée à partir des filtres.
  - *Révision 2026-12-01 (égaliseur adouci)* : le Q ≈ 4,3 d'origine faisait des bosses entre les centres quand plusieurs bandes voisines étaient baissées (« dos de chameau »). Les bandes sont désormais larges : **Q = 2**, largeur constante en octaves avec compensation de la déformation bilinéaire près de Nyquist (facteur plafonné à 2). Pour que des bandes larges voisines ne s'additionnent pas, une **correction d'interaction** (`EqCorrection`) calcule les gains internes des filtres : matrice d'interaction 31×31 (réponse de chaque filtre à chaque centre), moindres carrés par Gauss, puis 3 raffinements sur la réponse réelle (non linéaire en gain). Résultat : réponse à chaque centre = curseur (écart < 0,1 dB), ondulation entre centres < 0,2 dB pour un plateau (0,08 dB à 48 kHz, 0,15 dB à 44,1 kHz). Gains internes bornés à ±30 dB (une bande seule à ±15 entourée de 0 demande ≈ ±28 dB). Les centres des bandes restent exacts, sauf pour un ensemble de bandes « souples » résolu à part (moindres carrés par complément de Schur) : (1) une bande qui dépasserait la borne (encoche isolée de 30 dB, curseurs alternés) y reçoit sa propre régularisation de Tikhonov, doublée jusqu'à rentrer dans la borne — l'adoucissement reste local (bandes à plus de 2 octaves d'une encoche irréalisable : écart < 0,01 dB) ; (2) si la réponse réelle au milieu de deux centres dépasse de plus de 0,8 dB le curseur le plus haut (deux bandes voisines à +15 entourées de 0), ce milieu devient une équation et les deux bandes voisines deviennent souples : dépassement mesuré ≤ 0,85 dB, centres à −0,5 dB. L'intervalle dont le centre haut dépasse 0,4 × fs (16–20 kHz à 44,1 et 48 kHz) n'est pas surveillé : la bande 20 kHz y est déformée quoi qu'on fasse. Calcul au changement de réglage (≈ 1 à 2,5 ms), hors du fil audio et hors du verrou du moteur que prend le fil audio (`ProcessingChain.Prepare`, puis dépôt rapide) ; la rampe de 30 ms porte sur les gains internes. La courbe affichée est calculée à la fréquence d'échantillonnage réelle du moteur. Curseurs tous à 0 = filtre neutre exact.
- **Vue 10 bandes** (31.5 Hz … 16 kHz) : chaque curseur pilote les 3 bandes de son octave ensemble ; il affiche leur moyenne ; le bouger applique le même décalage aux 3. Les deux vues éditent les mêmes 31 valeurs.
- **Compresseur** : descendant, détection crête lissée, liaison stéréo. Réglages : seuil (−60…0 dB), taux (1:1…20:1), attaque (1…200 ms), relâchement (20…1000 ms), genou (0…12 dB), gain de compensation (0…24 dB), marche/arrêt. Indicateur de réduction de gain.
- **Limiteur** : plafond −1 dBFS fixe, attaque immédiate, relâchement ~150 ms, écrêtage dur à ±1 en dernier recours. Toujours actif. Indicateur quand il travaille de façon soutenue.
- **Changement de paramètres** : coefficients recalculés par bloc, gains rampés ; pas de clic audible en déplaçant un curseur.

### 5.3 Spectre

FFT maison (radix-2, 4096 points, fenêtre de Hann) sur le **signal de sortie** (ce qui part vers les prothèses), lissée en tiers d'octave, rafraîchie ~25 fois/s. Le moteur dépose les échantillons dans un anneau dédié ; l'interface lit sans bloquer le thread audio.

### 5.4 Réglages et préréglages

- Dossier : `%APPDATA%\AudioProtheses\`. `settings.ini` (sortie choisie : ID + nom, préréglage courant, compresseur, volume, vue 10/31, position de fenêtre, démarrage auto) ; `presets\<nom>.ini` pour les préréglages personnels.
- Format texte `clé=valeur` (31 gains séparés par des `;`), écrit par l'app, lisible à la main. Écriture atomique (fichier temporaire puis remplacement).
- Préréglages fournis, non modifiables : **Plat**, **Graves +**, **Voix claire**, **Teams** (voix : coupe sous 100 Hz, léger renfort 1–4 kHz, compression douce). Valeurs exactes laissées au constructeur, à affiner avec Jean-Luc.
- Toute modification des curseurs fait passer le préréglage en « (modifié) » ; « Enregistrer » / « Enregistrer sous… » / « Renommer » / « Supprimer ».

### 5.5 Interface

Fenêtre unique ~1100 × 680, redimensionnable, **thème sombre**, une couleur d'accent, textes ≥ 11 pt, contraste élevé. Mise en page dans l'esprit de l'app du Store (captures à venir de Jean-Luc ; on s'en inspire, on ne la copie pas : ni nom, ni logo, ni éléments graphiques).

```
┌──────────────────────────────────────────────────────────────────────────┐
│ ● Actif → Prothèses (Phonak…)   [Sortie ▾]   [Préréglage ▾] [Enregistrer]│
│                                               [ Brut | Traité ]   [⚙]   │
├──────────────────────────────────────────────────────────────────────────┤
│  +15 ┤        spectre (gris) + courbe EQ (accent)                        │
│    0 ┤──────────────────────────────────────────────────────────────    │
│  -15 ┤ 20   50  100  200  500  1k   2k   5k  10k  20k                    │
├──────────────────────────────────────────────────────────────────────────┤
│ [31 bandes | 10 bandes]   ▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮▮  [Remettre à plat]│
├───────────────────────────────┬──────────────────────────────────────────┤
│ COMPRESSEUR  [on]             │ NIVEAUX  Entrée ▬▬▬▬   Sortie ▬▬▬▬       │
│ Seuil  Taux  Attaque  Relâch. │ Pré-gain ─○─   Volume ─○─                │
│ Genou  Compensation  Réduc. ▮ │ Limiteur : repos / travaille             │
└───────────────────────────────┴──────────────────────────────────────────┘
```

- Curseurs des bandes : glisser, molette (±0,5 dB), double-clic = 0, valeur affichée au survol. Clic-glisser possible directement sur la courbe en vue 10 bandes (au choix du constructeur).
- **Icône près de l'horloge** : couleur selon l'état (actif / attente / pause-larsen / erreur ; veille en bleu, pause en gris) ; double-clic = ouvrir ; menu : Ouvrir, Mettre les prothèses en pause / Réactiver les prothèses, Brut/Traité, Sons de Windows dans les prothèses (case), Préréglages ▸, Quitter. Notification (bulle) au passage en attente, en pause larsen, en erreur et au retour à l'état actif.
- Fermer la fenêtre = la réduire dans l'icône. « Quitter » arrête le moteur.
- **⚙ Paramètres** : démarrage automatique (case à cocher → crée/retire le raccourci dans `shell:startup`), « Remettre automatiquement les haut-parleurs du PC en sortie par défaut » (cochée par défaut), rappel du montage (haut-parleurs du PC en sortie par défaut et coupés ; Teams sur micro et haut-parleur du PC), diagnostic copiable (formats, latences, compteurs, version Windows).
- **Instance unique** (mutex nommé) : un second lancement ramène la fenêtre existante au premier plan.

## 6. Vérification

- `scripts\verify.ps1` : compile `src\*.cs` exactement comme le lanceur, puis exécute `SelfTests` ; code de sortie 0 seulement si tout passe. Tests **sans matériel audio** :
  - égaliseur plat = signal inchangé (à 1e-6 près) ; réponse d'une bande à sa fréquence centrale ≈ gain demandé (±0,5 dB) ; plateau de bandes voisines sans bosse entre les centres (< 1 dB) ; réglages extrêmes : gains internes bornés, filtres stables ;
  - vue 10 bandes ↔ 31 bandes cohérentes ;
  - compresseur : courbe statique conforme (seuil, taux, genou) ;
  - limiteur : bruit aléatoire à +20 dB → aucun échantillon au-delà de −1 dBFS (après le régime transitoire d'attaque nulle : jamais) ;
  - rampes : un changement de gain n'introduit pas de saut d'échantillon > seuil ;
  - FFT : sinus pur → pic dans le bon tiers d'octave ;
  - réglages et préréglages : écriture puis relecture identiques, fichier corrompu → valeurs par défaut sans plantage ;
  - anneau / dérive : simulation capture plus rapide/plus lente que la sortie → latence bornée.
- **Sur le PC de développement** (une seule sortie : Realtek) : mode test du moteur qui renvoie vers la même sortie à −100 dB (comme le spike) ou jette le signal ; vérifie capture, compteurs, absence d'exception.
- **Recette sur le PC pro par Jean-Luc** (liste fournie) : son dans les prothèses ; haut-parleurs coupés ; **vrai appel Teams** (la voix ne baisse pas quand l'appel démarre) ; fenêtre réduite pendant 10 minutes sans craquement ; coupure puis retour du Bluetooth ; bascule de la sortie par défaut sur les prothèses → l'app remet les haut-parleurs et repart (option cochée) ou se met en pause larsen (option décochée) ; démarrage auto après redémarrage ; préréglages ; décalage image/son acceptable sur une vidéo.

## 7. Livraison sur le PC pro

Copie du dossier (OneDrive ou clé USB ; la messagerie bloque probablement les `.ps1` — Jean-Luc a dû renommer le spike en `.pdf` pour le transférer ; prévoir un `.zip` du dossier) → `Get-ChildItem -Recurse | Unblock-File` → `Install.ps1` (fait le déblocage, crée les raccourcis, propose le démarrage auto). Aucune écriture hors `%APPDATA%\AudioProtheses`, du dossier de l'app et des dossiers Démarrage/Bureau de l'utilisateur.

## 8. Étape 2 — réglage par application (cadrage seulement)

Windows 10 build 20348+ / Windows 11 permet de capter le son d'**un processus et de ses enfants** sans pilote (`ActivateAudioInterfaceAsync` + `AUDIOCLIENT_PROCESS_LOOPBACK_PARAMS`, modes *inclure* / *exclure*). Idée : un flux « Teams » (inclure l'arbre de Teams) et un flux « tout le reste » (exclure Teams), chacun avec sa chaîne et son préréglage, mélangés avant le limiteur. À concevoir à part une fois l'étape 1 utilisée au quotidien. L'étape 1 doit seulement ne pas l'empêcher (§ 5.1, `ProcessingChain`).

## 9. Laissé au constructeur

Valeurs exactes des préréglages fournis ; dessin détaillé des contrôles et couleurs (dans le cadre du § 5.5) ; découpage fin des fichiers C# ; détails de la FFT et du lissage du spectre ; mise en cache éventuelle de la compilation (seulement si le lancement dépasse ~5 s, et sans DLL hors du dossier de l'app).
