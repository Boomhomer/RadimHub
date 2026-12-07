# RadimHub – roadmapa 2.0

Revize 4. 12. 2026. Referenční commit `main` je `f9c242e0df6c2c4e9ffd7e66833585c8b9a75dbf`.
Tento dokument eviduje produktový backlog a pořadí plánovaných etap. Implementace, vydání a merge vyžadují vlastní schválení. RH-ID jsou stabilní a dokončené či překrývající se požadavky zůstávají v evidenci. Další volné ID je RH-069.

## Aktuální základ v `main`

| Komponenta | Verze |
| --- | --- |
| Shell | 0.5.0 |
| Rozcestník | 1.14.0 |
| Image Converter | 0.5.0 |
| XML Feed Explorer | 0.6.0 |
| XmlWorker | 0.4.0 |
| Kalendář | 0.3.0 |

Verze odpovídají vydání RH-050, které je od 5. 12. 2026 v `main` (fast-forward na `7662179`).

Autoritativní verze jsou v příslušných csproj, viz [MODULE_VERSIONING.md](MODULE_VERSIONING.md).
Existují Core, Contracts, Controls, VisualIdentity, TaskService, ImageProcessing, ImageDownloading a FileNaming. Rozšiřovat je podle potřeby; nevytvářet paralelní implementace. ImageDownloading a FileNaming mají zatím obrazově specifický rozsah. Revize vychází z vybraného kódu, changelogů a dokumentace, nikoli z nového běhu testů. Stav „částečně“ nebo „prověřit“ není potvrzením úplného splnění.

## Pořadí realizace a předávací bloky

| Etapa | Bloky | Náplň |
| --- | --- | --- |
| 0 | Stabilizace | Praktické ověření main, XML RC, Kalendář a známé regrese |
| K | K-A, K-B | Kalendář (malá etapa): jmeniny, mosty, čísla týdnů, kopírování týdne a data slovy (K-A, RH-054 až RH-058); přesun, duplikace a vrácení úpravy poznámky (K-B, RH-059, RH-060) |
| 1 | R-A až R-D | Rozcestník: audit a data; oblíbené/historie/řazení; akce a hromadná správa; artwork, dedikované ikony formátů (RH-053) a kvalifikace (3–4 bloky) |
| 2 | SPB-A až SPB-D | Settings, Profiles & Backup: audit/úložiště, profily, globální export/obnova, integrace (6–8 předávacích bloků). Hotovo jako RH-050, v `main` od 5. 12. 2026 |
| 2a | RN-01 až RN-04 | RadimNexus (RH-066): rebranding a placeholdery; header a navigace; domovská obrazovka; kvalifikace a sestavení. Implementačně dokončené na `feature/radimnexus` (RN-01 až RN-04), připravené k vydání, čeká na nezávislé review a schválení |
| 3 | S-A až S-D | Cílený audit Shellu, úlohy/diagnostika, stahování/pojmenování, bezpečné výstupy a kvalifikace (3–4 bloky) |
| 4 | IC-A až IC-F | Image Converter: audit, pipeline, geometrie, komprese/grafika, náhledy/profily/názvy, duplicity (8–12 bloků) |
| 5 | PDF-A až PDF-C | PDF prototyp, engine, UI a kvalifikace (5–7 bloků); prototyp lze zařadit dříve, nikoli současně druhým agentem |
| 6 | XML-A až XML-C | Ověření zbývajících potřeb XML Feed Exploreru podle praktického používání |
| 7 | AT-A až AT-C | Archive Tool Lite: prototyp/licence, engine, UI a kvalifikace (3–4 bloky) |
| 8 | W-A až W-C | Propojení modulů, historie/workflow, sledované složky a dry run (4–6 bloků) |
| 9 | Odloženo | RHA, Helios, updater, pokročilé PDF/OCR |

Počty a hranice bloků jsou orientační. Podrobné schválené zadání vzniká v dokumentu konkrétní etapy. Rozcestník lze realizovat před společnou správou nastavení pouze při zachování bezpečnosti a kompatibility jeho dat. Rozsáhlý redesign Shellu není nyní cílem.

## Backlog (67 stabilních požadavků)

