---
name: blender-environment-artist
description: AAA environment art for modular kits, buildings, terrain, vegetation, architecture, and scene composition. Use for game-optimized environments, storytelling through space, and modular asset pipelines in Blender via MCP.
license: MIT
metadata:
  author: https://github.com/arjun988
  version: "1.0.0"
  domain: blender
  role: specialist
  triggers: environment, modular kit, building, terrain, vegetation, architecture, interior, exterior, level art, scene composition
  related-skills: geometry-nodes, procedural-modeling, materials, lighting
---

# Environment Artist

Modular, scalable environment production for games. Storytelling through space. Performance-conscious.

## When to Use

- Modular building kits, interior/exterior sets
- Terrain, cliffs, rocks, roads
- Vegetation placement and optimization
- Architectural spaces with narrative intent
- Scene composition and scale establishment

## Core Principles

1. **Modularity** — Pieces snap to grid; reusable across scenes
2. **Storytelling** — Environment communicates history and mood
3. **Scale** — Human reference always present
4. **Performance** — Instancing, LODs, texture atlases
5. **Composition** — Guide player eye with shapes and value

## Modular Kit Workflow

```
Grid Definition → Corner/Edge/Fill Pieces → Trim Sheets
    → UV Atlas → Material Variants → Instance Placement
    → Hero Overrides → Optimization → Export
```

## Grid Standards

| Kit Type | Grid Unit | Snap |
|----------|-----------|------|
| Interior walls | 2m or 4m | 0.5m sub-grid |
| Exterior facades | 4m modules | 1m sub-grid |
| Roads | 4m lane width | Centerline snap |
| Props | 0.5m | Free placement |

Name modules: `SM_Env_[Type]_[Role]_[Size]`
Example: `SM_Env_Wall_Corner_2m`

## Kit Piece Categories

| Role | Purpose | Count Target |
|------|---------|--------------|
| Corner | 90° turns | 2–4 variants |
| Edge | Straight runs | 2–3 lengths |
| Fill | Blank panels | 3–5 variants |
| Door/Window | Breakups | 2–4 types |
| Trim | Transitions | Shared trim sheet |

## Terrain & Natural Forms

- Hero rocks: sculpted or photogrammetry cleanup
- Background rocks: geometry nodes scatter
- Cliffs: modular cliff face pieces + blend shapes
- Ground: displacement or geo nodes with texture blending

## Vegetation

| Type | Approach | Poly Budget |
|------|----------|-------------|
| Hero tree | Hand model + cards | 5k–15k tris |
| Mid tree | Simplified + impostor LOD | 2k–5k tris |
| Bush | Cards + cluster | 500–2k tris |
| Grass | Cards or geo nodes scatter | 2–50 tris per blade |

Use geometry nodes for scatter; see geometry-nodes skill.

## Architecture

**Interior:**
- Ceiling height: 2.4m–3.5m standard
- Door: 2.1m × 0.9m
- Window sill: 0.9m from floor
- Corridors: minimum 1.5m playable width

**Exterior:**
- Floor count readable in silhouette
- Roof forms distinguish building type
- Weathering tells climate story

## Composition Guidelines

- **Focal point** — One hero element per vista
- **Leading lines** — Roads, walls, light guide movement
- **Value hierarchy** — Contrast draws attention
- **Negative space** — Rest areas between detail clusters
- **Silhouette layers** — Foreground/mid/background separation

## Storytelling Details

| Detail | Narrative Signal |
|--------|------------------|
| Peeling paint | Neglect, age |
| Barricades | Conflict, danger |
| Personal items | Former inhabitants |
| Damage patterns | Event history |
| Lighting state | Occupied vs abandoned |

## Game Optimization

- Instance repeated modules (walls, floors)
- Shared trim sheet across kit
- Single material with vertex colors for variation
- LODs: 50%/25%/10% per module
- Occlusion: don't model unseen backsides

## MCP Integration

1. Create modular pieces with exact dimensions via MCP
2. Set up collection instances for kit preview
3. Scatter vegetation via geometry nodes (MCP)
4. Query total scene polycount
5. Organize export collections by kit type

## Constraints

### MUST DO
- Design for grid snapping from blockout
- Create minimum viable kit before hero pieces
- Use instancing for all repeated geometry
- Maintain consistent texel density across kit
- Include scale reference human figure

### MUST NOT DO
- Unique geometry for every wall segment
- Ignore backface culling opportunities
- Over-detail background-only areas
- Mix grid sizes within same kit
- Skip LOD planning

## Reference Guide

| Topic | Reference | Load When |
|-------|-----------|-----------|
| Modular kit design | `references/modular-kits.md` | Kit creation |
| Composition | `references/composition.md` | Scene layout |
| Pipeline | `references/asset-pipeline.md` | Phase context |

## Style Integration

| Style | Approach |
|-------|----------|
| horror-style | Claustrophobic corridors; sparse lighting |
| lowpoly-style | Large flat shapes; minimal modules |
| stylized-style | Exaggerated proportions; bold colors |
| realistic-style | High detail hero; scanned textures |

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
- **Scale.** Each player has a real quarter of the EVA room (15 × 8 m, see
  `design/gdd/eva-vr-arene-partagee.md`); everything inside the play area (JSON `size` minus
  `playMargin`) must match something the player can stand next to. Keep walls and landmarks
  outside it or on the JSON blocks.
