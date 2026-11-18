# Image Converter — technické ověření enginu, fáze A

Datum: 17. listopadu 2026. Výchozí ověřený main:
`97db00735d51c5389ed00b70dabe4941acd17333`. Pracovní klon:
`D:\Projects\RadimHub`, větev `feature/image-converter-0.2.0`.

## Závěr a hranice

**Magick.NET-Q8-x64 15.1.0 je technicky vhodný pro požadovanou první 8bitovou
verzi, s výslovnými podmínkami preflight, rušení a distribuce popsanými níže.**
JPG/PNG/WebP/AVIF byly opravdu zakódovány a znovu dekódovány, včetně všech
16 dvojic a ověření pixelů, nikoli jen nalezeny v seznamu kodeků. Doporučení:
pokračovat po schválení do B s touto knihovnou a s odmítáním nepodporovaných
vstupů. Není důvod automaticky přecházet na jiný engine.

Fáze A dodává samostatný probe, plán A–E a návrh veřejné knihovny. Produkční
`src/`, solution, UI, data, artwork a verze se nemění. Image Converter zůstává
0.1.0, Shell 0.2.0, Rozcestník 1.11.0, Core/Contracts 0.1.0. Nejde o dokončený
Image Converter 0.2.0. **B se bez výslovného schválení uživatelem nezahajuje.**

## Artefakty a reprodukce

- [Podrobný plán fází](IMAGE_CONVERTER_PLAN.md): rozsah, závislosti, akceptace,
  testy a schvalovací brány A–E.
- [Návrh knihovny a vlastnictví zdrojů](IMAGE_PROCESSING_ARCHITECTURE.md).
- [Probe a návod](../tests/RadimHub.ImageEngine.Probe/README.md): fixture writer,
  codec/robustness testy, child benchmarky, PE audit, přesný NuGet lockfile.
- [Naměřené výsledky finální validace](evidence/image-engine-phase-a/README.md).
  JSON obsahuje každý test, skutečnou dobu, důkaz nebo případnou chybu; log uvádí
  výstupy běhů. Živé fixture a publish adresáře zůstávají mimo Git v TestResults
  nebo se po testu odstraňují.

Z kořene repo, CMD a .NET 10 SDK (bez PowerShellu):

```cmd
tests\RadimHub.ImageEngine.Probe\run-phase-a.cmd
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --ui
dotnet list tests/RadimHub.ImageEngine.Probe package --vulnerable --include-transitive
```

Skript spouští locked restore, probe, Release build původní solution, základní
regrese a self-contained publish pro win-x64. Publikovaný EXE spouští znovu celý
probe s PATH omezeným na `%SystemRoot%\System32`. Vytváří unikátní nové reporty;
existující report se nepřepisuje. Podrobné příkazy jsou v README probe.

## Testované prostředí

Windows x64 build 26300, .NET SDK 10.0.402, runtime 10.0.13, 16 logických CPU.
Probe přepisuje zděděné WinForms nastavení na net10.0/UseWindowsForms=false.
Magick.NET-Q8-x64 a Magick.NET.Core **15.1.0** jsou zamčené content hashem.
Runtime hlásí ImageMagick 7.1.2-35 Q8 x64, commit `5d1bcc55f`, datum 2026-10-31.
Features neobsahují OpenMP; jde o zadaný běžný Q8-x64, nikoli jinou variantu.

Všechny vstupy jsou generované v privátní označené temp složce. Žádné osobní
fotografie, produkční výstupní adresáře, links.json nebo nastavení aplikace se
pro testování nepoužívají. Původní samostatný repozitář Rozcestníku se nemění.

## Výsledky dokončených kontrol

| Kontrola a skutečný příkaz | Výsledek |
| --- | --- |
| `run-phase-a.cmd` → locked restore a `dotnet run --project tests/RadimHub.ImageEngine.Probe --configuration Release --no-restore` | 68 prošlo, 0 selhalo |
| `dotnet build RadimHub.slnx --configuration Release --nologo` | 0 chyb, 0 varování |
| `dotnet run --project tests/RadimHub.Tests --configuration Release --no-build` | 61 prošlo, 0 selhalo |
| `dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --ui` | 47 prošlo, 0 selhalo; skutečné WinForms formuláře, izolovaná data |
| Self-contained win-x64 publish a publikovaný EXE s omezeným PATH | 68 prošlo, 0 selhalo; JSON potvrzuje selfContainedRuntime=true a systemOnlyPath=true |
| `dotnet list tests/RadimHub.ImageEngine.Probe package --vulnerable --include-transitive` | NuGet zdroje nehlásily známé zranitelné balíčky |

