# AudioProtheses — mode d'emploi

AudioProtheses prend le son de ton PC (Teams, vidéos, musique), le règle avec un égaliseur, un compresseur et un limiteur, puis l'envoie à tes prothèses auditives Bluetooth. Il tourne sans droits administrateur, depuis une petite icône ronde près de l'horloge.

## 1. Installation

1. Copie le fichier `AudioProtheses-aaaa-mm-jj.zip` (ou `…-mail.zip`) sur le PC, puis clic droit → **Extraire tout…**.
2. Dans le dossier extrait, clique dans la **barre d'adresse** de l'Explorateur, tape `powershell` puis appuie sur Entrée : cela ouvre PowerShell 5.1 directement dans ce dossier.
3. **Seulement si le zip finit par `-mail`** (version mail, voir plus bas) : remets les vrais noms des scripts.

   ```powershell
   Get-ChildItem -Recurse -File | Where-Object { $_.Name -match '\.(ps1|bat)\.txt$' } | ForEach-Object { Move-Item -LiteralPath $_.FullName -Destination ($_.FullName -replace '\.txt$','') -Force }
   ```

4. Débloque les fichiers (Windows les marque « venus d'ailleurs » et refuse de les lancer) :

   ```powershell
   Get-ChildItem -Recurse | Unblock-File
   ```

5. Lance l'installation :

   ```powershell
   powershell -NoProfile -File .\Install.ps1
   ```

**Version mail.** Gmail et la messagerie de l'entreprise refusent les fichiers `.ps1` et `.bat`, même dans un zip. La version mail (`AudioProtheses-aaaa-mm-jj-mail.zip`) contient donc `AudioProtheses.ps1.txt`, `Install.ps1.txt`, `Mettre-a-jour.ps1.txt`, `Mettre-a-jour.bat.txt` et `scripts\Import-Sources.ps1.txt` : l'étape 3 leur rend leur nom. Sans elle, `Install.ps1` est introuvable.

L'installation débloque les fichiers, vérifie que le programme se compile, crée deux raccourcis sur le Bureau (**AudioProtheses** et **Mettre à jour AudioProtheses**) et active le démarrage automatique (l'app se lance seule à l'ouverture de ta session, réduite près de l'horloge). Pour ne pas avoir le démarrage automatique : `powershell -NoProfile -File .\Install.ps1 -SansDemarrageAuto`. À la fin, elle te propose de lancer l'app.

Ne déplace pas le dossier après l'installation : les raccourcis pointent dessus. Si tu le déplaces, relance `Install.ps1`.

## 2. Le montage (à faire une fois)

- Les **haut-parleurs du PC** restent la sortie par défaut de Windows, et ils sont **coupés** (le son ne sort pas dans la pièce).
- Dans **Teams**, choisis le **micro du PC** et le **haut-parleur du PC**, pas ceux des prothèses. Sinon Windows passe les prothèses en mode « mains libres » : le son devient mauvais.
- Dans AudioProtheses, choisis comme **sortie** tes prothèses (la liste en haut de la fenêtre). Si elles apparaissent deux fois, prends celle qui n'est **pas** « mains libres » (« Hands-Free »).

AudioProtheses capte le son du PC, le règle, puis l'envoie lui-même aux prothèses.

## 3. Utilisation

**La fenêtre**
- En haut à gauche : le point de couleur et le message disent ce que fait l'app. À droite : **Brut | Traité** (Brut = le son du PC sans aucun réglage, Traité = avec l'égaliseur, le compresseur et le limiteur) et le bouton ⚙ pour les paramètres.
- Choisis la **sortie** (tes prothèses) et un **préréglage** : Plat, Graves +, Voix claire, Teams, ou les tiens. Dès que tu bouges un curseur, il s'affiche « (modifié) » ; **Enregistrer** ou **Enregistrer sous…** le garde.
- **Égaliseur** : glisse un curseur, ou utilise la molette (±0,5 dB), double-clic pour revenir à 0. « 10 bandes » règle trois bandes à la fois, « 31 bandes » est plus fin. « Remettre à plat » efface tout.
- **Compresseur** (rend les sons forts moins forts, sans écraser le reste) et **Niveaux** (Entrée, Sortie, Pré-gain, Volume). Le limiteur est toujours actif : ce qui part vers tes prothèses ne dépasse jamais un niveau de sécurité.
- **Graphe du compresseur** (à droite des curseurs) : en bas le niveau qui entre dans le compresseur, à gauche ce qui en sort (avec la compensation et le volume). La ligne pointillée en diagonale, c'est « sans traitement » ; la courbe bleue se couche au-delà du **seuil** (trait vertical), plus ou moins selon le **taux**, avec un passage arrondi (le **genou**, zone teintée). La ligne rouge en haut est le plafond du limiteur (−1 dBFS) : si la courbe le touche, cette partie devient rouge. Le point blanc montre le son du moment. Compresseur désactivé : courbe grise. Dessous, **Réduction** montre ce que le compresseur a enlevé pendant les 5 dernières secondes : on y voit l'effet de l'attaque et du relâchement.
- La croix de la fenêtre **ne quitte pas** l'app : elle la réduit près de l'horloge, et le son continue.

