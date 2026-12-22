# Trio • Atelier de trajectoires 3D

Ouvrir `project.godot` avec Godot 4.3 et lancer la scène avec F6 ou F5.
L’archive contient Core.glb, Kinetic.glb et Plasma.glb, à conserver à la racine du petit projet. Pour un lancement depuis le dépôt, ces trois modèles peuvent aussi être placés dans `Documents/Dogeball-Studio/Balle/`. Un chemin externe vers Core se précise avec `--balle=<chemin>` lorsque les modèles locaux sont absents. Ses deux voisins sont chargés à partir du même dossier.

Le dossier parent `sprint` contient un `.gdignore` pour séparer cet atelier du projet de jeu. Aucun casque n'est nécessaire pour l'ouvrir.

## Commandes

- À l’ouverture, cliquer sur un ballon. **4**, **5**, **6** ou **Q**, **W**, **E** choisissent Core, Kinetic et Plasma. **Tab** revient à la sélection.
- **M** montre en gros plan l’ouverture de l’iris ou l’accélération de la turbine.
- Le clic gauche maintenu lance la charge. Glisser verticalement modifie la courbe. Relâcher lance le ballon.
- Les touches **1**, **2**, **3** figent respectivement la charge, le vol et la réception. Le clic droit maintenu fait tourner la caméra et la molette règle le zoom.
- **R** retourne à la séquence automatique. **Espace** met en pause. Pendant la démo, les flèches permettent d'avancer ou de reculer image par image.
- **Échap** quitte l'atelier.

## Architecture

L’extension `forces.gd` ajoute à Core les anneaux de compression de Kinetic et la double hélice de Plasma. Le pilote `moteur.gd` agit sur les axes locaux des pivots Blender. Les volets avant et arrière de Kinetic s’ouvrent en sens opposés avec un débattement de 0,70 radian. En vol, la normale des ondes de compression suit la tangente de la trajectoire. Les turbines de Plasma se rétractent pendant le vol et se déploient à la réception.

Le centre du ballon est l'origine de `flux.gd`. Son rayon est de 12 cm. La rotation propre du modèle est portée par un nœud voisin, afin de préserver l'historique de vol.

- `charger(temps, niveau, depuis_verrou)` reçoit un niveau de 0 à 1 et le temps écoulé depuis le verrouillage, en secondes. Une valeur négative signifie que le verrouillage n'a pas encore eu lieu.
- `voler(temps, historique, intensité, turbulence)` attend les positions locales ordonnées de la plus récente, égale à zéro, à la plus ancienne. Rééchantillonner régulièrement la courbe avant l'appel.
- `recevoir(temps)` déclenche une onde de 430 ms. L'axe Z de l'effet suit la normale du contact.
- `arreter()` masque tous les effets.

Chaque filament est un maillage à sections hexagonales, avec une gaine additive. Les étincelles sont des pointes effilées. Les halos sont des volumes translucides. Le matériau atténue les points très proches de l'œil. Les shaders de surface ne déplacent pas les sommets en fonction de la caméra.

Le contrôleur de démonstration `studio.gd` calcule sa propre courbe de Bézier pour tester les effets isolément. L'atelier n'active ni OpenXR ni le réseau. Un portage sur le casque devra mesurer le coût des maillages dynamiques, l'occlusion et le confort dans les deux yeux.

## Reproduction

Après import, lancer l'exécutable Godot depuis le dossier du projet. Les options après `--` sont lues par la scène.

```
godot --path . -- --mode=trio --instant=0.21 --sortie=trio.png
godot --path . -- --mode=planche --serie=1 --sortie=kinetic.png
godot --path . -- --mode=planche --serie=2 --sortie=plasma.png
godot --path . --fixed-fps 60 --write-movie rotation.avi --quit-after 180 -- --mode=macro --serie=1
godot --path . -- --mode=orbite --instant=5.8 --sortie=vol.png
godot --path . --fixed-fps 60 --write-movie orbites.avi --quit-after 675 -- --mode=orbite
godot --path . --fixed-fps 60 --write-movie tirs.avi --quit-after 312 -- --mode=film
godot --path . --audio-driver Dummy --disable-vsync -- --essai
```

L’option `--serie=0` correspond à Core, `--serie=1` à Kinetic et `--serie=2` à Plasma. Le test injecte quatre tirs et vérifie que les touches et les rotations des trois poses figées fonctionnent. Ses mesures concernent les intervalles réels sur le PC hôte.

Les quarante-cinq sons sont des WAV mono à 48 kHz. `sons.py` les synthétise à partir de zéro avec Python, NumPy et SciPy. L’argument de sortie écrit le mixage stéréo de Core et ses deux variantes Kinetic.wav et Plasma.wav, chacun durant 5,2 secondes. Ils correspondent aux deux tirs du mode film pour chaque ballon.

```
python sons.py Aller-retour.wav
ffmpeg -i tirs.avi -i Aller-retour.wav -map 0:v -map 1:a -c:v libx264 -pix_fmt yuv420p -crf 15 -c:a aac -b:a 256k -movflags +faststart Aller-retour-3D.mp4
```
