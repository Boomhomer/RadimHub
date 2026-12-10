# Harvester – RH-078

Schválený plán 10. 12. 2026. Připravovaný modul, implementace nezahájena; konkrétní priorita po auditu. Calendar → Backup V2 zůstává bezprostřední prioritou. Harvester není správce stahování napojený na prohlížeč, ale specializovaný nástroj pro dávkový sběr, zpracování a pojmenování produktových podkladů.

## 1. Referenční implementace a rozsah

[FileDownload](https://github.com/Boomhomer/FileDownload), referenční snapshot [b1a42e6](https://github.com/Boomhomer/FileDownload/tree/b1a42e611b8836b891950b9bf3695cc764b9ef78). Předběžně zkontrolovány README, hlavní skript, struktura služeb a 59 Python souborů v handlers (nejde o počet domén), xlsx_reader, config a image_processor. Úplný audit teprve HV-00. Původní aplikace zůstává samostatná a funkční; žádná změna jejího repozitáře.

Cíl: zachovat funkční chování, všechny implementované zdroje, regionální varianty, výjimky, fallbacky, pravidla pořadí a výstupů. Nedostupné nebo omezené weby neoznačovat za ověřené. Nezavádět nový obecný download manager, browser extension ani automatické sledování prohlížeče.

## 2. Pracovní postup

Hlavní cesta: Excel Ctrl+C → Harvester Ctrl+V → kontrola → spuštění dávky. Editovatelná tabulka SORT_KOD, EPREL, URL 1 až N; import existujícího INPUT.xlsx jako plnohodnotná alternativa. Zachovat textové identifikátory včetně nul; záhlaví rozpoznávat jen jednoznačně, jinak náhled/mapování. EPREL nepovinné kladné celé číslo; URL nezávislé na EPREL. Podpora více URL v buňce oddělených středníkem podle referenčního kontraktu, prázdných buněk a proměnlivého počtu sloupců. Řádky bez zdrojů přeskočit s přehledem; neplatné EPREL nesmí blokovat platné URL. U XLSX číst skutečný cíl hyperlinku, ne popisek. Schránka: kvalifikovat TSV, HTML a metadata hyperlinků, nezaměňovat popisek za URL; při ztrátě odkazu nabídnout import XLSX. Formulové odkazy a hraniční případy ověřit auditem. Žádné tiché ztráty řádků.

Navržené části: Pracovní seznam, Výsledky, Historie běhů, Podporované zdroje, Nastavení. Ruční editace, přidávání dávek, kopírování zpět, validace, filtry. Trvalý seznam a historie oddělené od neměnného snímku běhu; přesný rozsah, ochrana citlivých URL a retenční politika k auditu. Předávání Synapse/Prism později přes RH-014, nikoli přímé závislosti modulů.

## 3. Výstupní kontrakt SORT

- První produktový obrázek ID.jpg, další ID_1.jpg, ID_2.jpg atd. Skutečné pořadí zdrojů, číslování a výjimky pro více URL, cloudové složky a opakování přesně zmapovat v HV-00. Zachovat determinismus i při paralelním stahování.
- Výstup downloaded/YYYY_MM/YYYY_MM_DD/HH-MM-SS/, kolize běhů přípona _1, _2 atd.; el_stitky/ID.jpg a infolisty/ID.pdf. Protokoly logs/YYYY_MM/YYYY_MM_DD/ (download_log, run, fail_log). Automaticky otevřít výslednou složku a při trvalé chybě chybový log podle stávajícího workflow.
- Produktové fotografie JPEG Q90, nejdelší strana max. 1000 px, průhlednost na bílé, téměř bílé okraje práh 250, pad 2 px, Lanczos při zmenšení. Neobrázkové soubory bez obrazové konverze. Shodu obrazového výstupu definovat tolerancí, ne předpokládanou bajtovou identitou různých kodeků.
- EPREL samostatně: energetický štítek z PNG 300 DPI do JPG Q80 bez zmenšení, český informační list PDF (validace), pojmenovat SORT_KOD. Chyba jednoho dokumentu neblokuje druhý ani URL. Přesná pravidla přeskakování existujících validních výstupů a opakování kvalifikovat.
- Referenční konfigurace 5 souběžných stahování, MAX_RETRIES=3 (přesnou sémantiku počtu pokusů ověřit), backoff, deduplikace URL a rozmístění výsledků ke všem položkám. Ochranný limit 100 MiB pro paměťové zpracování souboru, zvláštní potvrzení velkých obrázků z Drive nad 50 MiB, diskové zpracování velkých obrázků. Nezaměňovat s budoucím celkovým paměťovým rozpočtem.
- Opakování neúspěšných zdrojů bez původního Excelu, import současného fail-logu posoudit a ověřit; částečné galerie a jednotlivé EPREL dokumenty dle referenční logiky. Nepřepisovat staré běhy.

## 4. Architektura a migrace

Cílový směr C#/.NET 10/WinForms, postupná migrace. HV-01 rozhodne po auditu, zda čistě nativní migrace nebo dočasný izolovaný Python worker (verzovaný kontrakt, řízení procesu, rušení, závislosti, portable distribuce, licence, bezpečnost). Nezahazovat existující know-how a nepřepisovat vše jedním krokem. Python slouží jako referenční oracle.

### 4.1 Závazná pravidla postupné migrace (schváleno 10. 12. 2026)

- **Průběžná synchronizace s FileDownloadem:** Python aplikace zůstává během vývoje funkční a může se dále rozvíjet. HV-00 zaznamená přesný referenční commit; migrační katalog eviduje u každého zdroje, služby a relevantního společného pravidla stav portu, ověřený Python commit, odpovídající změnu C# a důkazy funkční shody. Před každou další migrační vlnou a závěrečnou kvalifikací porovnat aktuální referenční větev FileDownloadu s naposledy zpracovaným commitem, zaevidovat nové adaptéry, opravy a změny kontraktů, vyhodnotit jejich dopad a promítnout je do portu i testů. Neuzavírat paritu na zastaralém snapshotu bez vypořádání rozdílů; pro HV-11 stanovit a zdokumentovat konečný referenční commit.
- **Nativní cílová architektura:** produkční Harvester je modul C#/.NET 10 bez požadavku na instalaci či distribuci Pythonu, Python balíčků nebo spuštění původního skriptu. Trvalý hybrid není cílem. Případný izolovaný Python worker smí být pouze dočasnou vývojovou pomůckou, pokud jeho přínos prokáže HV-01 a bude samostatně schválen včetně plánu odstranění; nejpozději před produkční integrací musí být odstraněn. Potřebné nativní či prohlížečové závislosti se posoudí nezávisle v rámci portable kvalifikace.
- **Produkční integrace až po kvalifikaci:** implementovat a ověřovat po logických blocích na pracovní větvi; dílčí porty a testovací sestavení nejsou produkčním vydáním. HV-10 může připravit integraci Shellu pro testování na pracovní větvi. Aktivní produkční modul se začlení do `main` až po dokončení HV-11, vypořádání migračního katalogu, doložení funkční shody s dohodnutým referenčním commitem, ověření nativní distribuce bez Pythonu, závěrečné regresi a samostatném schválení vydání a merge uživatelem. Do té doby zůstává FileDownload provozní alternativou a případná karta Připravujeme neaktivní.

Shell / modul UI → orchestrace dávek → zdrojové adaptéry (galerie, přímé soubory, cloud/DAM, EPREL) → transport a zpracování. Posoudit reuse ImageDownloading (RH-043), ImageProcessing, FileNaming (RH-045), Contracts/TaskService, Controls, Storage, Profiles a Backup/Restore. Bez přímých odkazů na jiné moduly či Core/Integration/Shell z modulu. Nepředpokládat, že stávající knihovny již umějí všechna pravidla Pythonu. Obecnou archivační infrastrukturu posoudit podle skutečných potřeb a Backup V2/Singularity; žádné předčasné duplikace.

Katalog zdrojů: domény a cesty, rozpoznání, zdroj dat, pořadí a filtrace galerie, varianty, fallback, autentizace, limity, test fixture, stav parity, datum živého ověření, známé chyby. Zahrnout Google Drive, SharePoint, Dropbox, Nextcloud, Úschovnu, WeTransfer, TransferNow, SendGB, Bynder, další služby a EPREL. Chromium/Playwright je interní pomocný mechanismus, nikoli integrace do uživatelova prohlížeče.

Bezpečnost: validace typu, cest a názvů, kontrolované přesměrování a síťové hranice, limity souborů/dekódovaných pixelů/archivů, souhrnný rozpočet paměti, ochrana proti kolizím a neúplným zápisům, bezpečné rušení a korektní stav částečné galerie. Izolované relace, cookies a přístupové údaje neukládat do běžných logů, exportů či záloh; neposílat tajné URL do Gitu ani testovacích vzorků. Audit ověří bezpečné uložení přihlašovacích údajů a redakci diagnostiky. Zálohovat konfiguraci a profily dle schváleného rozsahu; produktové výstupy nejsou automaticky součástí systémové zálohy. Zásady Backup V2, volitelných cílů a obnovy respektovat, neměnit společný engine kvůli Harvesteru bez schválení.

## 5. Etapy

| Blok | Rozsah | Odhad /10 |
| --- | --- | ---: |
| HV-00 | Audit FileDownloadu: úplný soupis zdrojů, služeb, testů, naming, formátů, závislostí a rizik | 5 |
| HV-01 | Architektura, datový model, kontrakty a rozhodnutí o migraci/reuse | 6 |
| HV-02 | Transport, souběh, retry, deduplikace, rušení, bezpečná publikace | 7 |
| HV-03 | Migrace produktových galerií po skupinách adaptérů, parity fixtures | 9 |
| HV-04 | Cloudové/DAM a speciální zdroje, autentizace, browser fallback | 9 |
| HV-05 | EPREL dokumenty a jejich samostatné výsledky | 5 |
| HV-06 | Obrazové zpracování, pořadí, pojmenování a struktura SORT | 7 |
| HV-07 | Pracovní prostor, přímé vložení Excelu, XLSX a validace | 6 |
| HV-08 | Orchestrace, průběh, rozsahy a rušení dávek | 7 |
| HV-09 | Výsledky, historie, retry, export a trvalý pracovní seznam | 6 |
| HV-10 | Shell, vizuální identita, nastavení, profily, Backup V2 | 5 |
| HV-11 | Parita, bezpečnost, výkon, vizuální kvalifikace, úplná regrese, vydání | 7 |

Celková předběžná náročnost 8/10. HV-03 a HV-04 rozdělit na menší bloky podle katalogu. Závislosti a případné vertikální řezy upřesnit v HV-01; žádné zahájení bez samostatného schválení.

## 6. Akceptace a otevřené body

Prioritní funkční požadavky: přímé vložení Excelu, existující INPUT.xlsx, zachování podporovaných zdrojů, EPREL, pojmenování/struktura, obrazová parita v definované toleranci, více URL na položku, opakování neúspěšných stažení. Rozsah řízení a rušení dávek, trvalého pracovního seznamu a integrace profilů/záloh upřesnit při auditu. Bezpečné rušení a závěrečná kvalifikace podle AGENTS.md nejsou volitelné technické garance. Přesný stav individuálních zaškrtnutí v předchozí interaktivní ukázce nebyl ověřen; požadavky se tím nevyřazují.

Testovací matice: syntetické/offline fixtures, deterministické pořadí a názvy, kombinované vstupy a EPREL-only, neplatné vstupy, více položek se stejnou URL, částečné výsledky, retry, kolize, restart, zrušení, síťové chyby, velké soubory, zabezpečení a izolace. Živé zdroje samostatně kvalifikovat a datovat; změna webu není automaticky chyba portu. Výkon změřit vůči Pythonu a stanovit limity v HV-01. Před vydáním úplná regrese, oba motivy, DPI, portable distribuce a schválení verzí dle AGENTS.md.

## 7. Dokumentace a stav předání

Tento dokument je schválený výchozí plán. HV-00 vytvoří HARVESTER_AUDIT.md a HARVESTER_SOURCE_CATALOG.md; HV-01 HARVESTER_ARCHITECTURE.md a zpřesní tento plán; HARVESTER_PARITY.md vzniká průběžně, HARVESTER.md před vydáním. Ikona a vlastní vizuální identita podle MODULE_DESIGN_GUIDELINES, budoucí neaktivní karta Připravujeme (UI zatím neměnit).

Dokončeno: plánování, předběžná inventarizace a schválené zpřesnění migračních pravidel v kap. 4.1 (10. 12. 2026). Zbývá: úplný audit, rozhodnutí o architektuře a všechny implementační bloky. Žádný produktový kód, verze ani sestavení se nemění. Testy aplikace se pro dokumentační změnu nespouštějí. Další krok po samostatném schválení: HV-00. Priorita Harvesteru vůči ADX, System Tray, Scribe a dalším modulům zatím neurčena.
