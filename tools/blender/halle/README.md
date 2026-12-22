# Dogeball VR · Halle 10

L’accueil se joue dans la halle. Viser le ballon ou la plaque **Jouer** puis presser la gâchette. Sur PC, cliquer. La cible mène aux sept exercices, la caméra lance la tribune. Les curseurs ouvrent les réglages, l’écran ouvre la connexion à la salle. Les deux petites commandes affichent leur nom au survol.

## Jouer et vérifier sur PC

Lancer `Jouer-PC.cmd` à la racine du projet sous Windows. Le script utilise le SDK .NET et Godot 4.3 .NET installés sur le PC. Si Godot est ailleurs, lancer `tools\Jouer-PC.ps1 -Godot "D:\Godot\godot.exe"` en remplaçant le chemin. Le premier lancement compile le client et importe les modèles. Ajouter `-Importer` pour reconstruire les imports après une modification d’asset.

| Action | PC | Quest |
| --- | --- | --- |
| Prendre et attraper | Maintenir le clic droit au contact | Serrer la poignée au contact |
| Charger et lancer | Viser, maintenir puis relâcher le clic gauche | En mode geste, avancer la main et relâcher la poignée |
| Parer | Espace | Main ouverte vers le ballon |
| Passer à un partenaire | F | A sur la manette droite |
| Changer de main | F pendant le sixième exercice | Serrer la seconde poignée et ouvrir la première |
| Pause | P | Clic sur le stick gauche |
| Retour à l’accueil | L en pause | Y en pause |

En match, une reprise verrouillée dans la seconde suivant la réception d’une passe garantit au moins le deuxième palier pour une balle normale. La jauge de reprise indique le temps restant.

Le lanceur ouvre le client local. `Salle-LAN.cmd` lance séparément le PC de salle. Aucun branchement au casque n’est nécessaire pour le client local. Le menu VR conserve la main de pointage sélectionnée. L’accueil est ancré une fois à l’ouverture. Ses cibles physiques restent en place pendant l’animation.

Pour rejouer les sept exercices sans raccourci, lancer `tools\Jouer-PC.ps1 -Verifier`. Le script envoie uniquement des événements clavier et souris à cette instance de Godot après avoir choisi l’entraînement. Il vérifie que les gestes sont validés et que la dernière passe rouvre le menu. Le lancer à la souris et les manettes simulées ne mesurent pas la latence du suivi physique dans un casque.

## Construire les modèles dans Blender

Les références sont dans `design/personnages/halle-10`. Le terrain de 15 × 8 m, les six abris et les départs restent définis par `maps/halle10.json`. Exécuter les commandes depuis la racine du dépôt. Utiliser Blender 4.3 avec glTF, ou Python 3.11 avec bpy 4.3 et NumPy.

```powershell
$work = Join-Path $env:TEMP "Halle10"
$env:H10OUT = Join-Path $work "Modeles"
$env:HALLE_SOURCE = Join-Path $work "Sources"
New-Item -ItemType Directory -Force -Path $env:H10OUT,$env:HALLE_SOURCE | Out-Null
foreach ($name in 'gare','practice','service','duo','flux','patine','atelier') {
    blender --background --python-exit-code 1 --python "tools/blender/halle/$name.py"
    if ($LASTEXITCODE) { throw $name }
}
```

- `gare.py` produit la piste et la verrière. `practice.py` fabrique les quatre pistes d’exercice. `service.py` modélise le présentoir du ballon et les commandes émaillées.
- `duo.py` assemble les tenues de `textile.py`, les chaussures et les gants de `equipement.py`. Le tissu est simulé dans Blender, puis pondéré sur le squelette. Les volumes, lacets, œillets et semelles ont des niveaux de détail distincts.
- `flux.py` et `cadran.py` moulent le ballon de 18 cm. Les trois panneaux et le cadran communiquent la charge via `balle.gdshader`. La version de jeu a 3 702 triangles. L’exemplaire agrandi de l’accueil est décoratif.
- `patine.py` prépare la matière. `atelier.py` réunit le terrain, les deux athlètes et le ballon dans `Halle10.blend`. La collection **Service** contient le présentoir avec sa grande balle. Elle est masquée pour dégager la caméra. Le marquage au sol et les indications animées sont appliqués par Godot.
- `python tools/audio/gen_halle.py` produit la banque de sons de la halle.

