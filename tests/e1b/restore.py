"""Restore and verify the phase B inputs; extract only after verifying their digest."""
import concurrent.futures
import hashlib
import json
import shutil
import sys
import urllib.request
import zipfile
from pathlib import Path

root = Path(__file__).resolve().parents[2]
workspace = Path(sys.argv[1]).resolve()
if workspace.is_relative_to(root):
    sys.exit("Use a workspace outside RadimHub")
manifest = root / "docs/evidence/image-engine-phase-b/source-kit-bundle-complete.json"
rows = json.loads(manifest.read_bytes())["sourceArchives"]
if len(rows) != 42 or len({r["name"] for r in rows}) != 42:
    sys.exit("Invalid phase B manifest")
if (workspace / "sources").exists():
    sys.exit("Use a fresh sources directory")
archives = workspace / "archives"
archives.mkdir(parents=True, exist_ok=True)

def restore(row):
    path = archives / row["name"]
    if not path.exists():
        with urllib.request.urlopen(row["ArchiveUrl"], timeout=180) as src, path.with_suffix(".part").open("wb") as dst:
            shutil.copyfileobj(src, dst)
        path.with_suffix(".part").rename(path)
    with path.open("rb") as f:
        digest = hashlib.file_digest(f, "sha256").hexdigest().upper()
    size = path.stat().st_size
    match = size == row["bytes"] and digest == row["sha256"]
    if match:
        with zipfile.ZipFile(path) as z:
            z.extractall(workspace / "sources")
    return dict(name=path.name, bytes=size, sha256=digest, matchesPhaseB=match)

with concurrent.futures.ThreadPoolExecutor(4) as pool:
    results = list(pool.map(restore, rows))
(workspace / "verified.json").write_text(json.dumps(results, indent=2) + "\n", encoding="utf-8")
sys.exit(0 if all(r["matchesPhaseB"] for r in results) else 1)
