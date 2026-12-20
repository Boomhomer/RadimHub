# Heritage (dříve Archivist) – matice funkční parity

Zdroj: PostcardCollector 1.7.0, commit `fd444d55`, čteno ze zdrojů. README a changelog sloužily jen ke kontrole.

**Stav:** E existuje, Č částečné, N nepřenáší se. **Etapa** odkazuje na upravený plán v [auditu](../../docs/ARCHIVIST_AUDIT.md). Scénáře používají [fixtures](fixtures/). Jde o návrh ověření pro další etapy.

**Baseline UI, doplněno 19. 12. 2026.** Původní aplikace byla spuštěna v odděleném profilu nad syntetickými daty a její chování je v [ui-baseline.1.7.0.json](expected/ui-baseline.1.7.0.json): P-01, P-02, P-06, část P-07 (typ, GPS, rub, Wishlist), přehled a pole P-11 a P-13, zobrazení a obrázky stran z P-15, P-25, P-26, P-33, P-34, P-43, P-46 a P-47. Ostatní položky vycházejí jen ze zdrojů. Stav nativního modulu je v tabulce níže. Rozdělení zbytku na AR-05, 06 a 08 je v [AR-03](../../docs/ARCHIVIST_AR03.md#10-baseline-původního-ui-ar-rv-07).

**Nativní stav po AR-08, 20. 12. 2026,** na syntetických datech (včetně uzavřených review oprav AR-05B-REVIEW-FIX, AR-05C-REVIEW-FIX a schváleného rozhodnutí R3). Testy: `D` = `RadimHub.Archivist.Tests` (SearchTests, EditTests, WorkflowTests, StatsTests, ImageLayerTests, MapGeoTests, LabelPrintTests), `U` = `--archivist` (Gallery, Editor, Journey, Workflow, Stats, Image, Map, Print). Odchylky vysvětluje [AR-05a](../../docs/ARCHIVIST_AR05A.md#5-odchylky-od-170), [AR-05b](../../docs/ARCHIVIST_AR05B.md#5-odchylky-od-170), [AR-05c](../../docs/ARCHIVIST_AR05C.md#4-odchylky-od-postcardcollector-170), [AR-06a](../../docs/ARCHIVIST_AR06A.md#4-rozhodnutí-r3--stabilní-názvy-a-ruční-sjednocení-ar-06a-08) a [AR-06c](../../docs/ARCHIVIST_AR06C.md#4-odchylky-od-170).

| ID | Stav | Doklad | Rozdíl nebo co chybí |
| --- | --- | --- | --- |
| P-01 | PASS | U `GalleryPages`, `ImageGalleryViewerAndWorkflow`, objem 3 000, 10 000 a 1+ GB | Nativní obrazové náhledy s LRU a diskovou cache |
| P-02 | PASS | D `SearchOrder`, U `GalleryPages` | Stejné časy mají pevné pořadí |
| P-03 | PASS | D `LocalNotes`, U `GalleryKeyboard` | Motiv a panel řídí RadimNexus |
| P-04 | PASS | U `ImageGalleryViewerAndWorkflow` | Přepínání líce a rubu na kartě i klávesou `F` |
| P-05 | PASS | U `GalleryPages`, `GalleryKeyboard` | – |
| P-06 | PASS | D `SearchFields`, U `GalleryFilters` | – |
| P-07 | PASS | D `SearchFilters`, `SearchMembership`, `SearchImages`, U `GalleryFilters` | Chybějící obrázek jen s dokladem, nerozhodnuté členství zvlášť |
| P-08 | PASS | D `SearchCombined`, U `GalleryFilters` | – |
| P-09 | PASS | D `SearchCombined` | Záměrně neobchází ostatní filtry |
| P-10 | PASS | D `ImageAttachAndRemove`, U `ImageGalleryViewerAndWorkflow` | Drag & Drop i výběr souborů z nabídky Katalog |
| P-11 | PASS | D `DraftOneField`, U `EditTypes`, `EditStrange`, `ImageGalleryViewerAndWorkflow` | Formulář bez záložek. Obrázky se připojují, nahrazují a odebírají nad detailem (AR-06a), poloha a směr se upravují ve formuláři i na mapě (AR-06b) |
| P-12 | PASS | D `NewRecords`, `NewIds`, U `EditNew` | Smazané ID se znovu nepoužije |
| P-13 | PASS | D `DraftTypes`, U `EditTypes` | – |
| P-14 | PASS | D `DraftValues`, U `EditTypes` | Ukládá se s konceptem, ne hned |
| P-15 | PASS | D `PartsAdded`, `PartsRefused`, `ImageAttachAndRemove`, U `PartsWork`, `ImageGalleryViewerAndWorkflow` | Součásti, strany i jejich obrazové vazby a náhledy |
| P-16 | PASS | D `DraftTags`, U `EditTypes` | – |
| P-17 | PASS | D `PlaceSuggestions`, U `PlacesWork` | – |
| P-18 | PASS | D `DeleteLinks`, `DeleteConflicts`, U `DeleteRecords` | Nerozhodnuté vazby zůstanou |
| P-19 | PASS | U `EditTypes`, `EditUnsaved` | – |
| P-20 | PASS | D `TitlesMade`, U `PartsWork`, `BulkWork` | – |
| P-21 | PASS | D `BulkChanges`, `BulkFailures`, `BulkUnusual`, U `BulkWork`, objem 3 000 a 10 000 | Navíc náhled, výběr po úpravě zůstává |
| P-22 | PASS | D `CollectionLife`, `WishlistState`, U `CollectionsWork`, `WishlistWork` | – |
| P-23 | PASS | D `CollectionLife`, `CollectionConflicts`, `CollectionDelete`, U `CollectionsWork`, `CollectionsUndecided` | Titulní je záznam, náhled jeho obrázku P-37. Nerozhodnuté vazby zůstanou |
| P-24 | PASS | D `CollectionCodes`, U `CollectionsWork` | – |
| P-25 | PASS | D `WishlistState`, U `WishlistWork` | Pohled do galerie |
| P-26 | PASS | D `WishlistState`, U `WishlistWork` | – |
| P-27 | PASS | D `TagRename`, `TagStyles`, U `TagsWork` | Sloučení jen po potvrzení. Barvy jen ve správě štítků |
| P-28 | PASS | D `PlaceLife`, U `PlacesWork` | Úprava slovníku nemění záznamy |
| P-29 | PASS | D `PlaceChecks`, U `PlacesWork` | Sjednocení ponechá varianty jako další názvy |
| P-30 | PASS | D `PlaceFiles`, U `PlacesWork` | – |
| P-31 | PASS | D `StatsEmpty`, `StatsParity`, `StatsUnusualAndReadOnly`, `StatsUpdates`, U `StatsNavigationAndDrillDowns`, `StatsPerformance3kAnd10k` | Sdílená normalizace měst a štítků s galerií, nativní Fluent UI |
| P-32 | PASS | D `StatsParity`, `StatsQueryChips`, U `StatsNavigationAndDrillDowns`, `StatsUnsavedDraftProtection` | Viditelné a odstranitelné čipy filtrů, 1:1 shoda počtu, navíc proklik období |
| P-37 | PASS | D `ImageDecodeAndSafety`, `ImageThumbnailCache`, U `ImageGalleryViewerAndWorkflow` | EXIF AutoOrient, JPEG/PNG/WebP/GIF/BMP/TIFF/AVIF/HEIC, nativní prohlížeč |
| P-38 | PASS | D `MediaFolders`, U `MediaFolder` | Jen volba a stav složky. Síť a odkazy odmítnuty |
| P-39 | PASS | D `Concordance`, U `ImageGalleryViewerAndWorkflow` | Ruční výběr kandidátů při více shodách, nikdy automatický výběr |
| P-40 | PASS | U `ImageGalleryViewerAndWorkflow` (`MediaDiagnosticsDialog`) | Chybějící, nejednoznačné, neplatné i nepřiřazené soubory |
| P-41 | Nahrazeno (R3) | D `ImageRenameR3`, `ImageRenameRecovery`, U `ImageGalleryViewerAndWorkflow` | **Schválené R3:** stabilní názvy bez proměnlivých metadat + ruční sjednocení s náhledem a žurnálem zotavení |
| P-43 | PASS, fyzické měření NOT RUN | D `LabelPrintTests`, U `PrintGeometry`, `PrintPageWork`, `PrintIntoFile` | Písmo pevně Segoe UI, neplatná mřížka nebo ID bez místa blokuje tisk, dlouhé místo se zkrátí |
| P-44 | PASS | D `LabelPrintTests`, U `PrintPageWork`, `PrintPerformance` | Navíc zaškrtnutí jednotlivých záznamů; tisk v pořadí ID |
| P-45 | PASS | D `LabelPrintTests`, U `PrintAndState` | Odeslání stav nemění, potvrzuje uživatel; neznámé vlastnosti `label` zůstanou |
| P-46 | PASS, fyzické měření NOT RUN | U `PrintRecordWork`, `PrintGeometry` | Problém s obrázkem je uvedený před tiskem, navíc DPI |
| P-42 | Nepřenáší se | – | Nativně jediná cesta, složka na disku |
| P-47 | Rozsah 1.0.0 uzavřen | U `Scenario`, D testy AR-03 | Import je v aplikaci. Export pro 1.7.0 zůstává jen v CLI `migration/archivist/cli`, do aplikace se nepřidává; v aplikaci je export nativní kopie. Schváleno ve vydání [AR-09](../../docs/ARCHIVIST_AR09.md) |
| P-48 | Mimo rozsah 1.0.0 | – | Export výběru jako holý seznam není a vydání ho nevyžaduje. Schváleno ve vydání [AR-09](../../docs/ARCHIVIST_AR09.md) |
| P-49 | Nahrazeno | D `SaveSafetyTests`, U `EditFailures`, `Journey` | Výslovné uložení místo automatického |

**Mimo matici, AR-07a:** 1.7.0 zálohu katalogu neměla, uživatel si ukládal exporty. Nativní modul je součástí Backup V2 (D `BackupTests`, U `SettingsWork`, `SettingsLayout`, `OpeningAfterRestore`, integrační `--archivist-backup`). Původní obrázky v záloze nejsou, viz [AR-07a](../../docs/ARCHIVIST_AR07A.md).

**Mimo matici, AR-07b:** verzovanou zálohu a obnovu originálů 1.7.0 neměla. Je to schválené rozšíření R4, režim B (D `MediaBackupTests`, `MediaRestoreTests`, U `MediaBackupWork`, `MediaBackupRuns`, `MediaBackupLayout`, integrační `--archivist-backup`, kandidát `--archivist-published`), viz [AR-07b](../../docs/ARCHIVIST_AR07B.md). Skutečný NAS NOT RUN.

P-33 až P-36 jsou PASS z AR-06b, doklady jsou v tabulce map níže.

**Souhrn 49 položek pro Heritage 1.0.0:** 44 implementovaných, 2 nahrazené schváleným řešením (P-41, P-49), 1 se nepřenáší (P-42), 1 jen v příkazové řádce (P-47) a 1 mimo rozsah vydání (P-48). Podrobnosti jsou v [AR-08](../../docs/ARCHIVIST_AR08.md#3-08a--funkční-parita) a uzavření v [AR-09](../../docs/ARCHIVIST_AR09.md#4-uzavření-rozsahu).

## Galerie a hledání

| ID | Funkce | Zdroj | Vstup → výstup | Ověřovací scénář | Stav | Etapa |
| --- | --- | --- | --- | --- | --- | --- |
| P-01 | Mřížka karet po 300 na stránku | [gallery/render.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/gallery/render.js), [events.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/gallery/events.js) | záznamy → karty s názvem, místem, rokem, štítky a značkami GPS, směru a Wishlistu | 3 000 záznamů z `fixtures.js volume`: plynulý posuv, stránkování, shodné počty | E | 05a |
| P-02 | Řazení podle ID, data vytvoření sestupně a vzestupně | [state.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/core/state.js) `normalizeGallerySortMode` | volba → pořadí | ID `PC-12` a `P000003` z `legacy-array` | E | 05a |
| P-03 | Velikost karet 80–140 %, motiv, šířka panelu | [gallery-preferences.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/ui/gallery-preferences.js), [theme.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/ui/theme.js), [sidebar.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/ui/sidebar.js) | volba → místní nastavení | Restart zachová hodnotu. Motiv a šířku panelu určuje standard RadimNexusu | E | 05a |
| P-04 | Přepnutí líce a rubu na kartě | [app.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/app.js) `setupGalleryFlipControls` | klik → druhá strana | Záznam s rubem i bez něj | E | 06a |
| P-05 | Výběr, rozsah se Shiftem, vybrat vše z filtru | [selection.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/gallery/selection.js) | klik → množina ID | Výběr přes filtr a více stránek | E | 05a |
| P-06 | Fulltext bez diakritiky | [filters.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/gallery/filters.js) `buildSearchHaystack` | text → filtr přes ID, název, místo, zemi, rok, německý název, štítky, poznámky, Wishlist a polohu | „namesti“ najde „náměstí“. Údaje `documentDetails` a součástí se **neprohledávají** | E | 05a |
| P-07 | Filtry: období, typ, kolekce, města, GPS, směr, rub, Wishlist, chybějící obrázky | [filters.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/gallery/filters.js) `applyFilters` | kombinace → seznam | Každý filtr na `typical` samostatně a ve dvojici | E | 05a |
| P-08 | Štítky aktivních filtrů a reset | [filters.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/gallery/filters.js) `getActiveFilterChips` | filtry → odstranitelné štítky | Odebrání jednoho ponechá ostatní | E | 05a |
| P-09 | Režim „neúplné“ (chybí město nebo země) | [app.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/app.js) `isPostcardIncomplete` | přepínač → seznam a počet | Režim v 1.7.0 obchází hledání a období, to nekopírovat | E | 05a |
| P-10 | Přidání obrázků přetažením a dávkou, jeden záznam na obrázek | [drop.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/gallery/drop.js), [batch-import.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/gallery/batch-import.js) | soubory → nové záznamy | 3 soubory, z toho 1 nepodporovaný | E | 05b |

## Detail, typy, součásti

| ID | Funkce | Zdroj | Vstup → výstup | Ověřovací scénář | Stav | Etapa |
| --- | --- | --- | --- | --- | --- | --- |
| P-11 | Přehled a editace ve formuláři se záložkami | [modal.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/detail/modal.js), [detail/render.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/detail/render.js) | záznam → náhled a formulář | Úprava jednoho pole nezmění ostatní (E2) | E | 05a |
| P-12 | Nový záznam jako koncept, přidělení ID | [draft.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/detail/draft.js), [core/utils.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/core/utils.js) `generatePostcardId` | formulář → záznam | Zrušení nic nevytvoří. Nové ID je vždy vyšší než nejvyšší | E | 05a |
| P-13 | Pole podle pěti typů, skrytí nerelevantních sekcí | [document-type-schema.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/detail/document-type-schema.js) | typ → sada polí | Všech pět typů z `typical`. Změna typu tam a zpět zachová skryté údaje | E | 05a |
| P-14 | Poštovní údaje: známka, popsáno, razítko, odesláno (ano/ne/neznámo), datum | [modal.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/detail/modal.js) | přepínače → příznaky, ukládají se hned | `isPosted` ve třech stavech | E | 05a |
| P-15 | Součásti a strany: přidání součásti, přidání strany dopisu nebo faktury, obrázek strany | [document-type-schema.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/detail/document-type-schema.js), [modal.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/detail/modal.js) | volba → nová součást nebo strana | `P000002` z `typical`: tři strany a obálka | Č | 05b |
| P-16 | Štítky: editor, našeptávání, textový režim | [modal.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/detail/modal.js) | text → `tags` | Duplicity bez ohledu na velikost písmen | E | 05a |
| P-17 | Našeptávání míst česky a německy | [autocomplete.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/ui/autocomplete.js) | text → doplnění dvojice | `Vzorov` doplní `Musterstadt` | E | 05b |
| P-18 | Smazání záznamu a úklid kolekcí | [modal.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/detail/modal.js) `deletePostcard` | potvrzení → odstranění | Titulní obrázek kolekce se zruší, soubory zůstanou | E | 05a |
| P-19 | Zkratky Ctrl+S, Ctrl+Enter, Esc | [init.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/app/init.js), [modal.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/detail/modal.js) | klávesa → akce | Esc s neuloženou změnou se zeptá | E | 05a |
| P-20 | Vygenerování názvu z ID, města, země, typu a období | [app.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/app.js) `generateFileName` | záznam → název | Diakritika a mezery | E | 05b |

## Hromadné operace, kolekce, Wishlist

| ID | Funkce | Zdroj | Vstup → výstup | Ověřovací scénář | Stav | Etapa |
| --- | --- | --- | --- | --- | --- | --- |
| P-21 | Hromadná úprava: období, typ, město, země, rok, lokalita, německý název, štítky, jen prázdná pole | [bulk-edit.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/gallery/bulk-edit.js) `applyBulkEdits` | výběr a hodnoty → změny | „Jen prázdná“ nepřepíše vyplněné. Nově náhled počtu změn | E | 05b |
| P-22 | Hromadně do Wishlistu a do kolekce | [bulk-edit.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/gallery/bulk-edit.js) `addSelectedToWishlist`, [collections/view.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/collections/view.js) `openCollectionPicker` | výběr → příznak nebo členství | Opakované přidání nevytvoří duplicitu | E | 05b |
| P-23 | Kolekce: vytvoření, název, popis, titulní obrázek, odebrání, smazání | [collections/view.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/collections/view.js), [collections/utils.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/collections/utils.js) | akce → `collections` | Pořadí `P000007, P000001` z `typical` zůstane. Smazání kolekce nemaže záznamy | E | 05b |
| P-24 | Kódy kolekcí S0001, počítadlo v `meta` | [core/utils.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/core/utils.js) `allocateNextCollectionCode` | nová kolekce → kód | Po S0003 následuje S0004 | E | 05b |
| P-25 | Wishlist: přehled, poznámka, odkaz na zdroj | [wishlist/view.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/wishlist/view.js) | příznak → seznam | Otevře se jen `http` a `https`, odkaz `javascript:` z `edge-cases` ne | E | 05b |
| P-26 | Označit jako získané | [wishlist/view.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/wishlist/view.js) `markWishlistItemAcquired` | akce → `wishlist=false` | Poznámka a zdroj zůstanou, ostatní pole beze změny | E | 05b |

## Štítky, místa, statistiky

| ID | Funkce | Zdroj | Vstup → výstup | Ověřovací scénář | Stav | Etapa |
| --- | --- | --- | --- | --- | --- | --- |
| P-27 | Správce štítků: přejmenování, sloučení, smazání stylu, barvy a ikona | [manager.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/tags/manager.js), [app.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/app.js) `applyTagManagerChange` | štítek → změna ve všech záznamech | Sloučení „Ulice“ a „ulice“ z `edge-cases` | E | 05b |
| P-28 | Slovník míst česky, německy a s aliasy | [dictionary.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/places/dictionary.js) | položky → `placeDictionary` | Přidání, úprava, smazání, hledání | E | 05b |
| P-29 | Kontroly slovníku: více němčin, více češtin, překlepy, ignorování | [dictionary.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/places/dictionary.js) `computePlaceDictionaryWarnings` | slovník → varování a opravy | Překlep do vzdálenosti 2, ignorování přežije restart | E | 05b |
| P-30 | Samostatný import a export slovníku | [dictionary.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/places/dictionary.js) `importPlaceDictionaryFromJsonFile` | JSON ↔ slovník, sloučení | Opakovaný import nepřidá duplicity | E | 05b |
| P-31 | Statistiky: kvalita dat, geografie, žebříčky, období, roky, pošta, štítky | [stats/view.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/stats/view.js), [compute.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/stats/compute.js) | záznamy → souhrny | Počty na `typical` proti ručnímu výpočtu | E | 05c |
| P-32 | Proklik statistiky do galerie | [stats/view.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/stats/view.js) `matchesStatFilter` | položka → filtr | Počet ve statistice se rovná počtu v galerii | E | 05c |

## Mapa a poloha

| ID | Funkce | Zdroj | Vstup → výstup | Ověřovací scénář | Stav | Etapa |
| --- | --- | --- | --- | --- | --- | --- |
| P-33 | Mapa záznamů s náhledem v bublině | [map/view.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/map/view.js) | GPS → značky | **Ověřeno AR-06b:** 3+ záznamy, kolokované stejné GPS, 1 000 značek (17 ms/snímek), náhled přes `ThumbnailManager` | E | 06b |
| P-34 | Výseč směru u vybraného záznamu | [map/view.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/map/view.js) `showWedgeForPostcard` | směr, úhel, dosah → výseč | **Ověřeno AR-06b:** geodetická výseč, 0°/360°, vysoké šířky i jižní polokoule, výchozí 60° / 800 m | E | 06b |
| P-35 | Výběr polohy na mapě, zápis souřadnic | [location-picker.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/ui/location-picker.js) | klik nebo text → GPS | **Ověřeno AR-06b:** klik na mapu, čárka i tečka, `(0,0)` i záporné, odmítnutí mimo rozsah, offline použitelné | E | 06b |
| P-36 | Editor směru s tažením, otočení o 180°, vymazání | [view-heading.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/detail/view-heading.js) | tažení → směr a dosah | **Ověřeno AR-06b:** tažení na mapě, 0–360°, FOV 30–120°, dosah 0–5 000 m, otočení o 180°, vymazání | E | 06b |

## Obrázky

| ID | Funkce | Zdroj | Vstup → výstup | Ověřovací scénář | Stav | Etapa |
| --- | --- | --- | --- | --- | --- | --- |
| P-37 | Nahrání líce a rubu, náhled, velké zobrazení | [upload-handler.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/services/files/upload-handler.js), [image-preview.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/ui/image-preview.js) | soubor → obrázek a náhled | JPEG s orientací EXIF, PNG, WebP | E | 06a |
| P-38 | Připojení složky a obnovení přístupu | [restore.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/services/files/restore.js) | složka → kořen médií | Nativně bez opakovaného povolování | E | 05a |
| P-39 | Spárování souborů s výběrem při více shodách | [files/image-link.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/services/files/image-link.js), [relative-path.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/services/files/relative-path.js) | názvy → relativní cesty | Stejný název ve dvou podsložkách nabídne volbu | E | 06a |
| P-40 | Diagnostika: chybějící, duplicitní, nepřiřazené | [image-pipeline.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/services/files/image-pipeline.js) | složka a katalog → přehled | Smazaný, přesunutý a duplicitní soubor | E | 06a |
| P-41 | Automatické přejmenování originálů | [image-pipeline.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/services/files/image-pipeline.js) `autoRenamePostcardImages` | uložení → přejmenované soubory ve složce | **Schváleno R3 (AR-06a):** nahrazeno stabilními názvy a ručním sjednocením | E | 06a |
| P-42 | Dvě cesty k obrázkům: IndexedDB, nebo složka | [image-store.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/services/files/image-store.js), [relative-path.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/services/files/relative-path.js) | přepínač → zdroj | Důsledek prohlížeče, nepřenášet. Stačí složka | N | – |

## Tisk a data

| ID | Funkce | Zdroj | Vstup → výstup | Ověřovací scénář | Stav | Etapa |
| --- | --- | --- | --- | --- | --- | --- |
| P-43 | Tisk štítků na A4: rozměry, mřížka, mezery, posun, písma, ořezové značky | [labels/view.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/labels/view.js), [print-actions.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/labels/print-actions.js) | nastavení a výběr → stránky | **Ověřeno AR-06c** výpočtem, vykreslením a virtuálním tiskem (úsečka 100,00 mm). Odchylka do 1 mm na skutečné tiskárně: **NOT RUN** | E | 06c |
| P-44 | Výběr štítků podle místa, štítku, stavu a rozsahu ID, náhled | [data.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/labels/data.js), [preview.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/labels/preview.js) | filtry → seznam k tisku | **Ověřeno AR-06c:** kombinace filtrů, obrácený rozsah, prázdný výběr, 3 000 záznamů | E | 06c |
| P-45 | Stav „vytištěno“ včetně hromadné změny s potvrzením | [labels/view.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/labels/view.js) `applyLabelPrintedState` | akce → `label` | **Ověřeno AR-06c:** jednotlivě i hromadně s přesným počtem, atomicky, zrušení označení | E | 06c |
| P-46 | Tisk jednoho záznamu: líc a rub 148 × 105 mm na A4 | [modal.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/detail/modal.js) `openPostcardPrintWindow` | záznam → stránka | **Ověřeno AR-06c:** líc a rub, bez rubu, poškozený a chybějící soubor, originály beze změny | E | 06c |
| P-47 | Import a export celého JSON | [export.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/gallery/export.js), [init.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/app/init.js) `applyImportedCollection` | soubor ↔ katalog | E1 a E2 v [auditu](../../docs/ARCHIVIST_AUDIT.md) | E | 03 |
| P-48 | Export výběru jako holý seznam | [export.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/gallery/export.js) `exportFilteredPostcardsToJson` | výběr → JSON | Výsledek lze znovu načíst jako `legacy-array` | E | 03 |
| P-49 | Automatické ukládání do JSON a ukazatel stavu | [save-ui.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/services/save-ui.js) | změna → soubor po 800 ms | Nahradí ho bezpečné ukládání modulu. Soubor uživatele se nepřepisuje | E | 04 |

## Částečné funkce

- **P-15:** v UI nelze součást ani stranu odebrat, přejmenovat nebo přeřadit, přidat stranu obálce či příloze ani odebrat obrázek strany. Parita vyžaduje jen dnešní rozsah, odebrání a přeřazení je doporučené malé rozšíření.
- **P-06:** hledání nepokrývá údaje podle typu ani součásti.
- **Texty:** řada popisků mluví o pohlednicích i u faktur a dopisů. Nativní modul použije obecné „záznam“.

## Kód bez cesty z UI

Tyto funkce ve zdrojích jsou, ale uživatel se k nim nedostane. **Nejsou součástí parity:** založení nové prázdné sbírky (`startNewCollection`), vrstva všech výsečí na mapě (`renderPostcardViewCones`), přepínač filtru směru (`toggleViewHeadingFilter`), hromadná změna období mimo dialog (`applyBulkCategoryToSelection`), tisk štítků z galerie (`printLabelsFromGallery`), štítky do PDF (`generateLabelsPdf`, odkazované písmo `DejaVuSans.ttf` v repozitáři chybí), starší obnovy obrázků (`restoreImagesFromFolder`, `refreshImagesFromFolder`), prázdné `loadFromDisk` a `saveToDisk`. Snímek sbírky v IndexedDB se jen zapisuje, nikdy se nečte.

## Pouze plánované

Zdroje ani changelog neobsahují konkrétní plán funkcí, jen poznámky o přípravě na další typy a součásti. Geokódování, čtení GPS z EXIF, PDF výstup, shlukování značek ani sdílení v aplikaci **neexistují**.
