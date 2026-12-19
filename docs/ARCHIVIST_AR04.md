# Archivist – AR-03-FIX a AR-04: první nativní modul

Větev `feature/archivist-audit`. Určeno nezávislému review, uživateli k rozhodnutí a autorovi AR-05. Navazuje na [AR-03](ARCHIVIST_AR03.md), [audit](ARCHIVIST_AUDIT.md) a [matici parity](../migration/archivist/PARITY.md).

## 1. Schválené zadání

Zadání uživatele z 19. 12. 2026, zkráceně:

- **AR-03-FIX:** reprodukovat, opravit a doložit šest nálezů nezávislého review (AR03-RV-01 až 06). Otevřený vysoký nález blokuje dotčenou funkci v AR-04.
- **AR-04A:** nativní projekt WinForms vedle `Archivist.Data`, registrace pod stávající identitou Archivist bez duplicitní karty, vlastní identita a ikona. Model a soubory jen přes `Archivist.Data`.
- **AR-04B:** použitelná pracovní plocha: přehled katalogu, seznam, detail jen pro čtení, diagnostika, prázdné stavy, import s náhledem a potvrzením, nativní export. Bez nefunkčních tlačítek.
- **AR-04C:** katalog v profilu modulu, opětovné otevření, odmítnutí novějšího, poškozeného a zamčeného souboru, atomické uložení s kontrolou vnější změny. Zdroj a zpráva importu se nepřepisují.
- **AR-04D:** cílené testy, scénář v izolovaném profilu, 3 000 a 10 000 záznamů, vizuální kontrola, izolovaný kandidát `artifacts/ar04/candidate` se spouštěčem a vlastními daty.

**Není součástí:** galerie, editor, hromadné úpravy, Wishlist, mapy, tisk, dekódování obrázků, přejmenování souborů, Backup V2, merge do `main`, zveřejnění, `artifacts/current`, změna vydaných verzí, AR-05 a další, skutečná data, plošná regrese, RH-ID.

R1 a R2 zůstávají pracovním předpokladem, R3 vypnuté, R4 před AR-07, R5 neschváleno. Průběžné commity a push na pracovní větev jsou schválené.

## 2. AR-03-FIX

