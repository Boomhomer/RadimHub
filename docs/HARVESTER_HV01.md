# HV-01 – Architektura a technická specifikace modulu Harvester

## 1. Výchozí stav

Projekt: RadimNexus (RadimHub)

Repozitář: `Boomhomer/RadimHub`

Pracovní větev: `feature/harvester`

Výchozí commit:
`c786687311c9024a8ccdb756de9276035c249ef2`

Projektové označení: RH-078

HV-00A až HV-00J a převzetí HV-00T jsou dokončené a schválené.

Harvester Migration Kit je uložen v:

`migration/harvester/`

Referenční produkční Python commit FileDownloadu:
`f23e2f1e6ee7dd28963e20384fda2a238d32b7ce`

Schválený Migration Kit pochází z commitu FileDownloadu:
`1866f3040a096847f0d970272ec5f3f0d436e3bd`

Balíček byl přenesen beze změny a jeho integrita byla úspěšně ověřena také na pracovním počítači.

Obsahuje:

- 253 katalogových záznamů.
- 232 galerijních profilů.
- 271 explicitně pojmenovaných hostitelů.
- 6 přenositelných fixtures.
- 15 referenčních funkčních případů.
- 10 sdílených pravidel parity.
- Technický audit.
- Vstupní a výstupní kontrakty.
- Výkonnostní benchmark.
- Migrační plán.
- Nálezy nezávislého review HV-R01 až HV-R09.

## 2. Cíl etapy

Navrhnout kompletní, implementovatelnou architekturu nativního modulu Harvester pro C#/.NET 10 a WinForms.

Cílem není obecný architektonický popis. Výstup musí definovat konkrétní odpovědnosti komponent, hranice knihoven, datové modely, kontrakty, životní cyklus operací, bezpečnostní pravidla a implementační závislosti.

Etapa HV-01 je pouze návrhová a dokumentační.

Nevytvářej produkční projekty, produkční C# implementaci, UI, nové knihovny ani registrační kód modulu.

Nezahajuj HV-02.

## 3. Pravidla práce

Nejprve prostuduj `AGENTS.md` a respektuj všechny jeho požadavky.

- Ověř kořen repozitáře, pracovní stav, aktuální větev a vzdálené reference.
- Pracuj výhradně ve stávající větvi `feature/harvester`.
- Zachovej všechny existující uživatelské změny.
- Nevytvářej další klony, worktree ani paralelní pracovní kopie.
- Neměň main ani větev Calendaru.
- Neměň žádné existující produkční komponenty.
- Nespouštěj build RadimNexusu ani neaktualizuj artifacts/current.
- Neměň verze komponent.
- Nepřidávej závislosti do produkčních projektů.
- Nezahrnuj do Gitu autentizační údaje, skutečná pracovní data nebo neveřejné odkazy.
- Commit a push dokončených dokumentačních bloků do feature/harvester jsou schváleny.
- Merge do main není schválen.

Případné rozdíly mezi aktuální referencí FileDownloadu a převzatým snapshotem zkontroluj a eviduj. Neměň schválený migrační balíček bez odůvodněné a schválené aktualizace reference.

Bezprostřední projektová priorita zůstává Calendar → Backup V2.

Harvester HV-01 nesmí tuto prioritu měnit.

## 4. Povinné vstupní dokumenty

Prostuduj:

- AGENTS.md
- docs/ROADMAP.md
- docs/HARVESTER_ROADMAP.md
- docs/MODULE_DESIGN_GUIDELINES.md
- docs/MODULE_VERSIONING.md
- docs/BACKUP_FORMAT_V2.md
- docs/BACKUP_FORMAT_V2_REVIEW.md
- docs/ARCHIVE_TOOL_LITE.md

Z Migration Kitu prostuduj minimálně:

- README.md
- AUDIT.md
- ARCHITECTURE_MAPPING.md
- OUTPUT_CONTRACT.md
- MIGRATION_PLAN.md
- REVIEW_FINDINGS.md
- TEST_COVERAGE.md
- BENCHMARK.md
- benchmark_results.json
- source_catalog.json
- catalog_routes.json
- parity_rules.json
- expected/reference.json
- manifest.json

Před zahájením návrhu ověř integritu Migration Kitu.

