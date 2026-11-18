"""Execute published Windows programs, overwriting the vendor DLL only in a private publish tree."""
import hashlib
import json
import os
from pathlib import Path
import subprocess
import sys

w = Path(sys.argv[1]).resolve()
dll = Path(sys.argv[2]).resolve()
label = sys.argv[3]
if label not in ("vendor", "baseline", "modified"):
    raise ValueError(label)
marker = label == "modified"
root = Path(__file__).resolve().parents[2]
pub = w / "publish"
results = w / ("qualification-" + label)
results.mkdir()
env = dict(os.environ, TEMP=str(w / "temp"), TMP=str(w / "temp"))
native = dll.read_bytes()
digest = hashlib.sha256(native).hexdigest().upper()
vendor = "D0A95D90AED4B7A0012C15363012639DB7F5F3099412027890E2C4305FAF63AA"
if (digest == vendor) != (label == "vendor"):
    sys.exit("Unexpected vendor hash")
suites = [("RadimHub.Shell", [])]
if marker:
    suites += [("RadimHub.ImageProcessing.Tests", []), ("RadimHub.ImageBatch.Tests", [])]
    suites += [("RadimHub.ImageBatch.Tests", [arg]) for arg in ("--d2", "--d2d", "--csv-safety", "--e1-symlinks")]
    suites += [("RadimHub.Tests", [arg]) for arg in ("--image-batch-ui", "--image-batch-retry", "--image-redesign")]
failed = []
for project, args in suites:
    folder = pub / project
    dest = folder / "Magick.Native-Q8-x64.dll"
    if not dest.is_file():
        sys.exit(f"Missing expected publish input: {dest}")
    dest.write_bytes(native)
    runenv = dict(env)
    runenv["DOTNET_STARTUP_HOOKS"] = str(root / "tests/e1b/ShellProbe/bin/Release/net10.0-windows/ShellProbe.dll")
    name = project + "".join(args)
    if project == "RadimHub.Shell":
        runenv.update(E1B_REPORT=str(results / "shell.json"), E1B_MARKED=str(int(marker)), E1B_SHA256=digest)
    else:
        runenv["E1B_MODULE_LOG"] = str(results / (name + ".modules"))
    with (results / (name + ".log")).open("wb") as log:
        run = subprocess.run([folder / (project + ".exe"), *args], stdout=log, stderr=subprocess.STDOUT,
                             env=runenv, cwd=results, timeout=900)
    print(name, run.returncode, flush=True)
    if run.returncode:
        failed.append(name)
        continue
    if project == "RadimHub.Shell" and not json.loads((results / "shell.json").read_bytes())["valid"]:
        sys.exit(1)
    if project != "RadimHub.Shell":
        reports = list(results.glob(name + ".modules.*.json"))
        modules = [m for path in reports for m in json.loads(path.read_bytes())]
        if not reports or (not modules and args != ["--csv-safety"]) or any(
                Path(m["path"]).resolve() != dest or m["sha256"] != digest for m in modules):
            failed.append(name + " (loaded module)")

if failed:
    sys.exit("Failed suites: " + ", ".join(failed))
