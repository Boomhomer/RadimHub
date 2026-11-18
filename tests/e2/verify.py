"""Verify the final on-disk manifest, NuGet asset provenance and RC smoke reports."""
import hashlib
import json
from pathlib import Path
import platform
import subprocess
import sys
import zipfile

work, packages = map(Path, sys.argv[1:])
app = (work / "app").resolve()
ev = Path(__file__).resolve().parents[2] / "docs/evidence/image-converter-e2"
def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest().upper()
manifest = json.loads((ev / "manifest.json").read_bytes())
if {r["path"] for r in manifest} != {f.relative_to(app).as_posix() for f in app.rglob("*") if f.is_file()}:
    raise ValueError("Final candidate file set changed")
for row in manifest:
    file = app / row["path"]
    if file.stat().st_size != row["bytes"] or digest(file) != row["sha256"]:
        raise ValueError(row["path"])
assets = {}
for package, names in {
    "magick.net-q8-x64": ["runtimes/win-x64/native/Magick.Native-Q8-x64.dll", "lib/net10.0/Magick.NET-Q8-x64.dll"],
    "magick.net.core": ["lib/net10.0/Magick.NET.Core.dll"]
}.items():
    archive = packages / package / "15.1.0" / (package + ".15.1.0.nupkg")
    with zipfile.ZipFile(archive) as z:
        for name in names:
            with z.open(name) as stream:
                h = hashlib.file_digest(stream, "sha256").hexdigest().upper()
            if h != digest(app / Path(name).name):
                raise ValueError(name)
            assets[name] = dict(nupkg=archive.name, packageSha256=digest(archive), assetSha256=h)
for label in ("integration", "restart"):
    result = json.loads((ev / (label + ".json")).read_bytes())
    if not result["passed"] or Path(result["executable"]) != app / "RadimHub.Shell.exe" or result["hash"] != digest(app / "Magick.Native-Q8-x64.dll"):
        raise ValueError(label)
record = dict(windows=platform.version(), architecture=platform.machine(), sdk=subprocess.check_output(["dotnet", "--version"], text=True).strip(),
              runtimes=subprocess.check_output(["dotnet", "--list-runtimes"], text=True).splitlines(),
              manifestSha256=digest(ev / "manifest.json"), verifiedFiles=len(manifest), assets=assets)
(ev / "verification.json").write_bytes((json.dumps(record, indent=2) + "\n").encode())
print("OK:", len(manifest), "files; managed and native NuGet assets; both launches")
