# Recette d'AudioProtheses (étape 1) — à faire sur le PC pro

Source : spec § 6. À cocher par Jean-Luc, avec la date. Chaque point non coché ou douteux : copier le diagnostic (⚙ → Copier) et le noter à côté.

Date : ____ · Version du zip : ____ · Prothèses : ____

## Installation
- [ ] Zip extrait, `Get-ChildItem -Recurse | Unblock-File` puis `Install.ps1` : aucun message d'erreur.
- [ ] Raccourci AudioProtheses sur le Bureau ; il ouvre la fenêtre sans console visible.
- [ ] L'icône ronde apparaît près de l'horloge (sinon sous la flèche « ^ »).
- [ ] Un second lancement ramène la fenêtre existante au premier plan (pas de deuxième icône).

## Mise à jour par GitHub (réseau de l'entreprise)
- [ ] Le raccourci « Mettre à jour AudioProtheses » est sur le Bureau après `Install.ps1`.
- [ ] Double-clic : la fenêtre noire montre les 5 étapes, le téléchargement passe le proxy de l'entreprise, « Mise à jour terminée », pause à la fin. Si « Numéro de version indisponible » s'affiche (api.github.com bloqué), noter le message : ____.
- [ ] Première mise à jour (ancienne version sans canal « quitter ») : « Fermeture forcée », puis l'app revient seule près de l'horloge ; les réglages sont intacts.
- [ ] Mise à jour suivante : « Demande de fermeture envoyée… » puis « AudioProtheses est fermée » (sortie propre, pas de fermeture forcée), l'app revient seule, réglages intacts.
- [ ] Second double-clic juste après : « déjà à jour », l'app n'est pas fermée.
- [ ] Réseau coupé (Wi-Fi désactivé) : message rouge clair, « Ton application installée est restée intacte », l'app tourne toujours.
- [ ] Après la mise à jour et un redémarrage du PC : l'app démarre seule (fichiers bien débloqués).

## Son
- [ ] Du son (vidéo, musique) arrive dans les prothèses.
- [ ] Les haut-parleurs du PC sont coupés : aucun son dans la pièce, et pas de larsen.
- [ ] Brut / Traité : on entend la différence ; aucun clic en basculant ni en bougeant un curseur.
- [ ] **Égaliseur adouci** : baisser 4 ou 5 curseurs voisins (par exemple 630 Hz à 1,6 kHz à −6) : la courbe forme un plateau lisse, sans bosses entre les curseurs, et le son ne « grésille » pas d'un réglage à l'autre. Remonter un seul curseur à +6 : la bosse est nette et localisée. Impression d'écoute : ____.
- [ ] Charge processeur avec un préréglage actif (Gestionnaire des tâches, processus `powershell` d'AudioProtheses) : noter le pourcentage, et le nombre de canaux de la sortie (⚙ → Diagnostic) : ____ % / ____ canaux.
- [ ] Préréglages existants après l'adoucissement (Plat, Graves +, Voix claire, Teams, et les préréglages personnels déjà enregistrés) : ils sonnent comme avant ou mieux, sans excès ni manque nouveau ; noter ceux à retoucher : ____.
- [ ] Préréglages (Plat, Graves +, Voix claire, Teams, un préréglage personnel enregistré puis rechargé) : le son change comme attendu, « (modifié) » apparaît puis disparaît à l'enregistrement.
- [ ] Le spectre et les niveaux bougent en temps réel ; l'indicateur du limiteur s'allume sur un son très fort.
- [ ] **Graphe du compresseur**, à l'échelle d'affichage du PC pro (125 % ou 150 %, noter laquelle : ____ %) : la fenêtre tient dans l'écran (taille par défaut 1100 × 760, ramenée à la hauteur de l'écran), rien ne se chevauche dans les panneaux du bas, les chiffres des axes (−60 à 0), « seuil », « plafond −1 dBFS » et l'échelle de la réduction (0, −12, −24) se lisent sans effort. Si la fenêtre avait une taille mémorisée plus petite, l'agrandir une fois.
- [ ] Graphe, comportement : bouger **Seuil**, **Taux**, **Genou**, **Compensation** et **Volume** déplace la courbe aussitôt ; **Désactivé** la rend grise et droite ; le point blanc suit le son (il disparaît dans le silence) ; la bande « Réduction » monte sur un passage fort puis redescend au rythme du **Relâchement**. Compréhensible ? oui / non. Remarques : ____.
- [ ] Décalage image/son acceptable sur une vidéo.
- [ ] Graves + : si le son sature ou si la voix est écrasée, essayer des valeurs plus douces (+4 / +6 au lieu de +6 / +8) — valeurs à affiner avec Jean-Luc. Valeurs retenues : ____.
- [ ] Quitter pendant une vidéo : le clic éventuel est-il gênant ? oui / non.

