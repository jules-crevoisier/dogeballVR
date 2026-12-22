# Blender pour dogeballVR

À lire avant de suivre une compétence `blender-*`, et avant de toucher un script de carte
dans `tools/blender/`. Ces compétences viennent de `arjun988/blender-skills` (voir
`.claude/third-party/README.md`) et supposent un Blender piloté en direct par MCP et une
lumière calculée dans le moteur. Ce projet ne fait ni l'un ni l'autre. Quand une compétence
et ce guide divergent, le guide l'emporte.

## 1. Outils

- **Blender 4.2 LTS sans écran**, comme tous les scripts de `tools/blender/` :
  `/tmp/blender/blender -b -P tools/blender/<script>.py -- <arguments>`. Les sessions cloud
  démarrent sans lui : télécharger
  `https://download.blender.org/release/Blender4.2/blender-4.2.9-linux-x64.tar.xz` et le
  décompresser dans `/tmp/blender` (essayé le 22/12/2026, environ 340 Mo). `pip install bpy`
  donne la 5.x sur Python 3.13 : seulement si Blender 4.2 est impossible, et le dire dans la PR.
- **Ni interface ni MCP dans le cloud.** Chaque étape « MCP Integration » des compétences
  devient du code `bpy`. Blender par MCP sur le PC de jules : `docs/outils-ia.md`.
- **Regarder avant d'affirmer.** Rendu Cycles CPU (quelques secondes en 960×540, 24
  échantillons) à hauteur d'yeux depuis chaque départ d'équipe (points `marks` des `starts` du
  JSON, 1,6 m) et
  depuis la caméra TV (`scripts/Showcase/TvCamera.cs`, repère de jeu) : plan d'ensemble en
  (±9,81 ; 4,24 ; ±0,12) visant (±3,11 ; 1,4 ; 0), plans larges `WideSpots`
  ((−3,2 ; 5,4 ; 5), (3,2 ; 5,4 ; −5), (0 ; 6,2 ; 5,2), (−0,5 ; 5,6 ; −5,2)), et l'anneau du plan
  d'ensemble (rayon 7 à 11 m autour du centre, hauteur `WideHeight − 0,8` à `WideHeight`, soit
  4,7 à 5,5 m, `TvCamera.cs` → `TvShot.Overview`). Les plans d'action suivent les joueurs à
  plus basse hauteur. Une face retirée doit rester invisible depuis tous ces
  points. Comparer avec la version précédente.
- **Repères.** Le jeu raisonne en x est, y haut, z sud ; Blender en Z haut. Conversion :
  Blender = (x, −z, y), fonctions `G()` de `tools/blender/usine/concept_sechoir.py` et `gv()` de
  `tools/blender/common.py`. L'export glTF (+Y haut) rend le repère de jeu.

## 2. Les chaînes de fabrication des cartes

**Chaîne cible, la plus récente : Le Quartier** (`tools/blender/usine/quartier.py`,
`scripts/Arena/Quartier.cs`, appelée par `scripts/Arena/Halle.cs`).

1. Modéliser par zones : terrain proche (texture fine) et fond de ville (texture grossière).
2. Joindre chaque zone en un maillage (`joindre`) et retirer les faces que personne ne voit.
3. Cuire toute la lumière (soleil, ciel, rebonds, vitrines) avec Cycles dans une image par
   zone (`cuire` : UV automatiques, îlots tassés, `bake(type='COMBINED')`). Tailles et
   échantillons : variables d'environnement `TEX`, `FOND`, `SPP`.
4. Exporter un glb sans lumière : il ne contient que deux maillages, `Terrain` et `Fond`.
   Godot l'affiche **sans éclairage** (`Quartier.Baked`), le ciel est un panorama peint. Deux
   appels de dessin pour le décor cuit.

**Chaînes plus anciennes** : Halle 10, Tribunes, Écluse et Forges (`tools/blender/halle/`,
`Halle.cs` → `Model`) et Les Pans de Bois (`tools/blender/common.py` : un glb par élément du
JSON, lumière cuite dans les couleurs de sommets, `Arena.Visuals.cs` → `TryModel`). Ne pas les
étendre à une nouvelle carte sans que le fil des cartes l'ait décidé.

Conséquences, à l'inverse des réglages par défaut des compétences :

- Instances, couleurs de sommets et variantes de matières sont des **commodités de
  modélisation avant la cuisson**, pas des économies à l'exécution : après la cuisson, une
  zone = un maillage et une texture.
- L'occlusion, la lumière et la couleur **sont** cuites dans la couleur de base (le contraire
  de la règle PBR de `blender-texture-workflow`), puisque rien n'est éclairé à l'exécution.
