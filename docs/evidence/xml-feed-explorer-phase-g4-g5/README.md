# G3 Hardening + G4 + G5 – společný report

Dokončeno 30. 11. 2026 na větvi `feature/xml-feed-explorer-ui`, bez změny
produktových verzí a bez merge do main. Výsledkem je implementace připravená
k nezávislému technickému review, nikoliv finální produktové vydání H.

## Výsledek

- **G3:** samostatné rozměry úplnosti evidence, správná klasifikace doložených
  prázdných hodnot a přesná relativní poloha desetinných hodnot grafu.
  [Podrobnosti](../../XML_FEED_EXPLORER_PHASE_G3_HARDENING.md).
- **G4:** tabulkový import, 1–4 složky identity, volba feedů/skupin, libovolná
  dostupná sémantická pole, globální a individuální priority, konzervativní
  výběr, konflikty, podmíněné jednotky, stránkovaní kandidáti, ruční zásahy,
  zachování vstupů, globální filtry, souhrn a pojmenované předvolby.
  [Architektura, pravidla a rozpočty](../../XML_FEED_EXPLORER_PHASE_G4.md).
- **G5:** společný proudový XLSX/CSV backend, typované buňky, bezpečnost textu,
  profily a náhled, vícehodnotová pole, propojené dlouhé údaje, provenance,
  pravdivá diagnostika a bezpečné publikování souboru. Adaptéry pokrývají
  XML prohlížeč, strukturu, hledání, hromadné hledání, porovnání, duplicity,
  kvalitu, strukturální monitoring, obě historie a G4.
  [Formáty, technologie, rozsahy a omezení](../../XML_FEED_EXPLORER_PHASE_G5.md).

CSV/TSV, schránka a XLSX zachovávají původní pořadí i duplicitní vstupní
řádky. XLSX import neprovádí vzorce, makra ani externí načítání a výslovně
upozorňuje na číselné identifikátory s neobnovitelnými nulami či přesností.
Sémantická pole používají stabilní GUID společného schématu; nevzniká
nový katalog ani mapovací engine. Zdroje, generace, původní/interpretované
hodnoty a ruční zásahy zůstávají doložitelné. Výstup je pracovní analýza,
nikoliv automaticky sloučený produktový katalog.

## Nově provedené kontroly

| Kontrola | Výsledek a skutečný rozsah |
| --- | --- |
| Release build | Shell a celý Windows x64 obsah úspěšně publikován; izolovaný worker má vlastní runtime |
| `g3-hardening` | PASS: šest rozměrů evidence, neúplné identity, souhrn/filtry, prázdné hodnoty, mapování, přesná škála a piny |
| `g4` | PASS: 10 000 vstupů, duplicity, nuly, prázdné buňky, pořadí, složený klíč, více feedů, priority polí, konflikty, fyzika, historické a předpokládané jednotky, sjednocení, ruční výběr/zadání/reset, FillEmpty, explicitní NA pravidlo, omezený výsledek, aktivace nové generace a uvolnění pinů |
| `g5` | PASS: skutečné XLSX/CSV soubory, typy včetně booleanu, přesnost, Unicode, tabulátor/LF, formula injection, dlouhé hodnoty, profily, kolize, zrušení, zachování původního souboru, úklid a zpětný XLSX import |
| `g5-faults` | PASS: skutečně zamčený cílový soubor, nedostupný adresář a chyba čtení zdroje; zachování původního souboru a úklid |
| Adaptéry G5 | PASS: malé skutečné integrační exporty pro porovnání, duplicity, kvalitu, strukturu, historie, časovou řadu, hledání a XML prohlížeč; G4 také celek přes všechny stránky, globální filtr a výběr řádků |
| Schéma Open XML | Čtyři reprezentativní soubory bez chyb validátoru `DocumentFormat.OpenXml` 3.3.0; tato závislost je pouze v pracovní validační pomůcce, nikoliv produktu |
| Publikovaný Shell | PASS: jeden kombinovaný scénář G3/G4/G5, oba motivy, nativní DPI 96, syntetická data, skutečný export, zrušení a shutdown bez zbývajících pinů |
| Konfigurace profilů | PASS: překročení limitu 512 KiB odmítnuto, předchozí platný soubor zachován |
| Microsoft Excel | PASS: skutečně otevřený XLSX, 13 kontrol typů, hodnot, záhlaví a počtů; Excel 16.0 build 20625, DPI 96 |
| Systémová schránka G3 | PASS: skutečné vložení historické hodnoty `79228162514264337593543950335` do prázdného syntetického sešitu Excelu jako přesný text |

