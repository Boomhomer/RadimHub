# AR-09 – Heritage 1.0.0

Stav: **20. 12. 2026** · Větev: `feature/archivist-audit` · Výchozí commit: `52e016f` · `main` před sloučením: `4e157e9`

Modul Archivist vychází jako **Heritage 1.0.0** se Shellem 0.15.0. Ostrý převod sbírky součástí vydání není.

## 1. Schválené zadání

Uživatel 20. 12. 2026 po závěrečném review s verdiktem GO schválil přejmenování, integraci, vydání, sloučení do `main` i publikaci, bez další mezilehlé brány.

| Část | Obsah |
| --- | --- |
| **Přejmenování** | Uživatelský název Heritage všude v aplikaci a v aktuální dokumentaci. Historické záznamy zůstávají. Stabilní ID, cesty, schémata, manifesty a kompatibilita záloh se nemění, vzhled také ne |
| **Uzavření rozsahu** | P-47, P-48, R1, R2 a R5, viz [kapitola 4](#4-uzavření-rozsahu) |
| **Integrace** | Aktuální `main` se zachováním obou stran, hlavně Mastermind 0.5.0 a Singularity 1.0.0 |
| **Kvalifikace** | Předprodukční regrese, dokončené statické review tisku, izolovaný kandidát v `artifacts/ar09` |
| **Vydání** | Verze, dokumentace, sloučení a push bez přepisu historie, publikace do `artifacts/current` s kontrolou SHA-256 |

**Schválené výjimky:** skutečný NAS a fyzický tisk zůstávají NOT RUN a vydání neblokují. Ostrá migrace NOT RUN. Starší selhání `--backup-v2-lab boundary` se eviduje zvlášť.

**Mimo rozsah:** nové funkce, ostrá migrace, převod sbírky a změny Singularity.

## 2. Název a původní identifikátory

Změnil se jen název, který vidí uživatel. Všechno, podle čeho aplikace hledá data nebo pozná zálohu, zůstává pod původním jménem. Nic se proto nepřesouvá a nepřevádí.

| Co | Hodnota |
| --- | --- |
| Název v aplikaci | **Heritage** (dříve Archivist): navigace, Domů, záhlaví, dialogy, hlášení, nastavení, zálohy, tisková úloha, export do prohlížeče |
| ID modulu i komponenty Backup V2 | `Archivist` |
| Data v profilu | `Modules\Archivist` |
| Formáty souborů a manifestů | `radimnexus.archivist.*` |
| Projekty, jmenné prostory, názvy ovládacích prvků | `RadimHub.Archivist`, `RadimHub.Archivist.Data` |
| Název nové zálohy samotného modulu | Začíná `RadimNexus-Heritage-`. Obnova se řídí obsahem, dřívější názvy souborů platí dál |
| Mapový server | Aplikace se hlásí jako `RadimNexus-Heritage` s verzí modulu |

Kompatibilitu ověřuje samostatný test nad kopiemi profilu, archivů a úložiště médií, které vytvořil ještě Archivist: profil se otevře se stejným otiskem katalogu, starý archiv i společná obnova projdou a nová záloha do starého úložiště nezkopíruje znovu žádný nezměněný obrázek.

**Ruční kopie profilu** nepřenese oprávnění soukromých složek a záloha katalogů ji pak odmítne. Platí to stejně pro všechny moduly, běžné aktualizace aplikace se to netýká.

## 3. Integrace s `main`

Sloučení je samostatný commit `b155fca`. Konfliktů bylo deset, přesně podle [rozboru v AR-08](ARCHIVIST_AR08.md#10-integrace-s-main), a ve všech zůstaly obě strany.

- Singularity je v seznamech před Heritage, výčty ikon a motivů se jen doplňují. Barvy Mastermindu jsou z `main`.
- Povinných komponent zálohy je osm, Singularity zůstává volitelná. Výchozí výběr zálohy má devět komponent.
- Přesné seznamy modulů v testech Shellu jsou doplněné o oba moduly.
- Podmíněné režimy izolovaných kandidátů zůstaly vedle sebe a produkční sestavení neobsahuje žádný.

**Vada převzatá z `main`:** stránka zálohy označovala Singularity jako „Neznámá komponenta“ s nedoloženým rozsahem. Shell teď ukazuje její název a „profily komprese a extrakce“. Modul Singularity se nezměnil.

## 4. Uzavření rozsahu

| Položka | Rozhodnutí pro 1.0.0 |
| --- | --- |
| **P-47** Export zpět pro 1.7.0 | Zůstává v nástroji příkazové řádky `migration/archivist/cli`, do aplikace se nepřidává |
| **P-48** Export výběru jako holý seznam | Mimo rozsah |
| **R1** Uložení katalogu | JSON, bez databáze |
| **R2** Originály | Zůstávají ve vlastní složce uživatele |
| **R3** Přejmenování obrázků | Schválené ruční sjednocení se žurnálem, beze změny |
| **R4** Záloha originálů | Schválená samostatná záloha médií, beze změny |
| **R5** Skutečný export | Uzavřená je jen analýza. **23 nevyřešených obrazových vazeb** se řeší až při samostatně schválené migraci |

Žádná z položek neodporuje dřívějšímu rozhodnutí uživatele. U P-47 doporučovalo AR-08 doplnit export do nabídky, šlo ale jen o návrh.

Výsledek parity: 44 ze 49 položek implementovaných, 2 nahrazené, 1 se nepřenáší, 1 jen v příkazové řádce a 1 mimo rozsah. Podrobnosti jsou v [matici](../migration/archivist/PARITY.md).

## 5. Statické review tisku AR-06C

Přečtený byl celý tisk: výpočet archu, tisková úloha, průběh, vykreslení, štítky, tisk záznamu a oba dialogy. Opravy RV-01 až RV-03 jsou v kódu a drží.

| ID | Nález | Oprava |
| --- | --- | --- |
| **AR06C-RV-04** | Zrušení, které přišlo až po úplném předání dokumentu tiskárně, ohlásilo „zrušeno“, i když se dokument vytiskl | Dokončené odeslání se hlásí jako odeslané. Test ruší úlohu přesně v tomto okamžiku |

Další vada se nenašla. Jde o autorské review, **ne o nezávislé**. Fyzické přeměření zůstává NOT RUN.

## 6. Verze

| Komponenta | Verze | Důvod |
| --- | --- | --- |
| Heritage (modul i datová vrstva) | **1.0.0** | První vydání |
| Shell | 0.14.0 → **0.15.0** | Nový modul, jeho záloha, obnova a kontrola před zavřením |
| Contracts | 0.2.0 → **0.3.0** | `StartTracked` a `WorkResult` |
| Core | 0.6.0 → **0.7.0** | Sledované úlohy, `WorkResult` přesunutý do Contracts |
| Ostatní | beze změny | Backup a Restore jen zpřístupňují vnitřní typy testům |

## 7. Testy

Prostředí: Release, syntetická data, izolované profily. Všechno v 7.1 běželo nově nad sloučeným stavem 20. 12. 2026.

### 7.1 Nově spuštěné

| Sada | PASS | FAIL | Poznámka |
| --- | ---: | ---: | --- |
| Sestavení `RadimHub.slnx` | ✓ | 0 | 0 varování, 0 chyb |
| Data Heritage | 226 | 0 | |
| UI Heritage se snímky | 76 | 0 | Po každém kroku navíc hledá starý název ve všech textech |
| Tisk po opravě RV-04 | 12 | 0 | |
| Data z doby Archivistu (`--archivist-backup … --earlier`) | 1 | 0 | Profil, archivy a úložiště z `ar09-review-fix` |
| Heritage přes Backup V2 | 2 | 0 | |
| `RadimHub.Backup.Tests` | 36 | 0 | |
| `RadimHub.Restore.Tests` | 83 | 0 | |
| `RadimHub.Backup.Compatibility.Tests` | 4 | 0 | |
| `RadimHub.Profiles.Tests` | 14 | 0 | |
| Obecná sada Shellu | 81 | 0 | |
| Skladba nastavení / modernizace nastavení | 15 / 9 | 0 | Přesné seznamy modulů a komponent |
| RadimNexus | 50 | **1** | Známé selhání, viz 7.2 |
| Memoir | 17 | 0 | Jeden test poprvé selhal, protože schránku Windows držel jiný program. Samostatně prošel |
| Mastermind: editor / struktury / obsah uzlů / Backup V2 | 4 / 12 / 5 / 1 | 0 | Viz 7.2 |
| Singularity v Shellu | 9 | 0 | |
| Vzhled modulů / značka | 15 / 6 | 0 | |
| Kalendar / ImageBatch / ImageDownloading / XmlProcessing | 85 / 42 / 8 / 11 | 0 | ImageDownloading bez měření výkonu |
| Publikovaný kandidát | 1 | 0 | [Kapitola 8](#8-izolovaný-kandidát) |

Snímky ve světlém i tmavém režimu jsou zkontrolované: Domů, galerie, editor, kolekce, mapa, nastavení, záloha a obnova. Název Heritage je všude, starý nikde.

### 7.2 Selhání a opravené testy

- **RadimNexus, „drag can be cancelled“:** test simulované myši citlivý na časování, popsaný už v [RADIMNEXUS](RADIMNEXUS.md). Dřív samostatně procházel, teď opakovaně selhal i samostatně. Kód karet ani test se proti `main` nezměnily, vydání ho proto neblokuje. Dál se nezkoumal.
- **Mastermind MM-02:** editorový test z `main` hledal prvky, které verze 0.5.0 nahradila nebo doplnila (formátovaná poznámka, další seznam v inspektoru). Upravila se dvě hledání v testu. Kód Mastermindu se nezměnil.

### 7.3 Převzaté

Měření výkonu a mutace 18 z 18 z AR-08 a AR-09-REVIEW-FIX. Od té doby se v datové vrstvě Heritage změnily jen texty, název souboru zálohy, hlavička pro mapový server a verze.

### 7.4 Neprovedené

| Zkouška | Stav |
| --- | --- |
| Skutečný NAS | **NOT RUN**, schválená výjimka |
| Fyzický tisk a měření | **NOT RUN**, schválená výjimka |
| Ostrá migrace | **NOT RUN**, není součástí vydání |
| `--backup-v2-lab boundary` | **NOT RUN**, starší známé selhání ([AR-07A, kapitola 13.5](ARCHIVIST_AR07A.md)) |
| `RadimHub.XmlFeeds.Tests`, `RadimHub.XmlFeedExplorer.F2` | **NOT RUN** kromě režimů `b1` a `c1` nad produkčním workerem. Kód Synapse je shodný s `main`, změny Contracts jen přidávají |
| `RadimHub.ArchiveProcessing.Tests` | **Neúplné.** Na tomto místě chybí připravené soubory (`7z.exe`, vzorek odkazů): 20 testů prošlo, 3 selhaly na chybějícím souboru a sada potom skončila. Kód je shodný s `main`, platí výsledky z vydání Singularity 1.0.0 |

## 8. Izolovaný kandidát

`artifacts/ar09/candidate/`, spouštěče `run-candidate.cmd` a `run-candidate-obnova.cmd` ve složce `artifacts/ar09/`.

Na skutečném EXE prošla záloha v obou režimech, zálohy médií, společná obnova do druhého profilu s restartem a opětovné otevření obou profilů. Všechny čtyři starty skončily kódem 0 a otisk katalogů byl shodný. Bez `RADIMHUB_AR09_ROOT` nebo s cizí cestou skončí EXE kódem 64 a nic nezapíše.

SHA-256 souboru `RadimHub.Shell.exe` kandidáta: `3d1914692e6fd49551f5640b275eb357b0606f0b189194bb1e59a0df42cac688`.

## 9. Známá omezení

- Na síťovém úložišti nelze zaručit, že se přečtený objekt do konce zálohy nezměnil. Záloha je pak **úplná, ale neověřená**. Obsah potvrdí samostatné Ověřit úložiště.
- Důkladná záloha drží otevřené nejvýše 60 000 objektů. Větší se dokončí, ale obsah se neoznačí jako ověřený.
- Před tiskem na etikety je potřeba vytisknout a změřit zkušební stranu.
- Do ostrého převodu zůstává hlavní aplikací pro sbírku PostcardCollector 1.7.0.

## 10. Vydání

Produkční sestavení vzniká až z výsledného `main`:

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false -o artifacts/ar09/staging
```

**Git: RELEASED.** Vydání `e9d7736`, sloučení do `main` `0283146`, push bez přepisu historie.

**Místní publikace: DOKONČENO** 20. 12. 2026. `artifacts/current` obsahuje Release win-x64 z commitu `0283146`.

| Kontrola | Výsledek |
| --- | --- |
| Soubory | 270, všechny shodné se stagingem podle SHA-256 |
| `RadimHub.Shell.exe` | `c8042789205148752ed1d76086d8ee950434e1792776bd54990ffd8c3c22f902` |
| `RadimHub.Shell.dll` | `e541bf0b6532cd13c9e66dfe62be663d52571a358af8f33263814eabca4c1898` |
| `RadimHub.Archivist.dll` | `501db28a592fa9652bc8f1c3839b721108f089fb135e4a16d95b1b83f677efd0` |
| Start a čisté ukončení | 3 z 3 v izolovaném profilu, skutečný profil beze změny |
| Kód izolovaných kandidátů | V sestavení není |

**Předchozí `artifacts/current` byl neúplný:** ve složce `XmlWorker` chybělo 176 ze 194 souborů včetně `RadimHub.XmlWorker.exe`, takže Synapse v něm nemohl zpracovávat XML. Nové sestavení je kompletní a worker prošel dvěma sadami testů importu. Příčina neúplné kopie se nezjišťovala.

Git obsah `artifacts/` nepřenáší, na jiném počítači je potřeba nové sestavení.

## Stav předání

- **Hotovo:** přejmenování, integrace, uzavření rozsahu, statické review tisku, kvalifikace, kandidát, vydání i místní publikace.
- **Rozpracováno:** nic. Projekt jde sestavit.
- **Neověřeno:** skutečný NAS, fyzický tisk a skutečná sbírka.
- **Další krok:** žádný automaticky. Převod sbírky i vyřešení 23 obrazových vazeb vyžadují samostatné schválení.