**Mettre les prothèses en pause** (pour ne plus entendre le bruit ambiant amplifié)
- Tant que l'app envoie du son, tes prothèses restent en mode « streaming » et amplifient beaucoup le bruit autour de toi. Le bouton **Prothèses : actives** (en haut, à gauche de Brut | Traité) passe à **Prothèses : en pause** : l'app arrête complètement d'envoyer, le lien Bluetooth se ferme et tes prothèses repassent en mode normal. Un nouvel appui les réactive. Même chose par clic droit sur l'icône → **Mettre les prothèses en pause** / **Réactiver les prothèses**.
- La pause n'est pas mémorisée : à chaque lancement, les prothèses sont actives. La pause ne fait qu'arrêter l'envoi : si Windows remet les prothèses en sortie par défaut pendant la pause, l'app remet quand même les haut-parleurs du PC (option cochée), sinon Windows leur enverrait le son du PC sans aucun réglage ni limiteur.
- **Veille automatique** : quand le PC ne joue aucun son pendant 3 secondes, l'app coupe d'elle-même l'envoi (« En veille (pas de son) ») ; dès qu'un son revient, elle rouvre la sortie des prothèses. Réglage dans ⚙ : « Couper l'envoi quand il n'y a pas de son, après … secondes » (cochée par défaut, de 1 à 60 s). La pause manuelle passe avant : en pause, un son ne réveille rien.
- **Limite** : au retour du son, le tout début est perdu, le temps que les prothèses se reconnectent (environ une demi-seconde à deux secondes). Pour un appel Teams ou une vidéo, mets la durée plus haut, ou décoche la case, si ce début coupé te gêne.

**Ne pas entendre les sons de Windows dans les prothèses** (bips, sons des notifications de Windows)
- Le bouton **Sons Windows : entendus** (en haut, à gauche de « Prothèses : actives ») passe à **Sons Windows : coupés**. Même chose par clic droit sur l'icône → **Sons de Windows dans les prothèses** (coché = entendus), ou dans ⚙ → « Envoyer aux prothèses les sons de Windows ». Le choix est mémorisé ; par défaut, ils sont entendus (rien ne change).
- Sur **coupés** : dès que Windows commence un bip ou un son de notification, l'envoi aux prothèses baisse jusqu'au silence en 5 millisecondes (sans clic), puis remonte doucement environ 0,15 seconde après la fin du son. Pendant ce temps, la ligne d'état affiche « Son Windows coupé ». Les haut-parleurs du PC, eux, jouent le son normalement. Le lien Bluetooth reste ouvert : ce n'est pas une pause, tes prothèses ne repassent pas en mode normal.
- **Limite** : pendant le son de Windows, c'est **tout l'envoi** qui est coupé, voix comprise : si un bip arrive pendant un appel Teams, tu perds la voix pendant le bip (environ une seconde et demie pour un bip, un peu plus pour une notification).
- Seuls les sons **de Windows** sont concernés. Les sons de Teams (sonnerie, message), d'Outlook ou du navigateur viennent de ces programmes eux-mêmes : ils passent toujours dans les prothèses. (Exception possible : une bannière de notification affichée par Windows pour un programme et qui sonne avec le son de Windows est coupée, comme les autres sons de Windows.)
- En veille, un son de Windows seul ne réveille pas l'envoi (les prothèses restent en mode normal).