Zásadní požadavek: dokumentace a názvy knihoven nejsou důkazem jejich schopností. Pro závěry o možnosti reuse musíš prostudovat relevantní skutečný zdrojový kód, veřejná rozhraní a testy.

## 5. HV-01A – Audit cílové infrastruktury RadimNexusu

Prostuduj skutečnou architekturu RadimHubu, zejména:

- Shell a mechanismus registrace modulů.
- ModuleContext a modulové kontrakty.
- ITaskService a jeho životní cyklus.
- ImageDownloading.
- ImageProcessing.
- FileNaming.
- ArchiveProcessing, pokud existuje v aktuálním stromu.
- Controls.
- Storage.
- Profiles.
- Backup.
- Restore.
- Relevantní infrastrukturu souběžnosti, bezpečnosti a publikace souborů.

U každé komponenty vyhodnoť:

1. Skutečné současné schopnosti.
2. Relevantní veřejná rozhraní.
3. Použitelnost pro Harvester.
4. Existující testovací pokrytí.
5. Omezení a chybějící schopnosti.
6. Potřebná případná rozšíření.
7. Dopad na současné konzumenty.
8. Riziko narušení kompatibility.

Každou důležitou schopnost dolož konkrétním souborem, typem nebo symbolem.

Rozliš:

- Přímé využití bez úprav.
- Využití přes adaptér.
- Zpětně kompatibilní rozšíření.
- Potřebu nové sdílené komponenty.
- Funkcionalitu, která má zůstat interní součástí Harvesteru.
- Funkcionalitu plánovanou v jiné etapě, ale zatím neimplementovanou.

Nepovažuj plánované schopnosti Backup V2 ani Singularity za již existující implementaci.

Výstup: `docs/HARVESTER_REUSE_AUDIT.md`.

## 6. HV-01B – Cílová architektura

Navrhni logické a fyzické členění Harvesteru.

Zohledni zejména následující odpovědnosti:

- Modulové UI.
- Pracovní seznam.
- Validace vstupů.
- Neměnný plán dávky.
- Směrování zdrojů.
- Zdrojové adaptéry.
- Společné platformové extraktory.
- HTTP transport.
- Prohlížečový fallback.
- Autentizované relace.
- Stahování souborů.
- Staging.
- Obrazové zpracování.
- Plánování názvů.
- Bezpečná publikace.
- EPREL.
- Orchestrace.
- Evidence výsledků.
- Historie běhů.
- Retry.
- Nastavení, profily a zálohování.

U každé navržené komponenty stanov:

- Odpovědnost.
- Vlastnictví dat.
- Vstupy a výstupy.
- Závislosti.
- Životní cyklus.
- Model chyb.
- Možnost samostatného testování.

Navrhni konkrétní projektové hranice a závislostní diagram.

Nevytvářej samostatný .csproj pro každou logickou odpovědnost. Fyzické členění musí odpovídat skutečné potřebě izolace, reuse a testování.

Dodržuj stávající architektonická pravidla RadimNexusu. Modul nesmí přímo záviset na jiných modulech ani obcházet existující hostitelské kontrakty.

Zvlášť prověř hranici mezi obecným stahováním souborů a existující knihovnou ImageDownloading.

Nevytvářej duplicitní transportní, obrazovou, pojmenovací nebo archivní infrastrukturu bez doloženého důvodu.

Produkční Harvester musí být plně nativní C#/.NET 10 bez závislosti na Pythonu.

Posuď, zda je vůbec potřebný dočasný Python worker. Výchozí preferencí je postupná čistě nativní migrace s Pythonem jako samostatnou referenční implementací.

Pokud navrhneš dočasný worker, předlož samostatné zdůvodnění, přesný rozsah, náklady a plán odstranění. Jeho použití není předem schválené.

Výstup: `docs/HARVESTER_ARCHITECTURE.md`.

## 7. HV-01C – Datový model a kontrakty

Navrhni konkrétní datové typy a kontrakty pro:

### Pracovní seznam

- Vstupní řádek.
- Stabilní identitu řádku.
- SORT_KOD v textové podobě.
- EPREL Registration Number.
- Seznam zdrojových URL s pořadím.
- Stav validace.
- Původ vstupních údajů.
- Uživatelské úpravy.

