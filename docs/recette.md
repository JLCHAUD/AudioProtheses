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
- [ ] Préréglages (Plat, Graves +, Voix claire, Teams, un préréglage personnel enregistré puis rechargé) : le son change comme attendu, « (modifié) » apparaît puis disparaît à l'enregistrement.
- [ ] Le spectre et les niveaux bougent en temps réel ; l'indicateur du limiteur s'allume sur un son très fort.
- [ ] Décalage image/son acceptable sur une vidéo.
- [ ] Graves + : si le son sature ou si la voix est écrasée, essayer des valeurs plus douces (+4 / +6 au lieu de +6 / +8) — valeurs à affiner avec Jean-Luc. Valeurs retenues : ____.
- [ ] Quitter pendant une vidéo : le clic éventuel est-il gênant ? oui / non.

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