Algoritmické kontroly jsou oddělené od integračních kontrol. G4 používá
existující `HistoryChecks.Fixture`; unitové scénáře zásahů, priorit a důkazů
nepotřebují nový worker pro každou kombinaci. Omezení fyzikálního důkazu se
testují pouze cílenou úpravou syntetické databáze, nikoliv skutečných indexů.
Všechny testovací adresáře leží v ignorovaných `artifacts/`.

Strojové výsledky: [checks.log](checks.log), [UI průchod](ui-result.json),
[Excel kontroly](excel-checks.json), [Excel prostředí a hash vstupu](excel-environment.json),
[build a hashe](build.json), [měření](performance.json).

## Společné cílené měření

10 000 vstupních řádků, 800 různých identit, 3 feedy, 2250 připravených
indexovaných záznamů a 15 sémantických polí; chybějící údaje, konflikty,
ceny, zásoby, logistika a vícehodnotová galerie. Indexace fixture proběhla
před měřením. Nešlo o nový velký XML benchmark ani opakovanou kvalifikaci
akvizice nebo indexace.

| Veličina | Naměřeno |
| --- | ---: |
| Dohledání | 1183 ms |
| Výběr a materializace výsledků | 3223 ms |
| Celkem G4 | 4460 ms |
| První backendová stránka, 64 řádků | 40,84 ms |
| Další backendová stránka, 64 řádků | 30,33 ms |
| XLSX, celý výsledek 10 000 řádků | 6005,24 ms |
| CSV, celý výsledek 10 000 řádků | 6957,58 ms |
| Pracovní paměť backendu před měřením | 82 829 312 B |
| Nejvyšší vzorkovaná pracovní paměť | 120 782 848 B |
| Nárůst pracovní paměti | 37 953 536 B, přibližně 36,2 MiB |
| Analytické dočasné úložiště | 20 193 280 B |
| Výsledné XLSX / CSV | 1 700 474 B / 5 675 830 B |
| Zrušení během zápisu | 2,47 ms |

Paměť se vzorkovala po 25 ms v backendovém procesu. Stránkové časy jsou
časy backendového API, nezahrnují kreslení Shellu ani Excelu. Relace
nepřekročila rozpočty. Opakované pracovní běhy při opravách nejsou vykazovány
jako další finální benchmarky; tabulka a `performance.json` obsahují poslední
společné měření implementace `c57a041`. Následující `e667539` mění jen ochranu
souboru nastavení, její test a test boolean buňky; měřený backend/exportní
kód a závislosti jsou nezměněné, proto se měření znovu neopakovalo.

## Vizuální evidence

Osm snímků je skutečný `PrintWindow` publikovaného Windows Shellu nebo jeho
modálních oken, nikoliv webový mockup či AI obrázek. Devátý snímek je skutečné
okno Excelu; zachycená oblast vynechává titulkovou oblast účtu Office.
Všechny snímky mají nativní DPI **96** a obsahují pouze syntetická data.

1. [Vstupní tabulka](screenshots/01-vstupni-tabulka.png)
2. [Feedy a mapování identity](screenshots/02-zdroje-a-identita.png)
3. [Pravidla a priorita zdrojů](screenshots/03-priorita-zdroju.png)
4. [Výsledky obohacování](screenshots/04-obohacene-vysledky.png)
5. [Konflikt a kandidáti](screenshots/05-konflikt-a-kandidati.png)
6. [Profil a vlastní záhlaví](screenshots/06-exportni-profil.png)
7. [Náhled exportu](screenshots/07-nahled-exportu.png)
8. [Tmavý motiv a globální filtr](screenshots/08-tmavy-motiv.png)
9. [Skutečně otevřený XLSX v Excelu](screenshots/09-skutecny-excel.png)

Vizuálně se kontrolovaly oba motivy, čitelnost, kontrast, označení konfliktů,
stránkování, sbalení konfigurace přechodem na výsledkový krok a sbalitelné
pokročilé nastavení exportu. Artwork se neměnil. Vyšší nativní DPI a fyzické
přesuny mezi monitory zůstávají kvalifikací H.

## Převzatá evidence a neprovedené kvalifikace

