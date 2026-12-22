# Blender for dogeballVR

Read this before following any `blender-*` skill. Those skills come from
`arjun988/blender-skills` (see `.claude/third-party/README.md`) and are written for a
Blender driven live over MCP, with real-time lighting in the engine. This project does
neither. Where a skill and this page disagree, this page wins.

## 1. Toolchain

- **Blender 4.2 LTS, headless**, as every script in `tools/blender/` expects:
  `/tmp/blender/blender -b -P tools/blender/<script>.py -- <args>`. Cloud sessions start
  without it: download
  `https://download.blender.org/release/Blender4.2/blender-4.2.9-linux-x64.tar.xz` and
  untar it into `/tmp/blender` (tested 22/12/2026, about 340 MB). `pip install bpy` gives
  5.x on Python 3.13: use it only when Blender 4.2 cannot be had, and say so in the PR.
- **No GUI and no MCP in cloud sessions.** Every "MCP Integration" step in the skills
  becomes plain `bpy` code. Blender over MCP on jules's PC is described in
  `docs/outils-ia.md`.
- **Look before you claim.** Render a still in Cycles CPU (seconds at 960×540 and 24
  samples) from the player's eye height and from the TV camera, open it, and compare it
  with the previous version.

## 2. How the real maps are built

Reference: `tools/blender/usine/quartier.py` and `scripts/Arena/Quartier.cs`.

1. Model in Blender, thinking in zones: the near court (fine texture) and the far city
   (coarse texture).
2. Join each zone into one mesh, drop faces nobody can see (`joindre`, then culling).
3. Bake all the lighting (sun, sky, bounces, emissive windows) with Cycles into one image
   per zone (`cuire`: smart UV, packed islands, `bake(type='COMBINED')`). Sizes and samples
   come from the `TEX`, `FOND` and `SPP` environment variables.
4. Export a glb with no lights. Godot shows it **unshaded** (`Quartier.Baked`), the sky is
   a painted panorama. Three draw calls for the whole decor.

So, unlike the skills' defaults:

- Instancing, vertex colours and material variants are **modelling conveniences before
  the bake**, not runtime savings: after the bake every zone is one mesh and one texture.
- AO, light and colour **are** baked into the base colour (the opposite of
  `blender-texture-workflow`'s PBR rule), because nothing is lit at runtime.
- The budget is texture memory and draw calls, not material count.

## 3. Rules against the "AI look"

jules's verdict on the maps on 22/12/2026 was "trop IA". What caused it: the same
ornamented station canopy, clock, banners, garlands and robot stands on all four maps,
themes reduced to a skin (a lock with no water, a forge with no fire), glowing trims
everywhere, nothing reacting to the ball. So:

- **One landmark per side** that a player can name ("the soda machine", "the giant can").
- **The theme is geometry and use**: water in a lock, fire in a forge, hoops on a court.
  A texture or a colour alone is not a theme.
- **No module reads twice in a row.** Each repeat gets at least one break: height,
  damage or a missing piece, a repaint, an asymmetric piece turned round, something
  leaning on it, a different sign.
- **One story cluster per zone** (3 to 7 props telling one beat, see
  `blender-set-dressing`) and empty space elsewhere.
- **Nothing generic copied from another map.** A prop that could sit in any map says
  nothing about this one.
- Funny is welcome (the sock-drying factory made jules laugh), but he asked for places a
  wide audience recognises.

## 4. What belongs to the game, not to Blender

- Gameplay blocks, cover and their collisions come from `maps/<map>.json`, built by
  `scripts/Arena/Arena.Build.cs`. Never move a gameplay block in Blender: change the JSON
  and model around it.
- Each player has a real quarter of the EVA room (15 × 8 m,
  `design/gdd/eva-vr-arene-partagee.md`). Inside the play area (JSON `size` minus
  `playMargin`) nothing virtual should invite a player to lean or step on it.
- Things that react to the ball (cans spat by the soda machine, ducks, splats) are code:
  `scripts/Fx/Gags.cs`, `scripts/Arena/Quartier.cs`. The model only gives them a place.

## 5. Budgets

Quest, Mobile renderer, 72 fps, 13.9 ms a frame (`project.yaml` → `performance`). Triangle
ranges to start from: `blender-environment-artist/references/polycount-budgets.md`, then
cut for the Quest. Count triangles in the script and print them (see
`tools/blender/common.py` → `tri_count`).

## 6. Godot 4.3 import facts (tested 22/12/2026, Godot 4.3-stable)

- Name suffixes `-col` and `_col` keep the mesh and add a `StaticBody3D` child;
  `-colonly` and `-convcolonly` give a `StaticBody3D` with no mesh (the node name is lost).
  `-colonly` on a mesh makes a `ConcavePolygonShape3D` of that mesh, so a doorway cut in
  the mesh stays open.
- `COL_` and `UCX_` prefixes are Unreal habits: Godot 4.3 ignores them (plain mesh).
- Vertex colour exported with `export_vertex_color='ACTIVE'` arrives as `COLOR_0` and the
  imported material has `vertex_color_use_as_albedo = true`.
- An import check needs no C#: Godot 4.3-stable non-mono,
  `--headless --import --path <scratch project>`, then a small `extends SceneTree` script
  that loads the glb and counts nodes.

Test script for these facts and for the variation rules on a tiny corner:
`tools/blender/essais/kit_variation.py`. It is not the bake pipeline; for that, read
`quartier.py`.
