# Image Converter — E1: integrační a stabilizační ověření

Datum 18. 11. 2026. Větev `feature/image-converter-0.2.0`, schválený základ
`5cb241a34deeff4d8c3ce99241d332ea521c1bfb` (D3b). D3/D3b jsou schválené.
E1 připravuje kandidáta pro review, **nepotvrzuje připravenost veřejného vydání**.
Image Converter zůstává 0.1.0, Shell 0.2.0, Rozcestník 1.11.0 / schéma 4.
Žádný merge, release, zvýšení verze, redesign ani změna produkčního kódu.

## Metoda a skutečně provedená práce

Podle následného výslovného pokynu uživatele se již provedené testy neopakují.
Převzata je konkrétní evidence A–D3b; původní výsledky se nevydávají za nový
běh E1. Kontrola `git diff 5cb241a -- src` je prázdná. Změny C# jsou pouze
nový test dlouhodobějšího zpracování a samostatné testovací entry pointy;
žádná původní assertion se neodstraňuje ani neoslabuje.

Nově: Release build, cílená diagnostika symlink oprávnění, osm smíšených dávek
v jednom procesu s měřením paměti/handles a hashů, finální skutečné screenshoty,
inventarizace balíčku/notices a aktuální NuGet advisory kontrola. Vše přes CMD,
fixture pouze v privátním TEMP. Pomocný audit používá Python standard library,
nikoli PowerShell; není závislostí aplikace.

[Kompletní evidence a logy E1](evidence/image-converter-e1/README.md) obsahují
nové měření, SHA-256 vstupů/výsledků, manifest převzatých logů/JSON a přesné
podklady distribučního auditu. Dílčí neúspěšné kompilace při přípravě nového
testu byly opraveny (kvalifikace Timer a namespace Drawables); finální build
prošel s **0 warnings / 0 errors**. Nová integrační zkouška **1/1**, samostatný
screenshotový scénář **1/1**. Nejde o nové spuštění všech 383 regresí.

## Převzatá funkční a bezpečnostní matice

| Požadavek E1 | Existující skutečný důkaz / konkrétní scénáře |
| --- | --- |
| Všech 16 JPG/PNG/WebP/AVIF dvojic | B119: `B2 public conversion matrix`, čtení výstupů, rozměry a barevné patche; [JSON](evidence/image-converter-d2d/b119.json) |
| Sedm resize režimů, upscale a neplatné kombinace | B2 exact dimensions none/fit/width/height/percent/pad/crop, refusal conflicting/upscale; stejná sada B119 |
| JPG quality, PNG compression, WebP lossy/lossless, AVIF | B3 quality, exact RGBA i hidden color, compression mění bajty a zachovává pixely; AVIF se neoznačuje za RGB lossless |
| EXIF, ICC/sRGB, CMYK | B3 osm EXIF orientací, normalizace jednou; B2 AdobeRGB transformuje samples, profilovaný CMYK a odmítnutí bez profilu |
| Metadata/GPS, alfa/bílá, trim | B2/B3 opt-in a stripping, alfa-aware resize, bílé JPG pozadí, threshold/padding, ochrana jednolitých a průsvitných obrazů |
| Poškozené/nepodporované vstupy, limity | B119 Preflight/Boundary/StreamAndFile testy, animace a vyšší bitové hloubky odmítnuty; [report B](IMAGE_ENGINE_PHASE_B.md) |
| 3 výstupní režimy, Skip/Number/Overwrite | C37 + D2 engine, včetně původních cílů, race a source aliasů; [C37](evidence/image-converter-d2d/c37.json), [D2](evidence/image-converter-d2d/d2-engine.json) |
| Hardlinky, junctions, case/duplicate cesty | C37 / C4 skutečné file-ID, piny, aliasy, race a rollback; [C4](evidence/image-converter-d2d/c4.json) |
| Symlinky | Historické C37 skutečné úspěšné testy; současný host nedovoluje fixture, viz samostatná kapitola |
| Změna/mizení zdroje nebo adresáře | D2 materialized tree, changed bytes, missing source/protected source a odmítnutí před publikací |
| Stejně pojmenované kořeny, vybraný retry | D2d engine 8/8 a UI 5/5; [engine + hashe](evidence/image-converter-d3/d2d-engine.json), [UI](evidence/image-converter-d3/d2d-ui.json) |
| Cancel při read/encode/write, cleanup, zavření | C37 native gates a TaskService, D2 UI; testy čekají na skutečný návrat, nikoli pouze progress |
| Odmítnuté zavření, timeout a dispose | 47 UI regresí Shellu/Rozcestníku + LifecycleTests; [úplný D3b log](evidence/image-converter-d3b/remaining-regressions.log) |
| Navigace, motiv, drawer během dávky | D3 Navigation/BatchProgress, D2 UI; pozdních 100 % neodemkne dávku před Completion |
| Dark/Light, minimum, klávesnice, dlouhé názvy, 100–200 % | 48 logických geometrických kombinací a původní focus/accessibility testy; [D3b UI JSON](evidence/image-converter-d3b/d3b-ui.json) |
| Tisíce řádků, preview a odezva | D1 5 000 reálných souborů, 24MP preview a 40 náhrad bitmap; [měření D3](evidence/image-converter-d3/d1-measurements.json) |
| CSV struktura, publikace, ochrana souborů | D2 UTF-8/34 polí/quotes/CRLF, souběh, cancel, no-replace a odmítnutí SMB; formula injection není tímto vyřešena |

