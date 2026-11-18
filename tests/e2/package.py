"""Assemble the local FDD candidate and verify its source companion; run from repository root."""
import hashlib
import io
import json
import re
import shutil
import sys
import zipfile
from pathlib import Path

repo = Path(__file__).resolve().parents[2]
work, kit, runtime_notices = [Path(arg).resolve() for arg in sys.argv[1:]]
app = work / "app"
historical = repo / "docs/evidence"
ev = work / "evidence"
ev.mkdir(exist_ok=True, parents=True)
old = historical / "image-converter-e1b"
notices = app / "ThirdPartyNotices"
base = "native/src/ImageMagick/"
vendor = "D0A95D90AED4B7A0012C15363012639DB7F5F3099412027890E2C4305FAF63AA"
def sha(file):
    with file.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest().upper()
def read(path):
    return json.loads(path.read_bytes())
def save(path, value):
    path.write_bytes((json.dumps(value, ensure_ascii=False, indent=2) + "\n").encode("utf-8"))
def require(test, msg):
    if not test:
        raise ValueError(msg)

replay = read(old / "kit-replay.json")
kit_hash = sha(kit)
require(kit_hash.lower() == replay["kitSha256"], "Wrong source kit")
require(sha(app / "Magick.Native-Q8-x64.dll") == vendor, "Wrong native DLL")
deps = read(app / "RadimHub.Shell.deps.json")
require("Magick.NET-Q8-x64/15.1.0" in deps["libraries"] and "ImageConverter.Module/0.1.0" in deps["libraries"], "Unexpected product versions")
mapping = read(old / "link-members.json")
pins = read(historical / "image-engine-phase-b/source-kit-bundle-complete.json")["sourceArchives"]
sourcepins = read(notices / "source-inventory.json")["sources"]
register = []
licenses = {
    "ImageMagick": "ImageMagick License", "aom": "BSD-2-Clause + AOM Patent License",
    "brotli": "MIT", "bzip2": "bzip2 license", "cairo": "LGPL-2.1 or MPL-1.1 (open choice)",
    "croco": "Library GPL 2-or-later", "de265": "LGPL-3.0-or-later", "exr": "BSD-3-Clause",
    "ffi": "MIT", "fontconfig": "MIT-style", "freetype": "FreeType Project License (FTL option)",
    "fribidi": "LGPL-2.1-or-later", "gdk-pixbuf": "Library GPL 2-or-later headers; LGPL 2.1 COPYING",
    "glib": "LGPL-2.1-or-later", "harfbuzz": "Old MIT; per-file notices", "heif": "LGPL-3.0-or-later",
    "highway": "Apache-2.0 or BSD-3-Clause; per-file exceptions", "imath": "BSD-3-Clause",
    "jpeg-turbo": "IJG and BSD; per-file notices", "jpeg-xl": "BSD-3-Clause and bundled notices",
    "lcms": "MIT", "lqr": "LGPL-3.0", "lzma": "0BSD (liblzma)", "openh264": "BSD-2-Clause",
    "openjpeg": "BSD-2-Clause", "openjph": "BSD-2-Clause", "pango": "Library GPL 2-or-later",
    "pixman": "MIT-style; per-file notices", "png": "PNG Reference Library License",
    "raqm": "MIT", "raw": "LGPL-2.1 or CDDL-1.0 (open choice)", "rsvg": "Library GPL 2-or-later",
    "tiff": "LibTIFF License", "webp": "BSD-3-Clause and patent grant", "xml": "MIT-style",
    "zip": "BSD-3-Clause", "zlib": "zlib", "zstd": "BSD option",
}
notice = (notices / "Magick.NET-15.1.0.txt").read_text("utf-8-sig")
headers = list(re.finditer(r"(?m)^\[.*?https://github\.com/ImageMagick/([^/]+)/tree/([a-f0-9]{40}).*?\]\s*$", notice))
require(len(headers) == 38, "Vendor notice component count")
with zipfile.ZipFile(kit) as z:
    hashes = json.loads(z.read("sha256.json"))
    require(set(z.namelist()) == set(hashes) | {"sha256.json"} and len(hashes) == replay["verifiedFiles"], "Kit entries")
    for name, expected in hashes.items():
        with z.open(name) as f:
            require(hashlib.file_digest(f, "sha256").hexdigest() == expected, name)
    libs = replay["baselineLibraries"]
    for name, expected in libs.items():
        require(hashes[base + "Artifacts/lib/" + name] == expected, name)
    for name in mapping:
        require(name + ".lib" in libs, name)
    for row in pins:
        require(hashes["archives/" + row["name"]] == row["sha256"].lower(), row["name"])
    for name in ("libheif-handler.patch", "relink.cmd", "build.cmd", "native/Magick.Native.sln"):
        require(name in hashes, name)
    for extra in read(old / "extra-sources.json"):
        require(any(n.startswith(base + "Dependencies/" + extra["name"] + "/.ImageMagick/") for n in hashes), extra["name"])
    for i, h in enumerate(headers):
        name, pin = h.groups()
        source = next(s for s in sourcepins if s["Repository"] == name and s["Commit"] == pin)
        archive = "archives/" + source["Owner"] + "-" + name + "-" + pin + ".zip"
        section = notice[h.start():headers[i+1].start() if i+1 < len(headers) else None]
        directory = notices / "components" / name
        directory.mkdir(exist_ok=True, parents=True)
        (directory / "Vendor-Notice.txt").write_bytes(section.encode("utf-8"))
        with zipfile.ZipFile(io.BytesIO(z.read(archive))) as src:
            for member in src.namelist():
                bits = member.split("/")
                if len(bits) == 2 and re.fullmatch(r"(?:LICEN[CS]E|COPYING|COPYRIGHT|AUTHORS|NOTICE|PATENTS)(?:[._-].*)?|README\.ijg", bits[1], re.I):
                    (directory / bits[1]).write_bytes(src.read(member))
        projects = {"ImageMagick": ["MagickCore", "MagickWand", "coders"], "jpeg-turbo": ["jpeg-turbo", "jpeg-turbo-12", "jpeg-turbo-16"], "fontconfig": []}.get(name, [name])
        for project in projects:
            require("CORE_RL_" + project + "_" in mapping, project)
        register.append(dict(component=name, upstream=h.group().strip(), source=archive, linkedProjects=projects,
                             licenseFamily=licenses[name]))
    require({f"CORE_RL_{p}_" for row in register for p in row["linkedProjects"]} == set(mapping), "Unaccounted link project")
    (notices / "RELINK.md").write_bytes(z.read("kit-instructions.md"))
