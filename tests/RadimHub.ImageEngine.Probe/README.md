# Image engine probe — pouze fáze A

Samostatný testovací experiment, bez reference z produkční aplikace a mimo
`RadimHub.slnx`. Cíl `net10.0`, WinForms vypnuto, Windows x64,
Magick.NET-Q8-x64 **15.1.0** (přesná verze i NuGet content hashes v lockfile).
Nepředstavuje implementaci knihovny, dávkového enginu nebo UI fáze B–E.

Z kořene repozitáře, v CMD s .NET 10 SDK:

```cmd
tests\RadimHub.ImageEngine.Probe\run-phase-a.cmd
```

Skript provede locked restore, 68 testů enginu, build a základní regrese původní
solution a self-contained publish. Publikovaný EXE znovu provede plných 68 testů
s PATH omezeným na systém Windows. Každý běh vytváří nový JSON report v
`TestResults/image-engine-phase-a`; výsledky a publish zůstávají lokálně pro review.
UI regrese původní aplikace nejsou ve skriptu (vyžadují interaktivní Windows):

```cmd
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --ui
```

Samostatný běh nebo vlastní nový report:

```cmd
dotnet restore tests/RadimHub.ImageEngine.Probe --locked-mode
dotnet run --project tests/RadimHub.ImageEngine.Probe --configuration Release --no-restore
dotnet run --project tests/RadimHub.ImageEngine.Probe --configuration Release --no-build -- --report TestResults/image-engine-phase-a/my-new-report.json
```

Existující report se nepřepisuje (exit 2). Neplatné argumenty mají exit 2,
selhání kterékoli kontroly exit 1, všechny úspěšné kontroly exit 0. Úklid vlastní
fixture složky je součástí kontroly a jeho chyba také znamená selhání.

## Co se skutečně provádí

- Čtyři reálné encode/decode a všech 16 dvojic, následné rozměry a barevné pixely.
- Alfa 0/128/255 v PNG, JPG bílý kompozit, WebP i AVIF; skutečná RGBA shoda PNG
  a WebP lossless včetně nečerného RGB pod nulovou alfou.
- EXIF orientace 6 + resize + normalizace, AdobeRGB → sRGB s měnícími se pixely,
  CMYK JPEG s ICC, standardní PNG sRGB chunk i explicitní iCCP.
- AVIF lossless je charakterizace s naměřenou chybou, nikoli deklarace přesné
  RGB bezztrátovosti. Test vyžaduje chybu nejvýše 3 a zaznamená skutečnou hodnotu.
- PNG 16 bitů generované vlastním PNG writerem (nezávisle na Q8), skutečný
  důkaz kvantizace; vysokobitový AVIF kontejner vytvořený Q8 s 12bitovým výstupem
  ověřuje preflight, nikoli původní 12bitovou přesnost obsahu.
- Animovaný WebP, nezávisle generované APNG (detekce mezery PNG readeru),
  AVIF kolekce/sekvence i varianta s preferovaným primary still, která sekvenci
  před readerem skryje; poškozené hlavičky i těla všech čtyř formátů.
- Skutečné odmítnutí rozměrů 32768×1 a 6000×4000 pod nižším limitem;
  vyčerpání cache, disk spill při nízkém Area; native Thread/Memory/Disk limity.
- Osm převodů 2400×1600 → 1600×1067, postupně a se dvěma pracovníky, a jeden
  obraz 6000×4000 → 3000×2000. Každý výstup se znovu dekóduje.
- Pre-cancel, rušení běžícího native resize i AVIF progress callbackem a tokenem
  z jiného vlákna; deterministické rušení streamového čtení/zápisu. Čeká se na
  skutečný návrat před dispose. Nejde o slib přerušení opaque AV1 encoderu.
- PE imports x64 nativní DLL, SHA-256 a přítomnost úplného Notice, Apache licence
  a doplněné AOM patentní licence ze source commitu uvedeného v Notice.

## Izolace a měření

Všechny obrázky jsou syntetické. Fixtures vznikají pouze v nové označené složce
`%TEMP%/RadimHub-ImageEngine-Probe-<guid>` a odstraní se po běhu. Nečtou se
osobní fotografie, links.json ani nastavení RadimHubu. Resource policy a temp
config platí pouze pro probe proces. Negativní resource testy, benchmarky a I/O
cancel běží v privátních child procesech, jejichž exit a JSON se kontrolují.
Child timeout 90 s je chyba testu; runner může ukončit pouze svůj vlastní child.

Měří se celá operace včetně kontrolního decode, za malého warm-upu všech kodeků.
Paměť se vzorkuje po 20 ms: private bytes a working set celého samostatného
procesu zahrnují native allocations, runtime a jejich režii. Zvlášť je uveden
process-lifetime peak working set a managed allocated bytes. Nejde o tvrdý
limit ani přesné změření každého přechodného native allocation. Pořadí benchmarků
je pevné, osm operací je malý vzorek, žádná statistika produkčních fotografií.

Podrobné závěry, licence, omezení a návrh další práce:
[report A](../../docs/IMAGE_ENGINE_PHASE_A.md),
[architektura](../../docs/IMAGE_PROCESSING_ARCHITECTURE.md),
[plán fází](../../docs/IMAGE_CONVERTER_PLAN.md).
