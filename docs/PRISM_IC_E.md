# IC-E – Prism Preview, File Naming & Workspace Experience

**Stav: rozpracováno** (zahájeno 8. 12. 2026). Pracovní větev `feature/prism-modernization`, bez merge do `main` a bez
změny verzí. Navazuje na uzavřené etapy IC-B ([PRISM_IC_B.md](PRISM_IC_B.md)), IC-C ([PRISM_IC_C.md](PRISM_IC_C.md)) a
IC-D ([PRISM_IC_D.md](PRISM_IC_D.md)). Referenční uzavírací commit IC-D je `145e0f2`, poslední produkční commit IC-D
`2fe6667`. Audit: [PRISM_AUDIT.md](PRISM_AUDIT.md), roadmapa: [ROADMAP.md](ROADMAP.md).

## 1. Schválené zadání (8. 12. 2026)

Cílem je dokončit praktické uživatelské workflow Prismu, ne přidat izolované funkce. Rozsah:

| RH / K | Požadavek |
| --- | --- |
| RH-023 | Interaktivní porovnání před/po (výsledkový náhled) |
| — | Grafický editor ručního ořezu navržený v IC-C |
| RH-025 | Hromadné přejmenování |
| RH-045 | Šablony názvů s proměnnými |
| RH-042 | Náhled plánovaných změn (dry run) v rozsahu Prismu |
| RH-070 / K-03 | Import obrázků z URL |
| RH-073 / K-04 | Vestavěné konverzní předvolby |
| RH-074 / K-05 | Zachování seznamu a výsledků |
| RH-075 / K-06 | Vyhledávání a filtrování |
| RH-076 / K-07 | Otevření originálu a umístění |

### 1.1 Principy (kap. 3 a 14 zadání)

- Využít ImageProcessing, ImageEditPipeline, ImageBatchEngine, PrismConversionService, ImageDownloading, FileNaming,
  TaskService, Profiles, Storage, Backup, Restore a společné UI komponenty; žádná druhá implementace existující funkce.
- Zachovat ochranu originálů, atomickou publikaci, rezervace výstupů, kolizní politiky, bezpečné dekódování, neměnný
  snapshot dávky, řaditelné operace pipeline, integritu knihovny podkladů, limity dekódovaných podkladů, cílovou
  kompresi, neinteraktivní zpracování a kompatibilitu profilů, záloh, pracovního nastavení, Synapse a dosavadních
  konzumentů ImageProcessing, ImageDownloading, FileNaming a TaskService.
- Společný engine nezávisí na UI Prismu. Žádný globální redesign RadimNexusu (ADX následuje po Prismu), žádné
  spekulativní vrstvy pro budoucí moduly. Nové vlastnosti datových kontraktů ukládat kompatibilně; migraci jen
  s technickým důvodem, ochrannou kopií, validací a návratem. Starší sestavení nesmí neznámé funkce tiše ignorovat.

### 1.2 E1 – výsledkový náhled (RH-023, kap. 4 zadání)

- Zobrazit originál, náhled výsledku a porovnání. Náhled používá skutečný ImageProcessing a stejnou pipeline jako
  konverze (pořadí, zapnuté kroky, ořezy, rozměry, převzorkování, plátno, okraje, grafika, krytí a alfa, formát,
  kvalita, pozadí JPEG, cílová velikost); žádné aproximované paralelní algoritmy; odhad označit jako odhad.
- Náhled rozpracovaných (nepoužitých) změn rozšířených nastavení bez jejich potvrzení; rozlišit použité nastavení,
  rozpracované nastavení a skutečný výsledek dokončené konverze; Zrušit obnoví nastavení i náhled; dávka dál používá
  poslední použité nastavení (IC-C).
- Režimy: jen originál, jen výsledek, vedle sebe, posuvná dělicí čára (myš, případně klávesnice). Jednoznačné chování
  při rozdílných rozměrech či poměru stran bez zavádějící deformace; vedle sebe vždy dostupné.
- Zoom: přizpůsobit ploše, 1:1 (skutečný vztah obrazových a zobrazovacích pixelů), plynulé přibližování k kurzoru,
  posun, návrat; synchronizace porovnání, je-li geometricky smysluplná, s definovaným významem při rozdílných
  rozměrech; DPI a více monitorů.
- Informace: rozměry originálu a výsledku, formát, velikost originálu a zakódovaného výsledku, změna v %, kvalita,
  splnění cílové velikosti, zmenšení, varování; rozlišit predikci, odhad, skutečně zakódovanou velikost a údaje
  publikovaného souboru; velikost zmenšeného náhledu nevydávat za přesnou.
- Výkon: asynchronně, debounce, rušení zastaralých požadavků, generace, omezený souběh a cache, ruční přesný přepočet
  u náročných operací (AVIF, cílová komprese – ne desítky pokusů po každém pohybu posuvníku); starší výsledek nepřepíše
  novější; uvolňování prostředků; integrita a identita snapshotu podkladů.
- Životní cyklus: nepublikuje, nemění originál, nevytváří dávku ani záznam TaskService, nemění výsledky, nevyvolává
  kolizní dialogy, nevytváří trvalé soubory; uvolnění a zrušení při zavření; zachovat opravu F-06 (IC-B).
- Chyby: zachovat originální náhled, srozumitelný důvod, neoznačit položku za neúspěšnou konverzi, umožnit opravu;
  rozlišit neplatnou konfiguraci, chybějící podklad, nedostupný originál, zrušení a chybu dekódování.

### 1.3 E2 – grafický editor ručního ořezu (kap. 5 zadání)

- Rozšíření existujícího kroku Ruční ořez (CropOperation), žádný nový typ operace; numerické zadání zůstává; grafická
  i numerická editace pracují se stejnými hodnotami.
- Editor zobrazuje obraz na vstupu editovaného kroku (výsledek předchozích zapnutých kroků skutečným enginem), nikoli
  bez upozornění originál; následující kroky nejsou součástí vstupu.
- Tažení nového obdélníku, přesun, změna velikosti za rohy a hrany, úchyty, rozměry, odlišení ořezané oblasti; bez
  překročení hranic obrazu; geometrické limity, zaokrouhlení a převod px/% podle IC-C.
- Volný, uzamčený, přednastavený a vlastní poměr stran bez deformace obrazu.
- Převod souřadnic se zoomem, posunem, DPI, letterboxingem, skutečnými rozměry vstupu kroku a sníženým rozlišením
  pracovního náhledu; ověřit liché a malé rozměry a vysoké přiblížení.
- Upozornit, že absolutní souřadnice nemusí sedět na jiných rozměrech; nabídnout procenta, nevytvářet skryté parametry
  po položkách (individuální úpravy po položkách nejsou v rozsahu).
- Editace mění pracovní koncept, Použít/Zrušit podle IC-C (Zrušit vrátí i ořez); opakované kroky ořezu podle
  stabilního ID; preferovat integraci do výsledkového náhledu, samostatný režim jen se zdůvodněním.

### 1.4 E3 – šablony názvů a hromadné přejmenování (RH-025, RH-045, kap. 6 zadání)

- Rozšířit FileNaming o skutečně potřebné obecné schopnosti, žádný paralelní generátor; zachovat chování Synapse.
- Výchozí pojmenování beze změny, volitelné šablony výstupních názvů; proměnné minimálně původní název, původní
  přípona, výstupní formát, pořadové číslo, datum, šířka a výška výsledku; jednotná dokumentovaná syntaxe, přehled
  proměnných a snadné vložení.
- Pořadová čísla: počáteční hodnota, počet číslic, deterministické pořadí podle připravené dávky (ne podle dokončení
  pracovníků); stabilní při retry; odlišit od číslování kolizí.
- Rozměry závislé na pixelech (automatický ořez, cílová komprese) nevydávat za známé: pozdní dokončení názvu
  s rezervací a kontrolou kolizí, nebo proměnnou pro danou kombinaci odmítnout; žádná výjimka z ochrany originálů a
  rezervací; rozhodnutí zdokumentovat.
- Validace: neplatné znaky, rezervovaná jména, prázdný název, délka názvu a cesty, tečky a mezery na konci, Unicode a
  diakritika, velikost písmen, neznámé proměnné, pokus o cestu; žádný únik z výstupní složky; přípona podle
  skutečného formátu.
- Samostatný režim přejmenování bez konverze: šablona, prefix, suffix, nahrazení, číslování, velikost písmen,
  zachování přípony; nemění obsah; přejmenování přípony není konverze.
