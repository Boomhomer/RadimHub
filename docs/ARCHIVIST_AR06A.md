# Archivist – AR-06A: Obrazová vrstva a rozhodnutí R3

Stav 19. 12. 2026 na větvi `feature/archivist-audit` (navazuje na `0144c8ea64fdae06d146ddebc7c61bf00b8fb626` po dokončení a opakovaném nezávislém statickém review `AR-05C-REVIEW-FIX`).

## 1. Referenční audit, reuse a ověření stability identifikátorů (AR-06A-01)

Ověřeno proti PostcardCollector 1.7.0 (`fd444d55fcd99ce651bce45f0a8c3390479b8642`, položky parity `P-04`, `P-10`, `P-15`, `P-37`, `P-39`, `P-40`, `P-41`).

- **Bezpečné využití existujících služeb RadimHubu:** `RadimHub.Archivist.Data` referencuje sdílenou nemodulovou knihovnu `RadimHub.ImageProcessing` (`Magick.NET-Q8-x64 [15.1.0]`). Nevzniká žádná závislost mezi moduly (`ImageConverter.Module` není dotčen) ani žádná nová externí knihovna.
- **Ověření stability identifikátorů pro R3 (08A):**
  - **ID záznamů (`CatalogChanges.NextId()`):** Monotónní (`P000001`, …) a nikdy se nerecyklují (smazané záznamy jsou evidovány v `removed`, rezervují se i ID z karantény, konfliktů a obrazových klíčů). **Ověřeno stabilní.**
  - **ID součástí a stran (`RecordDraft.AddComponent`, `RecordDraft.AddPage`, `MediaSlot.PartId`):** Jsou uložena jako explicitní textové vlastnosti `component["id"]` a `page["id"]` nezávislé na pořadí v poli. Konvence R3 používá výhradně tyto stabilní řetězce z `MediaSlot.PartId`, nikoliv indexy v poli; chybí-li u importované součásti stabilní textové ID, je položka v náhledu R3 bezpečně označena jako `UnstablePartId` a přeskočena. **Nevyžaduje změnu datového schématu.**

## 2. Architektura obrazové vrstvy a cache (AR-06A-02, AR-06A-03)

- **`ArchivistImageService` (`src/Modules/Archivist/Archivist.Data/ArchivistImageService.cs`):**
  - Otevírá soubory výhradně přes `MediaRoot.OpenRead(relativePath)` (ověření handle, zákaz symlinků/junctions, traversal ochrana `RelativePath.Refusal`).
  - Podporované formáty: JPEG (včetně `AutoOrient()` podle EXIF orientace), PNG, WebP, GIF, BMP, TIFF, AVIF, HEIC + vložené `data:` URL.
  - Preflight limity před dekódováním pixelů: `MaxFileBytes = 100 MiB`, `MaxSourcePixels = 100 MP`, `MaxSourceDimension = 25 000 px`, `MaxEmbeddedBytes = 16 MiB`.
  - Asynchronní dekódování mimo UI vlákno s `CancellationToken` a omezenou souběžností (`SemaphoreSlim`, 2–4 vlákna dle CPU).
  - Originály jsou otevírány striktně read-only a při prohlížení ani generování náhledů se nikdy nemění.
- **`ThumbnailCache` (`src/Modules/Archivist/Archivist.Data/ThumbnailCache.cs`) a `ThumbnailManager` (`ThumbnailManager.cs`):**
  - Regenerovatelná disková cache uložena výhradně v profilu modulu (`<moduleDir>/cache/thumbs/<prefix>/<sha256>.thumb`), zcela odděleně od originálů.
  - Klíč cache obsahuje katalog, kořen médií, relativní cestu, velikost souboru, čas poslední změny (UTC ticks) a cílovou hranu (`GalleryEdge = 320 px`, `DetailEdge = 640 px`) → automatická invalidace při změně originálu, vazby nebo R3 přejmenování.
  - Limity: disková cache `DefaultMaxBytes = 256 MiB` (LRU prořezání), paměťová LRU cache v UI `DefaultMaxMemoryItems = 240` bitmap s okamžitým `Dispose()` při vyřazení.
  - Poškozené nebo smazané soubory cache se tiše a bezpečně regenerují na vyžádání. Při přepnutí stránky, filtru nebo katalogu se rozpracované požadavky ruší (`CancelPending()`).

