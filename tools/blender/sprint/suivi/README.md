# Intercepteur · Banc de suivi

Ce projet Godot 4.3 autonome charge les fichiers depuis `Documents/Dogeball-Studio`. Il attend `Robot/Intercepteur.glb`, `Robot/Paumes.json` et `Balle/Core.glb`. Il écrit dans `Suivi` et ne modifie aucun modèle.

| Commande depuis ce dossier dans PowerShell | Résultat |
| --- | --- |
| `& .\verifier.ps1 -Voir` | Inspecteur 3D |
| `& .\verifier.ps1 -Controle` | Contrôles numériques, sans fenêtre |
| `& .\verifier.ps1` | Contrôles, vues PNG, vidéo MP4 muette et planche de contrôle |

Les paramètres `-Godot`, `-FFmpeg` et `-Studio` permettent de changer les chemins. Seule la production vidéo nécessite FFmpeg.

## Manipulation

Les touches 1 à 7 sélectionnent la réception, la flexion, l'armé, l'extension, la prise latérale, la rotation de tête et la fermeture des mains. Les flèches gauche et droite parcourent le geste par pas de 2,5 %. Le glissement de la souris avec le bouton gauche fait tourner la vue. La molette rapproche la caméra du ballon. Échap ferme l'inspecteur.

## Ce qui est mesuré

Les entrées synthétiques dans `validation.gd` donnent les poses des yeux et du centre des paumes en mètres. L'axe −Z pointe vers l'avant du regard ou vers les doigts. Pour chaque main, +Y va vers le pouce. La base du personnage fait face à +Z. Un repère de sol facultatif sépare l'orientation des pieds de celle du casque.

`suivi.gd` recalcule chaque pose du squelette à partir des entrées. Le tronc, les coudes et les genoux sont estimés. Les pressions des doigts et la tenue du ballon interpolent les rotations locales du fichier de paumes. Les distances physiques des segments restent fixes. Une cible hors de portée est limitée à la longueur du membre et incrémente `clipped_limbs`.

`Controle.json` distingue les écarts de position en millimètres et les écarts angulaires en degrés sur sept séries de 41 poses. `max_contact_mm` compare le centre du ballon déduit du poignet à celui de la sphère lorsque la prise est complète. `max_wrist_deg` mesure la flexion entre l'avant-bras et la direction des doigts. Les seuils de contrôle sont propres à ces séries. Ils servent à détecter une régression dans le modèle ou le calcul des poses.

Un essai avec les contrôleurs physiques reste nécessaire pour évaluer la calibration des capteurs, le confort, la latence et les mouvements hors des séries synthétiques.

