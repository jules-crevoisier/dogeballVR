#!/usr/bin/env bash
# Vérifie qu'un glb s'importe dans Godot 4.3 comme prévu, sans .NET.
#   GODOT=/chemin/Godot_v4.3-stable_linux.x86_64 tools/blender/essais/verifier.sh modele.glb [porte]
# GODOT : Godot 4.3-stable non-mono (https://github.com/godotengine/godot-builds/releases/tag/4.3-stable).
set -euo pipefail
GLB="$(realpath "$1")"; shift || true
GODOT="${GODOT:-godot}"
ICI="$(cd "$(dirname "$0")" && pwd)"
PROJ="$(mktemp -d)"
trap 'rm -rf "$PROJ"' EXIT
printf 'config_version=5\n[application]\nconfig/name="verif-import"\n' > "$PROJ/project.godot"
cp "$GLB" "$PROJ/essai.glb"
cp "$ICI/verif_import.gd" "$PROJ/"
"$GODOT" --headless --import --path "$PROJ" >/dev/null 2>&1 || true
"$GODOT" --headless --path "$PROJ" --script res://verif_import.gd -- "$@" 2>&1 \
  | grep -E '^(StaticBody3D|couleur|rayon)'