### Rozcestník
| ID | Požadavek a zbývající rozsah | Stav |
| --- | --- | --- |
| RH-001 | Otevřít umístění vedle kopírování cesty; soubor označit v Exploreru, složku otevřít; lokální i síťové cesty | Plán |
| RH-002 | Nahradit Vše sekcí Oblíbené; hvězdička, trvalé uložení, zachování skupin, export/import | Plán |
| RH-019 | Ruční Drag & Drop řazení položek a skupin, trvalé pořadí, chování při filtrování | Prověřit existující řazení |
| RH-020 | Naposledy otevřené položky bez duplicit, vymazání historie; návrh limitu 20 | Plán |
| RH-021 | Neblokující kontrola dostupnosti cest, cache, ruční obnova, rozlišení neznámého/nedostupného/neexistujícího | Rozšíření |
| RH-022 | Multivýběr, přesun, oblíbené, odstranění s potvrzením; případně náhrada části cesty s náhledem | Plán |
| RH-047 | Nový tyrkysový artwork (kompas, dodané SVG), Hero/Background/Compact, oba motivy, DPI | Plán; SVG nutno dodat |
| RH-053 | Dedikované ikony nejpoužívanějších souborových formátů; automatický výběr podle přípony, ruční volba má přednost, sdílená komponenta FileTypeIcons | Schváleno, střední priorita, 3/10 |
| RH-068 | Převod datového souboru `links.json` ze schématu 3 na schéma 4 se souhlasem uživatele a přesnou zálohou; ostatní starší schémata zůstávají odmítnutá ([návrh zadání](RH-068_PATHFINDER_SCHEMA_MIGRATION.md)) | Návrh, čeká na schválení |

Zachovat výkon vlastního vykreslování 1.13.0, původní `links.json` schématu 4 a ochranu souběhu. Migraci a dopad na samostatný Rozcestník výslovně posoudit; nepřepisovat neznámá či poškozená data. Opravit známý kontrast karty, pokud souvisí s etapou. Dodržet [designový standard](MODULE_DESIGN_GUIDELINES.md).

#### RH-053 – Dedikované ikony souborových formátů

Realizovat při modernizaci Rozcestníku (etapa 1). Cílem je rychlé vizuální rozlišení souborů bez závislosti na nainstalovaných aplikacích a bez čtení obsahu souboru.

- Jednotný vektorový motiv dokumentu s rozlišitelným symbolem, zkratkou formátu a barvou; čitelnost i bez rozpoznání barvy.
- Výběr podle přípony bez ohledu na velikost písmen. Složené přípony rozpoznávat před jednoduchými (např. TAR.GZ, TAR.BZ2, TAR.XZ, TAR.ZST).
- Přednost: ručně zvolená ikona uživatele → dedikovaná ikona formátu → obecná ikona souboru. Zachovat stávající zvláštní ikony složek a jiných typů položek i uživatelská nastavení.
- Počáteční sada: XLSX, DOCX, PDF, PPTX, CSV, XML, JSON, TXT, ACCDB, SQL, ZIP, 7Z, RAR, EXE, LNK, JPG, PNG, PSD, PY, BAS, HTML, MD, BAT, PS1 a složené archivní přípony. RHA je rezerva pro budoucí RH-049, nikoli požadavek na implementaci tohoto formátu.
- Jeden sdílený katalog a renderer FileTypeIcons využitelný později v Archive Toolu, PDF Converteru, Image Converteru a XML Feed Exploreru. Umístění určit podle existující architektury; nevytvářet duplicity ani zbytečné závislosti mezi moduly.
- Podpora světlého a tmavého motivu, všech režimů zobrazení Rozcestníku a škálování DPI; cache s omezenou velikostí a správným uvolněním prostředků, bez síťových dotazů nebo diskového čtení při vykreslování.
- Akceptace: testy rozpoznání běžných, složených, neznámých a různě zapsaných přípon, přednosti vlastní ikony a fallbacku. Vizuální ověření dotčených režimů, motivů a DPI podle designového standardu; cílené ověření výkonu vykreslování proti stávajícímu Rozcestníku. Zachovat kompatibilitu schématu 4 a existující uživatelské ikony.