Předchozí kvalifikace G1/G1.1, G2/G2.1, G3.1, F5.1 a F6.2 platí pro
nezměněné společné algoritmy cenového kontextu, srovnatelnosti, jednotek,
schránky, akvizice a indexace. G4 je používá přímo; `ComparisonRules` se
v této práci mění pouze zpřístupněním stávající přesné škály grafu.
Veřejný limit běžného porovnání zůstává 12 polí; interní rozpočet 32 se
používá pouze v G4. Nové konzumenty ověřují výše uvedené cílené testy.

Neopakovala se úplná regrese všech modulů, úplná kvalifikace G1–G3,
F5.1, normalizace jednotek, dlouhodobé zátěže ani distribuční benchmarky.
Nebyly inventarizovány skutečné dodavatelské feedy. Tyto testy nejsou
vykazované jako nově úspěšně provedené. Rozsah odpovídá novým G4/G5,
třem cíleným opravám a skutečně změněným analytickým konzumentům.

Zbývající kvalifikační rizika: reálné síťové souborové systémy nebyly
samostatně testovány, stejně jako nedostatek fyzického místa na disku;
chyby se propagují bezpečným zápisovým protokolem. Nebyly nově vyčerpány
všechny mezní kombinace každého adaptéru ani všechny kombinace cenových
předpokladů v G4; sdílená pravidla jsou převzatá a omezení jsou viditelná.
Celková RSS procesu nemá tvrdý systémový limit, omezené jsou datové
podklady a proudový writer. CSV z principu nezaručuje typy při běžném
otevření v Excelu. Porovnávací adaptér exportuje souhrnné řádky identit,
nikoliv kompletní matici každé detailní hodnoty. Rozsahy ostatních adaptérů
jsou výslovně popsané v dokumentaci G5 a v dialogu.

## Build, Git a předání

Spouštěcí soubor: **`artifacts/current/RadimHub.Shell.exe`**, kompletní
Release pro Windows x64. Worker je v `artifacts/current/XmlWorker/` včetně
`System.Private.CoreLib.dll` a `includedFrameworks` v runtimeconfig.
Shell používá nainstalovaný desktop runtime; worker má svůj soukromý runtime.
Hashe konkrétního předaného obsahu jsou v `build.json`.

| Commit | Účel |
| --- | --- |
| `1f43fd6eb07dc1e42d33022f5ad8149c1e301de6` | G3 Hardening |
| `eb559e7a1c5416ad25a9299ea829999390217301` | G4 backend a pracovní plocha |
| `c57a041534b16763d3f6b1911c98934926b85e39` | G5 exportní centrum, adaptéry a společné ověření |
| `e6675398e1b9226d4a4c271ac6528ab685f325ad` | Ochrana původního nastavení při překročení velikostního rozpočtu |

[Porovnání implementace s výchozím commitem](https://github.com/Boomhomer/RadimHUB/compare/9d4fca3a73f66cdeaedf7b8665616cc5e57182f1...e6675398e1b9226d4a4c271ac6528ab685f325ad).
Následující commit ukládá finální evidenci a cílené testy chyb zápisu. Jeho SHA a skutečný
vzdálený HEAD uvádí závěrečný report v konverzaci po ověření push.

Verze XmlFeeds a XmlFeedExplorer zůstávají 0.1.0 podle výslovného zákazu
zvyšování verzí. Nové funkce by při budoucím schváleném vydání odpovídaly
MINOR; samotné opravy G3 PATCH. Shell 0.3.0 a ostatní komponenty nemají
nové produktové vydání; zde se pouze sestavují závislosti.

Lokální main zůstal `4d6f6ff9f343721275936c770f1c2348b249f929` a vzdálený
main `b62bc471006ef17f46ab4c35b8fae43751debf2c`. Na vstupu již existovaly
změny dvou `packages.lock.json`; zůstaly zachované mimo commity. Proto
pracovní strom není vydáván za zcela čistý. AGENTS.md, roadmapa, artwork
a zdrojové soubory ostatních modulů se neměnily. Žádné skutečné exporty,
přístupové údaje ani pracovní dokumenty nejsou součástí Git evidence.

Odstranění vlastních regenerovatelných build adresářů a nahrazených
syntetických UI fixture automatická kontrola odmítla (`blocked by policy`),
i po ověření konkrétních cest, vlastníka a nepřítomnosti přesměrování.
Mezivýstupy proto zůstávají v ignorovaných `artifacts/g3-hardening/` a
`artifacts/g4-g5/`; nejde o další klon ani worktree. Uživatelský spouštěcí
bod zůstává pouze `artifacts/current/RadimHub.Shell.exe`.
