# Harvester – RH-078

> **Změna směru 31. 12. 2026:** Radim zvolil postup po malých verzích. Harvester stahuje sám a weby se do něj přenášejí po skupinách, FileDownload je do té doby oddělený projekt. Platí [plán 0.1.0](HARVESTER_0_1_0_PLAN.md). Etapy HV-02 až HV-11 níže se v této podobě nezahajují a zůstávají jako podklad.

Schválený plán 10. 12. 2026. Připravovaný modul, implementace nezahájena; priorita neurčena, zahájení HV-02 vyžaduje souhlas. Harvester není správce stahování napojený na prohlížeč, ale specializovaný nástroj pro dávkový sběr, zpracování a pojmenování produktových podkladů.

## 1. Referenční implementace a rozsah

[FileDownload](https://github.com/Boomhomer/FileDownload), referenční snapshot [b1a42e6](https://github.com/Boomhomer/FileDownload/tree/b1a42e611b8836b891950b9bf3695cc764b9ef78). Předběžně zkontrolovány README, hlavní skript, struktura služeb a 59 Python souborů v handlers (nejde o počet domén), xlsx_reader, config a image_processor. Původní snapshot byl při HV-00 nahrazen ověřenou produkční referencí `f23e2f1e6ee7dd28963e20384fda2a238d32b7ce`. Audit a přípravný Migration Kit jsou dokončeny. Původní aplikace zůstává samostatná a funkční; žádná změna jejího repozitáře.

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
- Opakování bez původního Excelu. Výchozí retry galerie vybírá identifikovatelné neúspěšné obrázky. Celou galerii lze zvolit ručně a použije se také při nedoložené identitě. EPREL dokumenty se opakují samostatně. Nepřepisovat staré běhy.

## 4. Architektura a migrace

HV-01L schválila postupný nativní port C#/.NET 10 a WinForms. Python zůstává samostatnou referenční implementací pro vývoj a paritní ověřování. [Architektura](HARVESTER_ARCHITECTURE.md)

### 4.1 Závazná pravidla postupné migrace (schváleno 10. 12. 2026)

- **Průběžná synchronizace s FileDownloadem:** Python aplikace zůstává během vývoje funkční a může se dále rozvíjet. HV-00 zaznamená přesný referenční commit; migrační katalog eviduje u každého zdroje, služby a relevantního společného pravidla stav portu, ověřený Python commit, odpovídající změnu C# a důkazy funkční shody. Před každou další migrační vlnou a závěrečnou kvalifikací porovnat aktuální referenční větev FileDownloadu s naposledy zpracovaným commitem, zaevidovat nové adaptéry, opravy a změny kontraktů, vyhodnotit jejich dopad a promítnout je do portu i testů. Neuzavírat paritu na zastaralém snapshotu bez vypořádání rozdílů; pro HV-11 stanovit a zdokumentovat konečný referenční commit.
- **Nativní cílová architektura** používá C#/.NET 10 bez Python workeru. Úplná produkční distribuce obsahuje Microsoft.Playwright, kompatibilní driver a Chromium. Runtime běží podle potřeby a vyžaduje kvalifikovaný preflight. [Distribuční kontrakt](HARVESTER_SOURCE_ARCHITECTURE.md)
- **Produkční integrace až po kvalifikaci:** implementovat a ověřovat po logických blocích na pracovní větvi; dílčí porty a testovací sestavení nejsou produkčním vydáním. HV-10 může připravit integraci Shellu pro testování na pracovní větvi. Aktivní produkční modul se začlení do `main` až po dokončení HV-11, vypořádání migračního katalogu, doložení funkční shody s dohodnutým referenčním commitem, ověření nativní distribuce bez Pythonu, závěrečné regresi a samostatném schválení vydání a merge uživatelem. Do té doby zůstává FileDownload provozní alternativou a případná karta Připravujeme neaktivní.

Shell / modul UI → orchestrace dávek → zdrojové adaptéry (galerie, přímé soubory, cloud/DAM, EPREL) → transport a zpracování. Posoudit reuse ImageDownloading (RH-043), ImageProcessing, FileNaming (RH-045), Contracts/TaskService, Controls, Storage, Profiles a Backup/Restore. Bez přímých odkazů na jiné moduly či Core/Integration/Shell z modulu. Nepředpokládat, že stávající knihovny již umějí všechna pravidla Pythonu. Obecnou archivační infrastrukturu posoudit podle skutečných potřeb a Backup V2/Singularity; žádné předčasné duplikace.

Katalog zdrojů: domény a cesty, rozpoznání, zdroj dat, pořadí a filtrace galerie, varianty, fallback, autentizace, limity, test fixture, stav parity, datum živého ověření, známé chyby. Zahrnout Google Drive, SharePoint, Dropbox, Nextcloud, Úschovnu, WeTransfer, TransferNow, SendGB, Bynder, další služby a EPREL. Chromium/Playwright je interní pomocný mechanismus, nikoli integrace do uživatelova prohlížeče.

Bezpečnost: validace typu, cest a názvů, kontrolované přesměrování a síťové hranice, limity souborů/dekódovaných pixelů/archivů, souhrnný rozpočet paměti, ochrana proti kolizím a neúplným zápisům, bezpečné rušení a korektní stav částečné galerie. Izolované relace, cookies a přístupové údaje neukládat do běžných logů, exportů či záloh; neposílat tajné URL do Gitu ani testovacích vzorků. Autentizace platí pouze v aktuální aplikační relaci. DPAPI může chránit provozní odkazy a retry kontext. Backup V2 pokrývá konfiguraci, pracovní a výstupní profily, pracovní seznam a volitelně redigovanou historii; produktové výstupy nejsou automaticky součástí systémové zálohy. Zásady Backup V2, volitelných cílů a obnovy respektovat, neměnit společný engine kvůli Harvesteru bez schválení.

## 5. Etapy

| Blok | Rozsah | Odhad /10 |
| --- | --- | ---: |
| HV-00 | Audit a Migration Kit (A–J), převzetí HV-00T – dokončeno na pracovní větvi | 5 |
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

Celková předběžná náročnost 8/10. Podbloky a zpřesněné závislosti níže vycházejí z [HV-01](HARVESTER_HV01.md) a jsou schválené v HV-01L. Zahájení HV-02 vyžaduje samostatný souhlas.

### 5.1 Návrh implementačních bloků po HV-01

| Blok / odhad | Vstupy, podbloky a dodávky | Akceptace, testy a rizika |
| --- | --- | --- |
| HV-02 / 7–8 | Po samostatném souhlasu se zahájením HV-02. HV-02.1 immutable vstup/manifest/output plány, identity, journal port a testovací in-memory adaptéry v Engine. HV-02.2 FileTransfers extrahuje společný HTTP základ, regrese ImageDownloading. HV-02.3 protected staging, publisher no-replace a první vertikální řez: syntetické direct/gallery → discovery → stage → publish. HV-02.4 bezpečné ZIP primitives z SPB-V2-02 dle dostupnosti nebo interní BCL adaptér pod oddělenou politikou. | Pokrytí cancel/retry/redirect oddělených relací, skutečného Windows no-replace a injekce chyb před a po rename. Knihovny se mění pouze aditivně. Podle HV-R10 sestavit všechny dotčené konzumenty a doložit kompatibilitu změněných cest ImageDownloading a Synapse před uzavřením HV-02. Rizika egress, storage, per-host, zip64. |
| HV-03 / 9 | HV-02.1–3. HV-03.1 společné extraktory Shopify, JSON-LD, WooCommerce, Upgates, Magento, PrestaShop, Shopware, Fancybox, Shoptet. HV-03.2 jednoduché produktové galerie včetně LG, Teka, iiyama, BREL, Mora, offline Scene7. HV-03.3 API a specifické priority ASUS/eStore, Gorenje, Hisense, Beko, Samsung, Panasonic, dm, Xiaomi/Versuni, Makro, Mironet, XEVOS, Conrad. HV-03.4 dynamické varianty LAMAX, Delock, Dahua, Sony, Philips, Haier, Remax, bol.com, Lenovo a storefronty. Engine registry a portovaný katalog, evidence profilu. | Každý ID svědek routingu; galeriová pořadí, CDN, negativní regiony, prázdné a vadné odpovědi. HV-03.4 potřebuje společný runtime spike/security s HV-04.3. Statické části lze uzavřít offline, živé chování a omezení se datují. Rizika dynamických webů, ochrana přístupů, změna API. |
| HV-04 / 9 | HV-04.1 direct/listing: http, directory.known/detected, ImgBB, Nedis CDN/intranet, manuals. HV-04.2 veřejné drive.file/folder, Dropbox file/folder, Nextcloud, Úschovna, SendGB, WeTransfer, TransferNow. HV-04.3 SharePoint, Bynder SEB/SharkNinja, EStoreContent a credential režimy HTTP/listing/Drive z předešlých podbloků. Provider vrstvy Engine, session broker s autentizací pouze v aktuální relaci, kvalifikované archive primitives z HV-02.4. | Soubor, složka, limit, poškozený archiv, expirace, login a bezpečný egress. Intranet potřebuje schválený scope. Přístupová data a runtime ověřit odděleně na schváleném vzorku, bez předčasného uložení tajných údajů. Riziko autorizace, signed link, distribuce. |
| HV-05 / 5–6 | HV-02 transport a vstupní doménový typ z HV-02.1. HV-05.1 conflict/grouping a provider adaptér. HV-05.2 label/PDF validace, ImageProcessing opt-in encoding kvalifikace. HV-05.3 dokumentové retry a manifest. | Shodné a konfliktní EPREL u SORT_KOD, validace PNG/PDF, chybějící cs, nezávislé výsledky, 300 DPI/Q80, existující cíl. Offline fixture a později živá verifikace, závislost na dostupnosti EPREL. |
| HV-06 / 7–8 | HV-02.3, reprezentativní manifesty HV-03.1/HV-04.1. HV-06.1 ImageProcessing opt-in flatten/rounding, korpus; HV-06.2 FileNaming aditivní cesta a SORT alokátor; HV-06.3 propojení Windows publisheru s plánem. | Geometrie, tolerance JPEG, alfa, ICC, CMYK, metadata, načtení disku, cancel. Permutace futures, konflikt a chybějící main, casing, dlouhé cesty, retry slot. Rizika nativních zdrojů a kompatibility názvů. |
| HV-07 / 6 | HV-02.1 a validační matice HV-05. HV-07.1 TSV/HTML clipboard, XLSX/legacy import, HV-07.2 WinForms náhled, mapování, validace a virtuální seznam, HV-07.3 řazení, editace a verzovaný workspace port. Module, Engine, Controls přímým reuse. | Stejný importní model, testy hyperlinků a nul, mapování, vadné řádky s původem, 10k/20k. Vizuální důkaz motivů, klávesnice a DPI, kvalifikace skutečného Excelu. Rizika Excel reprezentací a odezvy mřížky. |
| HV-08 / 7 | HV-02–07 kontrakty. HV-08.1 koordinátor, budget, dávkové state transitions, HV-08.2 throttled progress a ITaskService adaptér, HV-08.3 kombinovaná kvalifikace, drain/close. | Smíšená dávka galerie + direct + EPREL, progres i při discovery, determinismus, live UI reakce, zrušení a cleanup, bounded queue. Core beze změny. Rizika přidělování kvót a host lifetime. |
| HV-09 / 7 | HV-07 workspace port a HV-08 journal events. HV-09.1 lokální DB schema, migrace, redigovaná historie a stránkování. HV-09.2 durable publish journal a crash recovery. HV-09.3 protected retry, import legacy, report/export. | Uložený pracovní seznam, kill/restart testy commit bodů, dílčí retry assetu/EPREL, expirace a metadata bez raw URL; minulé výstupy zachovány. Rizika DPAPI portable, konzistence FS/DB a retention. |
| HV-10 / 6–7 | HV-07–09, SPB-V2-02 a kvalifikovaný V2 pro plný rozsah, Shell integrace se řídí hostem a prioritou Calendar → Backup V2. HV-10.1 ModuleInfo/version/Controls/workspace identity a kompozice na pracovní větvi. HV-10.2 profily a nastavení. HV-10.3 registrace zálohy, preview/restore, povinné portable balení Playwright/driver/Chromium a kontrola jeho připravenosti. | Podporovaný shutdown/restore, konfigurace a schválené plné/vlastní zálohy bez tajných údajů, vizuální důkaz s reálnými screenshoty. Pokud V2 čeká, dílčí V1 konfigurace je možná v testovacím hostu, gate plného rozsahu zůstává otevřený. |
| HV-11 / 8 | HV-02–10, autorizovaná distribuční a provozní kvalifikace. HV-11.1 finální reference a evidence všech SourceId/RuleId, HV-11.2 bezpečnost/výkon/portable běžný účet a no-Python, HV-11.3 živá a vizuální kvalifikace, úplná aplikační regrese, release report a samostatné uživatelské schválení. | Rozhodnutí, odchylky a zbytková rizika vypořádána, žádné neoznačené neověřené profily. Kontrola verzí dle AGENTS.md. Rizika vendor změn, egress, native/AV, V2, reálných oprávnění. Aktivní integrace do main až po GO a schválení merge podle § 4.1. |

Odhady jsou relativní náročnost z deseti, nikoliv kalendářní termíny. Brzké vymezení kontraktů plánování, publish journalu a workspace portu v HV-02 umožní kvalifikovat každou větev s vlastními fixtures bez čekání na plné HV-06/HV-09. Produkční implementace SQLite a UI zůstávají v přidělených blocích. Browser/credential spike zahájit až s prvním skutečným konzumentem HV-03.4/HV-04.3, společné kontrakty stačí dříve. HV-05/HV-06/HV-07 mohou použít synteticky doložené úzké řezy před úplným katalogem, závěrečný gate HV-11 stále vyžaduje vypořádání všech. Tím se zachovává bezprostřední Calendar → Backup V2 i schválené pořadí ostatních modulů. [Evidence parity](HARVESTER_PARITY.md)

### 5.2 Závazné kontroly po HV-01L

| Požadavek | Etapy a akceptační důkaz |
| --- | --- |
| HV-R10 | HV-02 a HV-11. Zachované API, defaulty, výsledky, názvy, deduplikace, pořadí a ochrany ImageDownloading a Synapse. Sestavení všech dotčených konzumentů a cílená regrese před uzavřením HV-02. |
| HV-R11 | HV-02, HV-06, HV-08 a HV-11. Skutečný pracovní počítač s běžnými právy, přenosy, dekódování, souhrnná paměť a kodeky, Chromium, staging a kapacita, odezva, rušení, ukončení, portable, podniková síť a bezpečnostní software. |
| HV-R12 | HV-03.4, HV-04.3, HV-10 a HV-11. Preflight povinného offline runtime a jeho kompatibility, spustitelnosti a bezpečné sítě. Chybnou distribuci detekovat před dotčenou prací. |
| HV-R13 | HV-07, HV-09, HV-10 a HV-11. Backup V2 round-trip na jiném PC se stejnými RowId, povolenými veřejnými URL, označenými chráněnými odkazy, ručním doplněním/importem a novým přihlášením. |
| HV-R14 | HV-06, HV-09 a HV-11. Zkouška reálných návazných nástrojů SORT pro hlavní a další snímky, absenci hlavního, dílčí retry, oba dokumenty EPREL, přímé neobrázkové soubory, cloud a archivy v podstromu `soubory/`. |

## 6. Akceptace a otevřené body

Prioritní funkční požadavky: přímé vložení Excelu, existující INPUT.xlsx, zachování podporovaných zdrojů, EPREL, pojmenování/struktura, obrazová parita v definované toleranci, více URL na položku, opakování neúspěšných stažení. Rozsah řízení a rušení dávek, trvalého pracovního seznamu a integrace profilů/záloh upřesnit při auditu. Bezpečné rušení a závěrečná kvalifikace podle AGENTS.md nejsou volitelné technické garance. Přesný stav individuálních zaškrtnutí v předchozí interaktivní ukázce nebyl ověřen; požadavky se tím nevyřazují.

Testovací matice: syntetické/offline fixtures, deterministické pořadí a názvy, kombinované vstupy a EPREL-only, neplatné vstupy, více položek se stejnou URL, částečné výsledky, retry, kolize, restart, zrušení, síťové chyby, velké soubory, zabezpečení a izolace. Živé zdroje samostatně kvalifikovat a datovat; změna webu není automaticky chyba portu. Výkon porovnat s referenčním Pythonem, limity ověřit podle HV-R11. Před vydáním úplná regrese, oba motivy, DPI, portable distribuce a schválení verzí dle AGENTS.md.

## 7. Dokumentace a stav předání

Tento dokument je schválený výchozí plán. HV-00 dodal [audit](../migration/harvester/AUDIT.md) a [katalog zdrojů](../migration/harvester/source_catalog.json) v přeneseném Migration Kitu; HV-01 dodala HARVESTER_ARCHITECTURE.md a zpřesnila plán; HARVESTER_PARITY.md vzniká průběžně, HARVESTER.md před vydáním. Ikona a vlastní vizuální identita podle MODULE_DESIGN_GUIDELINES, neaktivní karta Připravujeme s dočasnou ikonou je připravena od 30. 12. 2026 (pouze prezentace, HV-02 tím nezačíná).

Dokončeno: plánování, audit HV-00A–J, nezávislé statické review kitu a schválené převzetí HV-00T do pracovní větve feature/harvester. Schválená architektura a její předání jsou v [HV-01](HARVESTER_HV01.md), včetně [architektury](HARVESTER_ARCHITECTURE.md) a [rozhodnutí](HARVESTER_DECISIONS.md). HV-01L uzavřela review a produktové volby. Další krok je samostatné rozhodnutí o zahájení HV-02. Priorita Harvesteru vůči ADX, System Tray, Scribe a dalším modulům zatím neurčena.

### 7.1 HV-00T – Stav předání (10. 12. 2026)

Převzat [Migration Kit](../migration/harvester/README.md) z FileDownload commitu [1866f30](https://github.com/Boomhomer/FileDownload/tree/1866f3040a096847f0d970272ec5f3f0d436e3bd/migration/harvester), produkční Python reference [f23e2f1](https://github.com/Boomhomer/FileDownload/tree/f23e2f1e6ee7dd28963e20384fda2a238d32b7ce). Všech 27 souborů včetně manifestu, binárního XLSX a .gitattributes převzato beze změny do migration/harvester/; Git blob SHA každého souboru porovnán se zdrojem. Manifest a jeho SHA-256 zůstávají nedotčeny. Python nástroje jsou pouze vývojové reference, nikoli závislost aplikace. Pro spuštění proti Pythonu použít výslovný --repo s ověřeným FileDownload checkoutem; samostatná validace kitu nepotřebuje zdrojový checkout.

253 katalogových záznamů, 232 galerijních profilů, 271 explicitních hostitelů. Převzaté výsledky Codexu: 483/484 původních testů, 15/15 přenositelných případů, 13/13 testů ověření reference. Původní test Samsung SK má vysvětlené zastaralé očekávání (HV-R07); HV-R09 technicky vyřešen. [Nálezy review](../migration/harvester/REVIEW_FINDINGS.md): HV-R01–06 a HV-R08 zůstávají požadavky navazujících etap. [Migrační vlny](../migration/harvester/MIGRATION_PLAN.md) jsou podkladem HV-01, nikoli schválenou implementací. Živé zdroje, autentizace, prohlížeče, plná C# parita a celkový RSS nebyly kvalifikovány.

HV-00T je pouze vzdálený přenos neměnných podkladů a dokumentace; aplikace, verze, sestavení, main a Calendar se nemění. Testy Pythonu ani aplikace se při přenosu znovu nespouštěly. Lokální ZIP nebyl přímo přístupný; zdrojem je ověřený Git commit. Na pracovním počítači po checkoutu doporučena kontrola python migration/harvester/tools/kit.py validate. Původní dokumenty a katalog neměnit bez řízené synchronizace reference. Záznam HV-00T předchází pozdějšímu schválení architektury v HV-01L. Merge vyžaduje samostatný souhlas. Calendar → Backup V2 zůstává bezprostřední prioritou.
