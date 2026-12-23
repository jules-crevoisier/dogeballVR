---
name: blender-godot-export
description: Godot-specific Blender export favoring GLTF/GLB with correct scale, materials, animation clips, and collision shapes. dogeballVR: Blender 4.2 headless bpy, read .claude/docs/blender-dogeballvr.md first.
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

> **dogeballVR:** read `.claude/docs/blender-dogeballvr.md` first. It replaces every MCP
> step with headless `bpy`, describes the baked-lighting pipeline the maps use, and sets the
> rules against the "AI look". Where it and this skill disagree, it wins.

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
> `.claude/third-party/blender-skills/`). Skills named in this file that are not in
> `.claude/skills/` were not installed.

- **Collisions.** Gameplay collisions come from the map JSON. Use name suffixes only for decor
  the ball must bounce on, and read guide § 6 first: the `COL_`/`UCX_` prefixes above do not
  work in Godot 4.3, `-col`, `_col`, `-colonly`, `-convcolonly` do.
- **Names.** Do not rename to `SM_`/`AN_` conventions: keep the names of the existing scripts
  (`Terrain`, `Fond` for Le Quartier). `scripts/Arena/Quartier.cs` gives any mesh named
  `Grillage` a translucent veil, so never use that name by accident (guide § 2).
