#!/usr/bin/env bash
# Vérifie qu'un glb s'importe dans Godot 4.3 comme prévu, sans .NET.
#   GODOT=/chemin/Godot_v4.3-stable_linux.x86_64 tools/blender/essais/verifier.sh modele.glb [porte]
# GODOT : Godot 4.3-stable non-mono (https://github.com/godotengine/godot-builds/releases/tag/4.3-stable).
set -euo pipefail
if [ $# -lt 1 ] || [ ! -f "$1" ]; then
  echo "usage : GODOT=<godot 4.3 non-mono> $0 modele.glb [porte]" >&2; exit 2
fi
GLB="$(realpath "$1")"; shift
GODOT="${GODOT:-godot}"
ICI="$(cd "$(dirname "$0")" && pwd)"
PROJ="$(mktemp -d)"
trap 'rm -rf "$PROJ"' EXIT
printf 'config_version=5\n[application]\nconfig/name="verif-import"\n' > "$PROJ/project.godot"
cp "$GLB" "$PROJ/essai.glb"
cp "$ICI/verif_import.gd" "$PROJ/"
"$GODOT" --headless --import --path "$PROJ" >/dev/null 2>&1 || true
CODE=0
SORTIE="$("$GODOT" --headless --path "$PROJ" --script res://verif_import.gd -- "$@" 2>&1)" || CODE=$?
if ! grep -E '^(StaticBody3D|couleur|rayon|préfixe)' <<<"$SORTIE"; then
  echo "ÉCHEC : Godot n'a pas chargé le glb. Sortie :" >&2
  echo "$SORTIE" | tail -20 >&2
  exit 1
fi
if [ "$CODE" -ne 0 ]; then echo "ÉCHEC : une vérification n'a pas donné le résultat attendu." >&2; exit 1; fi
