---
name: blender-set-dressing
description: Set dressing and environmental storytelling placement for interiors and exteriors using prop density, narrative clusters, and readability rules via MCP.
license: MIT
metadata:
  author: https://github.com/arjun988
  version: "1.0.0"
  domain: blender
  role: specialist
  triggers: set dressing, dressing, storytelling props, interior dressing, clutter, narrative placement, set decals
  related-skills: prop-artist, scene-assembly, environment-artist, horror-style, qa-review
---

# Set Dressing

Story through placement. Controlled clutter. Readable clusters.

## When to Use

- Interior/exterior dressing passes
- Narrative prop clusters
- Avoiding empty or overstuffed spaces
- After modular layout is locked

## Workflow

```
Layout locked → Hero narrative props → Secondary clusters
  → Background filler → Decals/wear → Lighting check → QA
```

## Density Rules

| Zone | Density |
|------|---------|
| Hero interact zone | High intent, low noise |
| Midground | Supporting story clusters |
| Background | Sparse; silhouette only |
| Traversal path | Clearance for player/camera |

## Cluster Method

1. Pick a story beat (meal abandoned, workbench used, escape rushed)
2. Place 3–7 props that sell the beat
3. Add 1–2 wear/decal cues
4. Stop — do not fill every surface

## Prop Sources

- `prop-artist` for unique pieces
- Kitbash / modular libraries for filler
- Instance repeats; vary rotation/scale slightly

## Horror / Sparse Styles

- Fewer props, more meaning
- Negative space intentional
- Coordinate with `horror-style` / `psx-horror-style`

## Constraints

### MUST DO
- Dress after greybox navigation works
- Keep player/camera paths clear
- Instance repeated meshes

### MUST NOT DO
- Uniform clutter wallpaper
- Block doors/windows without story reason

## Reference Guide

| Topic | Reference | Load When |
|-------|-----------|----------|
| Story Clusters | `references/story-clusters.md` | When needed |
| Density Map | `references/density-map.md` | When needed |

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
- **VR room safety.** Players walk in a real room. Dress outside the play area and on the faces of
  the JSON blocks; a virtual prop standing inside the play area with nothing real under it makes
  players dodge or lean on air. Gags that react to the ball belong in code
  (`scripts/Fx/Gags.cs`), the dressing only gives them a place to happen.
