"""Launch the actual local RC twice; the probe and original test DLL stay outside it."""
import json
import os
from pathlib import Path
import subprocess
import sys

work = Path(sys.argv[1]).resolve()
out = work / "evidence"
out.mkdir(parents=True, exist_ok=True)
for label in ("integration", "restart"):
    report = work / (label + ".json")
    report.unlink(missing_ok=True)
    env = dict(os.environ, DOTNET_STARTUP_HOOKS=str(work / "build/bin/Probe/release/Probe.dll"),
               E2_TEST_DLL=str(work / "build/bin/RadimHub.Tests/release/RadimHub.Tests.dll"),
               E2_FULL=str(int(label == "integration")), E2_RESULT=str(report))
    run = subprocess.run([work / "app/RadimHub.Shell.exe"], env=env, cwd=work, timeout=300)
    result = json.loads(report.read_bytes())
    print(label, result)
    if run.returncode or not result["passed"]:
        sys.exit(1)
    (out / report.name).write_bytes(report.read_bytes())