- Ochrana: jasně odděleno od konverze; před zápisem úplný plán, kolize, dostupnost zdrojů, konflikty v dávce a
  potvrzení; ošetřit existující cíl, výměnu A↔B, cykly, změnu jen velikosti písmen, změnu po plánu, přerušení,
  částečné selhání, zamčené soubory, symlinky a síťová úložiště v rozsahu stávající podpory; nikdy nepřepsat;
  mezikroky jen s jednoznačnou diagnostikou a zotavením, jinak plán odmítnout; vícesouborovou operaci nevydávat za
  atomickou.
- Výsledky: původní, plánovaná a skutečná cesta, výsledek, chyba či varování; aktualizace seznamu a referencí; při
  částečném selhání skutečný stav disku; žádná obecná historie ani Undo/Redo (návrat jen s ohledem na nové kolize).
- Profily: konverzní šablona v profilu; nastavení přejmenování oddělené od pipeline; běžná konverze nikdy nepřejmenuje
  originály; kompatibilita starších profilů.

### 1.5 E4 – náhled plánovaných změn (RH-042, kap. 7 zadání)

- Dry run konverze nad existujícím OutputPlanning a BatchPlan (žádný druhý plánovací engine): zdroj, plánovaná cesta,
  formát, předpokládané rozměry, šablona, kolize a její předpokládané řešení, neplatná konfigurace, chybějící podklad,
  další zjistitelné problémy; žádné finální soubory; údaje známé až při konverzi označit jako neznámé.
- Dry run přejmenování: původní a nový název, stav, důvod; snadná změna pravidla a přepočet; shoda plánu a provedení
  při nezměněném disku.
- Náhled neopravňuje obejít pozdější validaci; změny zdroje, cíle, složky, kolize, nastavení či podkladu po plánu
  skutečná operace zohlední nebo zastaralý plán odmítne; nikdy nepřepsat cizí soubor podle neaktuálního náhledu.

### 1.6 E5 – import z URL a vestavěné předvolby (RH-070, RH-073, kap. 8 a 9 zadání)

- Jedna i více URL, přehled úspěšných a neúspěšných, zrušení; existující ImageDownloading, žádný druhý správce
  stahování; zachovat protokoly, síťovou politiku, přesměrování, časové a velikostní limity, souběh, kontrolu
  skutečného formátu, bezpečné dekódování a deduplikaci enginu; neovlivnit TLS; žádné spouštění stažených souborů,
  scraping galerií ani obcházení přístupu; srozumitelná chyba pro neobrazovou URL.
- Stažené zdroje mají jednoznačné umístění a životní cyklus ve spravovaném úložišti; rozlišit externí soubor,
  stažený spravovaný zdroj, dočasný soubor a publikovaný výsledek; nesmí se ztratit, dokud jsou v uloženém seznamu;
  retence s RH-074; nemazat externí originály; citlivé části URL nelogovat ani nezálohovat bez ochrany.
- Bezpečný výchozí název (chybějící název, parametry, stejné názvy z různých URL, neplatné názvy, duplicitní obsah) a
  přípona podle skutečného formátu.
- Předvolby z ImageConversionPresets (minimálně Produktové fotografie a Energetické štítky) bez vymýšlení parametrů;
  rozlišit tovární předvolbu, uživatelský profil a pracovní nastavení; předvolby needitovat ani nemazat, aplikovat na
  pracovní nastavení, upravenou kopii uložit jako profil; bez kopií při každém startu; ochrana neuložených změn.

### 1.7 E6 – trvalý pracovní seznam a výsledky (RH-074, kap. 10 zadání)

- Po zavření záložky nebo restartu najít pracovní plochu ve smysluplném stavu: seznam, pořadí, identita, technické
  údaje, poslední výsledky, skutečné výstupní cesty, stavy a diagnostika, údaje o URL zdrojích; posoudit výběr a
  rozložení; žádná obecná obnova všech záložek.
- Samostatný verzovaný pracovní stav oddělený od nastavení, profilů, náhledů, cache a aktivních úloh; Storage a
  bezpečné dokumentové ukládání; žádné dekódované obrázky ani snapshoty podkladů v JSON; žádná neomezená historie
  (RH-039 zůstává širším požadavkem).
- Ukládání průběžné s omezením frekvence, atomické, odolné proti přerušení a neplatnému dokumentu, diagnostikovatelné,
  bez tiché ztráty, s ochranou před souběžnými zapisovateli.
- Obnovení bez automatické konverze či stahování, bez blokování UI a synchronního dekódování; postupná validace.
- Chybějící, přesunuté, přejmenované, změněné či nedostupné zdroje zůstanou se stavem; kontrola, odebrání, případně
  nová cesta; historický výsledek po změně zdroje není aktuální.
- Přerušené dávky po restartu nepůsobí aktivně; žádný úspěch z pouhé existence souboru; nejistá publikace bez
  automatického retry; o novém zpracování rozhoduje uživatel.
- Záloha: posoudit vztah k RH-050, zachovat rozlišení konfigurace, uživatelských a provozních dat, cache a dočasných
  souborů; objemná obrazová data do standardní zálohy nezahrnovat; nepředstírat přenos dat, která záloha neobsahuje.
- Úklid jen spravovaného úložiště Prismu, nikdy souborů v seznamu, aktivní dávce, náhledu nebo opakování; odebrání
  položky nemaže externí originál; jednoznačná retence.

### 1.8 E7 – vyhledávání, filtry a kontextové akce (RH-075, RH-076, kap. 11 a 12 zadání)

- Vyhledávání podle názvu, cesty, přípony či formátu (posoudit výsledné názvy a chyby); nemění seznam, pořadí ani
  identitu; vymazání obnoví pohled se zachováním ostatních filtrů.
- Stavové filtry: vše, čekající, dokončené, s varováním, chybové (návrat „jen chyby“), nedostupné zdroje; stavy podle
  skutečného výsledkového modelu.
- Kombinace hledání a filtru; počty všech, zobrazených a vybraných; filtr nesmí nepozorovaně změnit rozsah dávky;
  rozlišit celý seznam, vybrané a zobrazené položky.
- Výkon u tisíců položek bez přestavby celého modelu po každém znaku, bez náhledů, dekódování a sítě při filtrování.
- Kontextové akce: otevřít originál, zobrazit originál v Průzkumníku (s označením souboru), otevřít výsledek, zobrazit
  výsledek v Průzkumníku, kopírovat cestu, název, případně URL; bez závislosti na UI Pathfinderu; chybějící soubor,
  nedostupná či síťová složka, neplatná cesta, nepublikovaný výsledek, nejistá publikace; nic se nespouští jako
  nekontrolovaný příkaz.

### 1.9 UI, kvalifikace, dokumentace a organizace (kap. 13, 15–20 zadání)

- Desktopový charakter, MODULE_DESIGN_GUIDELINES, společné prvky, tokeny, oba motivy, DPI, klávesnice, hustota,
  přístupnost; přehledná plocha bez řady tlačítek (hlavní akce, kontextové nabídky, seskupené příkazy, panely,
  zkratky); nerozbít nemodální rozšířená nastavení a Použít/Zrušit; bez zbytečných potvrzení, u destruktivních
  operací výslovné rozhodnutí.
- Kvalifikace podle AGENTS.md (náhled, ořez, pojmenování, přejmenování, URL, pracovní seznam, filtry, regrese
  dotčených komponent podle diffu, vizuální kontrola); testy neoslabovat; kompletní kvalifikace Prismu v IC-F.
- Aktualizovat PRISM_IC_E, PRISM_AUDIT, ROADMAP, IMAGE_PROCESSING_ARCHITECTURE, IMAGE_CONVERTER_USER_GUIDE,
  SETTINGS_PROFILES_BACKUP; přesně evidovat stav RH požadavků.
- Schváleno: implementace IC-E, dokumentace, průběžné commity a push na `feature/prism-modernization`, aktualizace
  `artifacts/current` po dokončení. Neměnit verze, žádný merge do `main`, žádný force push. Zastavit se při zásadním
  architektonickém konfliktu, riziku ztráty dat nebo potřebě překročit rozsah. Novější dokumentační commity v `main`
  (Mastermind `28436aa`, `2a26256`, `812ab02`) nesynchronizovat; při finální integraci nesmí být ztraceny.
- Finální Release win-x64 framework-dependent do `artifacts/current` podle existujícího postupu, shoda s finálním
  produkčním commitem; self-contained distribuce jen evidovat (IC-F nebo samostatné rozhodnutí); izolovaná testovací
  data, žádná migrace skutečných uživatelských dat.
