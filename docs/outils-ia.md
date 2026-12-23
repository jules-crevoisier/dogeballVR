# Outils IA pour dogeballVR (tri du 22/12/2026)

jules a partagé une liste de 15 dépôts d'outils IA pour le jeu vidéo. Chacun a été lu
(licence, activité, compatibilité Godot 4.3 C#, conteneur sans écran ni GPU, coût, scripts
lancés). Rien de payant, aucune clé d'API créée.

## Installé (dans `.claude/skills/`)

Le texte seul des compétences a été copié : aucun script, hook, serveur MCP ni paquet.
Chacune commence par un renvoi et finit par une section `## dogeballVR` qui l'adapte au jeu.
Les compétences Blender renvoient toutes au guide commun `.claude/docs/blender-dogeballvr.md` :
Blender 4.2 sans écran, chaîne de cuisson des vraies cartes (`tools/blender/usine/quartier.py`),
règles contre l'effet « carte IA », import Godot 4.3. Sources, commits et licences :
`.claude/third-party/README.md`.

| Compétence | Source | Ce qu'elle apporte |
|---|---|---|
| `blender-environment-artist` | arjun988/blender-skills (MIT) | Kit modulaire sur grille, composition |
| `blender-set-dressing` | idem | Grappes d'accessoires qui racontent quelque chose, zone de jeu VR laissée libre |
| `blender-prop-artist` | idem | Accessoires lisibles à la distance du casque |
| `blender-texture-workflow` | idem | Atlas UV, marges, densité de texels, mémoire des textures cuites |
| `blender-godot-export` | idem | Export GLB vérifié sur Godot 4.3 (suffixes de collision, couleurs de sommet) |
| `game-feel` | gamedev-skills/awesome-gamedev-agent-skills (Apache-2.0) | « Juice » par niveau d'événement, adapté au confort VR |

Essai réel : `tools/blender/essais/kit_variation.py` construit un petit coin de mur avec
ses cassures (Blender 4.2.9 sans écran, rendu Cycles en quelques secondes), l'exporte en GLB,
puis Godot 4.3-stable l'importe (`tools/blender/essais/verifier.sh`, sans .NET) : 9 `StaticBody3D` en `ConcavePolygonShape3D`, 15 maillages (dont un témoin `COL_`),
couleur de sommet reprise en albédo ; un rayon passe par la porte du mur percé et touche le linteau. Le
même essai montre que le préfixe `COL_` conseillé par la source est ignoré par
Godot 4.3 : le guide le corrige. C'est un essai d'import, pas la chaîne des cartes (pour
celle-ci, lire `quartier.py`).

## Écarté ou reporté

| Dépôt | Verdict | Raison |
|---|---|---|
| Donchitos/Claude-Code-Game-Studios | Plus tard | Déjà installé en 1.2.0. La 1.3.0 sert surtout aux prototypes navigateur, et son `validate-push.sh` ne bloque plus les push sur `main` : une mise à jour se fera à la main, dans une PR à part. |
| gamedev-skills/awesome-gamedev-agent-skills | Pris en partie | Seul `game-feel` est pris. Les compétences Godot visent 4.8 / .NET 10, `level-design` vise le platformer. Plus tard : `game-ai` pour rendre les bots plus amusants, `physics-tuning` (recul, pas de simulation stable) et `audio-design` (mixage, priorités) pour le ressenti des coups ; toutes trois en GDScript pour Godot 4.7-4.8, donc à lire comme idées. Installation par `npx skills` évitée. |
| rehan-remade/universal-modder | Inutile | Modding de jeux PC tiers ; MCP fal.ai payant ; hook qui modifie le PATH. |
| htdt/godogen | Plus tard | Le motif « bpy sans écran → glTF » est le nôtre, mais il impose Jolt et le dernier Godot (contre le pin 4.3) et ses assets passent par des API payantes. |
| nexu-io/opengame | Inutile | Plateforme Node pour jeux navigateur, hook qui installe des paquets npm. |
| CoplayDev/unity-mcp | Inutile | Unity. |
| hi-godot/godot-ai | Plus tard | Demande Godot 4.7+ et l'éditeur ouvert ; télémétrie activée par défaut. À revoir si on change de version de Godot. |
| EpicGames/unreal-engine-skills-for-claude-code-plugin | Inutile | Unreal. |
| ZSeven-W/dsh-game-studio | Inutile | Jeux web Canvas/three.js, images via l'API OpenAI payante. |
| ahujasid/mcp-for-blender | Sur le PC de jules seulement | Il faut un Blender avec interface (l'addon refuse `blender -b`). Dans le cloud, on écrit des scripts bpy. Marche à suivre plus bas. |
| arjun988/blender-skills | Pris en partie | 5 compétences sur 95 ; son `.mcp.json` (Windows, `uvx`) n'est pas pris. Écartées entre autres : `lowpoly-style` (rendu PS1), `stylized-style` et `cartoon-style` (rendu NPR et toon, rejeté au profit du PBR stylisé cuit), `qa-review` (verdict sur captures du viewport par MCP : chez nous, rendus Cycles et revue indépendante). |
| scenario-labs/skills | Plus tard | Passe par le compte Scenario en ligne (crédits). Son Blockout est lui aussi payant ; sans frais, le plugin Blender Scenario que jules a déjà sur son PC ne sert qu'à faire exécuter du Python par Claude. |
| ACE-Music/ACE-Step-1.5 | Plus tard | Musique générée, code et poids MIT, usage commercial permis ; mais GPU recommandé, Python < 3.13, torch CUDA. À mesurer sur CPU avant d'en faire quoi que ce soit. |
| microsoft/playwright | Inutile | Déjà préinstallé dans les sessions ; rien pour un jeu Godot. |
| op7418/guizang-game-skill | Inutile | Jeu web three.js, licence AGPL-3.0 (on ne copie rien). |

## Sur le PC de jules (pas installé, à faire seulement s'il le veut)

Pour piloter Blender en direct depuis Claude, avec l'interface ouverte :

1. **Déjà sur son PC : le plugin Blender Scenario.** Son serveur MCP local marche sans clé
   (adresse relevée le 22/10/2026 sur la version 0.12.0 : `http://127.0.0.1:9876/mcp`, à
   confirmer dans le plugin installé). Dans Blender : cocher « Allow Online Access », puis
   dans les préférences du plugin « Allow connected agents to run Python ». Côté Claude Code :
   `claude mcp add --transport http scenario-blender http://127.0.0.1:9876/mcp`. Les outils
   payants du plugin (estimation, génération, Blockout facturé) refusent sans clé : Claude
   écrit le plan lui-même et le construit avec `execute_python`, ce qui a été essayé le 22/10.
2. **Ou MCP for Blender** (ahujasid, GPL-3.0, version 2.7.0 au 21/12/2026). Installer `uv`
   avec `winget install --id=astral-sh.uv -e`, puis `uvx mcp-for-blender install-addon` et
   `claude mcp add blender uvx mcp-for-blender`. Ajouter `DISABLE_TELEMETRY=true` et
   `BLENDERMCP_NO_UPDATE_CHECK=1` dans l'environnement du serveur. Il écoute lui aussi le port
   9876 : ne pas lancer les deux en même temps.

Les scripts du dépôt (`tools/blender/`) visent Blender 4.2 LTS ; avec un autre Blender, le
dire. Dans les deux cas, garder ces scripts comme source : ce qui est fait à la main dans
Blender doit finir en script pour être refait.
