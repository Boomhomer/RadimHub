"""Pinned license grants/headers, not classification by NOTICE license headings."""
import concurrent.futures, hashlib, json, re, urllib.request, zipfile
from pathlib import Path
out=Path('docs/evidence/image-converter-e1a'); cache=Path('TestResults/image-converter-e1a/licenses');cache.mkdir(parents=True,exist_ok=True)
notice=Path('docs/evidence/image-converter-e1/upstream-NOTICE.txt').read_text('utf-8-sig')
pins={repo:(owner,commit) for owner,repo,commit in re.findall(r'https://github.com/([^/]+)/([^/]+)/tree/([a-f0-9]{40})',notice)}
files={
 'heif':['COPYING','libheif/api/libheif/heif.h'], 'de265':['COPYING','libde265/de265.h'],
 'cairo':['COPYING','src/cairo.h'], 'croco':['COPYING','src/cr-doc-handler.h'],
 'fribidi':['COPYING','lib/fribidi.h'], 'gdk-pixbuf':['COPYING','gdk-pixbuf/gdk-pixbuf-core.h'],
 'glib':['COPYING','glib/glib.h'], 'lqr':['COPYING','COPYING.LESSER','lqr/lqr.h'],
 'raw':['COPYRIGHT','LICENSE.CDDL','LICENSE.LGPL','libraw/libraw.h'],
 'rsvg':['COPYING','COPYING.LIB','rsvg.h'], 'pango':['COPYING','pango/pango.h'],
 'lzma':['COPYING','COPYING.0BSD','src/liblzma/api/lzma.h']}
def fetch(pair):
    repo,file=pair; owner,commit=pins[repo]; url=f'https://raw.githubusercontent.com/{owner}/{repo}/{commit}/{file}'
    name=repo+'--'+file.replace('/','--')+'.txt'; path=cache/name
    try:
        if not path.exists():
            with urllib.request.urlopen(url,timeout=30) as response:data=response.read(1024*1024)
            path.write_bytes(data)
        data=path.read_bytes();text=data.decode('utf-8-sig',errors='replace');lines=text.splitlines()
        hits=set()
        for i,line in enumerate(lines):
            if re.search(r'license|licence|LGPL|GNU|MPL|CDDL|0BSD|either version|later version|relicens',line,re.I):
                hits.update(range(max(0,i-2),min(len(lines),i+4)))
        return dict(repo=repo,commit=commit,file=file,url=url,artifact=name,bytes=len(data),sha256=hashlib.sha256(data).hexdigest().upper(),
            excerpts=[dict(line=i+1,text=lines[i]) for i in sorted(hits)][:180])
    except Exception as e:return dict(repo=repo,file=file,url=url,error=str(e))
with concurrent.futures.ThreadPoolExecutor(max_workers=6) as pool: results=list(pool.map(fetch,[(repo,f) for repo,fs in files.items() for f in fs]))
(out/'license-grants.json').write_text(json.dumps(results,ensure_ascii=False,indent=2)+'\n','utf-8')
with zipfile.ZipFile(out/'license-sources.zip','w',compression=zipfile.ZIP_DEFLATED) as z:
    for r in results:
        if 'artifact' in r:z.write(cache/r['artifact'],r['artifact'])
for r in results:
    print(r['repo'],r['file'],r.get('error','OK'),flush=True)
    for h in r.get('excerpts',[])[:12]:print(h['line'],h['text'])
