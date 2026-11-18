"""Collect only actual E1a results, fresh symlink diagnostic and source boundaries."""
import ctypes,hashlib,json,re,shutil,subprocess,tempfile
from pathlib import Path
out=Path('docs/evidence/image-converter-e1a'); run=Path('TestResults/image-converter-e1a')
out.mkdir(parents=True,exist_ok=True)
def digest(p):return hashlib.sha256(Path(p).read_bytes()).hexdigest().upper()
def write(name,v):(out/name).write_text(json.dumps(v,ensure_ascii=False,indent=2)+'\n','utf-8')
groups=[]
for log in ['build.log','csv-safety.log','d2-engine.log','batch-ui.log','excel.log','native-audit.log','license-audit.log']:
    text=(run/log).read_text('utf-8-sig');(out/log).write_text('\n'.join(s.rstrip() for s in text.splitlines()).rstrip()+'\n','utf-8')
    m=re.search(r'RESULT: (\d+) passed, (\d+) failed',text)
    if m:groups.append(dict(suite=log,passed=int(m[1]),failed=int(m[2])))
    if log in ['csv-safety.log','d2-engine.log']:
        report=re.search(r'REPORT: (.+)',text)
        if not report:raise RuntimeError('Missing test report: '+log)
        shutil.copyfile(Path(report[1].strip()),out/('csv-safety.json' if log=='csv-safety.log' else 'd2-engine.json'))
for source,target in [(Path('TestResults/image-batch-ui/evidence.json'),'batch-ui.json'),(run/'excel-probe.json','excel-probe.json'),(run/'excel-probe.csv','excel-comparison.csv')]:shutil.copyfile(source,out/target)
development=[p for p in run.glob('*.json') if any('Prefix index 21:' in str(r.get('error','')) for r in json.loads(p.read_text('utf-8-sig')).get('results',[]))]
if development:shutil.copyfile(development[0],out/'development-fixture.json')
if len(groups)!=4 or any(g['failed'] for g in groups):raise RuntimeError('Incomplete or failed E1a validation')
write('regression-results.json',dict(groups=groups,passed=sum(g['passed'] for g in groups),failed=sum(g['failed'] for g in groups),
    wholeRegressionRepeated=False,unchangedEvidence='docs/evidence/image-converter-e1/coverage.json',
    note='Only relevant CSV/D2/UI suites rerun. Unchanged image-format matrix, C safety and D3b evidence reused; current-host symlink assertions remain unverified.'))
kernel=ctypes.WinDLL('kernel32',use_last_error=True);fn=kernel.CreateSymbolicLinkW
fn.argtypes=[ctypes.c_wchar_p,ctypes.c_wchar_p,ctypes.c_uint32];fn.restype=ctypes.c_ubyte
with tempfile.TemporaryDirectory(prefix='RadimHub-E1a-symlink-') as root:
    p=Path(root);(p/'source.txt').write_text('isolated fixture','utf-8');ctypes.set_last_error(0)
    ok=bool(fn(str(p/'link.txt'),str(p/'source.txt'),2));error=ctypes.get_last_error()
write('symlink-status.json',dict(created=ok,win32=0 if ok else error,flags=2,systemPolicyChanged=False,
    engineScenariosNewlyRun=False,historicalSuccess='docs/evidence/image-converter-d2d/c37.json',
    status='unverified on current host' if not ok else 'fixture creation available; run both original engine scenarios'))
if ok:raise RuntimeError('Privileged fixture is now available: run original --e1-symlinks tests before sealing report')
base='74c7be1330ec46e7ae7c8ae88995ce77774b3c6c'
patch=subprocess.check_output(['git','diff',base,'--','src']);(out/'production.patch').write_bytes(patch)
changed=subprocess.check_output(['git','diff','--name-only',base,'--','src'],text=True).splitlines()
assert changed==['src/RadimHub.ImageProcessing/ImageBatchCsvExporter.cs'],changed
current=Path(changed[0]).read_text('utf-8-sig');old=subprocess.check_output(['git','show',base+':'+changed[0]]).decode('utf-8-sig')
def header(s):return s[s.index('private static readonly string[] Headers'):s.index('private static IEnumerable<string?> Values')]
def values(s):return s[s.index('private static IEnumerable<string?> Values'):].replace('\r\n','\n')
assert header(current)==header(old) and values(current)==values(old)
write('source-boundaries.json',dict(baseCommit=base,changedProductionFiles=changed,headerAndValuesUnchanged=True,
    productionSha256=digest(changed[0]),unchanged=['engine','publisher','TaskService','Shell','Rozcestnik','contracts','versions','SMB remote profile'],
    tests=[dict(path=p.as_posix(),sha256=digest(p)) for p in [Path('tests/RadimHub.ImageBatch.Tests/CsvSafetyTests.cs'),Path('tests/RadimHub.Tests/ImageBatchUiTests.cs'),Path('tests/RadimHub.Tests/ExcelCsvProbe.cs')]]))
print('COLLECTED:',sum(g['passed'] for g in groups),'passed; production diff limited to CSV; header and values unchanged')
