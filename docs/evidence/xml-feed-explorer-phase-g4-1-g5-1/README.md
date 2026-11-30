# RadimHub G4.1 a G5.1

Výchozí commit je `85212de962734a10b221336e7d82bab9fd25ec28`. Release
pro místní ověření je v `artifacts/current/RadimHub.Shell.exe`. Sestavení
Windows x64 obsahuje izolovaný `XmlWorker` s vlastním runtime .NET 10.0.11.
[Identifikace sestavení a SHA-256](build.json).

| Nález | Oprava a důkaz |
| --- | --- |
| G4-01 | Dávkový dotaz hledá původní hodnoty přes `ValueField` a ověřuje složený klíč na jednom těle. Zohledňuje pokrytí, členství v připnuté generaci a omezení dotazu. Integrační test nalezl záznam na pořadí 250 002 a ověřil rozdíl mezi potvrzenou nepřítomností a neúplným důkazem. |
| G4-02 | Sjednocení respektuje `ManualOnly`, `SelectedSource`, explicitní seznam `Priority` a podmínky `NoConflict` a `Agreement`. Testy ověřují také neúplné a nejednoznačné kandidáty, skutečné přispěvatele, ruční zásah a reset. |
| G5-01 | CSV ukládá zdrojové popisy do `Provenance (JSON)` ve stejném souboru. XLSX používá pomocný list. Volba XLSX listu či zpracování dlouhé XLSX buňky se pro CSV odmítne před vytvořením souboru. |
| G5-02 | `ExportProjection` připravuje buňky pro náhled i zápis. Test porovnává fyzické soubory CSV a XLSX s náhledem včetně výskytů, typů buněk, vlastních záhlaví, přesnosti, ochrany CSV, dlouhých hodnot a diagnostiky. |
| G5-03 | Povinná diagnostika zachovává evidenci právě exportované reprezentace a rozlišuje historické mezery. Filtr změn se používá i na jednotlivé hodnoty. Zapsaný XLSX z uživatelského průchodu obsahuje zkrácenou hodnotu a její diagnostiku bez volitelného listu Provenance. |

[Návrh a rozpočty G4.1](../../XML_FEED_EXPLORER_PHASE_G4_1.md) · [Formáty a historická evidence G5.1](../../XML_FEED_EXPLORER_PHASE_G5_1.md)

## Nová evidence

| Kontrola | Výsledek |
| --- | --- |
| `g41` | PASS. Přesné textové a složené klíče, nuly, původní výskyty, duplicity, sdílená těla, částečné výsledky, strategická pravidla, rozpočty a uvolnění pinů po zrušení. |
| `g4` | PASS. Regrese změněné relace. Ověřila i konkurující aktivaci generace při otevřeném výsledku, stránkování duplicitních vstupů, konflikty a společná pravidla jednotek. |
| `g51` | PASS. Fyzické CSV a XLSX, oba způsoby provenance, odmítnutí profilu, společná projekce, cenový a jednotkový kontext, skutečná nula, prázdná, zkrácená a neindexovaná hodnota, mezery i filtr historie. |
| `g5-faults` | PASS. Zamčený cíl, nedostupný adresář a chyba čtení zdroje. Zachování původního souboru a úklid dočasného výstupu. |
| Publikovaný Shell | PASS. Syntetické feedy a vstupy, ruční strategie a výběr jediného zdroje, doložená shoda i nepotvrzená nepřítomnost, náhled i obsah výsledného CSV a historického XLSX. Pět snímků při nativním DPI 96 prošlo vizuální kontrolou. |

[Výstup testů](checks.log) · [Výsledek uživatelského průchodu](ui-result.json)

## Měření cíleného čtení

Test používá vytváření indexů existující fixture přes worker včetně
inkrementálního sdílení těl. Členství mimo hledané identity bylo doplněno
přímo v syntetické SQLite databázi. Celkový čas po přípravě fixture zahrnuje
vytvoření relace, první stránku, ověření detailu a krátký ruční zásah s resetem.
Rozsah výsledku ověřuje počet
skutečně načtených kandidátních vazeb a čtení náhradní cestou.

| Metrika | Nově naměřeno |
| --- | ---: |
| Členství v indexech fixture | 250 008 |
| Unikátní hledané identity | 6 |
| Načtené kandidátní vazby | 5 |
| Záznamy načtené náhradní cestou | 0 |
| Pořadí nalezeného produktu | 250 002 |
| Dohledání podkladů | 383 ms |
| Výběr hodnot | 96 ms |
| Celkem včetně kontrol nad relací | 574 ms |
| Dočasné úložiště | 40 960 B |

