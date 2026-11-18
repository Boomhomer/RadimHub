"""Verify the kit digest manifest in a fresh recipient directory, patch and relink."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys
import zipfile

w = Path(sys.argv[1]).resolve()
recipient = w / "r"
recipient.mkdir()
with zipfile.ZipFile(w / "source-relink.zip") as kit:
    manifest = json.loads(kit.read("sha256.json"))
    if set(kit.namelist()) != set(manifest) | {"sha256.json"}:
        sys.exit("Kit manifest mismatch")
    kit.extractall(recipient)
for name, expected in manifest.items():
    with (recipient / name).open("rb") as f:
        if hashlib.file_digest(f, "sha256").hexdigest() != expected:
            sys.exit("Damaged kit input: " + name)
base = recipient / "native/src/ImageMagick"
source = base / "Dependencies/heif/libheif/file.cc"
library = base / "Artifacts/lib/CORE_RL_heif_.lib"
dll = recipient / "native/src/Magick.Native/bin/ReleaseQ8/x64/Magick.Native-Q8-x64.dll"
def sha(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()
def inputs():
    return {p.name: sha(p) for p in sorted(library.parent.glob("*.lib"))}
before = inputs()
if dll.exists():
    sys.exit("Kit unexpectedly contains a pre-linked wrapper")
proof = dict(kitSha256=sha(w / "source-relink.zip"), verifiedFiles=len(manifest),
             sourceBefore=sha(source), baselineLibraries=before)
subprocess.run(["git", "-c", "core.autocrlf=false", "apply", str(recipient / "libheif-handler.patch")],
               cwd=base / "Dependencies/heif", check=True)
proof["sourceAfter"] = sha(source)
mapfile = recipient / "relink.map"
subprocess.run(["cmd", "/d", "/c", "relink.cmd"], cwd=recipient, check=True,
               env=dict(os.environ, _LINK_=f'/MAP:"{mapfile}"'))
after = inputs()
changed = [p for p in before if before[p] != after[p]]
if changed != [library.name] or before.keys() != after.keys():
    sys.exit(f"Unexpected changed libraries: {changed}")
proof.update(modifiedHeif=after[library.name], modifiedWrapper=sha(dll), changedLibraries=changed)
(w / "kit-replay.json").write_text(json.dumps(proof, indent=2) + "\n", encoding="utf-8")
