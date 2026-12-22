---
name: blender-godot-export
description: Godot-specific Blender export favoring GLTF/GLB with correct scale, materials, animation clips, and collision shapes via MCP.
license: MIT
metadata:
  author: https://github.com/arjun988
  version: "1.0.0"
  domain: blender
  role: specialist
  triggers: Godot, Godot export, Godot GLTF, Godot GLB, Godot materials, Godot animation
  related-skills: export-pipeline, lod-pipeline, collision-proxy, asset-optimization, materials
---

# Godot Export

GLTF/GLB first. Clean nodes. Godot-friendly materials and animation.

## When to Use

- Shipping meshes/animations to Godot 4.x
- GLB single-file props and characters
- Simple collision companions

## Pre-Flight

1. `asset-optimization` PASS
2. Apply transforms; Y-up friendly hierarchy
3. Materials metallic-roughness compatible

## Format

| Case | Format |
|------|--------|
| Default | GLB |
| Editable sidecar textures | GLTF separate |

## Settings

```
Format: GLB
+Y Up
Apply Modifiers: ON (when final)
Animation: include when needed
```

## Hierarchy

- Root empty or object named for scene root
- Avoid deep useless empties
- Keep collision meshes clearly named `COL_` / `UCX_` style

## Materials

- Principled BSDF → GLTF PBR
- Pack images or keep relative paths consistent
- Emission only where intended

## Animation

- NLA or actions exported as clips
- Name actions `AN_[Clip]`
- Root motion documented if used

## Verify in Godot

- [ ] Scale
- [ ] Import materials
- [ ] Animation libraries
- [ ] Collision shapes

## Constraints

### MUST DO
- Prefer GLB unless project says otherwise
- Test import once
- Keep naming consistent with `references/naming-conventions.md`

### MUST NOT DO
- Rely on Blender-only shader nodes that do not export

## Reference Guide

| Topic | Reference | Load When |
|-------|-----------|----------|
| Godot Checklist | `references/godot-checklist.md` | When needed |

## dogeballVR

> Added for dogeballVR (source: `arjun988/blender-skills` @ `7b6c2b1`, MIT, licence in
> `.claude/third-party/blender-skills/`). Where this section and the text above disagree,
> this section wins.

- **No MCP in cloud sessions.** There is no Blender GUI there, so every "MCP Integration" step
  becomes a `bpy` script run headless: `python3 -m venv /tmp/bpy && /tmp/bpy/bin/pip install
  "bpy==5.1.*"`, then `/tmp/bpy/bin/python tools/blender/<script>.py`. Render a still in Cycles
  CPU (about 4 s at 960×540, 24 samples) and look at it before claiming anything. Worked
  example that follows these skills end to end: `tools/blender/essais/kit_variation.py`.
- **No "AI look"** (jules's main complaint about the maps, 22/12/2026). Instance repeated
  modules for performance, but never let the same module read twice in a row: each repeat gets
  at least one break (height, notch or damage, repaint through vertex colour, 180° turn of an
  asymmetric piece, a prop leaning on it), and each zone gets one unique hero piece and one
  story cluster (`blender-set-dressing`). The theme lives in the geometry (water in a lock,
  fire in a forge), not only in a texture. This overrides any "instance all repeated geometry"
  or "no unique geometry per segment" rule above: instancing yes, visible sameness no.
- **Where things live.** Gameplay blocks and their collisions come from `maps/<map>.json`,
  built by `scripts/Arena/Arena.Build.cs`. The Blender glb is decoration only (for example
  `scripts/Arena/Quartier.cs` loads `quartier.glb`). Never move a gameplay block in Blender:
  change the JSON. Map scripts go in `tools/blender/<map or theme>/`.
- **Quest budget.** Mobile renderer, 72 fps, 13.9 ms a frame (`project.yaml` → `performance`).
  Lighting is baked into textures (the decor glb carries no lights), materials stay few. The
  art direction is stylised PBR, not toon and not PS1.
- **Godot 4.3 collision names (tested 22/12/2026 on Godot 4.3-stable, headless import).** Suffixes
  `-col` and `_col` keep the mesh and add a `StaticBody3D` child; `-colonly` and `-convcolonly`
  give a `StaticBody3D` with no mesh (the node name is lost). The `COL_` and `UCX_` prefixes
  above are Unreal habits: Godot 4.3 ignores them and imports a plain mesh. In this project
  gameplay collisions come from the map JSON anyway; use suffixes only for decor the ball must
  bounce on.
- **Vertex colour.** Exported with `export_vertex_color='ACTIVE'` (as `tools/blender/common.py`
  does), it arrives as `COLOR_0` and Godot 4.3 sets `vertex_color_use_as_albedo` on the
  material (tested). That is the cheap way to repaint a repeated module.
- **Check the import without C#.** Godot 4.3-stable non-mono, `--headless --import --path <tmp
  project>`, then a small `extends SceneTree` script that loads the glb and counts nodes. No
  .NET is needed for that check.
