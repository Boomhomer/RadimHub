"""Read-only pinned source/PE audit. Never builds or executes downloaded code."""
import ctypes, hashlib, json, os, re, shutil, struct, subprocess, urllib.request, zipfile
from pathlib import Path
out=Path('docs/evidence/image-converter-e1a'); out.mkdir(parents=True,exist_ok=True)
cache=Path('TestResults/image-converter-e1a/native-source');cache.mkdir(parents=True,exist_ok=True)
def sha(data): return hashlib.sha256(data).hexdigest().upper()
def write(name,value): (out/name).write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
manifest=json.loads(Path('docs/evidence/image-engine-phase-b/source-kit-bundle-complete.json').read_text('utf-8-sig'))
archives=[]; snippets=[]
for archive in manifest['sourceArchives']:
    name=archive['name']
    if not any(name.startswith(s) for s in ['dlemstra-Magick.Native-','ImageMagick-Configure-','ImageMagick-Dependencies-']): continue
    path=cache/name; url=archive['ArchiveUrl']
    try:
        if not path.exists():
            with urllib.request.urlopen(url,timeout=60) as response:
                data=response.read(256*1024*1024+1)
            if len(data)>256*1024*1024: raise RuntimeError('Archive exceeds limit')
            path.write_bytes(data)
        data=path.read_bytes(); matches=sha(data)==archive['sha256'] and len(data)==archive['bytes']
        archives.append(dict(name=name,url=url,bytes=len(data),sha256=sha(data),matchesHistoricalBundle=matches))
        if not matches: continue
        with zipfile.ZipFile(path) as z:
            names=z.namelist()
            for member in names:
                if not member.endswith(('.vcxproj','.props','.cs','.cpp','.cmd','.sh','.yml','.xml','.h')): continue
                if z.getinfo(member).file_size>2*1024*1024: continue
                text=z.read(member).decode('utf-8-sig',errors='replace'); lines=text.splitlines()
                hits=[dict(line=i+1,text=line.strip()) for i,line in enumerate(lines) if re.search(r'heif|de265|croco|fribidi|glib|lqr|raw|rsvg|pango|cairo|ConfigurationType|AdditionalDependencies|StaticLibrary|DynamicLibrary|/static|\.lib|vcvars|VS2026|LINK_LIB|pragma comment',line,re.I)]
                if hits: snippets.append(dict(archive=name,path=member,hits=hits))
            print(name,'entries',len(names),'matching files',len(snippets),flush=True)
    except Exception as e: archives.append(dict(name=name,url=url,error=str(e)))
write('source-archives.json',archives);write('link-source-evidence.json',snippets)

package=Path(os.environ['USERPROFILE'])/'.nuget/packages/magick.net-q8-x64/15.1.0'
dll=package/'runtimes/win-x64/native/Magick.Native-Q8-x64.dll'; b=dll.read_bytes()
pe=struct.unpack_from('<I',b,0x3c)[0]; nsections=struct.unpack_from('<H',b,pe+6)[0]; optsize=struct.unpack_from('<H',b,pe+20)[0]; opt=pe+24
assert b[pe:pe+4]==b'PE\0\0' and struct.unpack_from('<H',b,opt)[0]==0x20b
imagebase=struct.unpack_from('<Q',b,opt+24)[0]; sections=[]
for i in range(nsections):
    s=opt+optsize+40*i; vs,va,rawsize,raw=struct.unpack_from('<IIII',b,s+8); sections.append((va,max(vs,rawsize),raw))
def offset(rva):
    for va,size,raw in sections:
        if va<=rva<va+size:return raw+rva-va
    raise ValueError('Unmapped RVA '+str(rva))
def cstring(rva):
    start=offset(rva);return b[start:b.index(b'\0',start)].decode('ascii')
def directory(i): return struct.unpack_from('<II',b,opt+112+8*i)
imports=[]; rva,size=directory(1)
if rva:
    p=offset(rva)
    while any(b[p:p+20]): imports.append(cstring(struct.unpack_from('<I',b,p+12)[0]));p+=20
delayed=[];rva,size=directory(13)
if rva:
    p=offset(rva)
    while any(b[p:p+32]):
        attrs,name=struct.unpack_from('<II',b,p);delayed.append(cstring(name if attrs&1 else name-imagebase));p+=32
rva,size=directory(0);p=offset(rva);nfunc,nnames,af,an,ao=struct.unpack_from('<IIIII',b,p+20)
exports=[cstring(struct.unpack_from('<I',b,offset(an)+4*i)[0]) for i in range(nnames)]
baseordinal=struct.unpack_from('<I',b,p+16)[0]
export_table=[]
for i,name in enumerate(exports):
    index=struct.unpack_from('<H',b,offset(ao)+2*i)[0]
    target=struct.unpack_from('<I',b,offset(af)+4*index)[0]
    export_table.append(dict(name=name,ordinal=baseordinal+index,rva=target,forwardedTo=cstring(target) if rva<=target<rva+size else None))
write('native-pe.json',dict(path=str(dll),sha256=sha(b),bytes=len(b),machine=hex(struct.unpack_from('<H',b,pe+4)[0]),
    imports=imports,delayImports=delayed,exportedFunctions=nfunc,exportedNames=exports,exportTable=export_table,
    namedExportsSha256=sha('\n'.join(exports).encode()),independentRebuild=False,
    note='Import tables plus pinned static build recipe are evidence of monolithic linkage. They do not supply a link map or prove which unreferenced objects were discarded.'))
notice=(package/'Notice.txt').read_text('utf-8-sig')
headers=list(re.finditer(r'(?m)^\[.*https://github.com/.*$',notice)); licenses=[]
for i,h in enumerate(headers):
    header=h.group(); m=re.search(r'github.com/([^/]+)/([^/]+)/tree/([a-f0-9]{40})',header)
    if not m or m[2] not in ['heif','de265','croco','fribidi','gdk-pixbuf','glib','lqr','raw','rsvg','pango','cairo','lzma']:continue
    block=notice[h.start():headers[i+1].start() if i+1<len(headers) else len(notice)]
    licenses.append(dict(header=header,leadingTerms=block[:2500],
        versions=re.findall(r'Version [23](?:\.1)?[^\n]{0,60}',block)))
write('license-component-evidence.json',licenses)
write('toolchain.json',dict(tools={s:shutil.which(s) for s in ['cl','msbuild','cmake','bash']},
    vswhere=[str(p) for env in ['ProgramFiles','ProgramFiles(x86)'] if (p:=Path(os.environ.get(env,''))/'Microsoft Visual Studio/Installer/vswhere.exe').exists()],nativeRebuildPerformed=False))
print('PE imports:',imports,'delay:',delayed,'named exports:',len(exports),flush=True)
