"""Package source trees, generated build configuration and uncombined static libs."""
import hashlib
import json
import os
import sys
import zipfile
from pathlib import Path

w = Path(sys.argv[1]).resolve()
repo = Path(__file__).resolve().parents[2]
native = w / "native"
base = native / "src/ImageMagick"
kit = w / "source-relink.zip"
inputs = {}

def add_tree(source, target, ignored=lambda p: False):
    for directory, dirs, files in os.walk(source):
        current = Path(directory)
        dirs[:] = [d for d in dirs if d != ".git" and not ignored(current / d)]
        for name in files:
            path = current / name
            if not ignored(path):
                inputs[str(target / path.relative_to(source)).replace("\\", "/")] = path

def generated(path):
    rel = path.relative_to(native).as_posix()
    if rel.startswith(("src/Magick.Native/bin", "src/Magick.Native/lib/")) or rel == "src/Magick.Native/lib":
        return True
    if rel.startswith("src/ImageMagick/ProjectFiles/") and path.name == "x64" and path.parent.parent.name == "x64":
        return True
    if rel.startswith("src/ImageMagick/Artifacts/") and path.suffix.lower() in (".dll", ".exe", ".obj", ".pdb", ".ilk", ".exp"):
        return True
    return False

add_tree(native, Path("native"), generated)
add_tree(w / "archives", Path("archives"))
add_tree(w / "publish/RadimHub.Shell/ThirdPartyNotices", Path("ThirdPartyNotices"))
for file in ("libheif-handler.patch", "relink.cmd", "build.cmd", "kit-instructions.md"):
    inputs[file] = Path(__file__).parent / file
inputs["phase-b-manifest.json"] = repo / "docs/evidence/image-engine-phase-b/source-kit-bundle-complete.json"
hashes = {}
with zipfile.ZipFile(kit, "x", compression=zipfile.ZIP_DEFLATED, compresslevel=1) as z:
    for name, file in sorted(inputs.items()):
        z.write(file, name)
        with file.open("rb") as f:
            hashes[name] = hashlib.file_digest(f, "sha256").hexdigest()
    z.writestr("sha256.json", json.dumps(hashes, indent=2))
with kit.open("rb") as f:
    print(kit.name, kit.stat().st_size, hashlib.file_digest(f, "sha256").hexdigest(), len(hashes))
