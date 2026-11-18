"""Launch the actual local RC twice; the probe and original test DLL stay outside it."""
import json
import os
from pathlib import Path
import subprocess
import sys

repo = Path(__file__).resolve().parents[2]
work = Path(sys.argv[1]).resolve()
out = repo / "docs/evidence/image-converter-e2"
out.mkdir(parents=True, exist_ok=True)
for label in ("integration", "restart"):
    report = work / (label + ".json")
    report.unlink(missing_ok=True)
    env = dict(os.environ, DOTNET_STARTUP_HOOKS=str(repo / "tests/e2/Probe/bin/Release/net10.0-windows/Probe.dll"),
               E2_TEST_DLL=str(repo / "tests/RadimHub.Tests/bin/Release/net10.0-windows/RadimHub.Tests.dll"),
               E2_FULL=str(int(label == "integration")), E2_RESULT=str(report))
    run = subprocess.run([work / "app/RadimHub.Shell.exe"], env=env, cwd=work, timeout=300)
    result = json.loads(report.read_bytes())
    print(label, result)
    if run.returncode or not result["passed"]:
        sys.exit(1)
    (out / report.name).write_bytes(report.read_bytes())