## 3. Galerie, detail, prohlížeč, připojení a diagnostika (AR-06A-04 až AR-06A-07)

- **Galerie (`GalleryView.cs`):** náhledy na kartách se zachováním poměru stran (`DrawAspectFit`), přepínání líce a rubu (`Líc / Rub` pilulka na kartě + klávesa `F`, `P-04`), jasné rozlišení stavů (`Načítám…`, `Chybí soubor`, `Chyba obrázku`, `Bez složky médií`, `Bez obrázku`), Drag & Drop obrázků pro zakládání záznamů (`P-10`).
- **Detail (`RecordImageStrip.cs` + `ArchivistWorkspace.Media.cs`):** horizontální pás náhledů líce, rubu i všech stran součástí, akce `Zobrazit` a `Obrázky ▾` (připojit/nahradit líc, rub i konkrétní stranu součásti, odebrat vazbu bez smazání originálu, sjednotit názvy jednoho záznamu).
- **Nativní prohlížeč (`ImageViewerForm.cs`):** otevření z galerie i detailu, zoom `10–800 %` (kolečko myši, `+`/`-`, tlačítka), `Přizpůsobit` (`0`), `1:1` (`1`), tažení myší, přechod mezi stranami a součástmi (`←`/`→`, `PageUp`/`PageDown`), `Esc` pro návrat bez ztráty kontextu a okamžité uvolnění bitmap.
- **Připojení a zakládání záznamů (`CatalogMediaChanges.cs`, `MediaFileAttachment`):**
  - Existující soubor uvnitř složky médií zachovává původní název a umístění (08B).
  - Externí soubor se kopíruje do složky médií pod stabilním názvem R3 bez přepsání existujícího souboru.
  - Odebrání vazby (`ClearSlotImage`) nikdy nemaže fyzický soubor na disku.
  - Všechny operace respektují `LeaveDraft()` a atomický `CatalogStore.Commit`.
- **Diagnostika a párování (`MediaDiagnosticsDialog.cs`):** využívá `DiskInventory.Scan` + `Concordance.Build` z AR-03; zobrazuje platné, chybějící, nejednoznačné shody, neplatné cesty a nepřiřazené soubory; při více shodách nikdy nevybírá automaticky a vyžaduje ruční výběr uživatele.

## 4. Rozhodnutí R3 – stabilní názvy a ruční sjednocení (AR-06A-08)

**Schválené rozhodnutí R3 (závazná odchylka od PostcardCollectoru 1.7.0):**
Automatické přejmenování originálů při ukládání nebo úpravách katalogových metadat (`P-41` v 1.7.0) je záměrně odstraněno. Místo něj Archivist používá stabilní konvenci názvů (`{ID}_front.{ext}`, `{ID}_back.{ext}`, `{ID}_{součást}_{strana}.{ext}`, přípona malými písmeny, bez proměnlivých metadat) a explicitní ruční operaci **Sjednotit názvy obrázků (R3)** (`RenameImagesDialog.cs` + `ImageRenameEngine.cs`).

- **Náhled (`ImageRenamePlan.Build`):** striktně read-only, podporuje rozsah jeden záznam / vybrané záznamy / celý katalog; detekuje `AlreadyCanonical`, `MissingFile`, `TargetExistsCollision`, `BatchCollision`, `SharedFileConflict` (více katalogových vazeb na jeden soubor), `InvalidSourcePath`, `InvalidTargetName`, `UnstablePartId` i bezpečné case-only přejmenování (např. `.JPG` → `.jpg` ve 2 krocích bez přepsání).
- **Konzistence a zotavení po pádu (`ImageRenameEngine.Execute` / `RecoverPendingJournal`):**
  - Před přejmenováním vytváří minimální per-katalogový žurnál `rename-journal.json` ve složce katalogu (mimo složku médií).
  - Před každým fyzickým přejmenováním znovu ověřuje stav zdroje a cíle (`MediaRoot`).
  - Po přejmenování atomicky ukládá vazby do `catalog.json` přes `CatalogStore.Commit` (zachovává `originalName` a všechna ostatní metadata).
  - Při selhání uložení katalogu automaticky vrací přejmenované soubory na původní názvy bez přepsání jakéhokoli souboru; při přerušení/pádu procesu žurnál zůstává a `RecoverPendingJournal` bezpečně sladí vazby při příštím otevření.