### Plán dávky

- Identitu běhu.
- Neměnný snapshot vstupů.
- Snapshot zvoleného profilu a relevantního nastavení.
- Plán zdrojových úloh.
- Sdílené stahovací úlohy.
- Plán EPREL dokumentů.
- Konflikty.
- Pravidla deduplikace.

### Zdrojové adaptéry

- Identifikátor zdroje.
- Kontext požadavku.
- Výsledek směrování.
- Rozpoznaný typ zdroje.
- Extrahovaný asset.
- Stabilní identitu assetu.
- Pořadí a role assetu.
- Originální a normalizovanou URL.
- Metadata souboru.
- Požadavky na autentizaci.
- Výsledek extrakce.
- Diagnostiku a upozornění.

### Stahování a publikace

- Stagingový soubor.
- Výsledek přenosu.
- Výsledek zpracování.
- Plánovaný cílový soubor.
- Rezervovanou cestu.
- Výsledek publikace.
- Informaci o velikosti, formátu a případném kontrolním součtu.

### Výsledky a historie

- Úplný úspěch.
- Částečný úspěch.
- Neúspěch.
- Přeskočení.
- Konflikt.
- Zrušení.
- Opakování.
- Evidence jednotlivých pokusů.
- Vazby mezi původní a opakovanou dávkou.
- Chráněný retry kontext.
- Rozlišení uživatelského a technického diagnostického výstupu.

Pro každý typ stanov jeho vlastnictví, invarianty, životnost a pravidla serializace.

Navrhni rozhraní mezi komponentami včetně orientačních C# signatur.

Signatury uváděj pouze v dokumentaci, nevytvářej produkční zdrojové soubory.

Zamez nejednoznačným stavům, kdy stejný výsledek může současně znamenat úplný úspěch a neúspěch.

Výstup: `docs/HARVESTER_DATA_MODEL.md`.

## 8. HV-01D – Deterministické plánování a názvy

Vyřeš nálezy HV-R01 a HV-R02.

### HV-R01 – Kolize

Navrhni přesný algoritmus alokace jmen nezávislý na rychlosti dokončení jednotlivých operací.

Příklad:

První URL obsahuje tři produktové obrázky.

Druhá URL obsahuje samostatný obrázek.

Očekávaný výsledek při úplném úspěchu:

- ID.jpg
- ID_1.jpg
- ID_2.jpg
- ID_3.jpg

Opačné pořadí síťového dokončení musí vytvořit stejný výsledek.

Prověř varianty:

- Více galerií.
- Přímé obrázky.
- Smíšené obrázkové a neobrázkové výstupy.
- Cloudové složky.
- Archivy.
- Duplicitní SORT_KOD.
- Duplicitní URL.
- Sdílené stahovací úlohy a fan-out.
- Duplicitní assety uvnitř galerie.
- Rozdílné URL se stejným obsahem.
- Konflikty po normalizaci názvů.
- Windows case-insensitive kolize.
- Dlouhé cesty.
- Rezervované názvy Windows.
- Kolize s existujícími soubory.

Odděl:

- Identitu zdrojového assetu.
- Logické pořadí.
- Výstupní roli.
- Plánovanou cestu.
- Skutečný stav publikace.

Navrhni, kdy dochází k objevení assetů, plánování a rezervaci názvů, stagingu a finální publikaci.

Posuď, zda je potřeba dokončit discovery všech relevantních zdrojů před závazným plánováním názvů, a jak ovlivní neúspěšné nebo dynamické discovery zajištění determinismu.

### HV-R02 – Hlavní obrázek

Pokud první produktový obrázek selže, nesmí se jiný asset automaticky stát hlavním bez výslovně schválené politiky.

Vyhodnoť varianty:

- Zachování mezer v číslování.
- Číslování pouze úspěšných assetů.
- Rezervace původních indexů.
- Explicitní náhrada hlavního obrázku.
- Opakování pouze konkrétních assetů.
- Opakování celé galerie.

Výchozí požadavek je zachovat identitu hlavního obrázku a nezaměňovat jeho absenci za úspěšný výstup.

Pro každou variantu uveď dopad na pracovní postup SORT a kompatibilitu s FileDownloadem.

