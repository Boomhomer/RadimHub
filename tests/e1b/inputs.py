"""Inventory binary content in the phase B archives and compiler inputs in generated projects."""
import collections
import json
import sys
import xml.etree.ElementTree as ET
import zipfile
from pathlib import Path

w = Path(sys.argv[1]).resolve()
base = w / "native/src/ImageMagick"
archives = {}
for path in sorted((w / "archives").glob("*.zip")):
    with zipfile.ZipFile(path) as z:
        entries = [n for n in z.namelist() if Path(n).suffix.lower() in {".dll", ".lib", ".obj", ".exe", ".a", ".so", ".o"}]
        if entries:
            archives[path.name] = entries
projects = {}
ns = {"v": "http://schemas.microsoft.com/developer/msbuild/2003"}
for proj in sorted((base / "ProjectFiles/x64").glob("CORE*/*.vcxproj")):
    tree = ET.parse(proj)
    inputs = collections.Counter()
    for tag in ("ClCompile", "CustomBuild", "MASM", "Object", "Library", "ResourceCompile"):
        for node in tree.findall(f".//v:{tag}[@Include]", ns):
            inputs[tag + ":" + Path(node.attrib["Include"]).suffix.lower()] += 1
    projects[proj.stem] = inputs
def git_diff(src):
    import subprocess
    return subprocess.check_output(["git", "-C", str(src), "diff", "--name-only", "HEAD"], text=True).splitlines()
changes = {p.name: git_diff(p) for p in (base / "Dependencies").iterdir() if (p / ".git").is_dir()}
out = dict(archiveMembersWithBinarySuffix=archives, generatedStaticProjects=projects, trackedDelegateFilesChangedByBuild={k:v for k,v in changes.items() if v},
           sourceArchiveCount=len(list((w / "archives").glob("*.zip"))))
(w / "inputs.json").write_text(json.dumps(out, indent=2) + "\n", encoding="utf-8")