### Shell a společné služby
| ID | Požadavek a zbývající rozsah | Stav |
| --- | --- | --- |
| RH-010 | Cílený audit architektury Shellu, bez přepisu pro přepis | Zúženo |
| RH-011 | Centrální přehled úloh, průběh, rušení a detail; využít TaskService | Částečně |
| RH-012 | Centrum oznámení | Plán |
| RH-013 | Centrální zálohování | Hotovo v RH-050 |
| RH-014 | Bezpečné předávání dat mezi moduly bez přímé závislosti modulů | Plán |
| RH-015 | Diagnostické centrum, bezpečná diagnostika bez tajných údajů | Rozšíření |
| RH-016 | Aktualizace a rollback | Odloženo |
| RH-017 | Globální vyhledávání a příkazová paleta | Plán |
| RH-018 | Průběžný technický dohled, audit před rizikovými změnami | Průběžné pravidlo |
| RH-039 | Trvalá historie zpracování; odlišit od omezené historie TaskService | Prověřit |
| RH-040 | Automatizované pracovní postupy | Plán |
| RH-041 | Sledované složky za běhu aplikace | Plán |
| RH-042 | Dry run, náhled plánovaných změn bez zápisu | Plán |
| RH-043 | Sdílené stahování; rozšířit existující ImageDownloading podle potřeby | Částečně |
| RH-045 | Šablony názvů s proměnnými podle modulu; využít FileNaming | Částečně |
| RH-050 | Settings, Profiles & Backup (viz samostatná sekce) | Hotovo, uzavřeno a sloučeno do `main` (`7662179`, 5. 12. 2026) |
| RH-052 | Střídavý vývoj Codex/Claude | Schváleno, pravidla existují |
| RH-061 | Volitelné rozšíření kontraktu pro živý obsah karet modulů na domovské obrazovce (první konzument Kalendář, např. dnešní poznámky); stávající moduly se nemění; etapa 3, S-A | Plán |

### Image Converter
| ID | Požadavek a zbývající rozsah | Stav |
| --- | --- | --- |
| RH-003 | Audit a reorganizace všech rozšířených nastavení | Plán |
| RH-004 | Volitelná posloupnost obrazových operací; změna pořadí, vypnutí, individuální parametry; validace a finální kódování poslední | Plán |
| RH-005 | Nejdelší/nejkratší strana, šířka/výška, pevné rozměry, procenta, poměr stran a volba nezvětšovat | Částečně; nejdelší strana v XML UI přes Fit |
| RH-006 | Samostatné záložky Rozměry, Ořez, Automatický ořez; využít existující ořez bílých a průhledných okrajů | Rozšíření |
| RH-009 | Vlastní konverzní profily | Hotovo v RH-050 (pracovní profily Image Converteru 0.5.0) |
| RH-023 | Interaktivní porovnání před/po | Rozšíření náhledu |
| RH-024 | Cílová velikost souboru, definovat chování při nedosažitelném cíli | Plán |
| RH-025 | Hromadné přejmenování, využít FileNaming | Plán |
| RH-026 | Vodoznaky, loga, grafické štítky (např. Black Friday) | Plán |
| RH-027 | Duplicity: fyzická identita, SHA-256, shoda dekódovaných pixelů, experimentální perceptuální podobnost; testovací sada, potvrzení, bez automatického mazání | Částečný základ |
| RH-028 | Plátno, okraje, výplň, pozadí a kotvy | Rozšíření existující geometrie |
| RH-051 | Lanczos (výchozí), Mitchell, Bicubic, Bilinear, Nearest Neighbor v ImageProcessing; nezávisle na kvalitě komprese; Image Converter i XML Feed Explorer; vlastní profily | Plán, nízká priorita, 2/10 |

Pipeline nesmí obejít bezpečné dekódování, limity, ochranu originálů a publikaci. Zachovat výchozí chování a zpětnou kompatibilitu. IC-A audit, IC-B pipeline, IC-C geometrie a RH-051, IC-D velikost/grafika, IC-E náhledy/profily/názvy, IC-F experimentální duplicity.

### PDF Converter
| ID | Požadavek | Stav |
| --- | --- | --- |
| RH-007 | Dávkový PDF → obrázky; profil Energetické štítky | Plán |
| RH-008 | Samostatné PDF profily | Společný základ profilů hotový v RH-050, PDF profily vzniknou s PDF modulem |
| RH-035 | Extrakce vložených obrázků (odlišit od renderování stránky) | Pozdější rozšíření |
| RH-036 | Obrázky → PDF | Pozdější rozšíření |
| RH-037 | Slučování, rozdělování a organizace stránek | Pozdější rozšíření |
| RH-038 | Extrakce textu a OCR | Odloženo |

První verze vychází z dosavadního Python workflow: dávka PDF, JPEG RGB 200 DPI, kvalita 90, optimalizovaný progresivní výstup, každá stránka zvlášť, první base.jpg, další base_2.jpg atd., časová výstupní složka, paralelní zpracování, log a otevření výstupu. Chování ověřit proti skutečnému skriptu a vzorku štítků. Prototyp rendereru (např. PDFium) musí prověřit licence, distribuci, bezpečnost, souběh a výslednou kvalitu. Využít existující ImageProcessing pro bitmapový výstup a EnergyLabel preset po ověření, nikoli předávat PDF do obrazového enginu. 

