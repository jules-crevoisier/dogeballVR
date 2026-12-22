# Third-party skills (dogeballVR)

Skills copied into `.claude/skills/` from outside Claude Code Game Studios, on
22/12/2026. Only the Markdown was taken: no script, hook, MCP server or package.
Each copied SKILL.md ends with a `## dogeballVR` section that adapts it to this
project (Godot 4.3 C#, Quest VR, headless Blender); that section is the only change,
apart from: the `blender-` prefix on the folder and `name:`; a note under the title;
descriptions that start with "Blender (dogeballVR…)" (Blender skills) or end with a
dogeballVR sentence (`game-feel`) instead of "via MCP"; the shared `references/*.md`
files moved next to a skill that cites them, with their `../references/` paths
rewritten; "(not installed)" on references to skills we did not take. The Blender skills all defer to
`.claude/docs/blender-dogeballvr.md`.

| Skill in `.claude/skills/` | Source | Commit | Licence |
|---|---|---|---|
| `blender-environment-artist`, `blender-set-dressing`, `blender-prop-artist`, `blender-texture-workflow`, `blender-godot-export` | https://github.com/arjun988/blender-skills (`.claude/skills/<name>`) | `7b6c2b1` (10/12/2026) | MIT, `blender-skills/LICENSE` |
| `game-feel` | https://github.com/gamedev-skills/awesome-gamedev-agent-skills (`skills/disciplines/game-feel`) | `2edd54a` (21/12/2026) | Apache-2.0, `awesome-gamedev-agent-skills/LICENSE` and `NOTICE` |

To update one: copy the new upstream folder, keep the `## dogeballVR` section,
and change the commit here.