| Modèle de jeu | Triangles sur PC | Triangles sur Quest | Os |
| --- | ---: | ---: | ---: |
| Relais | 54 608 | 23 844 | 47 |
| Sillage | 54 028 | 22 640 | 47 |
| Gant seul, par main | 9 600 | 9 600 | 16 |

Les deux squelettes du duo comprennent les 15 articulations de chaque main. `GlovePose` utilise le rayon du ballon pour régler les doigts. `FirstPersonGlove` suit la pose de la manette et laisse au jeu ses points de prise et ses collisions. `contact.gdshader` dessine trois arcs pour la réception et des traits divergents pour la parade. Son plan est créé à l’entrée en scène.

## Vues et rotations

Lancer `showroom.py` une fois par sujet. Sans `H10SPIN`, les fichiers de présentation sont enregistrés dans `H10OUT`. Avec `H10SPIN=72`, chaque série est enregistrée dans `Rotation/<sujet>` à côté du dossier des modèles.

```powershell
$env:H10SPIN = '0'
foreach ($subject in 'duo','details','fleche','prise','paume') {
    $env:H10VIEW = $subject
    blender --background --python-exit-code 1 --python tools/blender/halle/showroom.py
}
$env:H10SPIN = '72'
foreach ($subject in 'chaussure-r','chaussure-s','fleche','prise','paume','relais','sillage') {
    $env:H10VIEW = $subject
    blender --background --python-exit-code 1 --python tools/blender/halle/showroom.py
}
```

## Vérifier dans le moteur

Utiliser Godot 4.3 .NET dans le PATH. Choisir un dossier de capture hors du projet. Les prises dans `revue.gd` utilisent des poses composées et des caméras fixes. Avec `HALLE_LOD=mobile`, les joueurs de comparaison emploient les maillages Quest sur le PC. `manettes.gd` instancie deux contrôleurs simulés.

```powershell
dotnet build
godot --headless --xr-mode off --import
$env:HALLE_REVIEW = Join-Path $work "Final"
New-Item -ItemType Directory -Force -Path $env:HALLE_REVIEW | Out-Null
godot --xr-mode off --resolution 1792x1008 --fixed-fps 72 --audio-driver Dummy --script res://tools/blender/halle/revue.gd -- --pc --mode=tuto --salon
godot --xr-mode off --resolution 1600x900 --fixed-fps 72 --audio-driver Dummy --script res://tools/blender/halle/manettes.gd -- --pc --mode=tuto --salon
godot --xr-mode off --fixed-fps 72 --audio-driver Dummy --disable-render-loop -- --arene-test
```

Après modification de la verrière, `reflet.gd` produit les quatre vues pour le sol à 640 × 640. Réimporter ensuite les textures. `film.gd` capture les 294 images de l’échauffement avec `--fixed-fps 30` et les options de jeu `--pc --host --warmup-preview`. La caméra de salle peut ainsi être vérifiée hors réseau.

Pour les films du parcours et des exercices, utiliser `--resolution 1600x900 --write-movie chemin.avi` avec `parcours.gd` à 30 images/s et `exercices.gd` à 36 images/s, suivis de `-- --pc --mode=tuto --salon`. Pour les exercices, régler la fréquence de mixage du moteur sur un multiple de 36 ou corriger la fréquence à l’encodage (1 333 échantillons par image à 48 kHz).

Le fichier `revue.html` est le gabarit de la revue. Il utilise les dossiers et les films énumérés dans son index. Utiliser le fichier `Comparatif.html` livré à la racine de l’archive pour consulter les captures et rotations hors ligne.