### XML Feed Explorer
| ID | Požadavek | Stav |
| --- | --- | --- |
| RH-029 | Porovnávání feedů | Prověřit rozsah |
| RH-030 | Validace produktových dat | Částečně |
| RH-031 | Statistiky | Základ existuje |
| RH-032 | Datové transformace | Základ existuje |
| RH-033 | Kontrola URL | Částečný základ |
| RH-034 | Historie feedů | Základ existuje |
| RH-044 | Galerie přímo v detailu produktu: náhledy, role, kopie/otevření URL, stažení a předání do konvertoru | Významný základ G6.2/H3; ověřit mezery |

Nevytvářet druhého správce obrázků. G6.2 již poskytuje náhledy, omezenou cache, stahování, pojmenování, konverzi a obsahovou deduplikaci. Před další implementací porovnat s aktuálním kódem a uživatelským workflow. 

### Kalendář
| ID | Požadavek a zbývající rozsah | Stav |
| --- | --- | --- |
| RH-054 | Jmeniny podle českého občanského kalendáře jako pevná data v kódu bez internetu; záhlaví dne, tooltip dne v malém měsíci, „Dnes má svátek“ v sidebaru; uvést zdroj seznamu, vyřešit dny bez jména a 29. 2.; hledání podle jména až v rámci RH-017 | Hotovo, K-A (Kalendář 0.2.0) |
| RH-055 | Zvýraznění mostů (jednodenní pracovní den mezi nepracovními dny) v týdnu i malém měsíci, nezávisle na barvě | Hotovo, K-A (Kalendář 0.2.0) |
| RH-056 | ISO čísla týdnů v malém měsíci, otevření týdne; ověřit minimální šířku okna a DPI | Hotovo, K-A (Kalendář 0.2.0) |
| RH-057 | Kopírování týdne jako prostý text do schránky (není export) | Hotovo, K-A (Kalendář 0.2.0) |
| RH-058 | Zadávání dat slovy („zítra“, „pátek“, „+3“) s jednoznačnými pravidly výchozího dne | Hotovo, K-A (Kalendář 0.2.0) |
| RH-059 | Přesun a duplikace poznámky přes místní nabídku | Plán, K-B |
| RH-060 | Vrácení poslední úpravy poznámky; zachovat ochranu pozdějších změn jako u vrácení smazání | Plán, K-B |
| RH-062 | Přetažení poznámky myší a našeptávání textů | Odloženo (riziko pro rychlý zápis a přístupnost) |

Žádný z požadavků nemění schéma `calendar.json`, kontrakt modulů ani Shell kromě běžného sestavení a posouzení verze při vydání. Živý obsah karty Kalendáře na domovské obrazovce je RH-061 v Shellu. Podrobné zadání K-A a jeho stav je v [KALENDAR_KA.md](KALENDAR_KA.md).

### Archive Tool a budoucí integrace
| ID | Požadavek | Stav |
| --- | --- | --- |
| RH-046 | SQLite referenční databáze EAN → interní ID Heliosu; až bude efektivní TXT/CSV export | Odloženo |
| RH-048 | Archive Tool Lite | Plán |
| RH-049 | Vlastní formát RHA | Odložený experiment |

RH-048: vytváření a rozbalování otevřených formátů ZIP, 7Z, TAR, TAR.GZ, TAR.BZ2, TAR.XZ, TAR.ZST, GZIP; RAR pouze čtení/rozbalování. Seznam je cílový, nikoli ověřená schopnost jedné knihovny. AT-A ověří engine, licence a portable distribuci; AT-B komprese, rozbalování, integrita a bezpečnost; AT-C UI, prohlížení obsahu, dávky, úroveň komprese, drag/drop, samostatné profily a kvalifikace. Chránit před únikem cest, odkazy, dekompresními bombami, kolizemi a nedostatkem místa. Šifrování, editace a vícedílné archivy nejsou podmínkou Lite.
RH-049: vlastní verzovaný kontejner s existujícími algoritmy (Zstandard/LZMA2), adaptivní kompresí, prověřeným šifrováním, obnovou poškozených dat a samostatnou čtečkou. Neznámý formát není šifrování. Bez závazku realizace.

## RH-050 – Settings, Profiles & Backup

