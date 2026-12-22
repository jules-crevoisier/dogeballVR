# Dogeball VR · Studio

Cette étude rassemble les modèles, les effets 3D et les essais de suivi. Elle est indépendante du jeu installé.

## Voir les essais

Ouvrir Studio.html dans un navigateur. Les flèches changent de vue, un clic agrandit l’image et le lecteur peut ralentir les clips. Les originaux des vidéos sont en MP4. Les vues portant le nom Flow sont des images de recherche. Les vues Blender et Godot montrent les modèles et les effets produits à partir de ces recherches.

Dans Effets, Trio.exe est un essai 3D local Windows. Choisir le ballon directement ou avec 4, 5 ou 6. Maintenir le clic gauche pour charger, glisser verticalement pour ajuster la courbe, relâcher pour tirer. M montre le mécanisme. Les touches 1, 2 et 3 figent la charge, le vol et la réception. Maintenir le clic droit pour tourner autour de l’effet. Molette pour zoomer, R pour revenir au tir, Tab pour revoir les trois ballons, Échap pour quitter. Trio.txt détaille les commandes. Les mentions du moteur sont dans Godot.txt.

## Manipuler le modèle

Dans Blender 4.3, ouvrir Robot/Pilote.blend. Les cibles des poignets se déplacent avec G et tournent avec R. Le panneau des propriétés personnalisées du poignet contient Index, Grip et Tenue. Gérer les deux côtés séparément. Alt G et Alt R remettent la cible sélectionnée à sa position et son orientation d'origine. Le point de regard contrôle la tête. Les commandes de bassin, chevilles, coudes et genoux permettent de vérifier les flexions.

Intercepteur.blend conserve les pièces et l’armature du robot. Reception.blend montre la prise à deux mains sur Core. Les trois ballons ont un rayon de 12 cm. Dans Balle/Kinetic.blend et Balle/Plasma.blend, lire la ligne de temps pour voir les mouvements internes. Les GLB gardent les pièces et leurs pivots. Le programme Godot anime ces pivots selon la phase du tir. Un simple lecteur GLB montre donc un ballon au repos.

## Vérifier le suivi

L’armature a 47 os dont 30 pour les doigts. Le banc de suivi reconstruit les membres à partir de la tête et des deux mains. Les coudes, les genoux et les appuis sont déduits. Suivi/Controle.json contient sept séries de 41 poses synthétiques. Les mesures évaluent le solveur dans ces poses, sans mesurer la précision physique du casque. Le film En-main réunit le même solveur, le modèle exporté et les effets des trois ballons.

Le modèle de présentation Blender contient les matériaux de studio. Le GLB de jeu est allégé et utilise des matériaux adaptés au moteur. Les performances multijoueurs, le contraste en stéréoscopie et l’alignement de la main sur le matériel restent à vérifier sur Quest.

## Sources

Les fichiers Python de modélisation utilisent Blender 4.3 et bpy. Le dossier effets contient les shaders et le pilote des animations, suivi le banc des capteurs et plateau.gd la scène de prise combinée. Les modèles se trouvent par défaut dans Documents/Dogeball-Studio. Les scripts de génération réécrivent leurs sorties. Travailler dans une copie pour conserver les retouches manuelles.

Pour reconstruire avec le Python de Blender et le module bpy, définir SPRINT sur le dossier de sortie et CORE_OUTPUT sur son sous-dossier Balle. Lancer core.py, kinetic.py et plasma.py. Pour le corps, exécuter robot.py avec les arguments Studio full puis vr. Exécuter commandes.py pour obtenir Pilote.blend. La variante de réception de robot.py prend les arguments Studio garde full. Les vues de détail prennent Details boot head. Les instructions propres aux deux projets Godot 4.3 se trouvent dans leurs README.

Pour le projet complet de démonstration Godot portant les trois ballons, extraire Effets/Trio-Godot.zip. Les objets GLB sont chargés à l’exécution. Aucun réseau ni casque n’est nécessaire à la démonstration.