**L'icône près de l'horloge** (si tu ne la vois pas, clique sur la petite flèche « ^ » à gauche de l'horloge)
- Couleur : **vert** = le son passe ; **bleu** = en veille (pas de son) ; **gris** = prothèses en pause, ou app arrêtée ; **orange** = en attente ou larsen évité ; **rouge** = erreur.
- Double-clic : ouvre la fenêtre. Clic droit : Ouvrir, Mettre les prothèses en pause, Son brut, Sons de Windows dans les prothèses, Préréglages, **Quitter**.
- Une bulle t'avertit quand l'app passe en attente, en « larsen évité » ou en erreur, et quand le son revient. La pause et la veille ne font pas de bulle.
- **Quitter** (clic droit sur l'icône) arrête vraiment l'app. Si tu relances l'app alors qu'elle tourne déjà, c'est la fenêtre existante qui revient au premier plan.

**Paramètres (⚙)** : lancer à l'ouverture de session, remettre automatiquement les haut-parleurs du PC en sortie par défaut, couper l'envoi quand il n'y a pas de son (et après combien de secondes), envoyer ou non les sons de Windows aux prothèses, rappel du montage, et un **diagnostic** copiable (à coller dans un message si tu me demandes de l'aide).

## 4. Que faire selon l'état

| État (message, couleur) | Ce que ça veut dire | Ce que tu fais |
|---|---|---|
| **Vert** — le son passe | Tout va bien. | Rien. |
| **Bleu — En veille (pas de son)** | Le PC ne joue rien : l'envoi est coupé, tes prothèses sont en mode normal. | Rien : l'envoi reprend seul dès qu'un son arrive (le tout début est perdu). |
| **Gris — En pause** | Tu as mis les prothèses en pause : rien n'est envoyé. | Appuie sur **Prothèses : en pause** (ou clic droit sur l'icône → Réactiver les prothèses). |
| **Orange — En attente des prothèses** | Les prothèses sont éteintes, hors de portée, ou aucune sortie n'est choisie. | Allume-les, rapproche-les du PC ; au premier lancement, choisis-les dans la liste de sortie. L'app reprend toute seule dès qu'elles sont là. |
| **Orange — Larsen évité** | Windows a choisi les prothèses comme sortie par défaut : envoyer le son reviendrait sur lui-même (écho). L'envoi est suspendu pour ta sécurité. | Remets les haut-parleurs du PC en sortie par défaut (Paramètres de Windows → Système → Son). Ou coche « Remettre automatiquement… » dans ⚙ : l'app le fait seule. |
| **Orange — Les prothèses refusent le format audio** | Les prothèses n'acceptent pas le format du son envoyé. Le message précise ce format (« Les prothèses refusent le format audio (…) : nouvel essai dans 2 s ») ; l'app réessaie seule toutes les 2 secondes. | Note le format indiqué. Débranche et reconnecte les prothèses, puis choisis-les de nouveau dans la liste. Si le message reste : ⚙ → Diagnostic → Copier, et envoie-le moi. |
| **Rouge — Erreur** | Le message dit pourquoi (par exemple le son du PC est dans un format que l'app ne prend pas en charge, ou une erreur dans le traitement du son). L'app ne réessaie pas seule. | Lis le message. Choisis de nouveau tes prothèses dans la liste de sortie, ou quitte et relance l'app. Si ça persiste : ⚙ → Diagnostic → Copier, et envoie-le moi. |
| **Bandeau « mains libres »** | La sortie choisie est la version téléphone des prothèses : son de mauvaise qualité. | Dans Teams, choisis le micro du PC. Dans AudioProtheses, prends l'autre sortie des prothèses (stéréo). |
| **Bandeau « sortie coupée »** | La sortie des prothèses est coupée (ou son volume est à 0) dans les paramètres son de Windows : l'app marche, les niveaux bougent, mais tu n'entends rien. | Paramètres de Windows → Système → Son → clique sur tes prothèses et réactive le son (ou remonte le volume). Le bandeau disparaît seul. |
| **« Son Windows coupé »** (ligne d'état) | « Sons Windows : coupés » est choisi et Windows joue un bip ou une notification : rien n'est envoyé aux prothèses pendant ce son. | Rien : l'envoi reprend seul juste après. Si un son de Windows s'entend quand même dans les prothèses : ⚙ → Diagnostic → Copier, et envoie-le moi. |
| **Son qui craque** | Le Bluetooth manque de réserve. | Rapproche les prothèses, éloigne d'autres appareils Bluetooth ; note-le pour la recette. |

Si l'app ne démarre pas du tout, une fenêtre d'erreur s'affiche et le détail est écrit dans `%APPDATA%\AudioProtheses\erreur.log`.

## 5. Mettre à jour

**Double-clique sur le raccourci « Mettre à jour AudioProtheses »** du Bureau (ou sur `Mettre-a-jour.bat` dans le dossier de l'app). Une fenêtre noire montre la progression :

1. elle cherche la dernière version sur GitHub (si tu l'as déjà, elle dit « déjà à jour » et s'arrête) ;
2. elle la télécharge et vérifie qu'elle se compile ;
3. elle ferme AudioProtheses, remplace les fichiers, puis **relance l'app** réduite près de l'horloge (même si elle n'était pas lancée avant) ;
4. « Mise à jour terminée » : appuie sur une touche pour fermer la fenêtre.

**Ne ferme pas la fenêtre noire avant le message de fin** : fermée pendant la copie des fichiers, elle laisserait l'app à moitié mise à jour (dans ce cas, relance simplement la mise à jour).

Si quelque chose échoue, le message le dit en rouge, avec ce qui s'est passé :
- « Rien n'a été touché » (réseau de l'entreprise, GitHub inaccessible…) : rien n'est fermé ni remplacé tant que la nouvelle version n'est pas téléchargée et vérifiée. Réessaie plus tard, ou utilise la méthode par mail ci-dessous.
- « L'ancienne version a été remise en place » : la copie a échoué, tout a été défait.
- « ATTENTION : … pas pu être entièrement remise en place » : suis les consignes affichées (le dossier de sauvegarde est indiqué).
- « La nouvelle version est installée, mais l'étape … a échoué » : l'app devrait fonctionner ; relance la mise à jour plus tard.

Tes réglages et tes préréglages sont dans `%APPDATA%\AudioProtheses` : la mise à jour n'y touche jamais. Elle ne remplace que les fichiers du programme (lanceur, installeur, mise à jour, mode d'emploi, `scripts\Import-Sources.ps1` et `src\`) ; tes autres fichiers dans le dossier de l'app ne sont pas touchés. Les anciens fichiers remplacés ou retirés de `src\` sont gardés dans `sauvegardes-maj\` (les 3 dernières mises à jour). La version installée est notée dans `version.txt`. Pour réinstaller même si tu es à jour : `powershell -NoProfile -File .\Mettre-a-jour.ps1 -Force`.

**Première fois (passage à la mise à jour par GitHub).** Si tu n'as pas encore le raccourci « Mettre à jour AudioProtheses », ton installation date d'avant : fais **une dernière mise à jour par mail** (ci-dessous). Elle apporte `Mettre-a-jour.bat` et son raccourci ; ensuite, plus besoin de mail.

### En secours : mise à jour par un zip reçu par mail

1. Clic droit sur l'icône près de l'horloge → **Quitter**.
2. Extrais le nouveau zip **par-dessus l'ancien dossier** (clic droit → **Extraire tout…**, même dossier, et accepte de remplacer les fichiers).
3. Dans ce dossier, clique dans la **barre d'adresse** de l'Explorateur, tape `powershell` puis appuie sur Entrée.
4. **Seulement pour la version mail** (zip en `-mail`) : remets les vrais noms des scripts, en remplaçant les anciens.

   ```powershell
   Get-ChildItem -Recurse -File | Where-Object { $_.Name -match '\.(ps1|bat)\.txt$' } | ForEach-Object { Move-Item -LiteralPath $_.FullName -Destination ($_.FullName -replace '\.txt$','') -Force }
   ```

5. Débloque les fichiers :

   ```powershell
   Get-ChildItem -Recurse | Unblock-File
   ```

6. Relance l'installation (elle crée aussi le raccourci « Mettre à jour AudioProtheses ») :

   ```powershell
   powershell -NoProfile -File .\Install.ps1
   ```

**Ne saute pas l'étape 5** (ni l'étape 4 avec la version mail : sinon l'ancienne version des scripts reste en place). Les fichiers extraits reprennent la marque « venus d'Internet ». Sans le déblocage, l'app ne démarre plus à l'ouverture de ta session, **sans aucun message** : pas d'icône, pas de fenêtre d'erreur, et pas de son dans tes prothèses.

## 6. Désinstaller

- Ouvre la fenêtre, clique sur ⚙ et **décoche** « Lancer à l'ouverture de session ».
- Clic droit sur l'icône près de l'horloge → **Quitter**.
- Supprime les raccourcis AudioProtheses et « Mettre à jour AudioProtheses » du Bureau.
- Supprime le dossier de l'app, et, si tu veux aussi tes réglages : `%APPDATA%\AudioProtheses`.
