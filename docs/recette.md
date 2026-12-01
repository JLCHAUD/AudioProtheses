# Recette d'AudioProtheses (étape 1) — à faire sur le PC pro

Source : spec § 6. À cocher par Jean-Luc, avec la date. Chaque point non coché ou douteux : copier le diagnostic (⚙ → Copier) et le noter à côté.

Date : ____ · Version du zip : ____ · Prothèses : ____

## Installation
- [ ] Zip extrait, `Get-ChildItem -Recurse | Unblock-File` puis `Install.ps1` : aucun message d'erreur.
- [ ] Raccourci AudioProtheses sur le Bureau ; il ouvre la fenêtre sans console visible.
- [ ] L'icône ronde apparaît près de l'horloge (sinon sous la flèche « ^ »).
- [ ] Un second lancement ramène la fenêtre existante au premier plan (pas de deuxième icône).

## Son
- [ ] Du son (vidéo, musique) arrive dans les prothèses.
- [ ] Les haut-parleurs du PC sont coupés : aucun son dans la pièce, et pas de larsen.
- [ ] Brut / Traité : on entend la différence ; aucun clic en basculant ni en bougeant un curseur.
- [ ] Préréglages (Plat, Graves +, Voix claire, Teams, un préréglage personnel enregistré puis rechargé) : le son change comme attendu, « (modifié) » apparaît puis disparaît à l'enregistrement.
- [ ] Le spectre et les niveaux bougent en temps réel ; l'indicateur du limiteur s'allume sur un son très fort.
- [ ] Décalage image/son acceptable sur une vidéo.

## Teams
- [ ] **Vrai appel Teams** : la voix ne baisse pas quand l'appel démarre.
- [ ] Atténuation de Teams pendant un appel : les autres sons (musique, vidéo) ne sont pas baissés de 80 % dans les prothèses ; si la voix de l'interlocuteur baisse au début de l'appel, le noter.
- [ ] Teams est sur le micro et le haut-parleur du PC ; la voix de l'interlocuteur arrive bien dans les prothèses via AudioProtheses.

## Bluetooth et sorties
- [ ] Fenêtre réduite pendant 10 minutes : aucun craquement.
- [ ] Réserve en Bluetooth : après ces 10 minutes, ⚙ → Diagnostic : « Silences comblés » et « Sauts (dérive) » restent faibles et ne grimpent pas en continu ; noter les deux valeurs : ____ / ____. Craquements entendus : oui / non.
- [ ] Coupure puis retour du Bluetooth (éteindre puis rallumer les prothèses) : l'état passe à « En attente des prothèses » avec une bulle, puis le son repart tout seul, sans clic.
- [ ] Refus du format par les prothèses : si elles refusent le format du son, l'état rouge affiche un message précis sur le format (et non une erreur vague). Noter le message : ____.
- [ ] Les prothèses apparaissent comme deux sorties (stéréo et mains libres) : on choisit la bonne (stéréo) ; avec la mauvaise, le bandeau « mains libres » s'affiche.
- [ ] Bascule de la sortie par défaut de Windows sur les prothèses, option « Remettre automatiquement… » **cochée** : l'app remet les haut-parleurs du PC en sortie par défaut et repart.
- [ ] Même bascule, option **décochée** : l'état « Larsen évité » apparaît, avec une bulle et l'explication, et aucun son n'est envoyé.

## Démarrage et veille
- [ ] Démarrage automatique après redémarrage du PC : l'icône est là à l'ouverture de session, fenêtre réduite, sans console visible, et le son passe sans rien toucher.
- [ ] Case « Lancer à l'ouverture de session » (⚙) : décochée, le raccourci disparaît du dossier Démarrage (`shell:startup`) ; cochée, il revient.
- [ ] Comportement après la veille : au réveil du PC, l'app repart seule (ou repasse par « En attente » puis « Actif ») ; le son revient sans relancer l'app. Noter le délai : ____.
- [ ] La croix de la fenêtre la réduit dans l'icône ; « Quitter » (clic droit sur l'icône) arrête vraiment l'app (plus d'icône, plus de processus `powershell` d'AudioProtheses dans le Gestionnaire des tâches).

## Sécurité
- [ ] Le niveau dans les prothèses n'est jamais brutal : aucun pic sur un son très fort, même avec les curseurs au maximum.