Navrhni doporučené řešení a příklady výsledků při úplném i částečném úspěchu.

Rozhodnutí měnící pozorované chování Pythonu označ jako vědomou změnu kontraktu k uživatelskému schválení.

Výstup: `docs/HARVESTER_NAMING_AND_PUBLICATION.md`.

## 9. HV-01E – EPREL a validace vstupů

Vyřeš HV-R03.

Navrhni zpracování:

- Duplicitních SORT_KOD.
- Shodných EPREL čísel u stejného SORT_KOD.
- Rozdílných EPREL čísel u stejného SORT_KOD.
- Neplatných EPREL čísel.
- Samostatných EPREL řádků.
- Nezávislého úspěchu štítku a infolistu.
- Opakování jediného dokumentu.
- Existujících výstupů.
- Chybějícího nebo neplatného energetického štítku.
- Chybějícího českého informačního listu.

Konfliktní EPREL čísla musí být rozpoznána před publikací dotčených dokumentů.

Běžná produktová URL nesmějí být bezdůvodně blokována konfliktem EPREL.

Navrhni vstupní validaci pro:

- Přímé vložení Excel tabulky ze schránky.
- Import XLSX.
- Zachování textových identifikátorů.
- Skutečné cíle hyperlinků.
- Slepené odkazy.
- Více URL v jedné buňce.
- Dynamický počet URL sloupců.
- Neplatné a neúplné řádky.
- Hlavičky a ruční mapování.
- Import původních fail-logů.

Rozliš chyby blokující celou dávku, chyby blokující řádek, chyby jednotlivého zdroje a pouhá upozornění.

Nepřipusť tiché ztráty vstupních dat.

Výstup: `docs/HARVESTER_INPUT_AND_EPREL.md`.

## 10. HV-01F – Transport, souběžnost a bezpečnost

Vyřeš HV-R04 a HV-R05.

### Transport

Navrhni:

- Životní cyklus HTTP klientů.
- Izolaci autentizovaných relací.
- Streaming.
- Timeouty.
- Retry a backoff.
- Zpracování Retry-After.
- Řízená přesměrování.
- Omezení souběhu.
- Zrušení operací.
- Průběhové události.
- Deduplikaci požadavků.
- Bezpečné dočasné soubory.
- Ochranu před neúplnou publikací.

Rozliš pravidla společného transportu a pravidla konkrétních poskytovatelů.

### Síťová bezpečnost

Navrhni politiku pro:

- HTTP a HTTPS.
- Lokální, interní a veřejné zdroje.
- Privátní a link-local adresy.
- DNS a změny cíle při přesměrování.
- Izolaci autorizačních hlaviček.
- Změnu hostitele.
- Stažení nedůvěryhodného obsahu.

Harvester musí zachovat možnost legitimní práce s uživatelem schválenými interními zdroji. Nezaváděj bezvýjimečný zákaz, který by znemožnil požadované podnikové workflow.

### Bezpečnost archivů

Navrhni jednotnou politiku zahrnující:

- Relativní cesty.
- Zip Slip a path traversal.
- Absolutní cesty.
- Symbolické odkazy a Windows reparse points.
- Kolize.
- Délky cest.
- Počty položek.
- Maximální rozbalenou velikost.
- Kompresní poměry.
- Vnořené archivy.
- Poškozené archivy.
- Staging, zrušení a úklid.

Posuď konkrétní hranice reuse s ArchiveProcessing, Backup V2 a Singularity.

Nezaměňuj společné nízkoúrovňové archivní operace za totožný bezpečnostní model jednotlivých konzumentů.

### Souhrnný rozpočet zdrojů

Navrhni společné řízení:

- Síťových bufferů.
- Dekódovaných obrázků.
- Nativních obrazových kodeků.
- Počtu paralelních operací.
- Prohlížečových procesů.
- Archivních operací.
- Dočasných souborů.
- Diskového prostoru.

Stanov mechanismus přidělování a vracení prostředků.

Navrhni výchozí konfigurační hodnoty nebo kvalifikační rozsahy s odůvodněním.

Jasně odliš návrhový odhad od skutečně naměřeného limitu.

Zohledni pracovní počítač s omezenými oprávněními a portable distribuci.

Výstup: `docs/HARVESTER_TRANSPORT_AND_SECURITY.md`.