## 5. Kvalifikace, integrita originálů a výkon (AR-06A-09)

Všechna ověření proběhla v konfiguraci **Release** nad syntetickými daty v izolovaných profilech:

| Sada | Výsledek | Rozsah |
| --- | --- | --- |
| `RadimHub.Archivist.Tests` (celá sada) | **129 PASS, 0 FAIL, 0 SKIP** | Všech 5 nových sad AR-06A (dekódování vč. EXIF AutoOrient & SHA-256 originálů, cache & regenerace, připojení/odebrání bez mazání souboru, R3 přejmenování/kolize/sdílené soubory/case-only/SHA-256, selhání commitu & rollback & zotavení z žurnálu) + kompletní regrese AR-03 až AR-05C |
| `RadimHub.Tests --archivist --only=AR-06A` | **3 PASS, 0 FAIL** | Galerie s náhledy, `Líc/Rub`, detail strip, prohlížeč (zoom, přepínání, opakované otevírání), založení z obrázků, diagnostika, R3 dialog, ochrana konceptu, snímky Light/Dark, výkon 3k / 10k / 1+ GB |

- **Integrita originálů:** u všech testovacích originálů (dekódování JPEG s EXIF, kopírování externího PNG, R3 přejmenování, rollback i zotavení z žurnálu) doložena přesná shoda **SHA-256** před a po operaci.

### Výkonnostní měření (Release, UI end-to-end)

| Scénář | První náhledy | Studená navigace (4 str.) | Zahřátá navigace (4 str.) | Otevření prohlížeče | R3 náhled | R3 dávka (10 souborů) | Disk cache / LRU | Working set |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| **3 000 záznamů** | 121 ms | 56 ms | 52 ms | 92 ms | 38 ms | – | 6 KB / 6 | 152 MB |
| **10 000 záznamů** | 95 ms | 52 ms | 49 ms | 85 ms | 106 ms | – | 6 KB / 6 | 206 MB |
| **1+ GB sbírka (1 047 MB, 208 souborů)** | 198 ms | – | – | – | 33 ms *(rozsah 10)* | 65 ms | 4 KB / 6 | 212 MB |

### Vizuální kontrola

Z reálného Release sestavení byly pořízeny a prohlédnuty snímky galerie s náhledy a pásem detailu ve světlém i tmavém motivu (`1280×860`, `840×600`), prohlížeče `ImageViewerForm`, dialogu `MediaDiagnosticsDialog` a dialogu `RenameImagesDialog`. Během kontroly byla odhalena a opravena chyba rozvržení odvozených dialogů (`ArchivistDialog.Row` + `Ready()`) a optimalizován výpočet sdílených cest v `ImageRenamePlan.Build` z $O(N^2)$ na $O(N)$ (`52 501 ms → 106 ms` na 10 000 záznamech).

## 6. Izolovaný kandidát a stav předání (AR-06A-10)

- **Spouštěč:** `artifacts/ar06a/run-candidate.cmd` (publikováno do ignorovaného `artifacts/ar06a/candidate/`, data v `artifacts/ar06a/data/`).
- **Izolace:** `ARCHIVIST_CANDIDATE` s proměnnou `RADIMHUB_AR06A_ROOT`, vlastním GUID sestavení a zámkem `.candidate.lock`. Bez proměnné odmítnuto (`ExitCode = 64`), s proměnnou ověřen čistý start, restart i ukončení (`ExitCode = 0`).
- `main`, produkční verze `.csproj`, `artifacts/current` ani větev Mastermindu nebyly dotčeny.

## 7. Zbývající rizika a neověřené oblasti

- Ověřeno výhradně na syntetických datech a syntetických obrázcích (včetně 1+ GB sbírky); ostrý uživatelský katalog a skutečné skeny nebyly dotčeny.
- **R1**, **R2** a **R5** zůstávají otevřené; **R3** je schváleno a implementováno.
- Mapy (`AR-06B`), tisk (`AR-06C`) a Backup V2 (`AR-07`) nejsou součástí této etapy.