- Mimo rozsah: IC-F, perceptuální podobnost, RH-039, RH-041, ADX, InfoCenter, System Tray, Scribe, nové moduly;
  K-01, K-02, K-08, K-09, K-10 v backlogu; otevřené body IC-F zůstávají (souhrnná paměť souběžných dávek s grafikou,
  snapshoty v programovém PrismConversionSession, závěrečná kompatibilita a kvalifikace, známá omezení). Žádné
  nefunkční placeholdery. Po dokončení výstupní report (kap. 20 zadání), zastavení a předání k review; pořadí
  IC-E → IC-F → ADX → System Tray → Scribe.

## 2. Výchozí analýza (E0)

### 2.1 Engine

- **Konverze** (`ImageProcessor.ConvertPageAsync`): preflight, dekódování, orientace, sRGB, pipeline
  (`ImageEditPipeline.Apply`) nebo pevné trim → resize, metadata, kódování, případně `EncodeToTarget` (cílová
  velikost). Výstup do libovolného streamu; nic nepublikuje. Na tomto vstupu lze postavit výsledkový náhled bez
  paralelního algoritmu: stejné volání do paměti, pak bezpečné dekódování vlastního výstupu do omezeného PNG.
- **Náhled zdroje** (`ImageSourceCatalog.ReadPreviewAsync`) dnes dělá právě to pro originál: PNG vměstnaný do
  640 × 420 px. Pro 1:1 je potřeba nastavitelná horní mez rozlišení.
- **Plánování dávky** (`BatchPlan.Create`): výstupní název je pevně `původní název + přípona formátu`
  (`PlannedSource.Requested`); `OutputPlanner.FindConflicts`/`Assign` pak v pořadí dávky hledají a rezervují konflikty.
  Šablona názvu se proto zapojí do jediného místa výpočtu požadovaného názvu a zbytek (kolize, rezervace, publikace)
  zůstává beze změny. Dry run potřebuje `Assign` bez rezervací.
- **Predikce rozměrů** (`ImageEditPipeline.PredictSize`) vrací null u kroků závislých na pixelech (bílý a automatický
  ořez); cílová komprese může rozměry zmenšit jen s povoleným zmenšením.
- **Vícestránkový TIFF** do jednotlivých souborů přidává k plánovanému názvu `-p001`.
- **Předvolby** `ImageConversionPresets.ProductPhoto` (JPEG 90, bílý ořez 250/2, vměstnat 1000 × 1000 px) a
  `EnergyLabel` (JPEG 80) existují jen v enginu; Prism je nepoužívá.

### 2.2 FileNaming a ImageDownloading

- `RadimHub.FileNaming` (bez verze a CHANGELOG) obsahuje jen produktový plánovač `ImageNamePlanner` (Synapse,
  ImageDownloading): syntaxe `{EAN}`, `{SKU}`, `{Custom:x}`, čištění komponenty názvu (`Component`: neplatné znaky,
  rezervovaná jména, tečky a mezery, NFC, délka). Obecné proměnné (název, počítadlo, datum, rozměry) chybí.
- `ImageDownloadEngine` (Synapse) stahuje dávku URL do kořenové složky s pojmenováním přes `ImageNamePlanner`
  (`{Custom:…}` umožní obecný název), kolizní politikou, limity, kontrolou formátu, SHA-256 a deduplikací v rámci
  dávky; originál zachová (`PreserveOriginal`). Přijímá i formáty, které Prism nečte (SVG, ICO, HEIF).

### 2.3 Prism

- Seznam (`ConverterWorkspace`, virtuální `ListView`) drží `ImageSourceItem` a výsledky `_outcomes` po cestě; filtr
  a hledání byly odstraněny v 0.3.0 (U-13), uživatelský návod je zastaralý.
- Náhled zdroje je jediná bitmapa bez zoomu (`ConverterPreview`), generace a rušení přes `WorkspaceJobs`; F-06
  (rušení a uvolnění náhledu) platí.
- Rozšířená nastavení jsou nemodální panel s pracovním konceptem (`_settings.Settings`) a použitým nastavením
  (`Committed`); dávka startuje z použitého (IC-C).
- Pracovní stav `workspace.json` (Storage `DocumentFile`, revize, blokace při cizí změně) obsahuje koncept, parametry
  dávky a rozložení náhledu; seznam souborů a výsledky se neukládají.
- „Otevřít výstup“ otevírá složku přes `explorer.exe`; společná služba pro označení souboru v Průzkumníku neexistuje.

### 2.4 Závěry

- Žádná z požadovaných funkcí nemá v repozitáři druhou implementaci, kterou by bylo třeba sjednotit; navazuje se na
  existující body uvedené výše.
- Nejrizikovější části: samostatné přejmenování (mění originální soubory), pojmenování s proměnnými závislými na
  výsledku a obnova seznamu po restartu (přerušené dávky, nejistá publikace).

## 3. Architektonická rozhodnutí

### 3.1 Výsledkový náhled (E1)

- Engine dostane veřejné API náhledu (`ImagePreviewRenderer` v ImageProcessing, bez UI): pro zdrojový soubor a snapshot
  nastavení provede **skutečnou konverzi do paměti** stejnou cestou jako dávka (`ConvertPageAsync`, první stránka) a
  zakódovaný výstup bezpečně dekóduje zpět do omezeného PNG. Zobrazené pixely jsou tedy pixely skutečně zakódovaného
  souboru (včetně ztrátové komprese, pozadí JPEG a cílové velikosti). Velikost zakódovaného výstupu je přesná pro daný
  snapshot a plné rozlišení – náhled nikdy nekóduje zmenšenou kopii.
- Zobrazovací PNG má horní mez rozlišení (`ImagePreviewRequest.DefaultDisplayPixels` = 4 Mpx); větší výsledek se
  pro zobrazení zmenší a náhled to uvádí (1:1 pak není pixelově přesné a je tak označeno). Originál se vykresluje
  stejnou cestou bez úprav. Mez 4 Mpx vychází z paměťového limitu enginu 192 MiB: při 16 Mpx se zdroj 24 Mpx
  s cílovým obrazem nevešel do paměti, pixel cache přešla na disk a náhled trval desítky sekund (měřeno v E1;
  při 8 Mpx 8 s, při 4 Mpx asi 4 s originál a 5 s výsledek JPEG, UI bez prodlev nad 110 ms).
- Rychlý a přesný režim: bez cílové velikosti je náhled vždy přesný (jedno kódování). S cílovou velikostí automatický
  náhled kóduje jen jednou při nejvyšší povolené kvalitě a je výslovně označen jako odhad; přesný přepočet (celé
  hledání kvality) spouští uživatel tlačítkem.
- Vstup kroku pro editor ořezu: pipeline zkrácená před zvolený krok (podle stabilního ID), bezztrátově (PNG), bez
  následujících kroků.
- Prism: náhled běží přes `WorkspaceJobs` (interní úloha, ne TaskService), s debounce, generací, zrušením zastaralé
  práce a jednou aktivní úlohou; podklady se rozlišují ze snapshotu knihovny jako u dávky.
- Prohlížeč `PrismCompareView`: režimy Originál, Výsledek, Vedle sebe a Posuvník (dělicí čára). Vedle sebe sdílí
  relativní zoom a normalizovanou polohu; 1:1 znamená skutečné pixely v každém panelu. Dělicí čára je jen pro
  stejný poměr stran (tolerance 1 %), jinak se zobrazí vedle sebe – překrytí různých geometrií by klamalo.
- Zdroj výsledku: použité nastavení (dávky), rozpracované nastavení otevřeného panelu (bez použití) nebo publikovaný
  soubor poslední konverze. Text pod náhledem odlišuje přesné, odhadované a jen předpokládané hodnoty.

### 3.1a Grafický editor ořezu (E2)

- Integrovaný do výsledkového náhledu (žádný samostatný dialog): tlačítko „Upravit výřez v náhledu“ u vybraného
  ručního ořezu (okraje nebo obdélník) přepne náhled na **vstup kroku** (`ImagePreviewKind.StepInput`, předchozí
  zapnuté kroky skutečným enginem, následující kroky ne) a nad něj položí `PrismCropOverlay`.
- Editor mění stejný `CropOperation` konceptu podle stabilního ID (`ConverterSettingsPanel.SetDraftCrop`) jako
  numerický editor; obě strany se navzájem sledují. Použít/Zrušit panelu rozhodují i o ořezu, Zrušit ho vrací.
- Geometrie patří enginu: `CropGeometry.Area` (oblast, kterou konverze skutečně vyřízne, s validací a zaokrouhlením
  IC-C) a `CropGeometry.FromArea` (hodnoty téhož režimu a jednotky, které vyříznou přesně danou oblast; procenta
  s nejmenším počtem desetinných míst 2–6, který pixely reprodukuje). Do 10 000 px stačí vždy 2 desetinná místa;
  numerický editor zobrazuje 2 místa, přesnější hodnotu ale zachová, dokud se pole nepřepíše ručně.
