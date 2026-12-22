---
name: blender-set-dressing
description: Set dressing and environmental storytelling placement for interiors and exteriors using prop density, narrative clusters, and readability rules in Blender. dogeballVR: Blender 4.2 headless bpy, read .claude/docs/blender-dogeballvr.md first.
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

> **dogeballVR:** read `.claude/docs/blender-dogeballvr.md` first. It replaces every MCP
> step with headless `bpy`, describes the baked-lighting pipeline the maps use, and sets the
> rules against the "AI look". Where it and this skill disagree, it wins.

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
> `.claude/third-party/blender-skills/`). Skills named in this file that are not in
> `.claude/skills/` were not installed.

- **Where to dress.** Outside the play area and on the faces of the JSON blocks; inside it,
  nothing a player in the real room might lean or step on (guide § 4).
- **Clusters that play.** Prefer a cluster that a gag can use (a soda machine that spits a
  can when hit, `scripts/Arena/Quartier.cs`): the dressing gives the place, the code the joke.
