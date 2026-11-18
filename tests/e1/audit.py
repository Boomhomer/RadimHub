import ctypes, hashlib, json, os, re, shutil, subprocess, tempfile, urllib.request
from pathlib import Path
out=Path('docs/evidence/image-converter-e1'); out.mkdir(parents=True,exist_ok=True)
def digest(p): return hashlib.sha256(Path(p).read_bytes()).hexdigest().upper()
def write(name,data): (out/name).write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n',encoding='utf-8')
kernel=ctypes.WinDLL('kernel32',use_last_error=True)
link=kernel.CreateSymbolicLinkW
link.argtypes=[ctypes.c_wchar_p,ctypes.c_wchar_p,ctypes.c_uint32];link.restype=ctypes.c_ubyte
attempts=[]
with tempfile.TemporaryDirectory(prefix='RadimHub-E1-symlink-') as root:
    p=Path(root); (p/'source.txt').write_text('isolated E1 synthetic source',encoding='utf-8')
    for flags in [0,2]:
        ctypes.set_last_error(0); ok=bool(link(str(p/f'link-{flags}.txt'),str(p/'source.txt'),flags));err=ctypes.get_last_error()
        attempts.append(dict(flags=flags,created=ok,win32=0 if ok else err,sourceSha256=digest(p/'source.txt')))
token=subprocess.run(['whoami','/priv'],capture_output=True).stdout.decode('oem',errors='replace')
(out/'privileges.txt').write_text('\n'.join(line.rstrip() for line in token.splitlines())+'\n',encoding='utf-8')
reg=subprocess.run(['reg','query',r'HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\AppModelUnlock','/v','AllowDevelopmentWithoutDevLicense'],capture_output=True)
write('symlink-diagnostic.json',dict(attempts=attempts,privilegePresent='SeCreateSymbolicLinkPrivilege' in token,developerModeQueryExit=reg.returncode,
    developerModeQuery=(reg.stdout+reg.stderr).decode('oem',errors='replace'),systemPolicyChanged=False,
    currentEngineSymlinkTests='not rerun: CreateSymbolicLinkW cannot create fixture; historical successful engine assertions are reused',
    providedPrivilegedEnvironment=False))
package=Path(os.environ['USERPROFILE'])/'.nuget/packages/magick.net-q8-x64/15.1.0'
notice=package/'Notice.txt'
write('package-audit.json',dict(package=str(package),files=[dict(path=str(p.relative_to(package)),bytes=p.stat().st_size,sha256=digest(p)) for p in [notice,package/'runtimes/win-x64/native/Magick.Native-Q8-x64.dll'] if p.exists()],
    independentNativeRebuild=False,tools={name:shutil.which(name) for name in ['cl','msbuild','cmake','bash']},
    vswhere=[str(p) for base in ['ProgramFiles','ProgramFiles(x86)'] if (p:=Path(os.environ.get(base,''))/'Microsoft Visual Studio/Installer/vswhere.exe').exists()]))
if notice.exists():
    (out/'upstream-NOTICE.txt').write_bytes(notice.read_bytes())
    print(notice.read_text('utf-8')[:14000])
    pins=re.findall(r'https://github\.com/([A-Za-z0-9_.-]+)/([A-Za-z0-9_.-]+)/tree/([a-f0-9]{40})',notice.read_text('utf-8'))
    pins += [('dlemstra','Magick.NET','80d8318173db37bd2ee9f3b53c4c736a1267e689'),('dlemstra','Magick.Native','ce236bfba506817317517c3d6113b5566ecd03cd'),('ImageMagick','Dependencies','8889f5cd9f0e0c1937a89350d95078d28a647a41'),('ImageMagick','Configure','cd4f71087861df15d781fb90b33556393825cf40')]
    expected={'-'.join(p)+'.zip' for p in pins}
    manifest=json.loads(Path('docs/evidence/image-engine-phase-b/source-kit-bundle-complete.json').read_text('utf-8-sig'))
    recorded={a['name'] for a in manifest['sourceArchives']}
    write('source-kit-pin-audit.json',dict(expectedCount=len(expected),recordedCount=len(recorded),namesMatch=expected==recorded,
        currentArchivesRehashed=False,historicalVerification='docs/evidence/image-engine-phase-b/source-kit-verified.log',
        manifestComplete=manifest['complete'],nativeRebuildTested=manifest['nativeRebuildTested']))
    if expected != recorded or len(expected)!=42: raise RuntimeError('Source manifest does not match current NOTICE')
reused=[]
for p in Path('docs/evidence').rglob('*'):
    if p.is_file() and 'image-converter-e1' not in str(p) and p.suffix in ['.json','.log']:
        reused.append(dict(path=p.as_posix(),sha256=digest(p)))
write('reused-evidence-sha256.json',reused)
urls={
 'native-workflow.txt':'https://raw.githubusercontent.com/dlemstra/Magick.Native/ce236bfba506817317517c3d6113b5566ecd03cd/.github/workflows/main.yml',
 'native-build.cmd.txt':'https://raw.githubusercontent.com/dlemstra/Magick.Native/ce236bfba506817317517c3d6113b5566ecd03cd/build/windows/build.cmd',
 'lgpl-3.0.txt':'https://www.gnu.org/licenses/lgpl-3.0.txt'}
fetch=[]
for name,url in urls.items():
    try:
        with urllib.request.urlopen(url,timeout=25) as r: data=r.read(1024*1024)
        (out/name).write_bytes(data);fetch.append(dict(url=url,artifact=name,sha256=digest(out/name),bytes=len(data)))
    except Exception as e:
        if (out/name).exists(): (out/name).unlink()
        fetch.append(dict(url=url,error=str(e)))
write('upstream-fetch.json',fetch)
build=Path('src/RadimHub.Shell/bin/Release/net10.0-windows/ThirdPartyNotices')
write('build-notices.json',[dict(path=p.as_posix(),bytes=p.stat().st_size,sha256=digest(p)) for p in build.glob('*') if p.is_file()])
print(json.dumps(attempts)); print('audit complete')