with zipfile.ZipFile(historical / "image-converter-e1a/license-sources.zip") as z:
    for row in read(historical / "image-converter-e1a/license-grants.json"):
        data = z.read(row["artifact"])
        require(hashlib.sha256(data).hexdigest().upper() == row["sha256"], row["artifact"])
        (notices / "components" / row["repo"] / row["artifact"]).write_bytes(data)
for name in ("LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"):
    shutil.copyfile(runtime_notices / name, notices / ("dotnet-" + name))
for row in register:
    row["texts"] = [f.relative_to(notices).as_posix() for f in sorted((notices / "components" / row["component"]).iterdir())]
shutil.copyfile(repo / "docs/IMAGE_CONVERTER_USER_GUIDE.md", app / "NAVOD.md")
shutil.copyfile(repo / "docs/IMAGE_CONVERTER_RC_DISTRIBUTION.md", notices / "DISTRIBUCE.md")
shutil.copyfile(repo / "src/RadimHub.ImageProcessing/ThirdPartyNotices/README.md", notices / "README.md")
save(notices / "components.json", register)
save(ev / "kit.json", dict(file=kit.name, sha256=kit_hash, bytes=kit.stat().st_size, verifiedFiles=len(hashes),
                          originalPins=len(pins), additionalProjectPins=read(old / "extra-sources.json"), linkProjects=len(mapping),
                          separateLibraries=len(libs), components=register, vendorSha256=vendor, product=deps["libraries"]))
files = [p for p in sorted(app.rglob("*")) if p.is_file()]
expected_binaries = {name.split("/")[0] + ".dll" for name in deps["libraries"]}
expected_binaries.update({"RadimHub.Shell.exe", "Magick.Native-Q8-x64.dll"})
require({p.relative_to(app).as_posix() for p in files if p.suffix.lower() in {".exe", ".dll"}}
        == expected_binaries, "Unexpected or missing executable")
require(not any(p.suffix.lower() == ".pdb" or "test" in p.name.lower() or "probe" in p.name.lower() for p in files), "Unexpected test/debug file")
save(ev / "manifest.json", [dict(path=p.relative_to(app).as_posix(), bytes=p.stat().st_size, sha256=sha(p)) for p in files])
print(len(files), "candidate files verified")