Všech šest nálezů se potvrdilo a je uzavřeno. Důkazy, opravy a zbytková omezení jsou v [kapitole 13 AR-03](ARCHIVIST_AR03.md#13-ar-03-fix--nálezy-nezávislého-review).

## 3. Závěr

| Část | Verdikt autora |
| --- | --- |
| **Migrační vrstva** | **GO.** Šest nálezů uzavřeno, modul ji používá beze změny pravidel |
| **První nativní modul (AR-04)** | **GO k nezávislému review.** Scénář od prázdného profilu po restart prošel v testu Shellu i v publikovaném EXE |
| **Skutečná migrace** | **CONDITIONAL GO**, beze změny. Chybí R5, inventura originálů a rozhodnutí o skutečných konfliktech |

Jde o autorské ověření na syntetických datech. Modul **není připravený pro ostrou sbírku**: neumí záznamy upravovat, jeho katalogy nejsou v záloze RadimNexusu a obrázky nezobrazuje ani nezálohuje. Uživateli to říká trvalý text v postranním panelu a Diagnostika.

## 4. Co modul umí

- **Domů:** aktivní karta Archivist místo karty „Připravujeme“. Vlastní motiv pohlednice a cihlový akcent.
- **Bez katalogu:** import z PostcardCollectoru 1.7.0, založení prázdného katalogu, otevření existujícího (nabídne se, jen když nějaký je).
- **Katalog:** název, počet záznamů, původ a počet nerozhodnutých konfliktů. Vlevo seznam, vpravo detail jen pro čtení. Detail ukazuje základní údaje, údaje podle typu, poštu, polohu, části dokumentu a **všechna další zachovaná pole**, i neznámá.
- **Diagnostika:** stav a umístění katalogu, výsledek důkazu bezeztrátovosti, typy, stav obrázků, konflikty, karanténa, přidělená ID.
- **Import:** výběr souboru → analýza bez zápisu → souhrn se ztrátami a konflikty → název → potvrzení → zápis do nového katalogu. Výslovně uvádí, že JSON neobsahuje originály obrázků. Bez inventury je jejich stav `UNKNOWN`.
- **Export:** kopie souborů katalogu do nové složky, bez obrázků.
- **Zkratky:** Ctrl+O, Ctrl+N, Ctrl+I, F5.

Úpravy záznamů UI nenabízí a tlačítko Uložit proto nemá.

## 5. Architektura

| Část | Umístění | Úkol |
| --- | --- | --- |
| Modul a UI | [Archivist.Module](../src/Modules/Archivist/Archivist.Module) | Registrace, pracovní plocha, dialogy, texty. Žádná pravidla migrace ani přímý zápis |
| Katalogy profilu | [CatalogStore.cs](../src/Modules/Archivist/Archivist.Data/CatalogStore.cs) | Seznam, otevření, založení, import, uložení, export |
| Migrace | [Archivist.Data](../src/Modules/Archivist/Archivist.Data) | Vrstva z AR-03, společná s CLI |

Vzorem byl Memoir: `IModule`, úlohy přes `ITaskService`, zápis přes společnou bránu obnovy `Lifecycle.EnterWriter`, sdílené prvky z Controls. Modul není v `HubComponents`, aby netvrdil, že je zálohovaný. **Integrační bod pro AR-07** je složka `Modules/Archivist/catalogs` a právě tento seznam.

```text
Modules/Archivist/
  workspace.json             naposledy otevřený katalog, jen pohodlí
  catalogs/<název>/
    catalog.json             pracovní katalog, jediný přepisovaný soubor
    source.json              zdroj importu, nepřepisuje se
    import-report.json       zpráva o importu, nepřepisuje se
```

Verze modulu je 0.0.0. Verze Shellu a ostatních modulů se nezměnily. Changelog vznikne až se schváleným vydáním.

## 6. Ukládání

> Zápis katalogu po nezávislém review nahradila přísnější verze, viz [kapitola 10](#10-ar-04-fix--nálezy-nezávislého-review). Tabulka chování platí dál.

Základem je stávající `DocumentFile` (dočasný soubor, zápis na disk, atomická náhrada, kontrola revize). Specializace přidává kontrolu původu katalogu, vnější změny a volného místa.

| Situace | Chování |
| --- | --- |
| Novější verze, poškozený, neúplný nebo chybějící katalog | Srozumitelné odmítnutí. Soubor zůstane beze změny, prázdný katalog místo něj nevznikne |
| Soubor drží jiný program | Odmítnutí, po uvolnění jde otevřít |
| Změna souborů katalogu mimo modul | Upozornění při návratu do okna a nabídka „Načíst znovu“. Uložení i export se odmítnou |
| Dva zápisy stejné revize | Vyhraje právě jeden, druhý dostane `changedOutside` |
| Plný disk, chyba zápisu, zrušení, probíhající obnova | Původní soubor zůstane, rozpracovaný stav jde uložit znovu |
| Přesměrovaná složka nebo soubor | `pathRefused` |

Zrušit operaci jde do okamžiku náhrady souboru nebo přejmenování složky. Potom už je výsledek platný. Uložení je ověřené přes datovou vrstvu změnou existující hodnoty, UI ho zatím nevolá.

## 7. Testy

Release, 19. 12. 2026, vše nově spuštěné. Plošná regrese neproběhla podle zadání.

| Sada | Výsledek |
| --- | --- |
| `RadimHub.Archivist.Tests <pracovní složka>` | **63 / 63**, z toho 8 nových testů ukládání, 0 přeskočeno |
| `RadimHub.Tests --archivist --screenshots <složka>` | **9 / 9** |
| `RadimHub.Tests --archivist --volume <složka> --only volume` | **2 / 2** |
| `RadimHub.Tests --archivist-published <run-candidate.cmd> <složka>` | **1 / 1** |
| `--memoir` | 17 / 17 |
| `--radimnexus`, `--settings-modernization`, `--module-design`, `--settings-composition` | 50 / 51, 7 / 9, 14 / 15, 13 / 14 |

Nástroje pro prohlížeč a inspektor z AR-03 se nezměnily, jejich testy se neopakovaly.

**Známá selhání mimo tuto změnu** (stav AR-04, uzavřeno v kapitole 10). Pět testů Shellu očekává stav před Mastermindem. Posouzeno rozborem kódu a diffu, na `main` znovu nespuštěno:

| Test | Zastaralé očekávání |
| --- | --- |
| RN-01, SPB-07E.3 | 6 zálohovaných komponent, od Mastermindu je jich 7. Archivist mezi nimi není |
| SET-11 | 19 changelogů, s Mastermindem je jich 20 |
| SET-D | 5 dlaždic modulů. S Mastermindem 6, na této větvi 7 |
| UI: sidebar | Verze v horní liště, dnes je ve stavové liště |

**Výkon** (jednoduchý seznam, ne galerie). Importovaný objem je syntetický:

| Měření | 3 000 záznamů, 8 MiB | 10 000 záznamů, 26 MiB |
| --- | ---: | ---: |
| Import s analýzou | 2,8 s | 5,6 s |
| Otevření po restartu | 0,4 s | 0,9 s |
| Nejdelší nečinnost okna při otevření / importu | 128 / 206 ms | 133 / 164 ms |
| Výběr záznamu, medián / nejhorší | 13 / 29 ms | 11 / 38 ms |
| Posun o stránku | 7 ms | 6 ms |
| Uložení | 0,18 s | 0,32 s |
| Nejvyšší paměť procesu | 383 MiB | 1 194 MiB |

Paměť je špička testovacího procesu při importu, u většího objemu obsahuje i předchozí běh. Měřeno před poslední opravou pořadí zobrazení, která výkon neovlivňuje.

**Chyby nalezené a opravené při kvalifikaci:**

- Na displeji s měřítkem nad 100 % by se prvky modulu a dialogů nezvětšily: automatické škálování proběhlo dřív, než byly prvky na místě.
- Pracovní plocha se při dlouhém názvu katalogu roztáhla mimo okno.
- První otevření 10 000 záznamů blokovalo okno 925 ms, nyní 133 ms.
- Při otevírání posledního katalogu na okamžik probliklo tlačítko importu z úvodní obrazovky. Nyní to hlídá test.
- Import ve větším měřítku zkracoval text potvrzení.

## 8. Kandidát a snímky

- **Spuštění:** `artifacts/ar04/run-candidate.cmd`. Vlastní data má v `artifacts/ar04/data`, složka je prázdná. Zkušební exporty k importu jsou v `artifacts/ar04/samples`.
- **Sestavení:** `dotnet publish src/RadimHub.Shell/RadimHub.Shell.csproj -c Release -r win-x64 --self-contained true -p:ArchivistCandidate=true -o artifacts/ar04/candidate`
- **Ochrana:** bez správného `RADIMHUB_AR04_ROOT` skončí kódem 64 a nic nezapíše. Ověřeno pro chybějící, cizí i relativní cestu. V titulku okna je „Archivist AR-04 · izolovaný profil“.
- **Ověřeno na publikovaném EXE:** start spouštěčem, otevření modulu z Domů, import, čisté ukončení, nový start, shodný katalog. Import v EXE volala zkouška přes datovou vrstvu, dialog importu ověřuje test Shellu.
- **Snímky:** `artifacts/ar04/screenshots` (Domů, prázdný stav, import, katalog, diagnostika, malé okno 840 × 600, oba motivy, 125/150/200 %).
- `artifacts/current` má před prací i po ní stejný otisk.

Složka `artifacts/` není v Gitu, na jiném počítači je potřeba kandidáta sestavit znovu.

## 9. Omezení

- **Skutečný displej s vyšším DPI** nebyl k dispozici. Měřítka 125 až 200 % jsou emulovaná nahrazením systémového DPI. Text detailu a textových polí v emulaci zůstává malý a ikony navigace jsou oříznuté, obojí je vlastnost emulace.
- **Čtečka obrazovky** nebyla spuštěna. Ověřeny jsou přístupné názvy, klávesnice a kontrast.
- **Exportovanou složku** katalogu UI neumí načíst zpět. Případná obnova patří do AR-07.
- **Konflikty** UI jen ukazuje, rozhodnout je umí zatím jen CLI.
- **Přejmenování a smazání katalogu** v UI není.

## 10. AR-04-FIX – nálezy nezávislého review

Všechny čtyři nálezy se potvrdily a jsou uzavřené. Regrese nese číslo nálezu v názvu testu (`AR04-RV-…`).

### RV-01 – pět testů Shellu

Baseline je `main` ve stavu `cb4ef95`, předek této větve, sestavený odděleně. **Všech pět testů selhává už tam**, chyby tedy nezavinil Archivist. Výjimkou je SET-D: ten na `main` našel 6 dlaždic a na větvi 7, jeho očekávání proto Archivist mění také.

| Test | Baseline | Větev před opravou | Příčina | Oprava očekávání |
| --- | --- | --- | --- | --- |
| RN-01 | 7 komponent místo 6 | stejně | Test plánovaných karet hlídal i cizí kontrakt, počet zálohovaných komponent | Ověřuje jen, že žádná plánovaná karta v záloze není. Přesný seznam hlídá SPB-07E.3 |
| SPB-07E.3 | 7 místo 6, 5 modulů | stejně, navíc by chyběl Archivist | Mastermind je zálohovaný i aktivní | Vyjmenovaný seznam 7 zálohovaných komponent a zvlášť 7 aktivních modulů. Nově hlídá, že Archivist v Backup V2 **není** |
| SET-11 | 20 místo 19 | stejně | Přibyl changelog Mastermindu | Vyjmenovaný seznam, Archivist v něm do prvního vydání není |
| SET-D | 6 místo 5 | 7 | Mastermind, na větvi i Archivist | Vyjmenovaný seznam dlaždic |
| UI: sidebar | verze není v horní liště | stejně | RN-06 ji přesunul do stavové lišty | Kontroluje stavovou lištu a přístupný název horní lišty |

Počty nahradily vyjmenované seznamy, takže příští změna řekne, co přesně přibylo. Produkční kód se kvůli těmto testům neměnil.

### RV-02 – bezpečnost uložení

**Reprodukce na kódu AR-04:** připravený soubor šlo přepsat mezi zápisem a náhradou. Původní katalog tím zanikl a zůstal porušený obsah, chyba přišla až po nahrazení. Založení katalogu v přesměrované datové složce vytvořilo `catalogs` za odkazem dřív, než ho kontrola odmítla. Zdroj a zpráva importu se po kontrole zavřely, před náhradou je tedy šlo změnit.

**Oprava:** [GuardedReplace.cs](../src/Modules/Archivist/Archivist.Data/GuardedReplace.cs) jen pro Archivist, `DocumentFile` ostatních modulů se nezměnil. Od první kontroly po náhradu drží otevřenou složku, zámek (stejný soubor jako `DocumentFile`), zdroj, zprávu i připravený soubor, vše bez následování odkazů. Původní katalog je držený proti zápisu a jeho totožnost se porovnává těsně před náhradou. Náhrada běží přes tentýž otevřený soubor. Chybějící složky se zakládají po jedné pod drženým rodičem. Nové `Commit` mění vlastní kopii, takže do úspěchu zůstává otevřený katalog beze změny.

**Zbytkové okno:** program, který nerespektuje zámek, může v okamžiku jediného systémového volání vyměnit *jméno* `catalog.json` za jiný soubor. Archivist pak nahradí tento cizí soubor. Nezapíše mimo složku katalogu, pozná to a ohlásí chybu místo úspěchu. Nechráněný je také zápis přes paměť namapovanou ještě před uložením. Na souborovém systému bez potřebného přejmenování (FAT, exFAT) se uložení odmítne a nic se nezmění.

**Testy:** 9 nových. Každý útok běží ve třech okamžicích uložení, mimo složku leží kontrolní soubor. Pokrývají i osm souběžných zápisů, nedostatek místa, zrušení, zavřenou bránu obnovy a selhání po náhradě.

### RV-03 – změna mimo aplikaci

**Reprodukce:** změna se stejnou délkou a vráceným časem, stejně jako změna samotného zdroje nebo zprávy, nebyla nalezena.

**Oprava:** `CheckOutside` porovnává otisk všech tří souborů, jejich zmizení, přibytí i přesměrování. Velikost ani čas nerozhodují. Stejný obsah v jiném běžném souboru je stále tentýž katalog. Kontrola běží na pozadí při návratu do okna, nejvýš jedna najednou, a výsledek pro už zavřený katalog se zahodí. Uložení a export ověřují totéž znovu samy.

### RV-04 – zrušení po dokončení zápisu

**Příčina:** `ITaskService.Start` označí úlohu jako zrušenou vždy, když zrušení přišlo, i když cíl už vznikl.

**Oprava:** `StartTracked` a `WorkResult`, které už měl `TaskService`, jsou nově v kontraktu `ITaskService`. Má výchozí implementaci, stávající implementace se tedy nemění a `ModuleApi.Version` zůstává. Vrátí-li práce výsledek, je úloha dokončená. Chyba po vzniku cíle je `Failed` s textem, že katalog existuje, a dialog se kvůli ní sám nezavře. Zrušený import říká „Nový katalog nevznikl“.

### Výsledky po opravě

| Sada | Výsledek |
| --- | --- |
| `RadimHub.Archivist.Tests` | **73 / 73**, opakovaně třikrát |
| `--archivist` | **10 / 10** (8 + 2 nové) |
| `--settings-modernization`, `--module-design`, `--settings-composition` | **9 / 9, 15 / 15, 14 / 14** |
| `--radimnexus` | **50 / 51** |
| `--settings-shell`, `--memoir` (uživatelé kontraktu úloh) | 7 / 7, 17 / 17 |

Zbylé selhání v `--radimnexus` je `UI RN-02.1` (klik myší na záložku). Při AR-04 i při prvním běhu baseline prošlo. Později spadlo stejně na **nezměněném sestavení baseline**, závisí tedy na prostředí, pravděpodobně na poloze skutečného kurzoru. Kód záložek se nezměnil.

## Stav předání

**Hotovo:** AR-03-FIX, AR-04A až AR-04D a AR-04-FIX na syntetických datech. Projekt jde sestavit.

**Otevřené:** formální R1 a R2, R4 před AR-07, R5 před skutečnou migrací, případné RH-ID.

**Známé chyby:** v Archivistu žádné. Jeden test myši v Shellu závisí na prostředí, viz kapitola 10.

**Další krok:** AR-05a, viz [ARCHIVIST_AR05A.md](ARCHIVIST_AR05A.md). Skutečnou migraci bez schválení nezahajovat.
