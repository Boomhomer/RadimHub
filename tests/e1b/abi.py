"""Compare the candidate with E1a PE evidence and the exact wrapper source archive."""
import hashlib
import ctypes
import json
import re
import subprocess
import sys
import zipfile
from pathlib import Path

w, dll, dumpbin = map(Path, sys.argv[1:])
repo = Path(__file__).resolve().parents[2]
baseline = json.loads((repo / "docs/evidence/image-converter-e1a/native-pe.json").read_bytes())
out = w / "abi"
out.mkdir(exist_ok=True)
def dump(option):
    raw = subprocess.check_output([dumpbin, option, dll])
    (out / (option[1:] + ".txt")).write_bytes(raw)
    return raw.decode("ascii", "replace")

exports = dump("/exports")
table = {int(ord_): name for ord_, name in re.findall(r"(?m)^\s*(\d+)\s+[0-9A-F]+\s+[0-9A-F]{8}\s+(\S+)", exports)}
expected = {row["ordinal"]: row["name"] for row in baseline["exportTable"]}
headers = dump("/headers")
nfunc = re.search(r"(?im)^\s*(\d+) number of functions", exports)
imports = dump("/dependents")
parts = re.split(r"(?i)image has the following delay load dependencies:", imports)
def modules(text):
    return sorted(name.lower() for name in re.findall(r"(?im)^\s+([\w.-]+\.dll)\s*$", text))
ordinary = modules(parts[0])
delayed = modules(parts[1]) if len(parts) == 2 else []
src = next((p for p in dll.resolve().parents if p.name == "Magick.Native"), None)
if src is None:
    sys.exit("Compare the build output in its corresponding wrapper source tree")
diff = []
declarations = {}
with zipfile.ZipFile(next((w / "archives").glob("*Magick.Native-*.zip"))) as z:
    for item in z.namelist():
        rel = item.split("/src/Magick.Native/", 1)
        if len(rel) == 2 and not item.endswith("/") and (src / rel[1]).read_bytes() != z.read(item):
            diff.append(rel[1])
        if len(rel) == 2 and item.endswith(".h"):
            header = z.read(item).decode("utf-8-sig")
            for signature in re.findall(r"^MAGICK_NATIVE_EXPORT\s+([^;{]+\([^;{]*\));", header, re.M):
                name = re.search(r"(\w+)\s*\(", signature)[1]
                if name in table.values():
                    declarations[name] = " ".join(signature.split())
(out / "declarations.json").write_text(json.dumps(declarations, sort_keys=True, indent=2), encoding="utf-8")
def runtime(path):
    library = ctypes.CDLL(str(path.resolve()))
    result = {}
    for name in ("Magick_ImageMagickVersion_Get", "Magick_Features_Get", "Magick_Delegates_Get", "Quantum_Depth_Get"):
        method = getattr(library, name)
        method.argtypes = []
        method.restype = ctypes.c_size_t if name == "Quantum_Depth_Get" else ctypes.c_char_p
        value = method()
        result[name] = value.decode("ascii") if isinstance(value, bytes) else value
    return result
vendor = runtime(w / "nuget/magick.net-q8-x64/15.1.0/runtimes/win-x64/native/Magick.Native-Q8-x64.dll")
candidate = runtime(dll)
record = dict(sha256=hashlib.sha256(dll.read_bytes()).hexdigest(), machineAMD64="8664 machine (x64)" in headers,
              expectedExports=len(expected), exports=len(table), exportCount=int(nfunc[1]) if nfunc else None,
              namedOrdinalsMatch=table == expected, regularImports=ordinary, delayImports=delayed,
              unexpectedImports=sorted((set(ordinary) | set(delayed)) - {v.lower() for v in baseline["imports"] + baseline["delayImports"]}),
              wrapperSourceDifferences=diff, pinnedPrototypes=len(declarations),
              vendorRuntime=vendor, candidateRuntime=candidate)
(out / "comparison.json").write_text(json.dumps(record, indent=2), encoding="utf-8")
if not (record["machineAMD64"] and table == expected and nfunc and int(nfunc[1]) == len(expected)
        and set(declarations) == set(expected.values()) and candidate["Quantum_Depth_Get"] == 8
        and ordinary and not record["unexpectedImports"] and not diff):
    sys.exit(1)