- Le budget, c'est la mémoire des textures et les appels de dessin, pas le nombre de matières.
- **Noms** : pas de préfixes `SM_` (habitude Unreal) ; garder les noms des scripts existants
  (`Terrain`, `Fond`). `Quartier.cs` lit des noms précis : un objet nommé `Grillage` recevrait
  le voile gris translucide de l'ancien grillage (aujourd'hui joint dans `Terrain`), et
  `ProtectionsService` est créé en C# (`RespawnTable.cs`), pas dans Blender.

## 3. Règles contre l'« effet IA »

Verdict de jules sur les cartes le 22/12/2026 : « trop IA ». Les causes : la même verrière de
gare ornée (horloge, bannières, guirlandes, tribunes de robots) sur les quatre cartes, des
thèmes réduits à un habillage (une écluse sans eau, des forges sans feu), des liserés
lumineux partout, rien qui réagit à la balle. Donc :

- **Un repère par côté** qu'un joueur peut nommer (« le distributeur », « la canette géante »).
- **Le thème est dans la géométrie et l'usage** : de l'eau dans l'écluse, du feu dans la
  forge, des paniers sur le terrain. Une texture ou une couleur seule n'est pas un thème.
- **Aucun module ne se lit deux fois de suite.** Chaque répétition reçoit au moins une
  cassure : hauteur, dégât ou pièce manquante, repeint, pièce asymétrique retournée, objet
  appuyé dessus, enseigne différente.
- **Une grappe qui raconte par zone** (3 à 7 accessoires pour une seule histoire, voir
  `blender-set-dressing`) et du vide ailleurs.
- **Rien de générique repris d'une autre carte.** Un accessoire qui irait dans n'importe
  quelle carte ne dit rien de celle-ci.
- Le drôle est bienvenu (l'atelier de chaussettes a fait rire jules), mais jules a demandé
  des lieux que le grand public reconnaît.

**Preuve attendue dans la PR** : le repère nommé de chaque côté, et des rendus avant/après
depuis chaque départ et depuis la caméra TV (§ 1).

## 4. Ce qui appartient au jeu, pas à Blender

- Blocs de jeu, couverts et leurs collisions viennent de `maps/<carte>.json`, construits par
  `scripts/Arena/Arena.Build.cs`. Ne jamais déplacer un bloc de jeu dans Blender : changer le
  JSON et modeler autour. Une collision dans le glb est une exception (décor sur lequel la
  balle doit rebondir).
- Chaque joueur a un vrai quart de la salle EVA (15 × 8 m,
  `design/gdd/eva-vr-arene-partagee.md`). Dans l'aire de jeu (`size` du JSON moins
  `playMargin`), rien de virtuel ne doit inviter à s'appuyer ou à marcher dessus.
- Ce qui réagit à la balle (canettes des distributeurs, canards, taches) est du code :
  `scripts/Fx/Gags.cs`, `scripts/Arena/Quartier.cs`. Le modèle lui donne seulement une place.

## 5. Budgets

Quest, renderer Mobile, 72 i/s, 13,9 ms par image (`project.yaml` → `performance`). Point de
départ concret : Le Quartier fait environ 77 000 triangles (`Terrain`) + 117 000 (`Fond`), avec
des textures de 4096² et 2048² ; il n'a pas encore été mesuré en vraie partie sur le casque.
**Plafond provisoire** : ne pas dépasser Le Quartier (environ 194 000 triangles, une texture
4096² et une 2048²) tant qu'une mesure en partie sur le casque n'a pas été faite. Les
fourchettes de `blender-environment-artist/references/polycount-budgets.md` sont celles d'un
jeu PC/console : ne pas les prendre pour un budget Quest. Compter les triangles dans le script et les afficher
(`tools/blender/common.py` → `tri_count`, ou `compter_triangles` dans l'essai).

## 6. Import dans Godot 4.3 (vérifié le 22/12/2026, Godot 4.3-stable)

- Suffixes de nom : `-col` et `_col` gardent le maillage et ajoutent un `StaticBody3D` enfant ;
  `-colonly` et `-convcolonly` donnent un `StaticBody3D` sans maillage (le nom du nœud est
  perdu). `-colonly` fait un `ConcavePolygonShape3D` du maillage : une porte découpée reste
  ouverte.
- Les préfixes `COL_` et `UCX_` sont des habitudes Unreal : Godot 4.3 les ignore (maillage
  simple).
- Une couleur de sommet exportée avec `export_vertex_color='ACTIVE'` arrive en `COLOR_0`, et la
  matière importée a `vertex_color_use_as_albedo = true`.
- Vérifier un import ne demande pas de C# : `tools/blender/essais/verifier.sh` (Godot
  4.3-stable non-mono, `--headless --import` dans un projet jetable, puis
  `verif_import.gd`).

Essai de ces faits et des règles de variation sur un petit coin de mur :
`tools/blender/essais/kit_variation.py`. Ce n'est pas la chaîne de cuisson : pour celle-ci,
lire `quartier.py`.