## 11. HV-01G – Zdrojové adaptéry a browser runtime

Navrhni architekturu pro postupnou migraci všech 253 katalogových profilů.

Rozliš:

- Směrovací profil.
- Poskytovatele.
- Platformový extraktor.
- Doménovou výjimku.
- Regionální variantu.
- API adaptér.
- Cloudovou službu.
- Autentizovanou službu.
- Přímý soubor.
- Obecný fallback.

Navrhni:

- Stabilní identifikátory.
- Registraci adaptérů.
- Jednoznačnou prioritu směrování.
- Pravidla pro překrývající se domény a cesty.
- Sdílení parserů.
- Izolaci výjimek.
- Fallback řetězce.
- Správu společných platformových mechanismů.
- Diagnostiku rozpoznaného zdroje.
- Vazbu na migrační katalog.
- Pravidla rozšiřování o další domény.

Cílem není vytvořit 253 samostatných C# tříd, pokud více profilů může bezpečně využívat společný extraktor.

Na druhou stranu nesmí obecná abstrakce odstranit důležité doménové a regionální výjimky.

### Browser runtime

Posuď kandidáty pro nativní .NET řešení, zejména Microsoft.Playwright, případně jiné relevantní možnosti.

Vyhodnoť:

- Podporované scénáře.
- Izolaci relací.
- Autentizaci.
- Browser lifecycle.
- Souběžnost.
- Timeout.
- Cancellation.
- Headless a případný interaktivní režim.
- Distribuci potřebného browser runtime.
- Aktualizace a bezpečnostní údržbu.
- Velikost portable balíčku.
- Fungování bez administrátorských práv.
- Licence a tranzitivní závislosti.

Browser fallback nesmí být zaměněn za integraci do uživatelova běžného prohlížeče.

Navrhni, zda bude browser runtime povinnou nebo volitelnou součástí instalace, včetně chování při jeho absenci.

Nespouštěj instalaci runtime ani živé prohlížečové testy v HV-01.

Výstup: `docs/HARVESTER_SOURCE_ARCHITECTURE.md`.

## 12. HV-01H – Autentizace, historie, profily a Backup V2

Vyřeš HV-R06.

Navrhni oddělení:

- Běžné konfigurace.
- Profilů.
- Pracovního seznamu.
- Historie.
- Neměnných snapshotů běhů.
- Provozních URL.
- Citlivých podepsaných URL.
- Cookies.
- Přístupových tokenů.
- Prohlížečového autentizačního stavu.
- Retry kontextu.
- Běžné a technické diagnostiky.

Posuď vhodné mechanismy Windows pro zabezpečené ukládání autentizačních údajů a jejich dopad na portable použití mezi více počítači.

Nevkládej skutečné přístupové údaje do dokumentace.

### Historie a retry

Navrhni:

- Trvalost pracovního seznamu.
- Životní cyklus záznamu běhu.
- Retenční politiku.
- Indexaci a vyhledávání.
- Obnovu po nečekaném ukončení.
- Rozpoznání neúplného běhu.
- Bezpečný retry jednotlivých zdrojů.
- Retry jednotlivých EPREL dokumentů.
- Vazbu na původní běh.
- Ochranu před nechtěným přepsáním minulých výstupů.

Posuď vhodný typ úložiště podle skutečné velikosti a četnosti změn dat.

Nevybírej SQLite, JSON ani jiný formát pouze na základě preference bez zdůvodnění.

### Nastavení a profily

Odděl:

- Nastavení aplikace.
- Pracovní profily.
- Výstupní profily, zejména SORT.
- Pravidla zpracování obrázků.
- Výstupní struktury.
- Pojmenování.
- Síťová omezení.
- Uživatelské preference pracovního prostoru.

### Backup V2

Navrhni budoucí rozsah záloh Harvesteru v souladu se schválenou specifikací Backup V2.

Rozliš:

- Konfigurační zálohu.
- Plnou zálohu.
- Vlastní výběr.
- Trvalá uživatelská data.
- Regenerovatelná data.
- Citlivá data.
- Provozní výstupy.
- Historii a retry kontext.

Produktové výstupy nesmějí být automaticky zahrnuty do systémové zálohy bez výslovného rozhodnutí.