## Pause et veille des prothèses
- [ ] Bouton **Prothèses : actives** → **en pause** pendant une vidéo : le son s'arrête sans clic, et **les prothèses repassent en mode normal** (le bruit ambiant n'est plus amplifié). Délai entre l'appui et le retour au mode normal : ____ s.
- [ ] En pause, une vidéo qui joue ne réveille rien ; la sortie par défaut de Windows n'a pas changé ; aucun bandeau ni bulle.
- [ ] En pause, éteindre puis rallumer les prothèses : pas de bulle « en attente » ; si Windows les remet en sortie par défaut, l'app remet les haut-parleurs du PC (option cochée) et rien n'arrive dans les prothèses ; l'état revient à « En pause ».
- [ ] Sortie des prothèses coupée dans Windows, plusieurs veilles et reprises : une seule bulle « sortie coupée », et le bandeau ne clignote pas.
- [ ] Réactiver (bouton, puis par le menu de l'icône) : le son revient sans clic. Délai : ____ s.
- [ ] Veille : vidéo en pause pendant plus de 3 s → l'état passe à « En veille (pas de son) » (icône bleue) et les prothèses repassent en mode normal.
- [ ] Reprise : relancer la vidéo → le son revient seul. **Mesurer** le délai de reprise (____ s) et le début de son perdu (____ s, par exemple en relançant une phrase connue). Gênant ? oui / non. Si oui, essayer une durée plus longue (⚙) : valeur retenue ____ s.
- [ ] Teams : pendant un appel, les silences de l'interlocuteur font-ils passer en veille (début de phrase coupé) ? oui / non. Si oui, noter s'il vaut mieux décocher la case pendant les appels.
- [ ] Après 10 minutes avec plusieurs veilles et reprises : ⚙ → Diagnostic, « Sauts (dérive) » et « Silences comblés » restent faibles : ____ / ____.
- [ ] Relancer l'app après une pause : les prothèses sont actives (la pause n'est pas mémorisée).

