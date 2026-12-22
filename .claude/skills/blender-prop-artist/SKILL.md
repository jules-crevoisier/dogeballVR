---
name: blender-prop-artist
description: Everyday and hero prop modeling for furniture, tools, household objects, kitbash parts, and readable game props. Use when hard-surface is too sci-fi/mechanical and the asset is a grounded prop.
license: MIT
metadata:
  author: https://github.com/arjun988
  version: "1.0.0"
  domain: blender
  role: specialist
  triggers: prop, props, furniture, chair, table, bottle, tool, kitbash, household, everyday object, hero prop, set prop
  related-skills: blender-modeler, hard-surface, materials, uv-workflow, asset-optimization, set-dressing
---

# Prop Artist

Grounded, readable props. Silhouette first. Real-world scale. Kitbash-friendly parts.

## When to Use

- Furniture, tools, containers, electronics, household objects
- Hero interactive props and background set dressing pieces
- Kitbash libraries (handles, brackets, panels, fasteners)
- When hard-surface sci-fi language would feel wrong

## Design Principles

1. **Real-world scale** — Measure against human (door 2.0–2.1m, chair seat ~0.45m)
2. **Silhouette readability** — Reads at game camera distance
3. **Wear hierarchy** — Contact edges dirty; protected faces cleaner
4. **Part logic** — Separate meshes where materials or LODs differ
5. **Pivot correctness** — Floor contact, grip, hinge, or socket as needed

## Workflow

```
Reference → Scale blockout → Primary volumes → Secondary forms
  → Edge bevels → Wear/damage → UVs → Materials → Optimize → Export
```

## Prop Tiers

| Tier | Tris (guide) | Detail | Use |
|------|--------------|--------|-----|
| Hero | 2k–8k | Full bevels, unique wear | Interactables, close-ups |
| Standard | 500–2k | Clean forms, shared mats | Midground |
| Background | 100–500 | Block forms, atlas mats | Far / dense dressing |

## Kitbash Rules

- Name parts `SM_KB_[Category]_[Part]`
- Keep origins at logical attach points
- Prefer modular dimensions (0.05 / 0.1 / 0.25m grid)
- Collection: `COL_Kitbash_[Set]`

## Material Guidance

- Limit unique materials; atlas where possible
- Separate glass / emissive / opaque when needed for engine
- Wear via roughness/AO, not only albedo dirt

## Handoff

- UVs → `uv-workflow`
- Look → `materials` / `lookdev`
- Placement → `set-dressing`
- Ship → `asset-optimization` → `export-pipeline` or engine export skill

## Constraints

### MUST DO
- Set real-world scale before detailing
- Place pivot intentionally
- Match prop tier to camera distance

### MUST NOT DO
- Over-greeble everyday objects
- Use sci-fi panel language on mundane props
- Skip collision planning for interactables

## Reference Guide

| Topic | Reference | Load When |
|-------|-----------|----------|
| Prop Tiers | `references/prop-tiers.md` | When needed |
| Kitbash Library | `references/kitbash-library.md` | When needed |
| Everyday Prop Checklist | `references/everyday-prop-checklist.md` | When needed |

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
- **Read distance.** Props are seen in a Quest from 3 to 15 m: silhouette and colour first, small
  detail goes into the baked texture. Budgets: `blender-lowpoly-style`.