**Autorský verdikt pro nezávislé review AR-06A:** **GO**.

## 8. AR-06A-REVIEW-FIX – opravy nálezů nezávislého review

Navazuje na commit `5292e1e58f80890f668d98b5881a1cd7f4582c59` (nezávislé review: **NO-GO**, 4 nálezy).

### AR06A-RV-01 – Žurnál a zotavení po pádu (kritická)

- **Stav:** Potvrzeno a opraveno.
- **Příčina:** `ImageRenameEngine.Execute` zapisoval `rename-journal.json` až po fyzickém přejmenování a neevidoval dočasnou cestu case-only přejmenování ani mezistavy operace.
- **Oprava (`ImageRenameEngine.cs`):**
  - Zaveden trvalý write-ahead žurnál (`version = 2`) s atomickým zápisem a `Flush(flushToDisk: true)` **před první změnou souboru**. Při selhání zápisu žurnálu se přejmenování vůbec neprovede.
  - Každá položka žurnálu eviduje `recordId`, `role`, `componentId`/`pageId`, `oldRelativePath`, `newRelativePath`, předem přidělenou `tempRelativePath` (pro case-only), `sourceSha256` a stav (`planned`, `movingToTemp`, `movedToTemp`, `movingToTarget`, `renamed`, `rollingBack`, `rolledBack`, `failed`).
  - Žurnál je aktualizován před každým fyzickým přesunem i během rollbacku a je smazán teprve po potvrzené konzistenci katalogu a souborů. Při nejednoznačném stavu zůstávají zachovány soubory i žurnál s konkrétním konfliktem; žádný soubor se nikdy nepřepisuje.
- **Ověření:** `AR06A-RV-01` v `ImageLayerTests.cs` – simulované přerušení v bodech `afterPlanJournal`, `afterMoveToTemp` (mezi kroky case-only rename), `beforeCommit`, `afterCommitBeforeJournalDelete` i během rollbacku (`beforeRollbackMove`), ověření SHA-256 originálů a konzistence po restartu.

### AR06A-RV-02 – Bezpečnost zotavení (vysoká)

- **Stav:** Potvrzeno a opraveno.
- **Příčina:** `RecoverPendingJournal` neověřoval shodu katalogu, složky médií, identity záznamu/součásti/strany, aktuální katalogové vazby ani obsahu cílového souboru.
- **Oprava (`ImageRenameEngine.cs`, `ArchivistWorkspace.Media.cs`):**
  - Zotavení ověřuje `catalogName` a kanonickou cestu `mediaFolder` proti žurnálu; při neshodě bezpečně odmítne zotavení a ponechá soubory i žurnál nedotčené.
  - Ověřuje existenci záznamu, slotu, stabilních `componentId`/`pageId` a že aktuální katalogová vazba odpovídá `oldRelativePath` nebo `newRelativePath` (změněnou vazbu nikdy nepřepíše).
  - Ověřuje fyzické soubory výhradně přes `MediaRoot.OpenRead` (ochrana proti traversal, symlinkům a junctions) a porovnává jejich **SHA-256** proti `sourceSha256` v žurnálu (cizí soubor stejného názvu je odmítnut jako konflikt).
  - Při částečném zotavení UI (`OpenRenameImagesAsync`) obnoví katalog a vyčistí paměťovou cache náhledů, aby zobrazení odpovídalo sladěným vazbám, a současně zobrazí hlášení o zbývajících konfliktech.
- **Ověření:** `AR06A-RV-02` v `ImageLayerTests.cs` – změněná složka médií, cizí cílový soubor s jiným SHA-256, změněná vazba v katalogu, smazaný záznam.

### AR06A-RV-03 – Sdílené obrázky (vysoká)