## Sons de Windows dans les prothèses
- [ ] Par défaut (bouton **Sons Windows : entendus**) : un bip de Windows s'entend dans les prothèses comme avant.
- [ ] Bouton → **Sons Windows : coupés** (puis relancer l'app : le choix est resté ; le menu de l'icône et ⚙ affichent le même état).
- [ ] Pendant une vidéo, provoquer un **bip** de Windows (par exemple `[System.Media.SystemSounds]::Asterisk.Play()` dans PowerShell, ou une boîte « Voulez-vous enregistrer ? ») : le bip s'entend sur les haut-parleurs du PC, **pas dans les prothèses** (ni son début) ; la vidéo s'interrompt dans les prothèses le temps du bip, **sans clic** ni à la coupure ni à la reprise ; la reprise est propre (pas de saut de volume). « Son Windows coupé » s'affiche pendant le bip.
- [ ] Même chose avec une **notification Windows** (bannière en bas à droite avec le son de Windows, par exemple au branchement d'une clé USB) : son non entendu dans les prothèses. Noter aussi ce que font les notifications de Teams et d'Outlook : leur son passe-t-il dans les prothèses ? Teams : oui / non ; Outlook : oui / non. (Attendu : un son joué par le programme lui-même passe ; une bannière Windows qui sonne avec le son de Windows est coupée.)
- [ ] **Pendant un appel Teams** : bip de Windows → la voix de l'interlocuteur est coupée le temps du bip (limite connue), le bip n'arrive pas dans les prothèses, la voix revient proprement juste après. Durée de voix perdue gênante ? oui / non : ____.
- [ ] Les prothèses ne repassent **pas** en mode normal pendant la coupure (le Bluetooth reste ouvert : ce n'est pas la pause).
- [ ] En veille (icône bleue), un bip de Windows seul ne réveille pas l'envoi (les prothèses restent en mode normal).
- [ ] ⚙ → Diagnostic après quelques bips : « Session « Sons système » : trouvée (rappel en place) » ; « Sons de Windows coupés » compte les bips ; **« Avance de la coupure sur le son »** : noter la dernière et le minimum (____ ms / ____ ms) et le nombre **« en retard »** (____). Si « en retard » n'est pas 0, ou si le début d'un bip s'entend : le noter (piste : ajouter quelques ms de latence seulement sur « coupés », voir la spec § 5.1).
- [ ] Changer la sortie par défaut de Windows (haut-parleurs ↔ casque ou station d'accueil), puis bip : toujours coupé (la session est retrouvée sur la nouvelle sortie).

## Teams
- [ ] **Vrai appel Teams** : la voix ne baisse pas quand l'appel démarre.
- [ ] Atténuation de Teams pendant un appel : les autres sons (musique, vidéo) ne sont pas baissés de 80 % dans les prothèses ; si la voix de l'interlocuteur baisse au début de l'appel, le noter.
- [ ] Teams est sur le micro et le haut-parleur du PC ; la voix de l'interlocuteur arrive bien dans les prothèses via AudioProtheses.

## Bluetooth et sorties
- [ ] Fenêtre réduite pendant 10 minutes : aucun craquement.
- [ ] Réserve en Bluetooth : après ces 10 minutes, ⚙ → Diagnostic : « Silences comblés » et « Sauts (dérive) » restent faibles et ne grimpent pas en continu ; noter les deux valeurs : ____ / ____. Craquements entendus : oui / non.
- [ ] Coupure puis retour du Bluetooth (éteindre puis rallumer les prothèses) : l'état passe à « En attente des prothèses » avec une bulle, puis le son repart tout seul, sans clic.
- [ ] Refus du format par les prothèses : si elles refusent le format du son, l'état passe à l'**orange** avec un message précis sur le format (« Les prothèses refusent le format audio (…) : nouvel essai dans 2 s »), et non une erreur vague ; l'app réessaie seule toutes les 2 s. Noter le message : ____.
- [ ] Les prothèses apparaissent comme deux sorties (stéréo et mains libres) : on choisit la bonne (stéréo) ; avec la mauvaise, le bandeau « mains libres » s'affiche.
- [ ] Couper la sortie des prothèses dans Windows : le bandeau apparaît ; la réactiver : il disparaît. (⚙ → Diagnostic : « Volume Windows de la sortie » indique « coupée », puis le pourcentage.)
- [ ] Bascule de la sortie par défaut de Windows sur les prothèses, option « Remettre automatiquement… » **cochée** : l'app remet les haut-parleurs du PC en sortie par défaut et repart.
- [ ] Même bascule, option **décochée** : l'état « Larsen évité » apparaît, avec une bulle et l'explication, et aucun son n'est envoyé.
- [ ] Remise des haut-parleurs au **premier lancement** : app quittée, `%APPDATA%\AudioProtheses` renommé (le remettre à la fin du test), prothèses déjà en sortie par défaut de Windows avant de lancer l'app, option cochée ; choisir les prothèses dans la liste : l'app remet les haut-parleurs du PC en sortie par défaut et repart (pas de « Larsen évité » qui reste).
- [ ] Remise des haut-parleurs **sans la station d'accueil** : après avoir utilisé les haut-parleurs de la station en sortie par défaut, débrancher la station, puis basculer la sortie par défaut sur les prothèses (option cochée) : l'app remet les haut-parleurs du portable et repart. Si une seule autre sortie existe et que c'est la version « mains libres » des prothèses, l'état « Larsen évité » est attendu.

## Démarrage et veille
- [ ] Démarrage automatique après redémarrage du PC : l'icône est là à l'ouverture de session, fenêtre réduite, sans console visible, et le son passe sans rien toucher.
- [ ] Case « Lancer à l'ouverture de session » (⚙) : décochée, le raccourci disparaît du dossier Démarrage (`shell:startup`) ; cochée, il revient.
- [ ] Comportement après la veille : au réveil du PC, l'app repart seule (ou repasse par « En attente » puis « Actif ») ; le son revient sans relancer l'app. Noter le délai : ____.
- [ ] La croix de la fenêtre la réduit dans l'icône ; « Quitter » (clic droit sur l'icône) arrête vraiment l'app (plus d'icône, plus de processus `powershell` d'AudioProtheses dans le Gestionnaire des tâches).

## Sécurité
- [ ] Le niveau dans les prothèses n'est jamais brutal : aucun pic sur un son très fort, même avec les curseurs au maximum.
