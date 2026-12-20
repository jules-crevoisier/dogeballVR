# Dogeball VR EVA — Halle 10

Dodgeball VR free-roam à 4 façon Knockout City : chaque joueur reste dans son quart de la salle EVA, et les 4 quarts sont
superposés sur la même carte. Règles : `design/gdd/eva-vr-arene-partagee.md`. Architecture : `docs/ARCHITECTURE.md`.

## Installer sur un Quest

1. Récupérer l'artifact `DogeballArene-quest-debug` du dernier run vert de la CI « Arène VR EVA » (onglet Actions).
2. Casque en mode développeur, branché en USB : `adb install -r DogeballArene-quest.apk`.
3. Lancer « Dogeball EVA Arène » dans Bibliothèque › Sources inconnues. Le lobby propose un entraînement et un match contre les bots.

La **Halle 10** conserve les 15 × 8 m et la marge de 50 cm. Le couloir central reste ouvert, deux tours coupent les diagonales et quatre protections basses permettent de tirer debout. Les couleurs, les numéros 01 et 02 et les repères A et B permettent de se situer. Le mode Test 2 m utilise sept postes spécifiques. Les cartes précédentes restent disponibles avec `--rooftop` et `--classic`.

Les sources de modélisation, la reconstruction des fichiers Blender et les choix de rendu sont détaillés dans [la fiche Halle 10](tools/blender/halle/README.md).

- **Pause** — clique le stick gauche ou appuie sur Menu. Vise un choix et presse la gâchette, ou utilise A pour reprendre, X pour afficher ou masquer les commandes et Y pour revenir au lobby depuis la pause. Sur PC, P ouvre ou ferme la pause et L revient au lobby depuis la pause.
- **Passe** — balle en main, appuie sur **A**. Le clic du stick droit fonctionne aussi. Sur PC, appuie sur **F**. Ton partenaire doit être libre et visible. Le trait vert signale une passe. Pour changer de main, rapproche les mains à moins de 32 cm, serre la poignée libre et relâche celle qui tenait la balle.
- **Effet** — incline le stick droit à gauche ou à droite en lançant sur une cible verrouillée à plus de 3 m. La traînée violette indique un tir courbe.
- **Défense** — serre et maintiens la poignée au contact pour garder la balle. Main ouverte, frappe vers la balle pour la dévier. Une flèche signale les tirs menaçants de côté ou de dos.

Dans le lobby, pointe et valide à la gâchette. Ouvre **Réglages** pour choisir ton espace de jeu, le type de lancer et la main qui pointe. Sur PC, clique directement sur les boutons.

- **Test 2 m** est le mode par défaut lorsque la zone est petite ou inconnue. Reste au centre de ton espace dégagé, limites du casque actives. En match, X avance d’un poste, Y revient au précédent et A revient au départ quand les mains sont vides. Les postes correspondent à des emplacements virtuels vérifiés sur cette carte. Aucun glissement. Les manches ne demandent pas de rejoindre la marque à pied.
- **Lancer au geste**. Serre la poignée pour prendre la balle, garde-la serrée, regarde la cible. En Arène EVA, amène la main près de l’épaule. Avance la main et relâche la poignée, sans lâcher la manette. En Test 2 m, la charge est automatique. Le réticule confirme la cible et la jauge passe au vert au maximum. Un geste court vers l’avant suffit. En Test 2 m, si tu as déjà une balle normale en main, une nouvelle pression sur la gâchette de cette main tire immédiatement, même sans élan. Une gâchette déjà serrée pendant le catch doit être relâchée avant de la presser à nouveau. Sur une cible verrouillée, ouvrir la poignée suffit aussi pour tirer. Pour poser la balle, regarde le sol et ouvre la main sans élan. Une seule main suffit pour rattraper une balle normale, même chargée. Les bombes demandent les deux mains. Pour contrer, attrape puis renvoie immédiatement.
- **Salon**. Choisis « Lancer gâchette » pour garder la balle en main, charger à la gâchette et tirer au relâchement. En match, maintiens X et vise le sol à gauche avec la manette, puis relâche sur le cercle vert.
- **Arène EVA**. Marche et gestes physiques uniquement. Prévoir un espace adapté.
- **Entraînement**. L’Atelier est une carte à part, avec sept exercices pour apprendre la prise, le tir, le catch, le contre, la parade, le transfert et la passe. Y recommence l’exercice, A le passe. Sur PC, Espace permet de parer, F sert au transfert puis à la passe dans les exercices 6 et 7. R recommence et Entrée passe une étape. Retour au lobby après le dernier exercice.
- **Trace automatique sur Quest**. REC indique que le jeu enregistre localement les poses virtuelles, commandes, événements, balles et FPS. Aucune vidéo, aucun son ni envoi automatique. B arrête ou reprend l’enregistrement pour cette session. Au retour dans l’application après une perte de focus, la capture reprend si elle était active. Le jeu garde les 12 derniers fichiers privés `user://trace-auto-*.csv`, chacun limité à environ 5 minutes ou 4 Mio. Les anciennes traces manuelles restent intactes.

