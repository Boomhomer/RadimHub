from pathlib import Path
import hashlib,json,re,shutil,subprocess
out=Path('docs/evidence/image-converter-e1')
run=Path('TestResults/image-converter-e1')
for name in ['build.log','soak.log','screenshots.log']:
    shutil.copyfile(run/name,out/name)
for p in (run/'screenshots').glob('*'): shutil.copyfile(p,out/p.name)
reports=[p for p in run.glob('*.json') if any(e.get('test')=='E1 sustained mixed-format production batches' for e in json.loads(p.read_text('utf-8-sig')).get('evidence',[]))]
report=max(reports,key=lambda p:p.stat().st_mtime)
shutil.copyfile(report,out/'soak.json')
d=json.loads(report.read_text('utf-8-sig')); e=d['evidence'][0]; rounds=e['rounds']
captureResult=re.search(r'RESULT: (\d+) passed, (\d+) failed',(run/'screenshots.log').read_text('utf-8-sig'))
if captureResult is None: raise RuntimeError('Missing final screenshot result')
summary=dict(passed=d['passed'],failed=d['failed'],rounds=len(rounds),milliseconds=e['milliseconds'],
    completed=sum(r['completed'] for r in rounds),failedItems=sum(r['failed'] for r in rounds),canceledItems=sum(r['canceled'] for r in rounds),
    canceledRounds=sum(r['cancel'] for r in rounds),meter=e['meter'],roundMeasurements=rounds)
(out/'measurements.json').write_text(json.dumps(summary,ensure_ascii=False,indent=2)+'\n','utf-8')
print(json.dumps(summary,ensure_ascii=False,indent=2))
print('SOURCE DIFF',subprocess.run(['git','diff','5cb241a34deeff4d8c3ce99241d332ea521c1bfb','--','src'],capture_output=True,text=True).stdout)
print('BUILD NOTICES',(out/'build-notices.json').read_text('utf-8'))
coverage=dict(baseCommit='5cb241a34deeff4d8c3ce99241d332ea521c1bfb',
    productionDiffEmpty=not subprocess.check_output(['git','diff','5cb241a34deeff4d8c3ce99241d332ea521c1bfb','--','src']),
    reused=dict(latestFullRun='docs/evidence/image-converter-d3b/regression-results.json',passed=381,failed=2,
        historicalSymlinkEngineSuccess='docs/evidence/image-converter-d2d/c37.json',
        functionalMatrix='docs/evidence/image-converter-d2d/b119.json',
        retry='docs/evidence/image-converter-d3/d2d-engine.json',
        ui='docs/evidence/image-converter-d3b/d3b-ui.json'),
    newlyExecuted=dict(soakPassed=d['passed'],soakFailed=d['failed'],uiCapturesPassed=int(captureResult[1]),uiCapturesFailed=int(captureResult[2]),
        symlinkFixtureError=1314,wholeRegressionRerun=False),
    unverified=['current-host engine symlink assertions','independent native rebuild/relink','remote SMB server',
        'physical DPI transitions','manual native pickers and Explorer','hours-long endurance'],
    releaseBlockers=['CSV policy decision','distribution LGPL/source/relink decision'],fullRegressionGreenClaim=False)
(out/'coverage.json').write_text(json.dumps(coverage,ensure_ascii=False,indent=2)+'\n','utf-8')
for p in [*out.glob('*.log'),out/'privileges.txt']:
    p.write_text('\n'.join(line.rstrip() for line in p.read_text('utf-8-sig').splitlines()).rstrip()+'\n','utf-8')
