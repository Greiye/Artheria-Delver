#!/bin/bash
# Builds the browser version of the game for itch.io: tools/web/build.sh <out.zip>
# Linux, about an hour from nothing and 20 minutes after that. Needs git, python3, unzip, the .NET 10 SDK, and 30 GB in $DELVER_WEB_WORK.
# Godot has no C# web export of its own: this uses the community build github.com/ComplexRobot/godot-dotnet-web-export.
# LEVEL=tutorial starts the page in that level, for a test. AOT=0 skips compiling the C# ahead of time: quick, but far too slow to play.
set -euo pipefail
here=$(cd "$(dirname "$0")" && pwd); repo=$(cd "$here/../.." && pwd); out=$(realpath -m "${1:?the zip to write}")
W=${DELVER_WEB_WORK:-$HOME/.cache/delver-web}; mkdir -p "$W"; cd "$W"
ver=4.8-stable; engine_commit=513fb48; emsdk=6.0.5
get() { [ -d "$3" ] || { curl -fL --retry 3 -o "$3.zip" "$1"; echo "$2  $3.zip" | sha256sum -c; unzip -q "$3.zip" -d "$3"; rm "$3.zip"; }; }

echo "1/6 tools"
get "https://github.com/godotengine/godot/releases/download/$ver/Godot_v${ver}_mono_linux_x86_64.zip" f470bda737ca82c46049b8a94886f56242652b3d65e3dae40606a34a53d60324 official
get "https://github.com/ComplexRobot/godot-dotnet-web-export/releases/download/4.8-stable/Godot_v${ver}_mono_web_export_win64.zip" a79059c5a4ed996373c6127d68d44c244c9de5499c8e238c7184e53383a03e85 community
# The official editor for Linux with the C# half of the community one
[ -d editor ] || { mkdir editor; cp official/*/Godot_v${ver}_mono_linux.x86_64 editor/godot; cp -r "$(find community -type d -name GodotSharp | head -1)" editor/; }
t=${XDG_DATA_HOME:-$HOME/.local/share}/godot/export_templates/4.8.stable.mono; mkdir -p "$t"; for z in web_release web_debug; do [ -f "$t/$z.zip" ] || cp community/*/$z.zip "$t/"; done
[ -d emsdk ] || { git clone -q --depth 1 https://github.com/emscripten-core/emsdk; emsdk/emsdk install $emsdk; emsdk/emsdk activate $emsdk; }
python3 -c 'import SCons, zstandard' 2>/dev/null || pip install -q scons zstandard
dotnet workload list | grep -q wasm-tools-net9 || dotnet workload install wasm-tools-net9 wasm-tools

echo "2/6 engine source, with the fixes in godot-4.8-web.patch"
if [ ! -f engine/.patched ]; then
  rm -rf engine; git clone -q --filter=blob:none -b 4.8 https://github.com/ComplexRobot/godot engine; git -C engine checkout -q $engine_commit
  git -C engine apply "$here/godot-4.8-web.patch"
  python3 "$here/stubs.py" engine/modules/mono
  p=engine/modules/mono/SdkPackageVersions.props
  [ -f $p ] || echo '<Project><PropertyGroup><PackageVersion_GodotSharp>4.8.0</PackageVersion_GodotSharp><PackageVersion_Godot_NET_Sdk>4.8.0</PackageVersion_Godot_NET_Sdk><PackageVersion_Godot_SourceGenerators>4.8.0</PackageVersion_Godot_SourceGenerators></PropertyGroup></Project>' > $p
  touch engine/.patched
fi

echo "3/6 GodotSharp for .NET 9"
export DELVER_WEB_TOOLS=$W/tools
if [ ! -f tools/nuget.config ]; then
  rm -rf sharp; cp -r engine/modules/mono sharp
  official/*/Godot_v${ver}_mono_linux.x86_64 --headless --generate-mono-glue sharp/glue
  (cd sharp && NUGET_PACKAGES=$W/nuget-build dotnet build glue/GodotSharp/GodotSharpEditor/GodotSharpEditor.csproj -c Release -v q --nologo)
  mkdir -p tools/nuget; cp editor/GodotSharp/Tools/nupkgs/Godot.{NET.Sdk,SourceGenerators}.4.8.0.nupkg sharp/glue/GodotSharp/*/bin/Release/*.nupkg tools/nuget/
  cat > tools/nuget.config <<X
<configuration><packageSources><clear/><add key="local" value="$W/tools/nuget"/><add key="nuget" value="https://api.nuget.org/v3/index.json"/></packageSources>
<packageSourceMapping><packageSource key="local"><package pattern="Godot*"/></packageSource><packageSource key="nuget"><package pattern="*"/></packageSource></packageSourceMapping></configuration>
X
fi

echo "4/6 game"
# A copy, because a web build rewrites .godot and the .csproj
mkdir -p game page; find game -mindepth 1 -maxdepth 1 ! -name .godot -exec rm -rf {} +
tar c -C "$repo" --exclude=.git --exclude=build --exclude=progress --exclude=.godot --exclude=bin --exclude=obj . | tar x -C game
echo "gitdir: $(git -C "$repo" rev-parse --absolute-git-dir)" > game/.git     # the menu's version label
export DELVER_WEB_AOT=${AOT:-1}
editor/godot --headless --path game --import > import.log 2>&1 || true
editor/godot --headless --path game --export-pack Web "$W/page/index.pck" > export.log 2>&1 || { tail -20 export.log; exit 1; }
if grep -E "ERROR.*(xport|uild)" export.log; then exit 1; fi

echo "5/6 engine, with the game's compiled C# in it"
aot=()
if [ "$DELVER_WEB_AOT" = 1 ]; then
  o=game/.godot/mono/temp/obj/ExportRelease/browser-wasm/wasm/for-publish
  rm -rf aot; mkdir aot; cp $o/*.dll.o $o/*.c $o/*.h aot/; aot=("mono_wasm_aot_dir=$W/aot")
fi
set +eu; source emsdk/emsdk_env.sh > /dev/null 2>&1; set -eu
(cd engine && scons platform=web target=template_release module_mono_enabled=yes optimize=speed lto=none ccflags=-DNDEBUG linkflags=-sMALLOC=mimalloc -j"$(nproc)" "${aot[@]}") > engine.log 2>&1 || { tail -20 engine.log; exit 1; }
rm -rf template; mkdir template; unzip -q engine/bin/*.mono.zip -d template

echo "6/6 page"
ARGS=$([ -n "${LEVEL:-}" ] && echo "[\"--\",\"--module=$LEVEL\"]" || echo '[]') python3 "$here/page.py" template page "Artheria: Project Delver"
mkdir -p page/licenses; cp engine/LICENSE.txt page/licenses/GODOT_LICENSE.txt; cp engine/COPYRIGHT.txt page/licenses/GODOT_COPYRIGHT.txt
(cd "$repo" && git ls-files | grep -E '(CREDITS|THIRD_PARTY)[^/]*\.md$' | while read -r f; do cp "$f" "$W/page/licenses/$(echo "$f" | tr / _)"; done)
rm -f "$out"; (cd page && python3 -m zipfile -c "$out" ./*)
ls -la page "$out"
