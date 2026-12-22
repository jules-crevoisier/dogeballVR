# Arène VR EVA — architecture et partage du travail

Projet Godot 4.3 .NET (C# 10, net6.0 / net7.0 Android) à la racine du dépôt, Mobile renderer, OpenXR,
72 Hz. Règles : `design/gdd/eva-vr-arene-partagee.md` (le GDD fait foi). Geste de lancer : prototype lancer-vr (PR #45, dans l'historique git).

## Principes

- **Repère carte** partout dans le gameplay : origine au centre, x est, z sud, y haut, mètres. Carte 15 × 8 m = un quart EVA.
  Le remap (F1) est fait par le pilote VR / l'arène : `Player` reçoit déjà des poses en repère carte.
- **Le gameplay tranche, la présentation écoute** : `Player`, `Ball`, `MatchDirector`, `Arena` appliquent les règles et
  déclenchent `GameEvents` ; Fx, HUD, son, annonceur, caméra TV et bots s'y abonnent.
- **Humain et bots passent par le même chemin** : un `IPlayerDriver` écrit la pose (tête + 2 mains), les boutons, et appelle
  `Player.Release(main, vitesse, effet)` au lâcher. Les bots bougent donc de vraies mains (lisible et spectaculaire à regarder).
- **Aucune valeur de gameplay en dur** : `Tuning.C.*` (valeurs du GDD, `config/arene.json`). Ajouter un champ = l'ajouter
  dans `scripts/Core/Tuning.cs` (défaut = GDD) ET dans `config/arene.json`.
- **Temps** : `GameClock.Now` (pas de physique, déterministe en `--fixed-fps 72`), jamais l'horloge murale pour une règle.
- **Chaque lot compile et se teste seul** : branchements par méthodes partielles (`Lots.*Impl`, hooks `partial void On…`).
  Un lot n'implémente QUE ses hooks, dans SES fichiers.
- **Quest 2** : budget 72 i/s. Scène entière < 150 k triangles, < 100 appels de dessin, pas d'ombres temps réel sur les
  décors (lumière cuite dans les textures / couleurs de sommets), une seule DirectionalLight, pas de MSAA 3D (plante lavapipe),
  particules CPU légères, pas de post-process lourd.
- C# 10 seulement : pas de constructeurs primaires, d'expressions de collection `[..]`, de chaînes brutes, de `required`.

## Lots et fichiers

| Lot | Possède (seul à écrire) | Hooks implémentés |
|---|---|---|
| Squelette (orchestrateur) | `scripts/Main.cs`, `scripts/Core/*`, `scripts/Tests/TestRunner.cs`, `project.godot`, `.github/workflows/eva-arene.yml` | — |
| 1 Cœur de jeu | `scripts/Gameplay/*` (Player.cs = contrat, + Player.Combat.cs, Ball.Flight.cs, Throw/…, Defense/…), `scripts/Tests/CombatTests.cs` | `Player.OnTick/OnRelease`, `Ball.OnSpawned/OnLaunchArc/OnPhysics` |
| 2 Match et objets | `scripts/Match/*`, `scripts/Items/*`, `scripts/Tests/MatchTests.cs` | `MatchDirector.OnSetup/OnStartMatch/OnPhysics` |
| 3 Arène, remap, sécurité | `scripts/Arena/*`, `scripts/Safety/*`, `scripts/Tests/ArenaTests.cs` | `Arena.On*`, `Lots.SetupEnvironmentImpl`, `Lots.SetupSafetyImpl` |
| 4 Modèles 3D (Blender) | `tools/blender/*`, `assets/models/arena/*`, `assets/models/props/*`, `assets/textures/*` | — |
| 5 VR et mains | `scripts/Vr/*`, `scripts/Tests/VrTests.cs` | `Lots.SetupXrImpl`, `Lots.CreateHumanDriverImpl` |
| 6 Effets, son, HUD | `scripts/Fx/*`, `scripts/Hud/*`, `scripts/Audio/*`, `assets/audio/*`, `assets/fonts/*`, `scripts/Tests/FxTests.cs` | `Lots.SetupPresentationImpl` |
| 7 Bots, vitrine, caméra TV | `scripts/Bots/*`, `scripts/Showcase/*`, `scripts/Tests/BotTests.cs` | `Lots.CreateBotDriverImpl`, `Lots.CreateAvatarImpl`, `Lots.SetupShowcaseImpl` |

Un contrat (`Player.cs`, `Ball.cs`, `Arena.cs`, `MatchDirector.cs`, `GameEvents.cs`, `Types.cs`) qui doit changer :
ajouter (jamais renommer ni retirer) et le signaler dans le rapport du lot.

## Commandes (conteneur Linux)

```bash
export PATH=/tmp/dotnet:$PATH DOTNET_ROOT=/tmp/dotnet
G=/tmp/godot/Godot_v4.3-stable_mono_linux_x86_64/Godot_v4.3-stable_mono_linux.x86_64
dotnet build EvaArene.csproj -v q                      # compile (~15 s)
$G --headless --path . --import --quit                 # importe les ressources (après ajout de glb/png/wav)
$G --headless --path . --fixed-fps 72 -- --arene-test=combat   # tests d'une suite (toutes : --arene-test)
# Rendu réel (Vulkan logiciel lavapipe), pour des captures :
VK_ICD_FILENAMES=/usr/share/vulkan/icd.d/lvp_icd.json xvfb-run -a -s "-screen 0 1280x720x24" \
  $G --path . --rendering-driver vulkan --write-movie /tmp/cap/f.png --fixed-fps 30 --quit-after 300 -- --pc --mode=spectacle
```

Blender 4.2 LTS sans écran : `/tmp/blender/blender -b -P tools/blender/<script>.py` (rendus d'aperçu en Cycles CPU, peu d'échantillons). Avant de modeler une carte : `.claude/docs/blender-dogeballvr.md` (chaîne de cuisson, règles contre l'« effet IA », import Godot 4.3).
