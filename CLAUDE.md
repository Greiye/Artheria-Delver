# CLAUDE.md

## Token rules
- Missing goal, file, error or done condition: ask once, max 3 questions, before starting
- Reuse first: this repo > my other repos > online. Max 3 searches; skip for edits under ~20 lines
- From scratch only if nothing fits; say why in one line
- Multi-file work: plan of 5 lines or fewer, then wait for OK
- Search within files; read only needed ranges
- Output diffs/edits only; no full-file reprints, no recap
- Run only tests covering the change
- Stop after 2 failed fixes; report findings
- No subagents unless asked

## Before and after
- Every change you can see gets the same view (or the same moves, as a clip) before and after, in `progress/` and in the pull request
- Moves are the cases in `tests/AngleFilm.cs`; add one there for a new move
- Only real captures: never edit, redo or restage an old one. If nothing can be captured, say so in the pull request

```bash
CLIP=1 tools/progress.sh origin/main jump 'dotnet build -v q --nologo; godot --headless --import . >/dev/null 2>&1 || true; SIZE=1280x720 tools/film.sh angle_film jump "${OUT%/*}/film" && cp "${OUT%/*}/film/jump.mp4" "$OUT"'
```