Finální skript vrátil exit 0. UI regrese byla spuštěna samostatně v interaktivní
relaci; archivovaný skriptový log obsahuje konzolové regrese a oba probe běhy.
Nebylo provedeno finální produktové testování B–E ani nové screenshoty produktu,
protože se v A žádné nové UI neimplementuje.

## Funkční důkazy a zjištěná omezení

| Oblast | Skutečně ověřeno | Důsledek pro B |
| --- | --- | --- |
| JPG/PNG/WebP/AVIF | 4 encode/decode + 16 konverzních dvojic; detekce formátu, rozměry a barevné patche | Všechny čtyři povinné formáty použitelné |
| Průhlednost | Alfa 0/128/255; PNG → JPG bílý kompozit; WebP a AVIF zachovaly alfa | JPEG pozadí nastavit explicitně, nikoli pouze zahodit kanál |
| EXIF orientace | JPEG orientace 6, správný směr otočení, resize až potom, normální orientace po reread | AutoOrient musí předcházet výpočtu cílových rozměrů |
| ICC | AdobeRGB `#8050B4` → sRGB `#8F4FB8`, transformace mění samples; color info přežije všechny formáty | Použít ICC transformaci, ne přeznačení ColorSpace |
| PNG sRGB | Default ukládá sRGB chunk místo identického ICC; preserve-iCCP zachová přesný profil při read/write | Platný sRGB chunk není ztráta profilu; testovat odpovídající semantiku |
| CMYK JPEG | Skutečný CMYK s USWebCoatedSWOP ICC, decode → sRGB → PNG; testovaný patch max. RGB rozdíl 10 | Neprofilovaný CMYK vyžaduje explicitní politiku, ne tichý odhad |
| Resize | Každý formát 192×128 → fit 90×90 dává 90×60, výstup znovu načten | Sedm produktových režimů je až B |
| PNG lossless | Přesná RGBA shoda | Komprese nemění pixely |
| WebP lossless | Přesná RGBA shoda s lossless=true, exact=true, i nečerné RGB pod nulovou alfou | Zapnout exact, má-li se zachovat také skrytý RGB obsah |
| AVIF „lossless“ | Quality 100 / lossless / 4:4:4 vykázaly odchylku RGB až 1 | AVIF v první verzi nenabízet jako garantovaně RGB lossless |
| Animovaný WebP | Ping kolekce i reálný decode dva odlišné snímky | Odmítnout animaci před běžnou konverzí |
| APNG | Nezávislý PNG writer zapsal dva snímky/acTL, Magick PNG ping ukázal jen jeden | Povinný vlastní bounded acTL preflight; samotný frame count nestačí |
| AVIF sekvence | Dva snímky kolekce se opravdu dekódují; varianta s primary still a still major brand je samostatný regresní scénář | Container guard musí odmítat sekvenci i při preferenci primary still |
| 16bitové PNG | Nezávisle napsané samples s nenulovými low bits; ping Depth 16, Q8 prokazatelně kvantizuje | Odmítnout před pixelovým decode; decoded Depth 16 nezaručuje 16bitové samples |
| Vysokobitový AVIF | 12bitový kontejner má při ping i decode Depth 12 | Preflight jej odmítne; obsah této fixture vznikl s přesností Q8, nejde o test 12bitové fidelity |
| Poškozená data | Krátké hlavičky i useknutá těla všech formátů → výjimka nebo upozornění | Zachytit také Warning, částečný JPEG nesmí být tichý úspěch |
| Streamy | Async read/write do file-backed streamů, caller stream zůstává otevřený | Prokázaná cesta bez nutného kopírování celého obrázku do byte[] |

EXIF test reprezentuje orientaci 6, ne všech osm orientací. Barevná kontrola
používá známé patche a knihovní profily, nikoli certifikované měření ΔE na
fotografické kolekci. Testy nevytvářejí produkční metadata/resize pipeline.
Externí exotické AVIF varianty, HDR a nevyhledávatelné streamy nejsou plošně
certifikované; B je musí validovat, případně srozumitelně odmítnout.

## Prostředky a rušení

Probe: Memory 192 MiB, policy map=0, Disk 512 MiB, Area 32 MP,
Width/Height 16384, ListLength 32, Thread 1, WebP thread-level false.
Nativní temp/config jsou privátní pro testovací proces.

- Memory 1 MiB + map 0 + Disk 0 odmítlo skutečný 3,84MP decode výjimkou
  MagickCacheErrorException. Limity tedy nejsou pouze zapsané v konfiguraci.
- Width/Height 1024 odmítly skutečný 6000×4000 PNG; platný 32768×1 vstup byl
  odmítnut i pod výchozím Width 16384.
