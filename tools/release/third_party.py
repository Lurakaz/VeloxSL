"""third_party.py <out.txt>: what else is in the programs, and under which licenses. The packages have to say so."""
import collections
import json
import pathlib
import re
import subprocess
import sys

root = pathlib.Path(__file__).resolve().parents[2]
meta = json.loads(subprocess.run(["cargo", "metadata", "--format-version", "1", "--locked"], cwd=root, capture_output=True, check=True, text=True).stdout)
packages = {(p["name"], p["version"]): p for p in meta["packages"]}
used = set()
for target in ("x86_64-unknown-linux-gnu", "x86_64-pc-windows-gnu"):
    for program in ("sl-server", "sl-overseer"):
        lines = subprocess.run(["cargo", "tree", "--locked", "-p", program, "-e", "normal", "--target", target, "--prefix", "none", "--format", "{p}"],
                               cwd=root, capture_output=True, check=True, text=True).stdout.splitlines()
        for line in lines:
            if m := re.match(r"(\S+) v(\S+)", line):
                used.add((m[1], m[2]))
own = {(p["name"], p["version"]) for p in meta["packages"] if p["source"] is None and "vendor" not in p["manifest_path"]}
texts = collections.defaultdict(list)
listed, without = [], []
for key in sorted(used - own):
    p = packages[key]
    listed.append(f"{p['name']} {p['version']}: {p['license'] or 'see its files'}  {p['repository'] or ''}".rstrip())
    folder = pathlib.Path(p["manifest_path"]).parent
    # Some contain a library in C, with a license of its own further down.
    files = sorted(f for f in folder.rglob("*") if f.is_file() and re.match(r"(LICEN[SC]E|COPYING|COPYRIGHT|NOTICE|UNLICENSE)", f.name, re.I)
                   and f.suffix.lower() not in (".rs", ".py", ".sh", ".h", ".cpp"))
    if not files:
        without.append(p["name"])
    for f in files:
        texts[re.sub(r"\s+", " ", f.read_text("utf-8", "replace")).strip()].append((f"{p['name']} {p['version']}", f))
# The libraries of the C++ that go into the package from outside.
out = ["VeloxSL contains the following software of others. rust-sl itself, which it is built on, is under the license in LICENSE.", "",
       "PhysX 4.1.1, Copyright (c) 2019 NVIDIA Corporation, is in vendor/physx-sys, under the BSD license below.",
       "Mono.Cecil, Copyright (c) Jb Evain and Novell, is in vendor/cecil, under the MIT license below. The server uses it for plugins made for LabAPI.",
       "The programs for Windows also contain the runtime libraries of GCC and MinGW-w64, whose license allows that in any program.", "", *listed, ""]
if without:
    out += [f"No license file of their own: {', '.join(without)}. The licenses named above apply, whose texts are below.", ""]
for users in texts.values():
    out += ["=" * 100, "Of " + ", ".join(sorted({u for u, _ in users})), "", users[0][1].read_text("utf-8", "replace").strip(), ""]
for name, file in (("PhysX", root / "vendor/physx-sys/LICENSE-BSD"), ("Mono.Cecil", root / "vendor/cecil/LICENSE.txt")):
    if not any(f == file for users in texts.values() for _, f in users):
        out += ["=" * 100, f"Of {name}", "", file.read_text("utf-8", "replace").strip(), ""]
pathlib.Path(sys.argv[1]).write_text("\n".join(out), "utf-8")
print(len(listed), "packages,", len(texts), "texts,", len("\n".join(out)) // 1024, "KB; without a file:", without)