Globální infrastruktura, ne funkce jediného modulu. RH-008, RH-009 a RH-013 se implementují v této etapě.
- SPB-A: audit existujících úložišť, společné rozhraní konfigurace, verze schémat, bezpečné migrace, atomický zápis, detekce poškození, obnova výchozích hodnot, ochrana před externí změnou. Zachovat existující bezpečnostní vlastnosti.
- SPB-B: společný technický základ profilů, samostatná data a parametry každého modulu; vytvoření, přejmenování, duplikace, odstranění, výchozí a poslední aktivní profil, rychlé přepnutí, samostatný export/import.
- SPB-C: sekce Zálohování a obnovení v Shellu; jeden verzovaný JSON, úplný/selektivní export a import, náhled změn, nahrazení nebo bezpečné sloučení, validace integrity/kompatibility/referencí, konflikty, automatická bezpečnostní záloha před obnovou a bezpečný rollback i při dílčím selhání. Přemapování cest mezi PC a nepřepisování nepodporovaných schémat. Integraci neznámých modulů, transakční obnovu přes různá úložiště a případný restart navrhnout explicitně.
- SPB-D: integrovat Shell a všechny čtyři aktuální moduly a definovat registrační kontrakt budoucích modulů. Převzít použitelné dosavadní exporty a předvolby; nevytvářet duplicitní ukládání.

Obsah zálohy: Shell (motiv a preference), Rozcestník (odkazy/skupiny/oblíbené/nastavení), Image Converter (konverze/výstupy/profily/preference), XML Feed Explorer (feedy/skupiny/zdroje bez tajných údajů, sémantické schéma, potřebné revize mapování, politiky aktualizace/indexace/retence, jednotky/transformace, UI preference), Kalendář (poznámky včetně stabilních ID a případná nastavení; nenahraditelná uživatelská data). Zahrnout konfigurační data uložená v SQLite logickým exportem, nikoli kopírováním živé DB.
Nezahrnovat indexy SQLite, XML snapshoty, stažené obrázky, dočasná data, cache, historii úloh, logy ani hesla/tokeny v otevřeném textu. Tajné údaje oddělit; při přenosu je znovu zadat nebo řešit zvlášť schváleným bezpečným mechanismem. Úplná záloha provozních dat je samostatný budoucí úkol.

**Stav 5. 12. 2026: dokončeno a uzavřeno.** RH-050 je dokončená v etapách SPB-01 až SPB-09 a sloučená do `main` jako fast-forward na `7662179`. Uživatel přijal výsledky, známá omezení i zbývající technický dluh. Schválené vydání: Shell 0.5.0, Rozcestník 1.14.0, Image Converter 0.5.0, XML Feed Explorer 0.6.0, Kalendář 0.3.0, Core 0.2.0, Controls 0.1.1, XmlFeeds 0.4.0 a nové knihovny Storage, Profiles, Backup, Restore a Integration 1.0.0. Katalog XML se jednosměrně migruje z v14 na v15 s ochrannou kopií v `Recovery\catalog-migration`. Finální kandidát je nasazený v `artifacts/current`. Evidovaná omezení a testový dluh (retence a správa ochranných kopií, nástroj pro stav Blocked, neověřená prostředí, zastaralé průchody XML F2, F3 a F31, harness ImageBatch C3) zůstávají pro budoucí vývoj. [Zadání a stav](SETTINGS_PROFILES_BACKUP.md) · [Kvalifikace](RH-050_QUALIFICATION.md) · [Provozní postupy](RECOVERY_OPERATIONS.md)

## RH-052 – Střídavý vývoj Codex a Claude

Platí [AGENTS.md](../AGENTS.md); tato roadmapa jej nenahrazuje. Paralelní vývoj není schválen.
- V jednom okamžiku pracuje pouze jeden agent; druhý neprovádí změny ani build.
- Stejná pracovní větev a existující pracovní kořen na daném PC; na jiném PC navázat po kontrole vzdáleného stavu a schváleném pullu. Nevytvářet další worktree/klony bez svolení.
- Zadání nezávislá na agentovi, malé uzavřené bloky s jasnými akceptačními kritérii.
- Schválené zadání a Stav předání v docs: hotovo, rozpracováno, zbývá, testy a důkazy, omezení, další krok.
- Commit a push po ověřeném bloku jen s uděleným souhlasem pro danou větev; WIP pouze podle pravidel. Přebírající agent ověří stav proti kódu a neopakuje nezměněné ověřené práce.
- Střídat implementaci podle dostupné kapacity; nezávislé review druhým agentem až po předání, nikoli souběžná práce.
- Cílené testy dle dopadu, vizuální kontrola změn UI, plná regrese dle AGENTS.md. Build pro uživatele do artifacts/current. Merge do main a vydání vyžadují zvláštní schválení.

### Další schválené návrhy

