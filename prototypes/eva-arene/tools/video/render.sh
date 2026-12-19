#!/usr/bin/env bash
# Rend un match Spectacle (4 bots, caméra TV) en mp4, sans GPU ni casque : xvfb + lavapipe + --write-movie.
# Usage : tools/video/render.sh [secondes=30] [sortie=spectacle.mp4] [graine=1]
set -euo pipefail
SECONDES="${1:-30}"; SORTIE="${2:-spectacle.mp4}"; SEED="${3:-1}"
ICI="$(cd "$(dirname "$0")/../.." && pwd)"
G="${GODOT:-/tmp/godot/Godot_v4.3-stable_mono_linux_x86_64/Godot_v4.3-stable_mono_linux.x86_64}"
TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT
FPS=30; IMAGES=$((SECONDES * FPS))
export LIBGL_ALWAYS_SOFTWARE=1 VK_ICD_FILENAMES="${VK_ICD_FILENAMES:-/usr/share/vulkan/icd.d/lvp_icd.x86_64.json}"
# Les arguments propres au jeu suivent « -- » (voir Main.cs : --mode=spectacle, --seed=N).
xvfb-run -a -s "-screen 0 1280x720x24" "$G" --path "$ICI" --rendering-driver vulkan \
  --resolution 1280x720 --fixed-fps "$FPS" --write-movie "$TMP/brut.avi" --quit-after "$IMAGES" \
  -- --mode=spectacle --seed="$SEED"
ffmpeg -y -loglevel error -i "$TMP/brut.avi" -c:v libx264 -pix_fmt yuv420p -crf 20 -movflags +faststart "$SORTIE"
echo "Vidéo écrite : $SORTIE ($SECONDES s)"
