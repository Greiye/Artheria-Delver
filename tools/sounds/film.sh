#!/bin/bash
# A clip with sound of tests/places_film.tscn: tools/sounds/film.sh <out.mp4>. Needs ffmpeg, and xvfb-run where there is no screen.
set -euo pipefail
out=$(realpath "$1"); cd "$(dirname "$0")/../.."
raw=$(mktemp -d); trap 'rm -rf "$raw"' EXIT
mkdir "$raw/project"; find "$PWD" -mindepth 1 -maxdepth 1 ! -name .git ! -name override.cfg -exec ln -s -t "$raw/project" {} +
printf '[display]\nwindow/size/viewport_width=854\nwindow/size/viewport_height=480\n' >"$raw/project/override.cfg"
run=(); if [ -z "${DISPLAY:-}" ]; then run=(xvfb-run -a -s "-screen 0 854x480x24"); export VK_ICD_FILENAMES=/usr/share/vulkan/icd.d/lvp_icd.json; fi
XDG_DATA_HOME=$raw/data "${run[@]}" "${GODOT:-godot}" --path "$raw/project" --rendering-driver vulkan --audio-driver Dummy --fixed-fps 15 --write-movie "$raw/raw.avi" res://tests/places_film.tscn >"$out.log" 2>&1 || { tail -20 "$out.log"; exit 1; }
from=$(grep -m1 '^FILM' "$out.log" | cut -d' ' -f2)
ffmpeg -v error -y -ss "$(awk "BEGIN{print $from/15}")" -i "$raw/raw.avi" -c:v libx264 -crf 27 -pix_fmt yuv420p -c:a aac -b:a 128k -movflags +faststart "$out"