| ID | Požadavek | Priorita, náročnost a závislosti |
| --- | --- | --- |
| RH-063 | AddressBook | Střední priorita, předběžně 6/10, integrace RH-050 |
| RH-064 | Systémové zálohy RHA | Závisí na RH-049 a RH-050 |
| RH-065 | Mastermind | Střední priorita, předběžně 8/10, integrace RH-050 |
| RH-066 | RadimNexus | Implementačně dokončené a připravené k vydání na `feature/radimnexus` (RN-01 až RN-04, 6.–7. 12. 2026); čeká na nezávislé review a schválení, do `main` nesloučené |

#### RH-063 – AddressBook

Samostatný modul kontaktů osob a organizací. Zahrnuje fotografie, kontaktní údaje, skupiny, štítky, oblíbené, vlastní pole, poznámky, historii a vztahy. Podporuje vyhledávání, filtrování a slučování duplicit. Narozeniny a výročí se propojí s Calendar.

#### RH-064 – Systémové zálohy RHA

Vlastní archivní kontejner pro celosystémové JSON zálohy s kompresí, kontrolou integrity a případným šifrováním. Zachová stávající JSON kontrakty, samostatný export do JSON, režimy Merge a Replace i transakční obnovu.

#### RH-065 – Mastermind

Samostatný editor myšlenkových map inspirovaný Xmind. Nabídne nekonečné plátno, uzly, vztahy, automatická rozložení, motivy, poznámky, přílohy a Undo/Redo. Knihovna map umožní vyhledávání a export do PNG, SVG, PDF, JSON a Markdown. Budoucí kompatibilitu s formátem Xmind a detailní architekturu posoudíme před zahájením implementace.

#### RH-066 – RadimNexus

| Dosavadní označení | Schválený zobrazovaný název |
| --- | --- |
| RadimHub | RadimNexus |
| Rozcestník | Pathfinder |
| Image Converter | Prism |
| XML Feed Explorer | Synapse |
| Calendar | Calendar |
| PDF Converter | Scribe |
| Archive Tool | Singularity |
| Kontakty | AddressBook |
| Myšlenkové mapy | Mastermind |

Rebranding se týká zobrazovaných názvů. Technický název projektu, repozitář, solution, existující namespaces, interní identifikátory, datové adresáře a zálohovací kontrakty zachovají dosavadní identitu. Zálohování a obnova zůstávají systémovou infrastrukturou.

Etapa je schválená 6. 12. 2026 v blocích RN-01 (rebranding, grafické podklady a placeholdery), RN-02 (header a navigace), RN-03 (domovská obrazovka včetně velkých hodin a data) a RN-04 (kvalifikace, dokumentace a finální sestavení). Každý další blok vyžaduje samostatné schválení.

**Stav 6. 12. 2026:** RN-01 je implementované na `feature/radimnexus`: nové logo pro oba motivy a ikona z dodaných podkladů, zobrazované názvy v Shellu a modulech a neaktivní placeholdery Scribe, Singularity, AddressBook a Mastermind na domovské obrazovce. ID, datové cesty, schémata a kontrakty záloh se nezměnily. Verze se zvýší až při vydání (návrh Shell 0.6.0, moduly PATCH). Centrum oznámení (RH-012), příkazová paleta (RH-017), přehled úloh (RH-011) a živý obsah karet (RH-061) zůstávají samostatnými požadavky. [Zadání a stav](RADIMNEXUS.md)

**Stav RN-02 (6. 12. 2026):** header Shellu má logo, Domů a záložky funkčních modulů s jednoznačně označeným aktivním modulem, volnou plochu pro budoucí paletu RH-017 a jednotnou skupinu akcí Přehled úloh, Nastavení a O aplikaci. Přepínání využívá stávající životní cyklus modulů a ochranu neuložených změn nastavení; při malé šířce se navigace zhušťuje. Domovská obrazovka, hodiny a datum zůstávají pro RN-03.

**Stav RN-02.1 (6. 12. 2026):** statické záložky nahradily dynamické záložky otevřených modulů. Po startu je vidět jen Domů, záložka vzniká s otevřením modulu, má křížek pro zavření, kontextovou nabídku, přesun přetažením, klávesové zkratky (Ctrl+Tab, Ctrl+W, Ctrl+1–9) a při nedostatku místa se zužuje a přetéká do nabídky. Zavření záložky je skutečné zavření pracovního kontextu modulu přes volitelný kontrakt `IModuleWorkspaceClose`; moduly chrání neuloženou práci vlastními mechanismy a běžící úlohy zavření blokují, neruší se. Záložky se neukládají ani neobnovují po restartu.

