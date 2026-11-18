"""Inspect the archived COFF libraries themselves with MSVC's librarian."""
import hashlib
import json
from pathlib import Path, PureWindowsPath
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET
import zipfile

kit, librarian = map(Path, sys.argv[1:])
evidence = Path(__file__).resolve().parents[2] / "docs/evidence/image-converter-e2"
audit = json.loads((evidence / "kit.json").read_bytes())
with kit.open("rb") as f:
    if hashlib.file_digest(f, "sha256").hexdigest().upper() != audit["sha256"]:
        raise ValueError("Different kit")
components = "heif de265 lqr glib fribidi gdk-pixbuf pango rsvg croco cairo raw".split()
results = {}
with zipfile.ZipFile(kit) as z, tempfile.TemporaryDirectory(dir=kit.parent) as tmp:
    for component in components:
        root = "native/src/ImageMagick/"
        lib = "CORE_RL_" + component + "_.lib"
        path = Path(tmp) / lib
        path.write_bytes(z.read(root + "Artifacts/lib/" + lib))
        project = "CORE_" + component
        tree = ET.fromstring(z.read(root + "ProjectFiles/x64/" + project + "/" + project + ".vcxproj"))
        src = [PureWindowsPath(n.attrib["Include"]).stem.lower() for n in tree.findall(".//{*}ClCompile[@Include]")]
        src.extend(PureWindowsPath(n.text.replace("$(IntDir)", "")).stem.lower()
                   for n in tree.findall(".//{*}ClCompile/{*}ObjectFileName") if n.text)
        members = subprocess.check_output([librarian, "/nologo", "/list", path], text=True).splitlines()
        objects = [PureWindowsPath(n) for n in members if n.lower().endswith(".obj")]
        if not objects:
            raise ValueError("No COFF objects in " + lib)
        results[component] = dict(library=lib, members=members, objectCount=len(objects),
                                  unmatchedObjectBasenames=sorted({p.stem.lower() for p in objects} - set(src)))
        path.unlink()
(evidence / "lgpl-libraries.json").write_bytes((json.dumps(results, indent=2) + "\n").encode())
print({k:(v["objectCount"],v["unmatchedObjectBasenames"]) for k,v in results.items()})