- Area 100 pixelů stále umožnilo 2400×1600, ale vytvořilo 11 520 000 B diskové
  pixel cache za života obrazu. **Area neomezuje maximální počet pixelů.**
- Cache policy není pevný limit paměti procesu. Delegates a runtime mohou
  alokovat mimo ni; interní threads kodeků se nesmějí zaměňovat s omezením
  počtu pracovníků. Limity jsou procesové, nelze je měnit per položka za běhu
  jiné operace. Negativní testy proto používají samostatné child procesy.
- Prošel již zrušený token při ReadAsync u všech čtyř formátů, zrušení během
  skutečného stream I/O a zrušení z jiného vlákna v native resize/AVIF progress.
  Vždy se čekalo na reálný návrat native práce a teprve pak uvolňovaly zdroje.
  Po async zrušení se znovu úspěšně dekódoval kontrolní PNG.
- Progress cancellation není garance okamžitého přerušení uvnitř opaque
  libheif/aom volání. Před publikací musí být další token checkpoint. Timeout
  nikdy nesmí předstírat konec práce nebo autorizovat Dispose; stávající Shell
  s tímto modelem již počítá. Tvrdý čas/RAM limit by vyžadoval samostatný worker
  proces a nové architektonické rozhodnutí, nikoli oslabení ochran Shellu.

