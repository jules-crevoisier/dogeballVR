# Dogeball VR EVA — « Les Pans de Bois »

Dodgeball VR free-roam à 4 façon Knockout City : chaque joueur reste dans son quart de la salle EVA, et les 4 quarts sont
superposés sur la même carte. Règles : `design/gdd/eva-vr-arene-partagee.md`. Architecture : `docs/ARCHITECTURE.md`.

## Installer sur un Quest

1. Récupérer l'artifact `DogeballArene-quest-debug` du dernier run vert de la CI « Arène VR EVA » (onglet Actions).
2. Casque en mode développeur, branché en USB : `adb install -r DogeballArene-quest-debug.apk`.
3. Lancer « Dogeball EVA Arène » dans Bibliothèque › Sources inconnues. Le jeu démarre sur le tutoriel, puis la partie contre les bots.

Dans le lobby, pointe et valide à la gâchette. Le bouton central en bas alterne entre le geste et la gâchette en petit espace.

- **Test 2 m** est le mode par défaut lorsque la zone est petite ou inconnue. Reste au centre de ton espace dégagé, limites du casque actives. En match, X avance d’un poste, Y revient au précédent et A revient au départ. Les postes correspondent à des emplacements virtuels vérifiés sur cette carte. Aucun glissement. Les manches ne demandent pas de rejoindre la marque à pied.
- **Lancer au geste**. Serre la poignée pour prendre la balle, garde-la serrée, regarde la cible et amène la main près de l’épaule. Avance la main et relâche la poignée, sans lâcher la manette. En Test 2 m, le verrouillage accepte un geste plus court. Pour contrer, attrape puis renvoie immédiatement.
- **Salon**. Choisis « Lancer gâchette » pour garder la balle en main, charger à la gâchette et tirer au relâchement. En match, maintiens X et vise le sol à gauche avec la manette, puis relâche sur le cercle vert.
- **Arène EVA**. Marche et gestes physiques uniquement. Prévoir un espace adapté.
- **Entraînement**. Quatre exercices à ton rythme. Y recommence l’exercice, A le passe. Retour au lobby après le dernier exercice.
- **Diagnostic facultatif**. B sur la manette droite démarre ou arrête la trace. L’indication REC reste visible pendant la capture. Fin automatique après dix minutes ou à la perte de focus. Chaque CSV privé dans `user://trace-*.csv` contient des poses virtuelles, commandes, événements, état des balles et FPS. Aucun micro, vidéo ou envoi automatique. Les traces restent sur le casque tant qu’elles ne sont pas supprimées.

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