Výsledky měří tento scénář na jednom stroji. Neposkytují srovnání rychlosti
s původním algoritmem ani odhad maximální propustnosti produkčních feedů.

## Screenshoty

1. [Ruční strategie a konflikt bez automatického výběru](screenshots/01-rucni-strategie.png)
2. [Výhradní zdroj a neúplné pokrytí](screenshots/02-jediny-zdroj-a-pokryti.png)
3. [Náhled původních výskytů a sloupce CSV s provenancí](screenshots/03-nahled-csv.png)
4. [Diagnostika zkrácení v náhledu historického exportu](screenshots/04-historicky-export.png)
5. [Doložená jediná shoda a nepřítomnost v pokrytém zdroji](screenshots/05-dolozena-shoda-a-nepritomnost.png)

## Rozsah a omezení

Nové kontroly pokrývají pět nahlášených změn a přímé konzumenty
obohacování a exportní projekce. Základní kvalifikace G3, akvizice a
indexace vychází ze schválené předchozí etapy. Pro původní testy Excelu,
Open XML, ostatních adaptérů a výkonu G4/G5 platí rozsah původního
sestavení. Aktuální běh ověřil zapsané XLSX přímým čtením jejich obsahu.
Kompletní regrese, dlouhý benchmark a kvalifikace skutečného Excelu
se v tomto běhu neopakovaly. Vyšší nativní DPI patří do kvalifikace H.
[Předchozí evidence](../xml-feed-explorer-phase-g4-g5/README.md).

`Trim` a `IgnoreCase` používají omezené čtení původních hodnot. Velikost
zdroje a neúplný index mohou omezit důkaz nepřítomnosti, i když zůstanou
k dispozici skutečné shody. Náhled kontroluje nejvýše pět řádků. Starší
profil CSV s aktivním listem Informace lze otevřít a opravit v dialogu.

## Reprodukovatelnost sestavení

Před prací byly lokálně upraveny `src/RadimHub.XmlFeeds/packages.lock.json`
a `tests/RadimHub.XmlFeeds.Tests/packages.lock.json`. U obou chybí místní
sekce `net10.0/win-x64` pro nativní závislost SQLite. Nebyl do nich proveden
zápis a zůstávají mimo commity. Běžné obnovení s RID může chtít lokální
zámek doplnit. V uzamčeném režimu vyžaduje konzistentní graf pro `win-x64`.

Pro tento build byly trackované zámky ze zdrojových projektů zkopírovány
příkazem `git show HEAD:<cesta>` do ignorovaného adresáře
`artifacts/g41-g51/publish-locks/` pod názvy `<projekt>.json`. Ignorovaný
`PublishLocks.targets` umístěný o úroveň výše nastavil vlastnost
`NuGetLockFilePath` výhradně projektům s `RestorePackagesWithLockFile=true`.
Obnovení proběhlo s `RestoreLockedMode=true` a následné sestavení použilo
stejný graf a `--no-restore`. Před i po buildu měly oba lokální soubory
shodné Git otisky `d3b7427e76f6f3e014f13ad1b6bafb2ca9e4d3d7` a
`24e3991ee76bd9e6dbab3143417054470cd18609`.

```xml
<Project>
  <PropertyGroup Condition="'$(RestorePackagesWithLockFile)' == 'true'">
    <NuGetLockFilePath>$(MSBuildThisFileDirectory)publish-locks/$(MSBuildProjectName).json</NuGetLockFilePath>
  </PropertyGroup>
</Project>
```

```powershell
$publishSettings = (Resolve-Path artifacts/g41-g51/PublishLocks.targets).Path
dotnet publish src/RadimHub.Shell/RadimHub.Shell.csproj -c Release -r win-x64 `
  --self-contained false --artifacts-path artifacts/g41-g51/publish-build `
  -o artifacts/current "-p:DirectoryBuildTargetsPath=$publishSettings" -p:RestoreLockedMode=true
```

G4.1 a G5.1 jsou opravy XML Feed Exploreru a backendu XmlFeeds, které
odpovídají opravné změně při příštím schváleném vydání. Toto předání je
místní sestavení pro review. Produktové verze Shellu ani modulu se v této
etapě nemění.

| Implementace | SHA |
| --- | --- |
| G4.1 | `9334a9de6f06672861e8f5d243eb0e395855d6d2` |
| G5.1 | `d89034e83df973e199f29934d45d70a08a7ea70d` |