Podporu resource limits a jejich procesový charakter potvrzuje také
[zdroj ResourceLimits v ověřené verzi](https://github.com/dlemstra/Magick.NET/blob/15.1.0/src/Magick.NET/ResourceLimits.cs).
Zejména native kodek nemusí poskytnout callback během každého vnitřního kroku;
viz [ověřený HEIC/AVIF coder](https://github.com/ImageMagick/ImageMagick/blob/5d1bcc55f2c83bc2ff802118b7369756610f3ad4/coders/heic.c).

## Orientační měření

Hodnoty z [finálního self-contained běhu](evidence/image-engine-phase-a/self-contained.json)
(17. 11. 2026, start 08:00:16 UTC / 09:00:16 Praha):

| Scénář | Čas | Peak private bytes (MiB) | Peak working set (MiB) |
| --- | ---: | ---: | ---: |
| 8 převodů, 1 pracovník | 5,132 s | 77,6 | 88,5 |
| Stejných 8 převodů, 2 pracovníci | 2,856 s | 98,9 | 106,2 |
| 24 MP → 6 MP WebP + kontrolní decode | 2,138 s | 133,8 | 154,2 |

Metoda: osm operací stejného syntetického RGB PNG
2400×1600; dvě kola JPG/PNG/WebP/AVIF, resize na 1600×1067, quality 85,
AVIF heic:speed=8. Čas zahrnuje read/resize/write i kontrolní reread. Každý
benchmark běží v novém procesu a před měřením malým vstupem zahřeje všechny
čtyři kodeky. Druhý scénář má prokázané maxActive=2, první maxActive=1.

Paměť je peak celého procesu (včetně native), vzorkovaný po 20 ms; JSON navíc
uvádí OS process-lifetime peak working set a managed allocated bytes.
Proces měl ve dvou benchmarkových scénářích až 29/30 vláken včetně runtime,
přestože ResourceLimits.Thread=1 — nejde o limit počtu vláken celého procesu.
Výsledky nejsou limit aplikace ani benchmark reálných fotografií, nezahrnují
budoucí UI/frontu, nejsou statistickým průměrem více hostů a nelze je vztáhnout
na jiné AVIF quality/speed bez dalšího měření.

## Nativní distribuce a licence

Přibalená `Magick.Native-Q8-x64.dll` má 24 928 432 B, SHA-256
`D0A95D90AED4B7A0012C15363012639DB7F5F3099412027890E2C4305FAF63AA`.
Reprodukovatelný PE audit našel jen KERNEL32.dll, USER32.dll, ADVAPI32.dll a
api-ms-win-core-synch-l1-2-0.dll. Není nutné instalovat ImageMagick, ffmpeg,
Ghostscript ani samostatný balíček AVIF/WebP kodeků pro ověřené čtyři formáty.
Přímé importy nejsou úplná inventura dynamicky načítaného software; skutečné
načítání kodeků proto navíc ověřuje publikovaný proces. Test na tomto hostu
nenahrazuje novou čistou Windows VM ani test jiných architektur.

Probe build/publish přibalí úplný upstream `Notice.txt`, Apache License text
a doplněnou AOM Patent License ze source commitu uvedeného v Notice;
test kontroluje jejich přítomnost. Notice je čten přímo ze zamčeného NuGet
balíčku; obsahuje konkrétní verze a source commity nativních komponent.
Samotný licenční údaj NuGetu není licencí všech součástí DLL.

| Součást skutečného balíčku | Zjištěná licence / podmínka |
| --- | --- |
| Magick.NET / Core | Apache-2.0; zachovat licenci a attribution |
| ImageMagick 7.1.2-35 | ImageMagick License; přibalit licenci a attribution |
| JPEG: libjpeg-turbo 3.2.1 | IJG a BSD podmínky podle přibaleného Notice |
| PNG: libpng 1.6.59, zlib 1.3.2 | PNG Reference Library License v2, zlib; zachovat notices |
| WebP: libwebp 1.6.0 | BSD podmínky a attribution |
| AVIF: aom 3.15.2 | AOM/BSD a související patentní podmínky |
| AVIF kontejner: libheif 1.23.7 | LGPL v3 uvedená v přibaleném Notice; distribuce má další povinnosti |
| Barevné transformace: lcms 2.19.1 | MIT |
| Další části monolitické DLL | Notice obsahuje např. libde265, cairo, glib, lqr, raw, rsvg a další včetně LGPL; nelze je z licencí odstranit pouhým skrytím formátu v UI |

Zdrojové podklady: [Magick.NET licence](https://github.com/dlemstra/Magick.NET/blob/15.1.0/License.txt),
[release 15.1.0 a verze knihoven](https://github.com/dlemstra/Magick.NET/releases/tag/15.1.0),
[libheif COPYING](https://github.com/strukturag/libheif/blob/master/COPYING),
[libheif podporované kodeky a licence](https://github.com/strukturag/libheif#license).
Patentní podmínky a povinnost přiložit text:
[AOM PATENTS přesného přibaleného source commitu](https://github.com/ImageMagick/aom/blob/949b2083094619a8cf6491938d47e6c4804ed108/PATENTS).
Rozhodující inventura pro tento test je Notice konkrétního NuGet balíčku,
nikoli současný stav libheif main/master.

**Otevřená distribuční práce:** před produkčním šířením připravit odpovídající
source/notices nabídku pro přesnou nativní distribuci, její build/link podklady
a možnost nahrazení/relinkování podle příslušných LGPL podmínek. Samotné
přibalení Notice není automatické splnění všech LGPL povinností. Fáze A tuto
povinnost identifikuje a nevydává vývojový smoke balík za distribuční schválení.
Pro nynější interní ověření nevzniká technická překážka; před release je to
konkrétní položka B/E. Pokud bude nutná výhradně permisivní distribuce, je
třeba samostatně rozhodnout o jiném AVIF backendu nebo upraveném native buildu.
Nevytváří se automatická migrace.

Kontrola NuGet vulnerability zdrojů 17. 11. 2026 nehlásila u probe ani jeho
transitivních balíčků známé zranitelné balíčky. To není úplný audit všech
staticky přilinkovaných C/C++ komponent. Byla zvolena aktuální 15.1.0 včetně
oprav uváděných v release; aktualizace závislosti musí znovu spustit probe.

## Vlastní code review

- Ověřeny hranice: v produkčním src/ nejsou změny a k Magick.NET nevede
  reference z aplikace; knihovna bude bez WinForms. Nezvyšují se verze.
- Prověřeno vlastnictví: caller streamy zůstávají otevřené, child procesy jsou
  awaitované, callbacky nativního kódu nevyhazují řízené testovací výjimky,
  dispose následuje až po skutečném návratu. Úklid smí odstranit jen čerstvou
  označenou temp složku tohoto runneru.
- Opraveny testové předpoklady: prázdný ExifProfile se nepřidává před vyplněním;
  sRGB chunk je platná alternativa přesných ICC bajtů; lossless WebP kontroluje
  také nenulové RGB pod nulovou alfou. Tyto změny nejsou zamlčení chyby enginu.
- Charakterizační testy výslovně nezaměňují prokázané omezení za hotovou
  produkční ochranu. APNG/AVIF guard, vyšší hloubka, warnings, stream spooling
  a publisher jsou akceptační práce B/C, ne již implementovaná funkčnost.
- Benchmarky se změnami globálních limitů jsou izolované; report nepoužívá
  jen GC údaje jako celkovou paměť. Skript ověřuje i publikovaný proces a
  zamčený balíček, nemá destruktivní operace nad produkčními daty.

## Další fáze

Po schválení A: B — vytvořit společnou `RadimHub.ImageProcessing`, implementovat
validaci/preflight a odmítnutí animací/vyšší hloubky, barevnou/metadata pipeline,
sedm resize režimů, volitelný bílý ořez, file/stream kontrakty a bezpečné vlastní
výstupy. Podrobnosti a závislosti v návrhu a plánu. Dávková fronta a pracovní UI
do B nepatří. Bez schválení se další implementace zastavuje.