Nevytvářej alternativní zálohovací engine pro Harvester.

Pokud Harvester závisí na zatím neexistující schopnosti Backup V2, eviduj závislost, návrhový požadavek a cílovou integrační etapu.

Výstup: `docs/HARVESTER_PERSISTENCE.md`.

## 13. HV-01I – Obrazové zpracování a výkonnostní kvalifikace

Navrhni přesný obrazový kontrakt podle OUTPUT_CONTRACT.md a existující knihovny ImageProcessing.

Zohledni:

- JPEG Q90 pro produktové obrázky.
- Nejdelší stranu maximálně 1000 px.
- Bez zvětšování malých obrázků.
- Složení průhlednosti na bílé pozadí.
- Ořez téměř bílých okrajů s prahem 250.
- Padding 2 px.
- Zachování celobílého obrázku.
- Lanczos nebo prokazatelně odpovídající mechanismus.
- Zaokrouhlování rozměrů.
- EXIF orientaci.
- Barevné profily.
- CMYK.
- Vícesnímkové formáty.
- Poškozené soubory.
- Zachování neobrázkových výstupů.
- Rozdíly mezi paměťovou a diskovou cestou.
- Nezávislý kontrakt EPREL štítků.

Porovnej požadované funkce se skutečnými schopnostmi ImageProcessing.

Navrhni toleranci funkční parity pro:

- Rozměry.
- Geometrii ořezu.
- Obsah obrázku.
- Průhlednost.
- Barevné odchylky.
- Ztrátovou JPEG kompresi.

Nevyžaduj bajtovou identitu různých obrazových kodeků.

Nepřebírej automaticky pozorované chyby Python implementace jako požadavek.

### Výkon

Vycházej z doložených výsledků BENCHMARK.md a benchmark_results.json.

Navrhni výkonnostní cíle a kvalifikační scénáře pro:

- 10 000 vstupních řádků.
- 10 000 až 20 000 URL.
- Hromadnou extrakci galerií.
- Obrazové konverze.
- Deduplikaci.
- Souběžné přenosy.
- Velké soubory.
- Dlouhé dávky.
- Rušení.
- Průběžné zobrazování výsledků.
- Paměťový rozpočet.
- Diskový staging.
- Prohlížečový fallback.

Referenční Python měření neobsahuje úplný RSS ani nativní paměť kodeků.

Neodvozuj z tracemalloc údajů závazný celkový paměťový limit budoucí aplikace.

Rozliš požadavek, návrhový cíl a měřitelný akceptační limit.

Výstup: `docs/HARVESTER_IMAGE_AND_PERFORMANCE.md`.

## 14. HV-01J – Parita a implementační roadmapa

Vytvoř `docs/HARVESTER_PARITY.md`.

Navrhni evidenci:

- Stabilního ID zdroje nebo sdíleného pravidla.
- Referenčního Python commitu.
- Odpovídajícího C# commitu.
- Stavu migrace.
- Použitých fixtures.
- Automatických testů.
- Doloženého výsledku.
- Vědomé odchylky.
- Známého omezení.
- Data živého ověření.

Převzaté Python referenční testy jsou pouze začátek kvalifikace.

Pro každý portovaný zdroj musí být doložena odpovídající evidence rozpoznání a chování. Sdílený test je přípustný tam, kde skutečně dokládá ekvivalentní mechanismus a konkrétní profil nemá odlišnou logiku.

Neoznačuj zdroje za plně portované pouze na základě existence C# třídy nebo úspěšné kompilace.

Navrhni pravidla průběžné synchronizace nových commitů FileDownloadu podle kapitoly 4.1 roadmapy.

### Aktualizace roadmapy

Zpřesni bloky HV-02 až HV-11 na základě dokončené architektury.

Zachovej stabilní identifikátory hlavních etap.

Pro každý blok stanov:

- Konkrétní rozsah.
- Vstupní závislosti.
- Výstupní artefakty.
- Navržené změny komponent.
- Podbloky.
- Akceptační kritéria.
- Testovací strategii.
- Rizika.
- Odhad náročnosti.
- Závislost na jiných etapách RadimNexusu.

Zvlášť prověř navržené členění:

- HV-03.1 – Společné platformové extraktory.
- HV-03.2 – Jednoduché produktové galerie.
- HV-03.3 – Specializovaná API.
- HV-03.4 – Dynamické galerie a browser fallback.
- HV-04.1 – Přímé soubory a listingy.
- HV-04.2 – Veřejné cloudy a úschovny.
- HV-04.3 – Autentizované zdroje.

Prověř, zda pořadí HV-02 až HV-09 umožňuje smysluplné samostatné kvalifikování bloků.

Pokud je vhodnější realizovat některé společné kontrakty nebo části pozdějších etap dříve, předlož zdůvodněnou revizi závislostí a pořadí. Neměň pořadí ostatních modulů RadimNexusu.

Zachovej zákaz produkčního začlenění Harvesteru před úplnou kvalifikací HV-11 a uživatelským schválením.

## 15. HV-01K – Architektonická rozhodnutí a předání

Vytvoř `docs/HARVESTER_DECISIONS.md`.

Každému významnému rozhodnutí přiděl stabilní identifikátor HV-D01, HV-D02 atd.

U každého rozhodnutí uveď:

- Problém.
- Ověřené skutečnosti.
- Posuzované varianty.
- Doporučenou variantu.
- Důvody.
- Nevýhody.
- Dopady na existující moduly.
- Dopady na migraci a distribuci.
- Cílovou implementační etapu.
- Stav schválení.

Minimálně vypořádej:

- Projektové a knihovní hranice.
- Přímý nativní port versus dočasný Python worker.
- Reuse ImageDownloading.
- Reuse ImageProcessing.
- Reuse FileNaming.
- Reuse archivní infrastruktury.
- Model zdrojových adaptérů.
- HTML a JSON parsery.
- Browser runtime.
- Deterministickou alokaci jmen.
- Identitu hlavního obrázku.
- Částečné výsledky a retry.
- Konflikty EPREL.
- Souhrnný paměťový rozpočet.
- Síťovou bezpečnost.
- Autentizační úložiště.
- Trvalý pracovní seznam.
- Formát historie.
- Zálohování a obnovu.
- Kritéria obrazové parity.
- Výkonnostní kvalifikaci.
- Strategii průběžné synchronizace Python reference.

Rozhodnutí, která vyžadují produktovou volbu uživatele, nesmíš vydávat za již schválená.

Ke každé takové volbě předlož doporučení a konkrétní důsledky alternativ.

Nevymýšlej rozhodovací otázky tam, kde existuje jednoznačný požadavek v již schválené dokumentaci.

## 16. Závislosti a licence

U všech navrhovaných externích knihoven prověř podle dostupných podkladů:

- Kompatibilitu s .NET 10 a Windows x64.
- Licence.
- Způsob distribuce.
- Tranzitivní závislosti.
- Nativní artefakty.
- Portable použití.
- Potřebu administrátorských oprávnění.
- Bezpečnostní údržbu.
- Dopad na velikost aplikace.
- Existující ekvivalent v RadimHubu.

Nevydávej neověřenou kompatibilitu či licenci za potvrzenou.

Pokud nemáš možnost ověřit konkrétní tvrzení, označ je jako otevřený bod kvalifikace.

V HV-01 žádné balíčky neinstaluj ani nepřidávej do projektů.

## 17. Závěrečné ověření

Proveď konzistenční kontrolu všech vytvořených dokumentů.

Ověř zejména:

- Jednoznačnost vlastnictví komponent a dat.
- Absenci cyklických projektových závislostí.
- Soulad s existujícími modulovými kontrakty.
- Soulad s Backup V2 a plánovanou archivní infrastrukturou.
- Pokrytí HV-R01 až HV-R09.
- Návaznost na zdrojový katalog.
- Implementovatelnost navržených rozhraní.
- Pokrytí bezpečnostních scénářů.
- Determinismus výstupů.
- Testovatelnost jednotlivých částí.
- Zachování nativní cílové architektury bez Pythonu.
- Nezměněnost původního Migration Kitu.
- Nezměněnost produkčního kódu.

Rozsah ověření odvoď podle AGENTS.md.

Protože HV-01 neobsahuje produkční kód, nespouštěj kompletní aplikační regresi ani build bez konkrétního doloženého důvodu.

