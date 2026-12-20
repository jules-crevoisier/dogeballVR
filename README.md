# Dogeball VR EVA — « Les Pans de Bois »

Dodgeball VR free-roam à 4 façon Knockout City : chaque joueur reste dans son quart de la salle EVA, et les 4 quarts sont
superposés sur la même carte. Règles : `design/gdd/eva-vr-arene-partagee.md`. Architecture : `docs/ARCHITECTURE.md`.

## Installer sur un Quest

1. Récupérer l'artifact `DogeballArene-quest-debug` du dernier run vert de la CI « Arène VR EVA » (onglet Actions).
2. Casque en mode développeur, branché en USB : `adb install -r DogeballArene-quest-debug.apk`.
3. Lancer « Dogeball EVA Arène » dans Bibliothèque › Sources inconnues. Le jeu démarre sur le tutoriel, puis la partie contre les bots.

Dans le lobby, pointe et valide à la gâchette. Le bouton Gaucher transfère le pointeur à la main gauche. Le tutoriel attend ton choix.

- **Salon** (sélectionné automatiquement si la zone détectée est inférieure à 14 × 7 m). Vérifie ce réglage avant de lancer une partie. Garde les limites du casque et un espace dégagé pour les bras.
- **Salon confort**. Tourne physiquement la tête. Les sticks, la marche simulée et les changements d’étage automatiques sont désactivés. Maintiens X, pointe le sol avec la manette gauche et relâche sur le cercle vert pour te téléporter (4 m maximum). Le bouton « Sur place » coupe aussi la téléportation.
- **Lancer en Salon**. Serre une poignée près de la balle pour la prendre. Elle reste en main. Regarde une cible, maintiens une gâchette pour charger puis relâche pour tirer. Une pression courte donne un tir rapide. Vise un équipier libre pour une passe.
- **Défense en Salon**. Serre la poignée au dernier moment pour attraper, puis presse et relâche la gâchette pour contrer. Les bombes demandent toujours deux mains.
- **Arène EVA**. Déplacements et rotations physiques uniquement. Ne choisis ce mode que dans un espace adapté.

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