Poslední úplný běh D3b zůstává **381/383**, se dvěma selháními při vytvoření
symlink fixture. Starší C37 úspěch je samostatný historický důkaz, nikoli
přepsání těchto dvou selhání. B119 119/119, služby 61/61, UI 47/47, C4 21/21,
D1 29/29, D2 18/18 + UI 22/22, D2d 8/8 + UI 5/5, D3/D3b 16/16.

## Přesná příčina symlink selhání

Oba původní testy volají `CreateSymbolicLinkW(..., 2)` před vlastními engine
assertion. V prvním se zaznamenal Win32 1314; druhý selhal na téže operaci
bez textu Win32. Nový izolovaný probe ověřil příznaky 0 i 2: **oba vracejí
1314 (ERROR_PRIVILEGE_NOT_HELD)**. Aktuální token neobsahuje
`SeCreateSymbolicLinkPrivilege`; registry hodnota pro Developer Mode chybí.
Neměnila se práva, registry, bezpečnostní politika ani Developer Mode.

Není dodaný jiný oprávněný Windows runner. Opakování původních dvou scénářů
zde by znovu skončilo před enginem, proto se po upřesnění uživatele neprovádí.
Na budoucím oprávněném hostu je připraven příkaz:

```cmd
dotnet run --project tests/RadimHub.ImageBatch.Tests -c Release -- --e1-symlinks
```

Spustí **přímo dva původní testy beze změny assertion**, tedy nejen vytvoření
odkazu. Přebíraný `image-converter-d2d/c37.json` je obsahuje jako úspěšné:
deduplikace přes skutečný symlink/junction cyklus a odmítnutí výstupního symlinku
s kontrolou SHA-256 zdroje. Engine se od D2d nezměnil. Pro aktuální host ale
zůstávají tyto scénáře **neověřené**; celá regrese není prohlášena za zelenou.

## Nová smíšená zátěž a měření

Jeden proces, 200 obrázků ve čtyřech formátech a různých rozměrech, jeden
poškozený PNG a jeden 6000 × 4000 PNG v každém kole. Šest celých dávek a dvě
zrušení po prvních pěti skutečně dokončených výstupech; různé výstupní formáty.
Žádné engine mocky nebo fault hooky. Kontrola všech originálů i všech dosud
publikovaných výsledků po každém kole, kontrolní decode každého nového výsledku.

| Měření | Výsledek |
| --- | --- |
| Doba včetně kontrol / počet kol | 148,364 s / 8 |
| Dokončené / chybné / zrušené položky | 1 216 / 6 očekávaných poškozených / 394 |
| Plná kola včetně decode/hash kontrol | 19,21–29,55 s; 6,80–10,46 dokončených obrázků/s |
| Peak aktivních pracovníků / fronty | 2 / 3, v mezích konfigurace |
| Vzorkovaný peak private / working set | 205 729 792 / 231 981 056 B |
| Peak managed heap / cumulative managed allocations | 10 183 424 / 2 710 392 496 B |
| Private po prvním plném kole / na konci | 32 501 760 / 35 299 328 B |
| Handles peak / po prvním kole / konec | 756 / 304 / 317 |
| Temp / native cache po kolech | Bez zbylých souborů; admission opět 2 |