Nezaměňuj statické architektonické ověření za úspěšný implementační test.

## 18. Organizace práce

Postupuj po blocích HV-01A až HV-01K.

Po každém logicky dokončeném a ověřeném bloku aktualizuj stav předání, proveď commit a push do stávající pracovní větve.

Zachovej schválené zadání a případná zpřesnění v dokumentaci etapy.

Před commitem ověř diff a rozsah změn.

Při neočekávané změně vzdáleného repozitáře postupuj podle AGENTS.md.

Pokud zjistíš, že některé architektonické rozhodnutí nelze odpovědně dokončit bez prototypu nebo experimentu, zaznamenej konkrétní požadavek na následné ověření. Nevytvářej produkční prototyp bez schválení.

## 19. Závěrečný report

Předlož:

1. Shrnutí cílové architektury.
2. Navržené projektové členění.
3. Závislostní diagram.
4. Přehled přímého reuse a potřebných rozšíření knihoven.
5. Návrh datového modelu.
6. Přehled řešení HV-R01 až HV-R09.
7. Doporučenou strategii nativní migrace.
8. Navržené externí závislosti.
9. Bezpečnostní model.
10. Návrh deterministického pojmenování.
11. Návrh historie, retry, profilů a záloh.
12. Aktualizovaný implementační plán.
13. Odhad náročnosti jednotlivých etap.
14. Seznam rozhodnutí HV-Dxx čekajících na uživatelské schválení.
15. Otevřená rizika a neověřené předpoklady.
16. Provedené kontroly a jejich výsledky.
17. Seznam vytvořených nebo změněných dokumentů.
18. Git commity a stav vzdálené větve.
19. Doporučení GO/NO-GO pro schválení architektury.

Samostatně potvrď:

- Produkční kód nebyl změněn.
- Migration Kit zůstal nezměněný.
- Verze komponent nebyly změněny.
- Calendar ani main nebyly změněny.
- HV-02 nebyla zahájena.
- Merge nebyl proveden.

Po dokončení HV-01 vyčkej na nezávislé review a uživatelské schválení architektonických rozhodnutí.

Nezahajuj implementaci.

## Stav předání

**Dokončeno:** HV-01A–K. [Registr rozhodnutí](HARVESTER_DECISIONS.md) obsahuje 24 rozhodnutí, pokrytí HV-R01–09 a brány review. Doporučený je postupný nativní C# port s neměnnými plány, deterministickou publikací, oddělenými dokumenty EPREL, lokální ochranou retry a volitelným kvalifikovaným browser runtime. Doporučení měnící chování nebo rozsah označuje registr jako uživatelskou volbu.

**Nově ověřeno:** Výchozí zadání bylo porovnáno s přílohou. Manifest kitu prošel na začátku i konci (`python -B migration/harvester/tools/kit.py validate`), bez změny tracked dat. Zkontrolovány lokální odkazy, bezcyklický graf projektových referencí, 24 rozhodnutí, 9 review nálezů, 10 implementačních bloků a katalogové klíče a reference. Provedeny statické průchody nad SORT, EPREL, rozdělenými trust scope, stagingem, zrušením, retry a plánem V2. `git diff --check` prošel. FileDownload `main` odpovídá schválenému SHA a přípravná větev stále ukazuje na převzatý kit.

**Převzatá evidence:** 483/484 původních Python testů (zastaralé očekávání Samsung SK, HV-R07), 15/15 přenosných případů a 13/13 testů ověření reference. Výkonové údaje jsou převzaté z kitu. Sestavení, aplikační testy, živá síť, browser runtime ani benchmark se v návrhové etapě nespouštěly. Produkované artefakty jsou dokumenty v Gitu, nové sestavení pro předání nepotřebují. Předem existující lokální `__pycache__` zůstala zachována.

**Předání:** GO k nezávislému review a rozhodnutí o architektuře. Implementace čeká na uživatelské schválení, HV-02 nebyla zahájena. Následující ověření zahrnuje reálné Windows commit/recovery záruky, browser egress, provozní přístupy a Excel, tolerance obrazu a výkonu a dostupné smlouvy Backup V2. Verze komponent se v čistě dokumentační etapě nezvyšují. Žádné sloučení do main. Priorita Calendar → Backup V2 platí.
