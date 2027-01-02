# Adds the callbacks Godot 4.8 introduced to the list of functions the web runtime may call: stubs.py <modules/mono>
import re, sys
root = sys.argv[1]
real = open(f"{root}/glue/GodotSharp/GodotSharp/Core/Bridge/ManagedCallbacks.cs", encoding="utf-8-sig").read()
path = f"{root}/runtime/GetRuntimePack/ManagedCallbacks.cs"
stubs = open(path, encoding="utf-8-sig").read()
fields = re.findall(r"public delegate\* unmanaged<(.*?)>\s+(\w+?)_(\w+);", real, re.S)
def split(s):
    out, depth, cur = [], 0, ""
    for c in s:
        if c == "," and not depth: out.append(cur.strip()); cur = ""; continue
        depth += (c == "<") - (c == ">"); cur += c
    return out + [cur.strip()]
made = []
for types, cls, name in fields:
    if re.search(rf"\b{name}\(", stubs): continue
    *args, ret = split(re.sub(r"\s+", " ", types))
    args = ["void*" if a.startswith("delegate*") or a.endswith("TrampolineDelegate") else a for a in args]
    sig = ", ".join(f"{a} a{i}" for i, a in enumerate(args))
    body = "{ }" if ret == "void" else "{ throw null!; }"
    block = re.search(rf"class {cls}\b[^{{]*\{{", stubs)
    stub = f"\n        [UnmanagedCallersOnly]\n        internal static unsafe {ret} {name}({sig}) {body}\n"
    stubs = stubs[:block.end()] + stub + stubs[block.end():]
    made.append(f"{cls}.{name}")
open(path, "w", encoding="utf-8").write(stubs)
print(len(fields), "callbacks, added:", *made)