25ms sampler měří celý proces včetně native. `private - GC heap` je jen
proxy zahrnující i CLR/JIT/fragmentaci, **nikoli přesné native allocated bytes**.
Cumulative managed allocations nejsou živá paměť. Hashovací test sám drží
rostoucí slovník hashů výsledků; konečné handles zahrnují runtime/native warmup.
Nové měření nedokazuje hodinovou stabilitu ani absolutní absenci leaků.
Po skutečném dokončení jsou ověřeny admission, temp a cache. Naměřená krátká
řada neposkytuje důvod měnit architekturu, limity nebo přidávat optimalizaci.

Porovnání s A: původních 8 operací 3,84MP mělo 5,132 s sequential / 2,856 s
parallel, peak private 77,6 / 98,9 MiB; samostatných 24MP → 6MP mělo 2,138 s
a peak private 133,8 MiB. C měřila 2 000 drobných souborů za 23,269 s,
handles 388 → 392. E1 má jiný host, větší mix, plánování a SHA/decode kontrolu;
tyto časy **nelze použít jako tvrzení zrychlení nebo regrese**. D1/D3 import
5 000 PNG: 17,532 s, nejhorší UI mezera 78 ms; 24MP preview 1,565 s / 31 ms.
Tato UI měření jsou převzatá, nikoli nový benchmark E1.

## CSV, licence, SMB a vydání

[Samostatný návrh rozhodnutí a E2 dokumentace](IMAGE_CONVERTER_E1_DECISIONS.md)
popisuje konkrétní výchozí fail-closed CSV bez změny hodnot, případný explicitní
raw export a budoucí XLSX. **Žádná z těchto politik není implementována.**

Inventura znovu ověřila původní DLL a plný Notice, Apache a AOM texty ve build
výstupu. Převzato skutečné B ověření 42 zdrojových archivů. Jeho manifest není
samotným distribučním source kitem. Zkontrolovány pinned native workflow/build
skripty; MSVC/VS2026 toolchain zde není. Nezávislý rebuild/relink se neprovedl;
náhrada DLL s jiným hashem jej nenahrazuje. Aktuální NuGet zdroj nehlásil
zranitelné balíčky; to není audit všech staticky zahrnutých C/C++ komponent.

Remote profil zůstává uzavřený. Neexistuje dodaný vzdálený SMB export; loopback
ani interní testovací scope nejsou kvalifikace vzdáleného NAS. Ověřené odmítání
nepodporovaných operací se nemění. Tento bod neblokuje místní funkčnost.

| Otevřený bod | Dopad |
| --- | --- |
| CSV formula injection a schválení politiky | Blokující rozhodnutí pro běžné vydání se současným exportem |
| Konkrétní LGPL řešení monolitické DLL, source/relink kit, independent rebuild | Blokuje schválení veřejné distribuce; výsledek se nepředstírá |
| Dva symlink scénáře na současném hostu | Brání označení místní regresní sady za plně úspěšnou; historické úspěchy evidovány |
| Skutečný vzdálený SMB / C4d | Blokuje remote profil, nikoli samotnou místní funkčnost |
| Fyzická DPI 120/144/192 a přechody mezi monitory | Neověřené; logická matice je nenahrazuje |
| Ruční pickery / Explorer / čistá Windows VM | Neověřené, musí být uvedeny v kvalifikačních omezeních |
| Hodinová endurance | Nad rámec nové 148s zkoušky, bez tvrzení dlouhodobé certifikace |

## UI, vlastní review a předání

Nové screenshoty jsou PrintWindow ze skutečného MainForm, 1440 × 900 client px
a skutečné minimum; Dark/Light, oba panely, běžící dávka a dokončené výsledky.
Kontrola viděla Stav za názvem, čitelné deaktivované popisky, zámek během práce,
po dokončení 0 aktivních úloh a Připraveno / Náhled: Dokončeno. Schválený design
D3b se nemění. Logická 100–200% geometrie i klávesnice jsou převzaté z D3b.

Vlastní code review: porovnány `src` a verze se schváleným základem; přečten
publisher a engine lifetime (piny do konce, Task.WhenAll, token před publikací,
TxF pro existing NTFS overwrite, Uncertain bez automatického mazání/retry).
Nenalezena nová prokázaná produkční chyba k opravě. CSV riziko je potvrzené
a úmyslně ponechané pro schválení. Nový test nemění globální limity, nesahá na
osobní data, hash kontroluje originály i dřívější výstupy a neoznačuje cancel
za úspěšnou konverzi. Sampler a testovací zdroje se uvolňují po dokončení práce.

E1 končí samostatným commitem a push na pracovní větev. Vzdálený HEAD a čistý
strom se ověří po push. E2, zvýšení verze na 0.2.0, release a merge do main
vyžadují nové samostatné schválení.
