import json,re,hashlib
from pathlib import Path
out=Path('docs/evidence/image-converter-e1')
for name in ['image-converter-d2d/c37.json','image-converter-d3b/regression-results.json','image-converter-d3/d1-measurements.json','image-engine-phase-a/self-contained.json','image-engine-phase-b/source-kit-bundle-complete.json','image-converter-d2d/excel-probe.json','image-converter-d3/d2d-engine.json']:
    p=Path('docs/evidence')/name; d=json.loads(p.read_text('utf-8-sig'))
    print('\nFILE',name, 'keys',list(d) if isinstance(d,dict) else 'list')
    if 'c37' in name:
        print(json.dumps([r for r in d['results'] if 'symlink' in r['name']],ensure_ascii=False))
    elif 'self-contained' in name:
        print(json.dumps([r for r in d.get('results',d.get('tests',[])) if any(k in str(r).lower() for k in ['sequential','parallel','isolated process: large'])],ensure_ascii=False)[:8000])
    elif 'bundle-complete' in name: print('source archives',len(d['sourceArchives']), 'rebuild',d.get('nativeRebuildTested'))
    elif 'measurements' in name: print(json.dumps(d,ensure_ascii=False)[:6000])
    elif 'excel-probe' in name: print(json.dumps(d,ensure_ascii=False))
    else: print(json.dumps(d,ensure_ascii=False)[:1200])
notice=(out/'upstream-NOTICE.txt').read_text('utf-8-sig')
headers=list(re.finditer(r'(?m)^\[.*(?:https://github.com/|Magick.NET).*$',notice))
sections=[]
for index,match in enumerate(headers):
    block=notice[match.start():headers[index+1].start() if index+1<len(headers) else len(notice)]
    sections.append(dict(component=match.group(),characterOffset=match.start(),characters=len(block),
        containsLesserGplText=bool(re.search('GNU LESSER GENERAL PUBLIC LICENSE|GNU LIBRARY GENERAL PUBLIC LICENSE|Lesser General Public',block,re.I)),
        note='Text inventory, not a legal determination of all available licensing alternatives. See full NOTICE.'))
    print('LICENSE',match.group(),block[len(match.group()):len(match.group())+450].replace('\n',' '))
(out/'license-sections.json').write_text(json.dumps(sections,ensure_ascii=False,indent=2)+'\n','utf-8')
print('\nLICENSE SECTIONS',json.dumps(sections,ensure_ascii=False))
sources=[]
for p in Path('src').rglob('*'):
    if p.is_file() and not any(x in p.parts for x in ['bin','obj']):
        sources.append(dict(path=p.as_posix(),sha256=hashlib.sha256(p.read_bytes().replace(b'\r\n',b'\n')).hexdigest().upper()))
(out/'production-source-sha256.json').write_text(json.dumps(sources,ensure_ascii=False,indent=2)+'\n','utf-8')
