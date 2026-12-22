# Third-party skills (dogeballVR)

Skills copied into `.claude/skills/` from outside Claude Code Game Studios, on
22/12/2026. Only the Markdown was taken: no script, hook, MCP server or package.
Each copied SKILL.md ends with a `## dogeballVR` section that adapts it to this
project (Godot 4.3 C#, Quest VR, headless Blender); that section is the only change,
apart from the `blender-` prefix on the folder and `name:` and the shared
`references/*.md` files moved next to the skill that cites them.

| Skill in `.claude/skills/` | Source | Commit | Licence |
|---|---|---|---|
| `blender-environment-artist`, `blender-set-dressing`, `blender-prop-artist`, `blender-lowpoly-style`, `blender-godot-export` | https://github.com/arjun988/blender-skills (`.claude/skills/<name>`) | `7b6c2b1` (10/12/2026) | MIT, `blender-skills/LICENSE` |
| `game-feel` | https://github.com/gamedev-skills/awesome-gamedev-agent-skills (`skills/disciplines/game-feel`) | `2edd54a` (21/12/2026) | Apache-2.0, `awesome-gamedev-agent-skills/LICENSE` and `NOTICE` |

To update one: copy the new upstream folder, keep the `## dogeballVR` section,
and change the commit here.