**Stav RN-03 (6. 12. 2026):** domovská obrazovka Command Center má úvod, velké hodiny s českým datem, ISO týdnem a jmeninami z dat Calendaru, oddělovač, kompaktní karty modulů v až čtyřech sloupcích (stávající artworky, nové krátké popisy, verze z modulů, šipka) a pod nimi kompaktní sekci Připravujeme. Hodiny běží jen na viditelném Domů a reagují na půlnoc, změnu času či pásma a probuzení. Karta otevírá nebo aktivuje záložku stávající navigací RN-02.1. Přizpůsobení rozložení, RH-012, RH-017, RH-011 a živý obsah RH-061 zůstávají mimo.

**Stav RN-03.1 (6. 12. 2026):** domovská obrazovka se přizpůsobuje skutečné ploše okna (okraje, písmo, karty a artworky podle logické šířky i výšky, ultrawide bez roztažení, P3-01 opraveno, plný název 17. 11.). Rozšířené zadání Adaptive Workspace & Dashboard přidalo čtyři režimy Domů volitelné v Nastavení (Classic Grid výchozí, Dashboard Workspace, Application Dock, Editorial Workspace) nad jednou sadou prvků, hodiny 80–110 px se svátkem vpravo dole a přehled se skutečnými daty (stav aplikace a úlohy ze snímku Shellu, nejbližší poznámky Calendaru bez otevření modulu, stav automatických záloh). Synapse a oblíbené odkazy Pathfinderu nemají bezpečné čtecí rozhraní a jsou vynechané. Volba je v nastavení i záloze Shellu (homeLayout). Čeká na vizuální převzetí uživatelem.

