#!/usr/bin/env bash
# The beds and the music of places, from the downloads named in demo/sounds/CREDITS.md: tools/sounds/places.sh <folder with them>
# Beds are cut, looped with their tail faded into their head, and brought to -24 LUFS; music to -18. Needs ffmpeg.
set -euo pipefail
in=$1 to=$(cd "$(dirname "$0")/../../demo/sounds" && pwd); tmp=$(mktemp -d); trap 'rm -rf "$tmp"' EXIT
pack=$in/austral/AustralWaves_CC0_Ambience_Pack
gain() { ffmpeg -hide_banner -nostats -i "$1" -af ebur128 -f null - 2>&1 | awk -v to="$2" '/ I: /{v=$2} END{printf "%.2f", to-v}'; }
save() { ffmpeg -v error -y -i "$1" -af "volume=$(gain "$1" "$2")dB,alimiter=limit=0.89:level=false,aresample=44100" -map_metadata -1 -c:a libvorbis -q:a "$4" "$3"; }
bed() { # <from> <saved as> <start> <seconds> <fade> <channels> <filter>
  ffmpeg -v error -y -ss "$3" -t "$(($4 + $5))" -i "$1" -ac "$6" -af "$7" "$tmp/$2.wav"
  # The last seconds over the first ones
  ffmpeg -v error -y -i "$tmp/$2.wav" -filter_complex "[0]atrim=$4,asetpts=N/SR/TB[tail];[0]atrim=0:$4,asetpts=N/SR/TB[body];[tail]afade=t=out:d=$5:curve=qsin[t];[body]afade=t=in:d=$5:curve=qsin[b];[b][t]amix=inputs=2:duration=first:normalize=0" "$tmp/$2_loop.wav"
  save "$tmp/$2_loop.wav" -24 "$to/places/$2.ogg" 2
}
tune() { ffmpeg -v error -y -i "$1" -af "silenceremove=start_periods=1:start_threshold=-60dB" "$tmp/$2.wav"; save "$tmp/$2.wav" -18 "$to/music/$2.ogg" 3; }
mkdir -p "$to/places" "$to/music"
bed "$in/morning.ogg" morning 1 56 5 2 highpass=f=120 &
bed "$pack/08_Autumn_Forest_Morasko.mp3" woods 20 80 6 2 highpass=f=90 &
bed "$pack/09_Night_River_Crickets_Frogs.mp3" night 20 80 6 2 highpass=f=90 &
bed "$in/crickets.mp3" crickets 0 9 2 2 highpass=f=300 &
bed "$in/crowd.ogg" crowd 1 22 3 2 "lowpass=f=1800,highpass=f=120" &
bed "$in/dungeon.ogg" cave 2 84 6 2 anull &
bed "$pack/02_River_High_Flow.mp3" river 30 30 4 1 highpass=f=70 &
# Three seconds of fire, again and again a little faster or slower, so that it doesn't tick like a clock
args=() join="" n=0
for rate in 1 0.93 1.06 0.97 1.1 0.9 1.03 0.95 1.08; do args+=(-i "$in/fire.wav"); join+="[$n]aformat=channel_layouts=mono,aresample=44100,asetrate=44100*$rate,aresample=44100[f$n];"; n=$((n + 1)); done
for ((i = 1; i < n; i++)); do join+="[$([ $i = 1 ] && echo f0 || echo m$((i - 1)))][f$i]acrossfade=d=0.35:c1=qsin:c2=qsin[m$i];"; done
ffmpeg -v error -y "${args[@]}" -filter_complex "${join%;}" -map "[m$((n - 1))]" "$tmp/fires.wav"
bed "$tmp/fires.wav" fire 0.2 18 1 1 highpass=f=80 &
bed "$in/drips.flac" drips 0 17 2 1 highpass=f=200 &
for t in exploration:exploration harvest:harvest_season moon:rising_moon market:market_day inn:old_tower_inn bard:bards_tale victory:victory defeat:defeat; do tune "$in/${t%:*}.mp3" "${t#*:}" & done
wait
