"""Collect compact evidence without copying build products or the distribution kit."""
import hashlib
import json
import re
import shutil
import sys
import zipfile
from pathlib import Path

w = Path(sys.argv[1]).resolve()
repo = Path(__file__).resolve().parents[2]
out = repo / "docs/evidence/image-converter-e1b"
q = w / "qualification-modified"
def sha(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest().upper()
def write(name, value):
    (out / name).write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")
for src, dest in [(w / "abi/comparison.json", "modified-abi.json"), (w / "kit-replay.json", "kit-replay.json"),
                  (q / "shell.json", "modified-shell.json")]:
    shutil.copyfile(src, out / dest)
files = [w / name for name in ("configure.log", "static.log", "wrapper.log", "publish.log", "package.log", "replay.log",
                                "r/heif.log", "r/relink.log", "r/relink.map")]
files.extend((w / "abi").glob("*"))
files.extend(p for p in q.rglob("*") if p.suffix in (".log", ".json"))
with zipfile.ZipFile(out / "logs.zip", "w", compression=zipfile.ZIP_DEFLATED, compresslevel=9) as z:
    for p in files:
        z.write(p, p.relative_to(w))
suites = {}
for p in sorted(q.glob("*.log")):
    if p.name == "RadimHub.Shell.log":
        continue
    log = p.read_text("utf-8-sig", errors="replace")
    suites[p.stem] = dict(passed=len(re.findall(r"(?m)^PASS:", log)), failures=re.findall(r"(?m)^FAIL:.*", log),
                          summary=[line for line in log.splitlines() if "RESULT:" in line][-1:])
write("suites.json", suites)
objects = {}
for label, base in (("baseline", w), ("modified", w / "r")):
    folder = base / "native/src"
    for p in (folder / "ImageMagick/Dependencies/heif/libheif/file.cc",
              folder / "ImageMagick/ProjectFiles/x64/CORE_heif/x64/Release/file.obj",
              folder / "ImageMagick/Artifacts/lib/CORE_RL_heif_.lib",
              folder / "Magick.Native/bin/ReleaseQ8/x64/Magick.Native-Q8-x64.dll"):
        objects[label + "/" + p.relative_to(folder).as_posix()] = sha(p)
write("native-lineage.json", objects)
maptext = (w / "r/relink.map").read_text("utf-8", errors="replace")
members = {}
for lib, obj in re.findall(r"\b(CORE_RL_\S+?_):([^\r\n]+?\.obj)\s*$", maptext, re.M):
    members.setdefault(lib, set()).add(obj)
write("link-members.json", {lib: sorted(objs) for lib, objs in sorted(members.items())})
for p in out.iterdir():
    if p.suffix != ".zip":
        normalized = p.read_text("utf-8-sig").rstrip() + "\n"
        p.write_bytes(normalized.encode("utf-8"))
write("artifact-hashes.json", {p.name: sha(p) for p in sorted(out.iterdir()) if p.name != "artifact-hashes.json"})