- Souřadnice editoru jsou vždy skutečné pixely vstupu kroku nezávisle na zoomu, posunu, DPI, letterboxingu a
  zmenšeném zobrazení; obraz začíná na celém pixelu zařízení, takže vykreslení a souřadnice se shodují.
- Poměr stran: volný, zamknout současný, předvolby a vlastní; Shift při tažení zamkne současný tvar. Poměrový ořez
  (kotva) nemá volnou oblast – editor ho jen zobrazí.
- Klíč náhledu vstupu kroku obsahuje jen kroky před ním, takže úprava ořezu vstup znovu nepočítá.
- Absolutní pixely: panel i informace pod náhledem upozorňují, že platí pro všechny obrázky stejně, a nabízejí
  procenta; u menšího obrázku editor oblast nevymýšlí a ukáže důvod (výřez přesahuje). Parametry po položkách nevznikají.
- Prostor: editor rozbalí náhled na celou výšku pracovní plochy; na úzké ploše (panel by ji celou zakryl) se panel
  během úpravy dočasně skryje a „Hotovo“ (nebo Esc v náhledu) ho vrátí; koncept zůstává otevřený.

### 3.2 Šablony názvů (E3)

- FileNaming dostane obecný `FileNameTemplate` (parsování, validace, expanze) se stejnou syntaxí složených závorek
  jako produktové šablony; `ImageNamePlanner` zůstává beze změny chování (Synapse).
- Proměnné `{Name}`, `{Extension}`, `{Format}`, `{Counter}`, `{Date}`, `{Width}`, `{Height}`; počítadlo s počátkem a
  počtem číslic; deterministické podle pořadí položky v připravené dávce (pořadí se při retry přenáší).
- `{Width}`/`{Height}` jen tam, kde jsou rozměry předem známé (predikce pipeline a cílová komprese bez zmenšení).
  Pro kroky závislé na pixelech se šablona odmítne před dávkou s vysvětlením (bez pozdního dokončení názvu – zachová
  plánování a rezervace před konverzí beze změny).
- Šablona tvoří jen název souboru bez cesty; přípona vždy podle výstupního formátu; výsledek prochází validací
  komponenty názvu (neplatné znaky, rezervovaná jména, tečky a mezery, délka).
- Upřesnění při implementaci (E3):
  - `ImageBatchSettings.Naming` (`ImageOutputNaming`: šablona, počátek, počet číslic, datum) je volitelné; `null`
    zachovává dosavadní názvy beze změny cest enginu. `ImageBatchInput.Ordinal` nese pořadí položky.
  - `{Width}`/`{Height}` se odmítnou při zapnutém ořezu bílých okrajů nebo automatickém ořezu a u cílové velikosti se
    zmenšováním; jinak se rozměry předpovídají z inspekce zdroje (inspekce se pro takovou šablonu spustí vždy).
  - Pořadové číslo v Prismu odpovídá pořadí v seznamu tak, jak je zobrazen (aktuální řazení), ne pořadí importu ani
    dokončení. Datum `{Date}` se určí při spuštění dávky. Retry přenáší pořadí i datum z původní dávky
    (`ImageBatchCsvRow.Ordinal`, datum v uloženém snímku nastavení); chyby z dávek s různým datem se při šabloně
    s `{Date}` neopakují společně.
  - Číslování kolizí (` (1)`) zůstává samostatné a řídí ho volba „Při shodě názvů“; šablona bez `{Name}` a `{Counter}`
    v panelu upozorní, že všechny výstupy dostanou stejný název.
  - Profil: volitelné `Output.Naming` (`ConverterNaming`) se ukládá jen pro jinou než výchozí šablonu, takže profil bez
    šablony je beze změny a starší sestavení profil se šablonou odmítne (neznámý člen), místo aby ji tiše ignorovalo.
    Datum se do profilu neukládá.

### 3.3 Samostatné přejmenování (E3)

- Plán a provedení v modulu Prism nad šablonou FileNaming; nikdy nepřepisuje (přesun bez nahrazení), kontrola identity
  a změn zdroje proti plánu, řetězce v topologickém pořadí, cykly přes jednoznačně pojmenovaný dočasný název ve stejné
  složce se zotavením; výsledky po položkách se skutečnou cestou. Operace je označena jako neatomická.
- Upřesnění při implementaci (E3):
  - Pravidlo `FileRenameRule` (FileNaming): šablona → nahrazení → předpona a přípona názvu → velikost písmen (cs-CZ) →
    validace komponenty; přípona souboru zůstává. `{Width}`, `{Height}` a `{Format}` se odmítnou (obsah se nemění).
  - Plán (`PrismRenamer.Plan`) blokuje: stejný nový název pro více souborů (žádné automatické číslování), existující cíl,
    který neodchází, chybějící soubor, symbolický odkaz a jiný bod znovuzpracování, neplatné pravidlo. Změna jen
    velikosti písmen je povolená.
  - Provedení (`PrismRenamer.Execute`) ověří délku a časy souboru proti plánu, přesouvá bez nahrazení, cykly řeší
    dočasným názvem `~prism-rename-…` ve stejné složce; při selhání vrací původní název, a když to nejde, hlásí dočasný
    název. Zrušení dokončí rozpracovaný cyklus a další soubory přeskočí.
  - Dialog „Přejmenovat soubory…“ (nabídka Další) přepočítá plán z disku před provedením a zastaralý plán odmítne,
    teprve potom žádá potvrzení. Po provedení je pravidlo zamčené; seznam, výběr a výsledky dávky sledují skutečné nové
    cesty. Pořadová čísla podle zobrazeného pořadí seznamu.

### 3.3a Náhled plánu dávky (E4)

- Engine: `ImageBatchEngine.PreviewAsync` projde stejné plánování jako dávka (`BatchPlan.Create` s validací nastavení,
  kontrola výstupních složek bez vytváření, inspekce všech zdrojů, názvy podle šablony, `OutputPlanner`) a vrátí
  `ImageBatchPreview` s položkami `ImageBatchPreviewItem` (plánovaná cesta, výsledek `BatchPreviewOutcome`, kolize,
  předpokládané rozměry, počet stránek, problém). Žádný druhý plánovač: `OutputPlanner.Assign` má režim bez rezervací
  (`reserve: false`), který rozhoduje stejně, ale nic nerezervuje; výchozí cesta dávky je beze změny.
- U politiky Dotázat se náhled hlásí kolize jako dotazy (rozhodne uživatel při spuštění). Rozměry po ořezu podle obsahu
  jsou neznámé s vysvětlením, u cílové velikosti se zmenšením je uvedeno, že se mohou zmenšit.
- Prism: `PrismConversionService.PreviewAsync` použije stejný engine, stejné mapování politiky a stejné načtení
  grafických podkladů jako konverze (chybějící podklad je chyba plánu). Pracovní plocha skládá požadavek společnou
  metodou s dávkou (`PrepareBatch`, `ComposeBatch`: zdroje, validace, pořadí, datum šablony) a spouští kontrolu jako
  sledovanou úlohu. Dialog umí spustit dávku; dávka plánuje znovu a plán ze změněného nastavení nebo seznamu nespustí.
- Náhled přejmenování (RH-042 pro přejmenování) je plán dialogu E3, přepočítávaný při změně pravidla a ověřovaný před
  provedením.

### 3.3b Import z URL a tovární předvolby (E5)

- Stahování provádí výhradně existující `ImageDownloadEngine` (RadimHub.ImageDownloading) beze změny: jeho síťová
  politika (jen https, http jen s povolením, žádné privátní ani místní adresy), přesměrování, limity velikosti, rozměrů
  a počtu, souběh, kontrola formátu, bezpečné dekódování a deduplikace. Prism jen sestaví požadavky
  (`PrismUrlImport`), nic nestahuje sám, neprohledává stránky a nic staženého nespouští. Jediná změna knihovny je
  `InternalsVisibleTo` pro testy Prismu (testovací transport místo sítě).
- Nastavení enginu pro Prism: originál beze změny (`PreserveOriginal`), název `{Custom:Name}` bez číslování, kolize
  názvů `Unique` (číslování), všechny adresy jedné skupiny s `GalleryDuplicatePolicy.SkipIdentical`: stejný obsah
  z více adres se uloží a přidá jednou, opakovaná adresa se stáhne jednou.
