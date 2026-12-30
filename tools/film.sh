#!/bin/bash
# Films a test scene and cuts the clip: tools/film.sh <scene> <film> <out folder> [more scene arguments]
# Makes <film>.mp4 (all eight views), <film>-front.mp4 and so on (one view each) and the scene's stills.
# The scene uses AngleRig and prints "FILM <first frame> <last frame>". Needs ffmpeg, and xvfb-run where there is no screen.
# GODOT = the Godot binary, SIZE = the whole grid, FPS = frames a second.
set -euo pipefail
scene=$1 film=$2 out=$(mkdir -p "$3" && cd "$3" && pwd); shift 3
cd "$(dirname "$0")/.."
size=${SIZE:-1920x1080} fps=${FPS:-60} raw=$(mktemp -d); trap 'rm -rf "$raw"' EXIT
# Movies come out at the project's window size, so film from a folder of links to the project that sets its own.
mkdir "$raw/project"; find "$PWD" -mindepth 1 -maxdepth 1 ! -name .git ! -name override.cfg -exec ln -s -t "$raw/project" {} +
printf '[display]\nwindow/size/viewport_width=%s\nwindow/size/viewport_height=%s\n' "${size%x*}" "${size#*x}" >"$raw/project/override.cfg"
run=(); if [ -z "${DISPLAY:-}" ]; then run=(xvfb-run -a -s "-screen 0 ${size}x24"); fi
icd=/usr/share/vulkan/icd.d/lvp_icd.json; if [ -z "${DISPLAY:-}" ] && [ -f $icd ]; then export VK_ICD_FILENAMES=$icd; fi
"${run[@]}" "${GODOT:-godot}" --path "$raw/project" --rendering-driver vulkan --audio-driver Dummy --fixed-fps "$fps" \
  --write-movie "$raw/raw.avi" "res://tests/$scene.tscn" -- "film=$film" "out=$out" "$@" >"$out/$film.log" 2>&1 || { tail -20 "$out/$film.log"; exit 1; }
read -r _ from to < <(grep '^FILM ' "$out/$film.log") || { echo "The scene printed no FILM line, see $out/$film.log"; exit 1; }
enc=(-c:v libx264 -preset fast -crf 19 -pix_fmt yuv420p -movflags +faststart)
cut="trim=start_frame=$((from + 2)):end_frame=$to,setpts=PTS-STARTPTS"
ffmpeg -v error -y -i "$raw/raw.avi" -vf "$cut" -an "${enc[@]}" "$out/$film.mp4"
views=(front front-34-right right back-34-right back back-34-left left front-34-left)
args=(); for i in "${!views[@]}"; do
  args+=(-vf "crop=iw/4:ih/2:$((i % 4))*iw/4:$((i / 4))*ih/2" "${enc[@]}" "$out/$film-${views[$i]}.mp4"); done
ffmpeg -v error -y -i "$out/$film.mp4" "${args[@]}"
echo "$out/$film.mp4 ($((to - from)) frames)"
