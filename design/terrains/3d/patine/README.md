# Dogeball VR • Étude des matières

Ouvrir **Arenes.html** sur le PC. La visite démarre au ras du quai de Minuit Express. Le bouton **Voir avant** ou la touche **B** change les matières et l’éclairage en gardant la caméra, le décor et les joueurs en place. Les comparaisons utilisent la même géométrie, y compris les ajouts du quai.

## Où regarder

- Sur **La Corniche**, choisir « Au pied des arches » pour voir le carrelage, les joints et l’enduit des piliers. Les parties les plus touchées et les soubassements ont un traitement différent.
- Sur **Minuit Express**, choisir « Le banc ». Le reflet de la rame évolue sur les zones humides. Les dalles tactiles longent le quai et les pieds des piliers portent des traces de rouille.
- Sur **Le Barrage**, choisir « Au bord du pont ». Regarder les plaques et les marques d’appui au sol, les impacts sur la peinture et les strates du grès.

Les touches 1, 2 et 3 changent de terrain. T affiche les téléporteurs, H masque l’interface et Espace joue le tir suivant. Dans **Défi relance**, appuyer sur Espace pour servir, maintenir quand le curseur atteint la zone verte puis relâcher pour renvoyer. Les flèches permettent de changer de tir entre la prise et le renvoi.

## Fichiers

**Comparaison.mp4** montre six cadrages fixes avec un volet qui révèle les nouvelles matières. **Avant-apres.jpg** et **Details.jpg** résument ces six comparaisons.

**Blender** contient les trois scènes Cycles avec textures incorporées, matériaux éditables et caméras. Les robots, effets animés, reflets dynamiques du sol et certains détails propres aux shaders WebGL appartiennent à la visite interactive. Le résultat Cycles et la visite ne sont donc pas identiques.

**modeles** sert à la construction de la visite. Les GLB contiennent la géométrie, les teintes et une donnée de visibilité par sommet. Le moteur de la visite applique les matières et les effets spécifiques à chaque support. Pour modifier les surfaces dans Blender, partir des fichiers du dossier **Blender**.

Il s’agit d’une étude sur PC. Les versions installées sur les casques et la régie n’ont pas été modifiées.

## Reproduction dans le dépôt

Les scripts sont sous `design/terrains/3d/patine`. ARENA_OUT désigne le dossier de sortie distinct des originaux. ARENA_BUILD est un dossier temporaire. Créer les sous-dossiers modeles, matiere et vues dans la sortie. Les sources Python de Blender utilisent bpy 4.3. Les générateurs des textures et de visibilité utilisent Python 3.12 avec numpy, Pillow, scipy et embreex.

1. Copier les .blend, .glb et .json de référence des trois arènes dans le nouveau dossier modeles. Exécuter gare.py dans le Python équipé de bpy pour l’extension du quai et les nouvelles caméras.
2. Exécuter matieres.py avec le chemin du répertoire matiere, puis bake.py. Les deux canaux rouge et vert des PNG contiennent les masques d’occlusion au sol et sur la passerelle. Les canaux bleu et alpha contiennent les variations d’humidité et les marques de chaussures. La donnée _patina des GLB encode l’occlusion de proximité par sommet.
3. Exécuter blender_mats.py dans le Python de bpy avec les arguments `-- --base <dossier de sortie>` pour créer les scènes Cycles.
4. Depuis dogeballVR, compiler avec `node design/terrains/3d/compiler.cjs`. Les dépendances sont three 0.170.0 et esbuild 0.24.2.
5. Pour vérifier le résultat, utiliser les scripts du dossier 3d. `node verifier.cjs views` capture les deux états. `node verifier.cjs test` simule le changement de matières, les téléportations et les renvois. `node trajectoires.cjs` mesure les marges des neuf tirs. Ces vérifications sur PC ne mesurent pas la fréquence d’affichage en VR.
6. Lancer `node design/terrains/3d/patine/comparaison.cjs` depuis la racine du dépôt avec FFMPEG défini si besoin. La génération des vues demande Playwright et Chrome.