- **Stav:** Potvrzeno a opraveno.
- **Příčina:** `ImageRenamePlan.Build` považoval každou stranu libovolné součásti téhož záznamu se stejnou cestou jako líc/rub za zrcadlenou vazbu.
- **Oprava (`Media.cs`, `ImageRenameEngine.cs`):**
  - `MediaSlot` nově nese `IsMainDocumentMirror`, který je `true` **výhradně** pro stranu součásti s `componentType == "mainDocument"` a odpovídajícím `legacyImageField` (`imageFront` / `imageBack`) se shodnou cestou.
  - `ImageRenamePlan.Build` v lineární složitosti $O(N)$ napříč celým katalogem (bez ohledu na zvolený rozsah) započítává všechny nezrcadlené vazby; samostatné součásti téhož záznamu i vazby z jiných záznamů sdílející stejný soubor jsou bezpečně označeny jako `SharedFileConflict` a přeskočeny.
- **Ověření:** `AR06A-RV-03` v `ImageLayerTests.cs` – skutečné zrcadlení `mainDocument`, nezávislá součást `envelope-1` téhož záznamu i sdílení mezi různými záznamy (včetně jednozáznamového rozsahu).

### AR06A-RV-04 – Invalidace náhledů (střední)

- **Stav:** Potvrzeno a opraveno.
- **Příčina:** Paměťová LRU cache v `ThumbnailManager.cs` nekontrolovala změnu zdrojového souboru pod stejným názvem a disková cache mohla vrátit poškozený `.thumb` soubor s platnou obrazovou hlavičkou bez regenerace.
- **Oprava (`ThumbnailCache.cs`, `ThumbnailManager.cs`, `ArchivistWorkspace.cs`):**
  - Každá položka paměťové cache si pamatuje `(SourceLength, SourceWriteTicks, Status, CheckedTickCount)`. `OnPaint` nadále neprovádí žádné blokující diskové I/O; po uplynutí intervalu (`1 500 ms`) nebo po návratu do okna (`WindowActivated` → `InvalidateStamps()`) proběhne lehká asynchronní kontrola razítka (`TryGetFileStamp`). Při změně, nahrazení, smazání či opětovném objevení souboru se náhled automaticky aktualizuje a stará bitmapa se uvolní.
  - Pokud dekódování souboru z diskové cache selže (včetně poškozeného souboru s platnou JPEG hlavičkou), `ThumbnailManager` automaticky zavolá `ThumbnailCache.GetOrCreateWithStampAsync(..., forceRegenerate: true)` a cache bezpečně regeneruje z originálu.
- **Ověření:** `AR06A-RV-04` v `ArchivistImageTests.cs` – nahrazení souboru pod stejným názvem (modrá → červená), smazání (`Missing`), obnovení (zelená) a samooprava poškozené diskové cache s platnou JPEG hlavičkou.

### Cílené ověření AR-06A-REVIEW-FIX (Release)

- `RadimHub.Archivist.Tests --only=AR-06A`: **5 PASS, 0 FAIL, 0 SKIP**.
- `RadimHub.Archivist.Tests --only=AR06A-RV`: **3 PASS, 0 FAIL, 0 SKIP** (`RV-01`, `RV-02`, `RV-03`).
- `RadimHub.Tests --archivist --only=AR06A-RV-04`: **1 PASS, 0 FAIL** (`RV-04`).
- `RadimHub.Tests --archivist --only="gallery thumbnails"`: **1 PASS, 0 FAIL** (plný UI průchod AR-06A).
- **Převzaté výsledky:** Dřívější velkoobjemová výkonnostní měření (3 000, 10 000 záznamů a 1+ GB sbírka) a vizuální kontrola Light/Dark ze sekce 5 zůstávají v platnosti s výjimkou dávky R3 (přeměřeno v sekci 9 po zavedení SHA-256 a write-ahead žurnálu). Poznámka k I/O: opakované překreslení již načtené položky v paměťové cache neprovádí synchronní I/O a revalidace razítka běží asynchronně na pozadí; při prvním načtení dosud neuloženého náhledu však `ThumbnailCache.GetOrCreateWithStampAsync` před přepnutím do worker vlákna provede rychlou kontrolu razítka a čtení existujícího `.thumb` souboru (známé omezení ponechané beze změny).
- **Aktualizovaný izolovaný kandidát (`artifacts/ar06a/run-candidate.cmd`):** znovu publikován v Release win-x64; guard bez `RADIMHUB_AR06A_ROOT` odmítnut (`ExitCode = 64`), start i čisté ukončení ověřeny (`ExitCode = 0`).

