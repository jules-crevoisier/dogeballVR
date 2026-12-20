#!/usr/bin/env bash
# Rend un match Spectacle (4 bots) en mp4, sans GPU ni casque : xvfb + lavapipe + --write-movie.
# Usage : tools/video/render.sh [--cam=tv|casque] [--duree=30] [--sortie=spectacle.mp4] [--seed=1] [--images=t1,t2,...] (durées en s)
#   --cam=casque : vue première personne simulée du joueur 0 (bot) avec interface VR ; --cam=tv : réalisation TV (défaut).
#   --images=5,12,... : en plus, extrait ces instants de la vidéo en png (même dossier, <sortie>_<n>.png).
# Compat. ancienne forme : render.sh [secondes] [sortie] [graine]
set -euo pipefail
CAM=tv; SECONDES=30; SORTIE=spectacle.mp4; SEED=1; IMAGES_T=""; POS=()
for a in "$@"; do case "$a" in
  --cam=*) CAM="${a#--cam=}";; --duree=*) SECONDES="${a#--duree=}";; --sortie=*) SORTIE="${a#--sortie=}";;
  --seed=*) SEED="${a#--seed=}";; --images=*) IMAGES_T="${a#--images=}";; *) POS+=("$a");; esac; done
[ ${#POS[@]} -ge 1 ] && SECONDES="${POS[0]}"; [ ${#POS[@]} -ge 2 ] && SORTIE="${POS[1]}"; [ ${#POS[@]} -ge 3 ] && SEED="${POS[2]}"
ICI="$(cd "$(dirname "$0")/../.." && pwd)"
G="${GODOT:-/tmp/godot/Godot_v4.3-stable_mono_linux_x86_64/Godot_v4.3-stable_mono_linux.x86_64}"
TMP="$(mktemp -d)"; trap 'rm -rf "$TMP"' EXIT
FPS=30; IMAGES=$((SECONDES * FPS))
export LIBGL_ALWAYS_SOFTWARE=1 VK_ICD_FILENAMES="${VK_ICD_FILENAMES:-/usr/share/vulkan/icd.d/lvp_icd.x86_64.json}"
# Les arguments propres au jeu suivent « -- » (voir Main.cs : --mode=spectacle, --seed=N, --cam=).
xvfb-run -a -s "-screen 0 1280x720x24" "$G" --path "$ICI" --rendering-driver vulkan \
  --resolution 1280x720 --fixed-fps "$FPS" --write-movie "$TMP/brut.avi" --quit-after "$IMAGES" \
  -- --mode=spectacle --seed="$SEED" --cam="$CAM"
ffmpeg -y -loglevel error -i "$TMP/brut.avi" -c:v libx264 -pix_fmt yuv420p -crf 25 -preset slow -movflags +faststart "$SORTIE"
echo "Vidéo écrite : $SORTIE ($SECONDES s, caméra $CAM)"
if [ -n "$IMAGES_T" ]; then
  n=0; BASE="${SORTIE%.mp4}"
  for t in ${IMAGES_T//,/ }; do n=$((n+1)); ffmpeg -y -loglevel error -ss "$t" -i "$SORTIE" -frames:v 1 "${BASE}_${n}.png"; done
  echo "Images : $n"
fi
