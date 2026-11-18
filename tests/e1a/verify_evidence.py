import hashlib,json,re,subprocess,zipfile
from pathlib import Path
out=Path('docs/evidence/image-converter-e1a')
results=json.loads((out/'regression-results.json').read_text('utf-8-sig'))
assert results['passed']==53 and results['failed']==0
safety=json.loads((out/'csv-safety.json').read_text('utf-8-sig'))
assert sum(e.get('rejected',0) for e in safety['evidence'])==216
archives=json.loads((out/'source-archives.json').read_text('utf-8-sig'))
assert len(archives)==3 and all(a.get('matchesHistoricalBundle') for a in archives)
grants=json.loads((out/'license-grants.json').read_text('utf-8-sig'))
assert not any('error' in x for x in grants)
with zipfile.ZipFile(out/'license-sources.zip') as z:
    assert len(z.namelist())==len(grants)
    for grant in grants:assert hashlib.sha256(z.read(grant['artifact'])).hexdigest().upper()==grant['sha256']
for p in out.glob('*.json'):json.loads(p.read_text('utf-8-sig'))
for p in [Path('docs/IMAGE_CONVERTER_PHASE_E1A.md'),Path('docs/IMAGE_CONVERTER_NATIVE_DISTRIBUTION_DECISION.md'),out/'README.md']:
    for target in re.findall(r'\]\(([^)]+)\)',p.read_text('utf-8')):
        if not target.startswith(('http:','https:')) and not (p.parent/target.split('#')[0]).exists():raise RuntimeError(str(p)+' broken link: '+target)
base='74c7be1330ec46e7ae7c8ae88995ce77774b3c6c'
assert not subprocess.check_output(['git','diff',base,'--','src/RadimHub.Shell','src/Modules/Rozcestnik','src/RadimHub.Core','src/RadimHub.Contracts','src/Shared'])
for p in Path('src').rglob('*.csproj'):
    if any(s in p.parts for s in ['bin','obj']):continue
    assert not subprocess.check_output(['git','diff',base,'--',str(p)])
manifest=dict(baseCommit=base,resultsChecked=True,linksChecked=True,versionsAndOtherModulesUnchanged=True,
    note='Artifact SHA-256 records this workspace snapshot; source patch/vendor archives preserve exact bytes.',
    artifacts=[dict(path=p.name,bytes=p.stat().st_size,sha256=hashlib.sha256(p.read_bytes()).hexdigest().upper()) for p in out.iterdir() if p.is_file() and p.name!='artifact-manifest.json'])
(out/'artifact-manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n','utf-8')
print('VERIFIED: 53 tests, 216 rejected inputs, source pins, grants, report links, unchanged versions/Shell/Rozcestnik')