- Spravované úložiště: `downloads\<yyyyMMdd-HHmmss>-<id>\` v datové složce Prismu, jedna nová podsložka pro každé
  stažení, takže stejné názvy z různých stahování nikdy nekolidují. Podsložka, která zůstane prázdná, se hned odstraní;
  jinak Prism ve spravovaném úložišti nic nemaže (úklid podle pracovního seznamu je E6). Úložiště není součástí
  standardní zálohy (`ImageConverterTransfer` zálohuje jen workspace, profily a podklady).
- Kategorie souborů: externí soubor uživatele (`Origin` null), stažený spravovaný zdroj (cesta v `downloads\`, původ
  v `_origins`), dočasný soubor enginu (staging, uklízí engine) a publikovaný výsledek konverze. Dávka odmítne ukládat
  výsledky vedle stažených zdrojů i do spravovaného úložiště, aby výsledky uživatele nikdy nepatřily úklidu úložiště.
- Názvy: poslední segment cesty adresy bez dotazu a přípony, dekódovaný a očištěný od nepovolených znaků, nejvýše 80
  znaků; bez použitelného názvu `obrazek-N` (N = řádek). Přípona odpovídá skutečnému formátu podle obsahu.
  Rezervované názvy Windows řeší `ImageNamePlanner`.
- Adresy se zobrazují a uchovávají jen ve tvaru schéma, server, port a cesta; uživatelské jméno, heslo, dotaz
  a fragment (typicky přístupové klíče) se nezobrazují, neukládají ani nezálohují; dotaz naznačí „?…“. Diagnostika
  enginu obsahuje jen kódy a autoritu.
- Stažení běží jako sledovaná úloha (`WorkspaceJobs.Start`, panel úloh) s průběhem a zrušením; zavření dialogu během
  stahování ho zruší a počká na skutečné dokončení. Úspěšné soubory se přidají běžným importem (stejná inspekce
  a deduplikace jako u souborů). Formát, který engine přijme, ale Prism nepřevádí (SVG, ICO, HEIF), se hlásí jako
  selhání a do seznamu se nepřidá.
- Předvolby: `ImageConversionPresets.ProductPhoto` a `EnergyLabel` beze změny parametrů (popis se čte z definice).
  Jsou pevné v kódu, nelze je upravit ani odstranit a nevytvářejí profil ani kopii při startu. Použití nahradí jen
  konverzi pracovního nastavení (formát, kvalita, ořez bílých okrajů, rozměry; kroky úprav se vrátí do výchozího
  pořadí, cílová velikost se vypne); výstup, šablona názvu a kolize zůstávají. Nastavení mimo profil nebo neuložené
  změny profilu nahradí až po potvrzení. S připojeným profilem vzniknou neuložené změny, které uživatel uloží, uloží
  jako nový profil, nebo zahodí; stav profilu ukazuje, že nastavení odpovídá tovární předvolbě.

### 3.4 Pracovní seznam (E6)

- Samostatný dokument `worklist.json` v datové složce Prismu (Storage `DocumentFile`, verze formátu, revize, blokace
  při cizí změně), oddělený od `workspace.json`; jen metadata, žádná obrazová data; ukládání s omezením frekvence.
- Stažené zdroje ve spravovaném úložišti `downloads\` datové složky Prismu; maže se jen soubor, na který už nic
  neodkazuje. Pracovní seznam ani stažené soubory nejsou součástí standardní zálohy (provozní data).

Upřesnění implementace E6 (`PrismWorklist.cs`, `ConverterWorkspace.Worklist.cs`):

- **Dokument.** Formát `radimhub-imageconverter-worklist` verze 1, nejvýše 20 000 položek. Položka: cesta, kořen
  importu, délka a čas poslední změny zdroje při inspekci, technické údaje (formát, rozměry, bitová hloubka, alfa,
  orientace, barevný prostor, ICC, počet stránek), chyba inspekce (kód, text, detail), zobrazitelná adresa
  staženého zdroje a poslední výsledek (stav, skutečná výstupní cesta či stránky, požadovaný cíl, kód a text chyby,
  rozměry a velikost výsledku, splnění cílové velikosti, čas, délka a čas zdroje při výsledku, příznak
  `interrupted`). Dále výběr a řazení. Rozložení a nastavení zůstávají v `workspace.json`.
- **Čtení.** Striktní (`UnmappedMemberHandling.Disallow`, výčty jen jménem, úplné cesty, jedinečné cesty). Nečitelný
  dokument se nejdřív přesně zkopíruje vedle (`worklist.unreadable-*.json`, ověřeno porovnáním bajtů), pak začne
  prázdný seznam; bez kopie se nezapisuje. Novější verze se nečte ani nepřepíše. Cizí změna (revize) zablokuje
  zápis do konce relace s důvodem ve stavovém řádku. Prázdný seznam bez existujícího dokumentu se nezapisuje.
- **Zápis.** Snímek seznamu vzniká na UI vlákně (jen záznamy), kódování a atomický zápis běží na pozadí, vždy jen
  nejnovější snímek, nejvýše jednou za 2 s; ihned při spuštění a dokončení dávky; při zavření záložky a aplikace
  finálně (zavření na zápis čeká). Zápis používá sdílenou bránu obnovy přímo: reentrantní brána modulu by souběžný
  zápis z jiného vlákna odmítla a kolidovala by s ukládáním nastavení. Během zmrazení kvůli obnově se zápis odkládá.
- **Přerušená dávka.** Zdroje běžící dávky se ukládají jako `interrupted` (výsledek neznámý) a teprve skutečný
  výsledek je nahradí. Pád nebo vynucené ukončení během dávky proto po obnově ukáže „Přerušeno · výsledek neznámý“.
  Při řádném ukončení aplikace během dávky se po jejím skončení (zrušení službou dávek) zapíší skutečné výsledky.
  Nic se automaticky neopakuje; o nové dávce rozhoduje uživatel. Nejistá publikace z dřívější relace blokuje dávku
  stejně jako v relaci, kdy vznikla (položku je nutné po ručním ověření odebrat).
- **Historické výsledky** (předpona „Dříve“) jsou jen informace: nespouštějí ani nepřeskakují práci, nejdou do CSV,
  retry ani výsledkového náhledu. Výsledek je označen jako neaktuální, když se zdroj od výsledku změnil (délka, čas),
  a „výstup chybí“, když výstupní soubor zmizel. Nová dávka historický výsledek položky nahradí.
- **Obnova a kontrola.** Obnova nic nedekóduje, nepřevádí ani nestahuje; seznam se zobrazí hned z uložených údajů
  a dostupnost zdrojů a výstupů se ověří na pozadí (`FileInfo`, `File.Exists`). Chybějící či nedostupný zdroj zůstane
  v seznamu se stavem, nezařadí se do dávky ani mezi chráněné zdroje (plán dávky by jinak odmítl celý seznam) a nové
  načtení ho vynechá. Během kontroly nelze spustit dávku ani plán. **Další → Zkontrolovat soubory** zopakuje
  kontrolu a dostupné zdroje znovu načte (inspekce enginem). Nová cesta pro přesunutý soubor se nenabízí: položku lze
  odebrat a soubor přidat znovu.
- **Spravované stažené zdroje.** Soubor v `downloads\` existuje, dokud na něj odkazuje uložený seznam. Úklid běží až
  po úspěšném zápisu seznamu (při otevření Prismu a po odebrání či vymazání položek se staženými zdroji), ne během
  stahování ani načítání, a jen když zápis není zablokovaný cizí změnou. Chrání se položky seznamu, jejich výstupy,
  právě stažené soubory na cestě do seznamu a náhled. Maže jen běžné soubory uvnitř `downloads\` starší než 10 minut
  (ochrana souběžného stahování jiného okna); odkazy a spojení (junction) se nenásledují ani nemažou; prázdné
  podsložky jednotlivých stažení se odstraní. Externí originály ani výsledky v úložišti neleží (dávka do něj
  zapisovat odmítá), odebrání položky externí soubor nikdy nemaže.
- **Engine.** Aditivně `ImageSourceItem.LastWriteUtc` (čas zdroje při inspekci); stávající cesty beze změny.

## 4. Implementační plán a bloky

| Blok | Obsah | Hlavní komponenty |
| --- | --- | --- |
| E0 | Analýza, rozhodnutí, plán (tento dokument) | dokumentace |
| E1 | Engine náhledu výsledku a vstupu kroku; prohlížeč porovnání (režimy, zoom, posun, dělicí čára); integrace s konceptem | ImageProcessing, Prism |
| E2 | Grafický editor ručního ořezu nad vstupem kroku | Prism |
| E3 | Šablony názvů ve FileNaming, napojení na plánování dávky a profil; samostatné přejmenování | FileNaming, ImageProcessing, Prism |
| E4 | Dry run konverze (plánovač bez rezervací) a přejmenování | ImageProcessing, Prism |
| E5 | Import z URL přes ImageDownloading; vestavěné předvolby | Prism |
| E6 | Trvalý pracovní seznam a výsledky, přerušené dávky, spravované stažené zdroje | Prism |
| E7 | Vyhledávání, filtry, rozsah dávky, kontextové akce | Prism |
| E8 | Kvalifikace, dokumentace, sestavení `artifacts/current` | vše dotčené |

## 5. Stav předání

### 5.1 Dokončeno

- E0: analýza a plán (kap. 2–4).
- E1 (RH-023, výsledkový náhled):
  - Engine: `ImagePreviewRenderer` (`ImagePreviewKind` Original, Result, StepInput; `ImagePreviewRequest`,
    `ImageRenderedPreview`). Výsledek je skutečné zakódování stejnou cestou jako dávka a zpětné dekódování; nic se
    nezapisuje na disk; chyby se vracejí jako výsledek, zrušení vyhazuje výjimku.
  - Prism: `PrismCompareView` (režimy, zoom kolečkem kolem kurzoru, posun, Přizpůsobit, 1:1, dělicí čára myší i
    Shift+šipkami, klávesy +/−, 0, 1, šipky) a lišta náhledu (`ConverterWorkspace.Preview.cs`): režim, zdroj
    výsledku, Přesně (celé hledání cílové velikosti), Zvětšit (skryje seznam). Rozhraní `ICompareOverlay` je
    připravené pro editor ořezu E2.
  - Rozložení: otevřený panel rozšířených nastavení stojí vedle pracovní plochy (dříve ji překrýval) a úzké rozložení
    dává náhledu nejméně 150 px výšky.
  - Odstraněn nepoužívaný ovládací prvek `ConverterPreview` (`ConverterArtwork.cs`), nahrazený `PrismCompareView`.
- E2 (grafický editor ručního ořezu, kap. 3.1a):
  - Engine: `CropGeometry` (`Area`, `FromArea`) a `ImageCropArea`.
  - Prism: `PrismCropOverlay` (nový výřez, posun, 8 úchytů, ztmavení ořezané části, třetiny, rozměry, klávesnice,
    poměr stran), `ConverterWorkspace.Crop.cs` (lišta: poměr, vlastní poměr, px/%, Celý obrázek, Vrátit, Hotovo),
    panel: tlačítko „Upravit výřez v náhledu“, upozornění na absolutní pixely, `DraftCrop`/`SetDraftCrop`.
  - `PrismCompareView` zarovnává počátek obrazu na celý pixel zařízení (shoda vykreslení a souřadnic).
- E3 (RH-045 šablony názvů, RH-025 hromadné přejmenování, kap. 3.2 a 3.3):
  - FileNaming: `FileNameTemplate` (syntaxe, proměnné, validace, expanze) a `FileRenameRule`; `ImageNamePlanner`
    beze změny (Synapse).
  - Engine: `ImageOutputNaming`, `ImageBatchInput.Ordinal`, názvy v `BatchPlan` (včetně předpovědi rozměrů),
    `ImageBatchCsvRow.Ordinal`.
  - Prism: pole šablony na záložce Výstup (vložení proměnné, počátek a počet číslic jen s `{Counter}`, příklad,
    důvod odmítnutí, upozornění na stejné názvy), profil `Output.Naming`, validace pracovního nastavení, pořadí a datum
    dávky a retry, dialog přejmenování (`PrismRenamer`, `PrismRenameDialog`, `ConverterWorkspace.Rename.cs`).

- E4 (RH-042 náhled plánovaných změn, kap. 3.3a): `ImageBatchPreview.cs`, `ImageBatchEngine.PreviewAsync`, režim
  bez rezervací v `OutputPlanning.cs`; Prism `PrismConversionService.PreviewAsync`, `ConverterWorkspace.Plan.cs`
  (nabídka Další → Zkontrolovat plán dávky…), `PrismPlanDialog`; společná příprava dávky `PrepareBatch`/`ComposeBatch`.
- E5 (RH-070 import z URL, RH-073 předvolby, kap. 3.3b): `PrismUrlImport` (rozbor adres, zobrazitelná adresa, název,
  nastavení enginu, stažení do `downloads\`), `PrismUrlDialog`, `ConverterWorkspace.Urls.cs` (Přidat → Stáhnout
  z adres URL…, původ staženého zdroje v detailu, ochrana spravovaného úložiště v `PrepareBatch`),
  `ConverterWorkspace.Presets.cs` (šipka u Uložit do profilu → Použít předvolbu …); reference modulu na
  ImageDownloading.
- E6 (RH-074 trvalý pracovní seznam a výsledky, kap. 3.4): převzatý rozpracovaný `PrismWorklist.cs` (úložiště
  `PrismWorklistStore`, dokončeno a rozšířeno) s ukládáním na pozadí `PrismWorklistSaver` a úklidem
  `PrismDownloadStore`; `ConverterWorkspace.Worklist.cs` (obnova, snímek, omezené ukládání, kontrola dostupnosti,
  historické a přerušené výsledky, Další → Zkontrolovat soubory); napojení v `ConverterWorkspace.cs`
  (konstruktor, načtení, přestavba, odebrání, ukončení, zmrazení), `ConverterWorkspace.Batch.cs` (stavy, detail,
  vyloučení nedostupných zdrojů, okamžité uložení dávky), `ConverterWorkspace.Urls.cs` (stažené soubory na cestě do
  seznamu), `ConverterWorkspace.Rename.cs`; `ImageConverterServices.SharedWriter`; engine
  `ImageSourceItem.LastWriteUtc` (aditivně).

### 5.2 Rozpracováno a zbývá

- E7 a E8 (E7 až po review E6).
- RH-045, RH-025, RH-042, RH-070, RH-073 a RH-074 jsou implementované a ověřené testy; uzavření požadavků v auditu
  proběhne v E8. Uživatelská příručka a SETTINGS_PROFILES_BACKUP jsou pro E6 doplněné, PRISM_AUDIT a ROADMAP se
  aktualizují v E8.

### 5.3 Testy (E1, nově naměřeno)

- `RadimHub.ImageBatch.Tests --ice-preview` 4/4: shoda pixelů, velikosti a varování náhledu s výstupem dávky pro
  JPEG, WebP, bezztrátový WebP, AVIF, PNG, GIF, TIFF a BMP; vstup kroku a vypnutý krok; cílová velikost přesně
  a odhadem; zmenšené zobrazení; EXIF orientace; chybějící, poškozený a neznámý vstup; zrušení; 8 souběžných náhledů.
- `RadimHub.Tests --prism-ice` 5/5 včetně snímků Light/Dark, vedle sebe, posuvník, koncept a nejmenší okno.
- Regrese dotčeného rozložení a náhledu: `--prism-icc --ui` 14/14, `--prism-icd --ui` 28/28, `--image-redesign`
  18/18, `--image-workspace` 28/28, `--image-batch-layout` 1/1, `--preview-panel` 1/1.
- Upravené existující testy:
  - `--image-workspace` D1 „24 megapixel preview“: místo náhledu 640 × 420 ověřuje mez zobrazení enginu,
    poměr stran, označení zmenšení, vykreslení výsledku a odezvu UI (nejhorší prodleva < 1 s).
  - D1 „malformed inputs“ hledá `PrismCompareView` místo odstraněného `ConverterPreview`.
  - `--image-redesign` D3 Geometry: počet záložek panelu 5 místo 4. Test byl zastaralý od IC-D (záložka Grafika),
    sada se v IC-D nespouštěla; nesouvisí s E1, oprava umožnila ověřit, že se panel vejde i po změně rozložení.
- Vizuální kontrola snímků `artifacts/ice/shots/e1` (Light, Dark, nejmenší okno): bez překryvů a ořezů, lišta
  náhledu v nejmenším okně na dvou řádcích.
- Při ladění se jednou omylem spustila výchozí sada `RadimHub.Tests` (`--no-build` po neúspěšném buildu): 36
  úspěšných, 3 známá nesouvisející selhání C3; vytvořila ignorovaný report `TestResults` v kořeni repozitáře.

### 5.3a Testy (E2, nově naměřeno)

- `RadimHub.ImageBatch.Tests --ice-crop` 3/3: 2 520 oblastí (rozměry 1 × 1 až 16 384 × 16 384, liché a velmi malé)
  v okrajích i obdélníku, v px i % se zpět vyříznou přesně (nejvýše 3 desetinná místa, do 10 000 px nejvýše 2);
  poměrový ořez, oblasti mimo vstup a neplatné kroky; skutečná konverze s uloženým ořezem vyřízne pixelově shodnou
  oblast vstupu kroku (po zmenšení na 61 %, lichý rozměr).
- `RadimHub.Tests --prism-ice` 10/10 (E1 5 + E2 5): vstup kroku, nový výřez, posun, roh, hrana za okraj, předvolba
  a zámek poměru, převod jednotek, numerický editor oběma směry, Vrátit, Hotovo; zoom 4× a klávesnice; menší obrázek
  s absolutními pixely; Zrušit a Použít (výsledek má rozměr výřezu); zmenšené zobrazení 1000 × 500 přes bitmapu
  100 × 50, vstup 3 × 5, limit zoomu, zámek poměru na rohu a hraně, jen pro čtení; dva kroky ořezu podle ID,
  přesná procenta po úpravě jiného pole, poměrový ořez, odebrání kroku; snímky Light/Dark, panel a nejmenší okno.
- Regrese (změna panelu, rozložení a transformace náhledu): `--prism-icc --ui` 14/14 (se snímky 15/15),
  `--prism-icd --ui` 28/28, `--image-redesign` 18/18, `--image-workspace` 28/28, `--preview-panel` 1/1.
- Vizuální kontrola `artifacts/ice/shots/e2` a `e2-icc`: editor v Light/Dark, panel s tlačítkem a upozorněním,
  nejmenší okno (panel během úpravy skrytý, editor použitelný); poměrový ořez bez tlačítka.
- Při ladění se podruhé omylem spustila výchozí sada `RadimHub.ImageBatch.Tests` po neúspěšném buildu (36/39, stejná
  3 známá selhání C3); spouštění testů je od té doby podmíněné úspěšným buildem.

### 5.3b Testy (E3, nově naměřeno)

- `RadimHub.ImageBatch.Tests --ice-naming` 5/5: syntaxe a validace šablon (neznámá proměnná, cesta, neplatné znaky,
  rezervovaná jména, prázdný název, délka, Unicode), pravidlo přejmenování, názvy dávky podle pořadí a stabilní
  pořadí při retry, kolize šablonou, rozměry (předpověď i odmítnutí u ořezu podle obsahu a cílové velikosti se
  zmenšením).
- `RadimHub.Tests --prism-ice` 14/14 (E1 5 + E2 5 + E3 4 bez snímků; se snímky 7 testů E3): plán přejmenování
  (předpona, pořadí, velikost písmen, duplicitní názvy, existující cíl, chybějící soubor, 6 odmítnutých pravidel, plán
  nic nezapíše), řetězec, výměna A↔B, cyklus tří souborů, změna jen velikosti písmen bez zbylých dočasných názvů,
  změna souboru po plánu, cíl vzniklý po plánu (nepřepsán), zamčený soubor ve výměně (návrat původních názvů),
  zamčený odkládaný soubor, zrušení; profil (výchozí šablona se neukládá, kulatá cesta, validace, zrcadlo panelu a
  `Effective`); dávka v Prismu (názvy podle zobrazeného řazení, datum dávky, retry zachová číslo); dialog (rozsah
  výběr/vše, živý plán, zastaralý plán odmítnut, odmítnuté potvrzení, výsledky, zamčené pravidlo, seznam a výběr
  sledují nové cesty).
- Regrese (panel nastavení, profil, spuštění dávky a retry, engine plánování): `--settings-imageconverter` 34/34
  (včetně kontroly klasifikace všech vlastností nastavení), `--image-batch-retry` 5/5, `--image-batch-ui` 25/25,
  `--prism-icc --ui` 14/14, `--prism-icd --ui` 28/28, `--image-workspace` 28/28, `--prism-conversion` 4/4,
  výchozí sada `RadimHub.ImageBatch.Tests` 36/39: 3 známá nesouvisející selhání prostředí (C1 symbolické odkazy bez
  oprávnění, chyba 1314, a C3 registrace DragDrop v testovacím vlákně); kód těchto testů ani dotčené cesty E3 nemění.
- Sestavení celého řešení (všichni konzumenti FileNaming a ImageProcessing včetně ImageDownloading a Synapse) bez chyb a
  upozornění. Testy ImageDownloading se nespouštěly: `ImageNamePlanner` ani jiný existující kód FileNaming se nezměnil,
  přibyly jen nové soubory.
- Vizuální kontrola `artifacts/ice/shots/e3`: šablona na záložce Výstup (Light, Dark, nejmenší okno), dialog
  přejmenování (Light, Dark, nejmenší velikost). Opraveno při kontrole: barvy rozbalovacích seznamů dialogu v tmavém
  motivu a šířky sloupců (všechny sloupce viditelné i v nejmenším dialogu).

### 5.3c Testy (E4, nově naměřeno)

- `RadimHub.ImageBatch.Tests --ice-dryrun` 2/2: náhled se shoduje s následnou dávkou (plánované cesty, číslování
  duplicit v dávce i existujícího souboru, předpokládané rozměry = skutečné), nic nezapíše ani nerezervuje
  (strom složek beze změny, 0 rezervací); politiky přeskočit, přepsat, dotázat se, výstup = zdroj; neznámé rozměry po
  ořezu podle obsahu, poznámka u cílové velikosti se zmenšením; neplatné nastavení a chybějící zdroj jako chyba plánu;
  šablona s rozměry; zrušení.
- `RadimHub.Tests --prism-ice` 16/16 (E4 2 bez snímků, se snímky 3): dialog plánu (řádky, výsledky, rozměry, souhrn,
  nic nezapsáno), dávka spuštěná z dialogu vytvoří přesně plánované soubory, soubor poškozený po importu selže už
  v plánu; politika Dotázat se, zrušení dialogu nic nespustí, plán ze změněného nastavení dávku nespustí, neplatná
  šablona se odmítne před prací, chybějící grafický podklad.
- Regrese (plánovač dávky, refaktor spuštění dávky, dotazování úloh): výchozí sada `RadimHub.ImageBatch.Tests` 36/39 se
  stejnými 3 známými selháními prostředí jako v E3, `--ice-naming` 5/5, `--image-batch-retry` 5/5,
  `--image-batch-ui` 25/25, `--prism-icd --ui` 28/28, `--image-workspace` 28/28, `--prism-conversion` 4/4; celé
  řešení bez chyb a upozornění.
- Vizuální kontrola `artifacts/ice/shots/e4` (Light, Dark, nejmenší dialog). Opraveno při kontrole: automatická šířka
  sloupce rozložení vytlačila tlačítka z nejmenšího dialogu, nezalamované popisky, zastaralý vodorovný posuvník
  seznamu (stejná pojistka doplněna do dialogu přejmenování), plánovaný výstup zobrazuje název (celá cesta v popisku).

### 5.3d Testy (E5, nově naměřeno)

- `RadimHub.Tests --prism-ice` 20/20 (E5 4 bez snímků, se snímky 5): rozbor adres (prázdné řádky, opakování, limit
  200), zobrazená adresa bez jména, hesla, dotazu a fragmentu, bezpečné názvy (dekódování, nepovolené znaky, bez
  názvu, tečky, délka); stažení přes testovací transport enginu: soubor podle názvu z adresy, přípona podle skutečného
  formátu, stránka HTML odmítnuta bez stahování odkazů, 404, http odmítnuto bez požadavku, stejný obsah z jiné adresy
  přidán jednou, soubory v nové podsložce `downloads\`, import do seznamu, původ adresy, žádná citlivá část v JSON
  souborech Prismu, zdroje beze změny; zrušení (sledovaná úloha, seznam beze změny), odmítnutí výstupu vedle staženého
  zdroje a do úložiště, dávka do jiné složky; předvolby (dotaz u neuložených změn a jeho odmítnutí, parametry
  ProductPhoto a EnergyLabel, výstup zachován, žádný profil nevznikne, zahození, čistý profil bez dotazu, uložení jako
  nový profil, upravená předvolba už není předvolbou).
- Regrese (pracovní plocha, příprava dávky, ovládání profilů, detail položky): `--image-workspace` 28/28,
  `--settings-imageconverter` 34/34, `--image-batch-ui` 25/25, `--prism-icd --ui` 28/28, `--prism-icc --ui` 14/14,
  `--image-batch-retry` 5/5, `--prism-conversion` 4/4; celé řešení bez chyb a upozornění. Testy ImageDownloading se
  nespouštěly: knihovna se nezměnila kromě `InternalsVisibleTo`.
- Vizuální kontrola `artifacts/ice/shots/e5` (dialog Light, Dark, nejmenší; použitá předvolba v pracovní ploše).
  Opraveno při kontrole: oříznutý stav profilu (název předvolby přesunut do popisku), dlouhá cesta úložiště v poznámce
  (přesunuta do popisku), stísněný seznam výsledků v nejmenším dialogu (sdílená výška zadání a výsledků).

### 5.3e Testy (E6, nově naměřeno 9. 12. 2026)

- `RadimHub.Tests --prism-ice --only IC-E6` 6/6 (5 bez snímků + snímky), nová sada `IceWorklistUiTests`:
  - Úložiště: formát a verze, kulatá cesta všech metadat, prázdný seznam bez dokumentu se nezapíše; druhý zapisovatel
    (revize) zablokuje první bez přepsání cizího dokumentu; novější verze se nečte ani nepřepíše; nečitelný dokument,
    neznámý člen a relativní cesta → přesná kopie `worklist.unreadable-*`, pak prázdný seznam.
  - Zavření záložky a restart: seznam, pořadí, výběr, řazení, technické údaje, historické výsledky se skutečnými
    výstupy; obnova nic nepřevede; mezi relacemi smazaný výstup („výstup chybí“), změněný zdroj („zdroj se změnil“),
    smazaný zdroj („Zdroj nebyl nalezen“, zůstane v seznamu, vynechán z dávky, dávka ostatních proběhne a nahradí
    historii); Zkontrolovat soubory po návratu souboru znovu načte zdroj a starý výsledek označí jako neaktuální.
  - Přerušená dávka: při spuštění se zdroje hned uloží jako přerušené, po dokončení skutečné výsledky; čistá funkce
    pro výsledky dávky při ukončení aplikace; simulovaný pád → „Přerušeno · výsledek neznámý“, nic se samo nespustí;
    nejistá publikace z dřívější relace blokuje dávku; po odebrání ji uživatel spustí, originál zůstane.
  - Stažené zdroje: původ adresy po zavření a otevření (bez citlivé části v JSON); úklid při otevření odstraní starý
    neodkazovaný soubor a prázdnou složku, ponechá odkazovaný, čerstvý (do 10 min), spojení (junction) i soubor za ním;
    odebrání stažené položky ho odstraní až po uložení seznamu, externí originály zůstanou; po nečitelném seznamu se
    v dané relaci nic nemaže.
  - Záloha (skutečný `BackupEngine` exportu): neobsahuje seznam, cesty zdrojů ani stažené soubory. Omezení
    frekvence: 40 změn řazení → 1–5 zápisů, zápis na pozadí.
- Regrese (změněné cesty pracovní plochy: konstruktor, načtení, přestavba seznamu, stavy, příprava a skládání dávky,
  ukončení, zmrazení, stahování, přejmenování; sdílená brána zápisu): `--prism-ice` 31/31 se snímky (E1–E6),
  `--image-workspace` 28/28, `--image-batch-ui` 25/25, `--image-batch-retry` 5/5, `--prism-icd --ui` 28/28,
  `--prism-icc --ui` 14/14, `--settings-imageconverter` 34/34 (nastavení, profily, přenos, centrální správa,
  zmrazení), `--prism-conversion` 4/4, `--settings-composition` 22/22 (skutečná brána obnovy, potvrzená, vrácená,
  zablokovaná a odložená obnova, `CheckForIllegalCrossThreadCalls`). Celé řešení i testy bez chyb a upozornění.
- Po regresích se změnily jen cesty obnovy (úklid vypnutý po nečitelném seznamu, text pod lištou po obnově); ověřeno
  opakovaným `--prism-ice --only IC-E6` 6/6.
- Nespouštěno: testy ImageDownloading (knihovna beze změny), `RadimHub.ImageBatch.Tests` (engine změněn jen aditivní
  vlastností `LastWriteUtc`, stávající cesty beze změny; sestavení všech konzumentů proběhlo), kompletní regresní sada
  (není finální vydání).
- Vizuální kontrola `artifacts/ice/shots/e6` (obnovený seznam Light a Dark se stavy Dříve, Zdroj nebyl nalezen,
  výstup chybí a Přerušeno; vybraná přerušená položka; detail): bez překryvů a ořezů, dlouhé stavy zkrácené
  výpustkou (celý text v popisku a detailu). Opraveno při kontrole: text pod lištou po obnově. Kontextová nabídka se
  snímkem okna nezachytí (samostatné okno), příkaz Zkontrolovat soubory ověřen asercí. Zjištěno, nesouvisí s E6:
  v úplném detailu se slévají řádky technických údajů („KiB8 bitů“), protože `Details` používá `\n` v TextBoxu.

- Release win-x64 (E6): framework-dependent ze zdrojů commitu `347f2ce` (po něm jen dokumentace), příkazem z IC-D
  (`dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/ice/build
  -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false
  -o artifacts/ice/publish`). Bez chyb a varování, lock soubory beze změny; 235 souborů, stejná sada jako předchozí
  `artifacts/current`; `ProductVersion` Shell i Prism `0.6.0+347f2ce…` (verze beze změny podle zadání). Zrcadleno do
  `artifacts/current` (SHA-256 všech souborů shodné), mezivýstupy publikace smazány. Sestavení se nespouštělo na
  skutečných uživatelských datech; na jiném počítači je pro ruční test potřeba nové sestavení stejným příkazem.

### 5.4 Známá omezení

- Obrázky nad 4 Mpx se pro zobrazení zmenšují; 1:1 u nich není pixelově přesné (náhled to uvádí).
- Vícestránkové zdroje: náhled ukazuje první stránku.
- Náhled 24 Mpx trvá jednotky sekund (běží na pozadí, UI zůstává plynulé).
- Editor ořezu: pod měřítkem 1:1 pokrývá bod obrazovky více pixelů obrazu, přesné pixely se zadají zoomem,
  klávesnicí nebo numericky. Poměrový ořez (kotva) se graficky needituje, jen zobrazí. Individuální ořez po
  položkách není v rozsahu.
- Šablony: `{Width}`/`{Height}` nejsou dostupné s ořezem podle obsahu a cílovou velikostí se zmenšováním (odmítnuto
  předem, bez pozdního dokončení názvu).
- Přejmenování: identita souboru se ověřuje délkou a časy (ne obsahem); v plánu se dlouhý důvod zkracuje (celý je
  v popisku řádku). Návrat přejmenování (Undo) není v rozsahu. Symbolické odkazy se nepřejmenovávají.
- Náhled plánu: velikost výsledného souboru a rozměry po ořezu podle obsahu určí až konverze; u vícestránkových zdrojů
  uvádí počet stránek, názvy jednotlivých stránek neplánuje. Náhled přečte a dekóduje hlavičky všech zdrojů (u velkých
  dávek trvá úměrně inspekci před dávkou).
- Import z URL: najednou nejvýše 200 adres; zobrazená adresa skrývá dotaz, ale citlivé části v samotné cestě adresy
  rozpoznat nelze. Opakované stažení téže adresy v jiném stažení vytvoří nový soubor (deduplikace enginu platí v rámci
  jednoho stažení). Předvolby jsou dostupné ze šipky profilu; s nedostupnou knihovnou profilů se nabídka nezobrazí.

- Pracovní seznam (E6): opakování jen chyb z dřívější relace (retry) ani CSV historických výsledků nejsou k dispozici;
  novou dávku spouští uživatel nad celým seznamem (rozsah dávky přinese E7). Přesunutý zdroj nelze přiřadit k nové
  cestě (odebrat a přidat znovu). Změna zdroje se pozná podle délky a času poslední změny, ne podle obsahu. Při
  vynuceném ukončení může chybět posledních ≤ 2 s změn seznamu (dávka se ukládá ihned). Úklid spravovaného úložiště
  ponechává soubory mladší 10 minut (do dalšího úklidu). Zápis seznamu po cizí změně je do konce relace zablokovaný
  (stejně jako `workspace.json`). Kontrola dostupnosti nedostupné síťové cesty trvá podle časového limitu systému
  (běží na pozadí, dávku lze spustit až po ní). Stažené soubory z relací před E6 (bez uloženého seznamu) první
  úklid odstraní, protože na ně nic neodkazuje.

### 5.5 Doporučený další krok

- Review E6. Po schválení E7 – vyhledávání, filtry, rozsah dávky a kontextové akce (RH-075, RH-076).
- Na jiném počítači stačí běžné sestavení; `artifacts/` Git nepřenáší. Pracovní seznam je místní provozní stav,
  mezi počítači se nepřenáší (ani zálohou).