**Stav RN-04 (7. 12. 2026):** Release Qualification opravila nálezy review přehledu (čtení po deaktivaci, počet dnešních poznámek, relativní data neaktuálních poznámek), zdokumentovala kompatibilitu `homeLayout` při návratu ke starší verzi a odstranila nestabilitu testu Pathfinderu (R2) v testové infrastruktuře. Verze: Shell 0.6.0, Core 0.3.0, Contracts 0.2.0, Integration 1.1.0, Backup 1.1.0, Restore 1.0.1, Pathfinder 1.15.0, Prism 0.6.0, Synapse 0.7.0, Calendar 0.4.0. Kompletní regrese prošla až na známá nesouvisející selhání, finální sestavení je v `artifacts/current`. RH-066 je implementačně dokončené a připravené k vydání; čeká na nezávislé review a schválení, merge do `main` a vydání neproběhly. Souhrn Synapse a oblíbené odkazy Pathfinderu v přehledu nejsou. [Kvalifikace](RADIMNEXUS.md#rn-04--release-qualification)

### Kandidáti na budoucí moduly

#### RH-067 – Disk Explorer

Kandidát na samostatný modul analýzy obsazení disků, inspirovaný WizTree a TreeSize. Priorita neurčena, předběžná náročnost 6/10; implementace ani zařazení do etapy nejsou schváleny.

- Rychlé skenování lokálních disků a vybraných složek, včetně síťových cest a NAS; prověřit volitelné zrychlení NTFS a fallback bez administrátorských práv.
- Strom složek podle velikosti, interaktivní Treemap, největší soubory a statistiky podle přípon.
- Vyhledávání duplicit s ověřením obsahu, export XLSX/CSV a porovnávání historických snímků obsazení.
- Neblokující skenování s průběhem a možností zrušení; bezpečné zacházení s odkazy, hardlinky, nepřístupnými cestami a částečnými výsledky. Výchozí režim pouze pro čtení, bez automatického mazání.
- Před implementací posoudit výkon, oprávnění, přesnost velikostí a integraci s TaskService a RH-050; rozsah první verze upřesnit samostatně.

## Technický dluh a kvalifikace

- XML H3: RC kvalifikace, čisté Windows, licence/distribuce; katalog v12 není zpětně kompatibilní, záloha před migrací.
- ImageProcessing: produkční SMB není kvalifikováno (C4d); neobcházet ochrany, testovat na reálném cílovém prostředí. Distribuční/licenční podmínky nativních knihoven zůstávají relevantní.
- Známé regrese: pixelový baseline artworku Image Converteru a kontrast karty Rozcestníku ve světlém hover stavu; stav ověřit při relevantní etapě.
- Kalendář: reálné vyšší DPI 125–200 % (ověří uživatel); verze 0.1.0 vydána 3. 12. 2026, verze 0.2.0 (K-A) sloučena do `main` 3. 12. 2026 a je ve společném sestavení s XML Feed Explorerem 0.5.0 v `artifacts/current`. UI testy závislé na fokusu okna jsou nestabilní při současné práci na počítači.
- ImageDownloading a FileNaming: explicitní verze a changelog při prvním schváleném vydání.
- Portable Windows x64, bez administrátorských práv; framework-dependent distribuce vyžaduje příslušný runtime. Zachovat licenční doprovod a izolovaný worker.

## Orientační zbývající náročnost

Orientační náročnost v bodech z deseti. Rozcestník 4, cílený Shell 2,5, společné služby 3,5, Settings/Profiles/Backup 6–7, Image Converter 6,5, první verze PDF 4–5, Archive Lite 4, formát RHA 8–9, AddressBook 6, Mastermind 8 a rebranding RadimNexus 2–3.

## Historický vývojový plán

Následující původní záznam je zachován pro kontext; jeho starší verze a pořadí nenahrazují aktuální backlog výše.


0. Základ Shellu, explicitní moduly, domovská navigace, motivy, oddělené nastavení,
   evidencia úloh, dva placeholdery a automatické testy.
1. Samostatně navrhnout integraci Rozcestníku: vlastnictví dat, import se souhlasem,
   zachování stávajícího UI a bezpečnostních ochran. Zdroj 1.8.0 zůstává samostatný.
2. Navrhnout Image Converter: vstupní/výstupní formáty, validační pravidla, frontu
   a teprve potom vybrat knihovny. Etapa 0 obrázky nezpracovává.
3. Doplnit přehled úloh s ovládáním jednotlivých operací, oznámení, dostupnost,
   finální ikonu, více DPI a ruční ověření více monitorů.
4. Připravit Windows distribuci (dotnet publish / případně MSIX), podpis a instalátor.
   Monorepo se zpočátku vydává jako celek s manifestem verzí komponent.
5. Samostatné aktualizace DLL nebo dynamické pluginy až po návrhu kompatibility,
   podpisů, obnovy po chybě a bezpečného rollbacku. Zatím se nepoužívají.

Bez automatického zakládání vzdáleného repozitáře, bez push a bez zásahu do původního projektu.

Etapa 1 nyní integruje Rozcestník se schématem 4, beze změn původního repozitáře.
Migrace starších schémat a protokol sdílení napříč Windows relacemi zůstávají
samostatně schvalovanou prací; viz ROZCESTNIK_INTEGRATION.md.

Image Converter 0.2.0 se realizuje podle [fázového plánu](IMAGE_CONVERTER_PLAN.md).
A–D dodaly engine, dávky přes TaskService a pracovní rozhraní D3b. E1a
uzavřela výchozí CSV guard a E1b ověřila relink libheif. E2 předává lokální
win-x64 kandidát pro [nezávislé review](IMAGE_CONVERTER_PHASE_E2.md).
Před verzí 0.2.0 zbývá schválení konkrétní distribuce a předání source kitu.

XML Feed Explorer prošel etapami 0–E (engine, zdroje, mapování, index,
aktualizace), F1–F6 (uživatelské rozhraní), G (analytika, export, správce
obrázků) a H1–H3. Verze 0.4.0 s katalogem v12 je začleněná do `main`
(merge `7dc726c`, 2. 12. 2026). Zbývá plná kvalifikace Release Candidate
podle etapy H plánu: audit distribuce a licencí, kvalifikace na čistých
Windows a schválené vydání.
[Fázový plán](XML_FEED_EXPLORER_PLAN.md) · [Předání H3](XML_FEED_EXPLORER_PHASE_H3.md)

Verze 0.5.0 zjednodušuje pracovní postupy a přidává měření délek hodnot a
politiku při překročení limitu. Společné ověřovací sestavení má schválené verze
XML Feed Explorer 0.5.0, XmlWorker 0.4.0 a Shell 0.4.0. Katalog se při prvním
otevření migruje z v12 na v14. Etapa je sloučená do `main` (merge `f9c242e`,
3. 12. 2026). Uživatel sestavení vyzkoušel a potvrdil, že vše funguje. Zbývá
ověření při vyšším DPI a evidovaná selhání širší regrese. [Stav předání](XML_FEED_EXPLORER_WORKFLOW_REFINEMENT.md)

Modul Kalendář 0.1.0 (týdenní poznámky místo papírového kalendáře) je hotový
a se Shellem 0.4.0 začleněný do `main` (merge `ea5a121`, 2. 12. 2026).
Vydání 0.1.0 bylo schváleno 3. 12. 2026. Zbývá ověření při škálování
125–200 % ve skutečném okně. Vylepšení 0.2.0 (etapa K-A, RH-054 až RH-058) jsou hotová
a sloučená do `main` (3. 12. 2026). Jsou ve společném sestavení s XML Feed
Explorerem 0.5.0 v `artifacts/current`.
[Zadání a stav](KALENDAR.md) · [Etapa K-A](KALENDAR_KA.md)
