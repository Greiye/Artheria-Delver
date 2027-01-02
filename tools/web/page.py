# Puts the community template's files and the page beside index.pck: page.py <template folder> <out folder> <title>
import json, os, shutil, sys
tpl, out, title = sys.argv[1:4]
for a in ("godot.js", "godot.wasm", "godot.audio.worklet.js", "godot.audio.position.worklet.js"):
    shutil.copy(os.path.join(tpl, a), os.path.join(out, a.replace("godot", "index", 1)))
shutil.copy(os.path.join(os.path.dirname(os.path.abspath(__file__)), "isolate.js"), out)
size = {n: os.path.getsize(os.path.join(out, n)) for n in ("index.pck", "index.wasm")}
config = dict(args=json.loads(os.environ.get("ARGS","[]")), canvasResizePolicy=2, emscriptenPoolSize=int(os.environ.get("POOL","24")), ensureCrossOriginIsolationHeaders=False, executable="index",
              experimentalVK=False, fileSizes=size, focusCanvas=True, gdextensionLibs=[], godotPoolSize=4)
# Ducking (Ctrl) while walking (W) is the browser's own "close this tab": ask first, and in full screen give the keys to the game where it can be done
head = """<script src="isolate.js"></script>
<script>addEventListener("beforeunload", e => e.preventDefault());
document.addEventListener("fullscreenchange", () => document.fullscreenElement && navigator.keyboard?.lock?.().catch(() => {}));</script>"""
page = open(os.path.join(tpl, "godot.html"), encoding="utf-8").read()
page = page.replace('<img id="status-splash" class="$GODOT_SPLASH_CLASSES" src="$GODOT_SPLASH" alt="">', "")
for k, v in {"$GODOT_PROJECT_NAME": title, "$GODOT_SPLASH_COLOR": "#14161a", "$GODOT_HEAD_INCLUDE": head, "$GODOT_URL": "index.js",
             "$GODOT_CONFIG": json.dumps(config), "$GODOT_THREADS_ENABLED": "true"}.items():
    page = page.replace(k, v)
open(os.path.join(out, "index.html"), "w", encoding="utf-8").write(page)
