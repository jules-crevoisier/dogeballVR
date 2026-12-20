# Halle 10

Cette halle de sport fictive de Troyes reprend la structure d'une gare à verrière. Les chiffres 01 et 02 identifient les camps. Le vert acide est réservé à la balle, à la sélection et aux consignes. Les vies restent au poignet. Le chrono et le score sont placés en périphérie de la vue et sur le tableau.

## Reconstruction

Depuis la racine du dépôt avec Blender 4.3 et son module glTF actif, exécuter `blender --background --python tools/blender/halle/studio.py`. Le script peut aussi être lancé avec le module bpy 4.3.0 et NumPy sous Python 3.11. Le générateur remplace les exports dans `assets/models/halle`. Les fichiers .blend éditables vont dans `.scratch/Halle10` ou le dossier indiqué par la variable HALLE_SOURCE. Relancer ensuite l'import Godot et les tests.

- `piste` et `verriere` regroupent les surfaces opaques. Les six obstacles et les deux plots proviennent de `maps/halle10.json`. Les raccords et biseaux sont décoratifs. Les collisions restent des volumes simples.
- Atelier est la salle d’entraînement indépendante. Pour la régénérer, lancer blender --background --python tools/blender/halle/practice.py.
- balcon est une galerie circulaire d'accueil. Les deux athlètes y utilisent les mêmes squelettes qu'en match.
- `impact` et `sprint` disposent chacun d'un squelette articulé et de protections rigides. Le jeu pilote tête, bras et jambes avec AvatarBody. Les mains visibles en première personne gardent leurs animations de prise existantes.
- `flux`, `surcharge`, `module` et `garde` servent respectivement de balle, bombe, caisse et bouclier.
- Les peintures sont stockées dans les couleurs des sommets. L'alpha signale les tubes lumineux. Le vert pur est remplacé par la couleur du camp sur la tenue. Dans `dalles.png`, R contient l'occlusion au sol, G les variations de surface et B l'usure des joints.
- `halle.gdshader` calcule le liseré des armures, les reflets simplifiés et la brume de profondeur. Les ombres des poutres et les reflets des turbines sont simulés. Les appuis utilisent un dégradé planaire. Les panneaux du lobby et de pause ont leurs propres matériaux.

## Vérification en jeu

Les tests HalleGeometry et HalleAthletes vérifient les trajectoires, les postes et les mains. En complément, jouer une manche et vérifier la lecture du tableau, les tirs depuis les flancs et le confort au casque. Les performances PC ne mesurent pas celles du Quest.