## Salle PC et spectateurs

Le PC arbitre une partie 2 contre 2 sur la Halle 10 et affiche la caméra TV. De un à quatre clients occupent les places orange et bleue en alternance. Des bots prennent les places restantes. Le PC reçoit les poses virtuelles et les commandes et renvoie le match aux casques. Chaque Quest calcule son image en OpenXR. Les traces de diagnostic restent sur le casque.

1. Installe la même version sur le PC et les Quest. Les lanceurs Windows supposent Godot 4.3 .NET, le SDK .NET et ADB. Les chemins personnalisés se passent à `tools/Salle-PC.ps1` avec les options `-Godot` et `-Adb`.
2. En USB, branche le Quest autorisé en mode développeur puis ouvre `Salle-USB.cmd`. Dans le lobby, pointe **Salle PC** puis **USB**. Le pont ADB local utilise le port TCP 39710. Pour un lancement groupé, le régisseur peut déposer le fichier vide `user://salle-usb.once` avant le démarrage du jeu. Le casque le consomme une seule fois.
3. Sur un réseau privé de confiance, ouvre `Salle-LAN.cmd` et choisis **Salle PC** dans le casque. Un PC détecté est rejoint automatiquement. Si plusieurs répondent, sélectionne **Autre PC** puis **Rejoindre**. Si la découverte UDP est bloquée, utilise **Saisir IP** ou le dernier PC mémorisé. Maintiens **I** sur le PC pour voir son adresse. Le protocole local utilise UDP et TCP 39710 en clair, sans authentification. Tout appareil compatible du réseau local peut rejoindre la partie. Ne publie pas les ports sur Internet.
4. La première connexion lance la rencontre après un court délai. **Espace** sur le PC alterne réalisation automatique et vue large. La pause du casque ouvre les commandes ou permet de quitter. Le match des autres joueurs continue. Un bot remplace le joueur parti.

Cette première version réseau utilise le mode Test 2 m, le lancer physique et les balles normales. Utilise des zones physiques séparées pour chaque joueur. Le mode Arène EVA, le lancer à la gâchette et les objets spéciaux restent disponibles en autonome. Le réseau n’assure pas le suivi de plusieurs personnes dans un même espace physique.

## Lancer sur PC (sans casque)

```
dotnet build EvaArene.csproj
godot --path . -- --pc --mode=spectacle        # partie entre bots, caméra TV
godot --path . -- --pc --mode=vitrine          # vitrine en 3 manches
godot --path . -- --pc --cam=casque            # vue casque simulée
godot --headless --path . -- --arene-test      # suite de tests (suite complète)
```

Options utiles : `--salon` (petite pièce), `--seed=N`, `--stats --log-evts` (journal des moments forts),
`--dump-tuning` (réglages par défaut de `config/arene.json`). Vidéo de démonstration : `tools/video/render.sh`.

## Historique

L'ancien jeu PC/VR (arènes PC, jeu en ligne, Steam) et le prototype de lancer ne sont plus sur `main` depuis le
20/12/2026 : ils restent dans l'historique git (avant la PR #47) et sur leurs branches.

### Vidéo spectateur sur Windows

Les lanceurs PC utilisent FFmpeg avec le filtre Windows `gfxcapture` et libx264. Placer l’exécutable dans `%LOCALAPPDATA%\DogeVRTools\ffmpeg.exe` ou définir `DOGEBALL_FFMPEG` avec son chemin absolu. La partie fonctionne aussi si l’encodeur manque.

La connexion du premier casque démarre une vidéo MP4 720p à 30 images/s dans **Vidéos/Dogeball**. Seule la fenêtre de la salle est capturée, sans son. Garde-la ouverte et non minimisée. Le témoin **REC** apparaît sur la vue spectateur. **F8** arrête ou reprend dans un nouveau fichier, **F9** ouvre le dossier. Le départ du dernier casque ou la fermeture du jeu termine la vidéo. L’enregistrement s’arrête sous 1 Go libre. Les vidéos restent sur le PC et ne sont pas envoyées au dépôt.