## 9. AR-06A-REVIEW-FIX-02 – dokončení RV-01 a RV-02

Navazuje na commit `429b007fb10bb7dbe4f9e7216b0f594531ab134d` (`RV-03` a `RV-04` byly uzavřeny v předchozím kole review).

### RV-01 – Zabránění předčasnému odstranění žurnálu

- **Příčina:** Při zachycené `IOException` v druhém kroku case-only přejmenování nebo při selhání zápisu žurnálu po fyzickém přesunu mohly ukončovací větve v `ImageRenameEngine.ExecuteCore` smazat `rename-journal.json`, i když na disku zůstala nedokončená fyzická změna (např. soubor v dočasné cestě `tempRelativePath`).
- **Oprava (`ImageRenameEngine.cs`):**
  - Každá položka sleduje příznak `TouchedDisk` od okamžiku zahájení fyzické operace.
  - Při zachycené `IOException` ve druhém kroku case-only rename se provede bezpečný rollback `temp → src` bez přepsání; selže-li i rollback, položka zůstane v žurnálu ve stavu `movedToTemp`, další fyzické operace se zastaví a vrátí se `RecoveryPending = true`.
  - Při selhání zápisu žurnálu v kterémkoli kroku se okamžitě zastaví všechny další fyzické operace a žurnál se nesmaže.
  - Všechny ukončovací větve (0 přejmenovaných, částečně úspěšná dávka po commitu i selhání commitu/rollbacku) odstraňují `rename-journal.json` výhradně tehdy, když neexistuje žádná nejistá nebo fyzicky rozpracovaná položka; u částečné dávky se v žurnálu ponechají pouze nedokončené položky.
- **Regresní testy (reálně zachycená `IOException`):** `AR06A-RV-01-FIX2` v `ImageLayerTests.cs` – 1) selhání druhého přesunu case-only (čistý rollback i uvíznutí v temp + zotavení po restartu), 2) selhání zápisu žurnálu po fyzickém přesunu (zastavení další položky + zotavení), 3) částečně úspěšná dávka s jednou uloženou a jednou uvízlou položkou (zachování žurnálu + zotavení po restartu) a kontrola SHA-256 originálů.

### RV-02 – Povinné ověření SHA-256 při zotavení

- **Příčina:** `RecoverPendingJournal` při prázdném/chybějícím `sourceSha256` vyhodnocoval shodu jako `true`, takže mohl automaticky sladit starší nebo neúplný žurnál jen podle názvu souboru.
- **Oprava (`ImageRenameEngine.cs`):** Zavedena povinná validace `IsValidSha256(expectedSha)` (přesně 64 hexadecimálních znaků). Chybějící, poškozený nebo neshodný hash je vždy vyhodnocen jako konflikt; soubory ani katalogová vazba se nemění, žurnál zůstává zachován a hlášení výslovně uvádí důvod konfliktu.
- **Regresní testy:** `AR06A-RV-02-FIX2` v `ImageLayerTests.cs` – chybějící hash, neplatný tvar hashe, neshodný 64znakový hash (vše odmítnuto jako konflikt) a platný shodný hash (čisté zotavení).

### Cílené ověření a přeměření R3 dávky (Release)

- `RadimHub.Archivist.Tests --only=AR-06A-08`: **2 PASS, 0 FAIL, 0 SKIP**.
- `RadimHub.Archivist.Tests --only=AR06A-`: **6 PASS, 0 FAIL, 0 SKIP** (`RV-01`, `RV-02`, `RV-03`, `RV-01-FIX2`, `RV-02-FIX2`, `PERF-R3`).
- **Přeměření R3 dávky s WAL + SHA-256 (10 × ~5 MB BMP, ~53 MB celkem):** `r3Preview10 = 56 ms`, `r3Batch10 = 163 ms` (původně před SHA-256 a `Flush(true)` WAL: `33 ms` / `65 ms`).
- **Izolovaný kandidát (`artifacts/ar06a/run-candidate.cmd`):** znovu publikován v Release win-x64, ověřen guard (`ExitCode = 64`), spuštění i čisté ukončení (`ExitCode = 0`).

**Autorský verdikt pro závěrečné cílené review RV-01 a RV-02:** **GO**.
