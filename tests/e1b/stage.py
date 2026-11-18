"""Prepare the native Windows source layout for the pinned ReleaseQ8 wrapper."""
import concurrent.futures
import hashlib
import re
import shutil
import subprocess
import sys
import urllib.request
from pathlib import Path

w = Path(sys.argv[1]).resolve()
s = w / "sources"
native = w / "native"
base = native / "src/ImageMagick"
if native.exists():
    sys.exit("Requires a fresh native directory")
shutil.copytree(next(s.glob("Magick.Native-*")), native)
pins = (next(s.glob("Dependencies-*")) / "clone-dependencies.sh").read_text()
dependencies = re.findall(r"clone '([^']+)' '([a-f0-9]{40})'", pins.split("clone_optional_dependencies()")[0])
dependencies.append(("fontconfig", "943048d94dfa3d7d4a213f36f9ef7af988397cd4"))
inputs = [(name, commit, base / ("NonWindowsDependencies" if name == "fontconfig" else "Dependencies") / name) for name, commit in dependencies]
inputs.append(("ImageMagick", (base / "ImageMagick.commit").read_text().strip(), base / "ImageMagick"))

def checkout(item):
    name, commit, dest = item
    dest.mkdir(parents=True)
    def git(*args):
        return subprocess.check_output(["git", *args], cwd=dest, text=True).strip()
    git("init", "-q")
    git("remote", "add", "origin", f"https://github.com/ImageMagick/{name}.git")
    git("fetch", "--quiet", "--depth=1", "origin", commit)
    git("-c", "core.autocrlf=false", "checkout", "--quiet", "--detach", "FETCH_HEAD")
    if git("rev-parse", "HEAD") != commit:
        raise RuntimeError(name)
    print(name, commit, flush=True)

with concurrent.futures.ThreadPoolExecutor(5) as pool:
    list(pool.map(checkout, inputs))
cfg = base / "Configure"
shutil.copytree(next(s.glob("Configure-*")), cfg)
exe = cfg / "Configure.Release.x64.exe"
url = "https://github.com/ImageMagick/Configure/releases/download/2026.10.31.1239/" + exe.name
urllib.request.urlretrieve(url, exe)
if hashlib.sha256(exe.read_bytes()).hexdigest() != "30efdd7e625579bd86b6faa000417839f63590017a9a44c4a8e679a1883d0e1e":
    sys.exit("Configure executable checksum mismatch")
