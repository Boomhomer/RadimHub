# IC-D – Prism Graphic Assets, Overlays & Target File Size

**Stav: uzavřeno 8. 12. 2026** po nezávislém review a opravách IC-D7 (kap. 6, 7; referenční commit `3315ceb`). Pracovní větev `feature/prism-modernization`, bez merge do `main` a bez změny verzí.

Etapa modernizace Prismu (Image Converter) navazující na uzavřené etapy IC-B ([PRISM_IC_B.md](PRISM_IC_B.md)) a IC-C
([PRISM_IC_C.md](PRISM_IC_C.md)). Referenční uzavírací commit IC-C je `a78500a`, poslední změna produkčního kódu IC-C
`6903367`. Audit: [PRISM_AUDIT.md](PRISM_AUDIT.md), roadmapa: [ROADMAP.md](ROADMAP.md).

## 1. Schválené zadání (8. 12. 2026)

Rozsah: **RH-026** (vodoznaky, loga, grafické štítky) s **interní knihovnou grafických podkladů** a její integrací
s profily, zálohou a obnovou, univerzální operace **Vložit grafiku**; **RH-024** (komprese na cílovou velikost) s nižší
prioritou. Závazná rozhodnutí Q1–Q10 z [PRISM_IC_B.md](PRISM_IC_B.md#11-schválená-rozhodnutí-q1q10), zejména **Q6**
(interní knihovna místo cesty k souboru) a **Q8** (nejlepší výsledek s varováním, nebo nepublikovat podle profilu).

### 1.1 Principy

- Využít ImageProcessing, ImageEditPipeline, PrismConversionService, Profiles, Backup, Restore, Storage, TaskService a
  společné UI komponenty. Žádný paralelní systém profilů, záloh, publikace ani správy úloh.
- Zachovat ochranu originálů, atomickou publikaci, rezervace výstupů, kolizní politiky, neinteraktivní zpracování,
  neměnný snapshot dávky, validaci vstupů, bezpečnostní limity a kompatibilitu Synapse. Engine nezávisí na UI Prismu;
  správa knihovny nezávisí na otevřené obrazovce Prismu.

### 1.2 Knihovna grafických podkladů (D1)

- Jedna společná knihovna pro loga, vodoznaky, štítky, piktogramy a další překryvy; kategorie je jen organizační údaj.
- Import jednoho i více souborů; formáty podle skutečných bezpečných dekodérů ImageProcessing, primárně PNG s alfou;
  žádný nový dekodér; SVG a animace nejsou povinné. Kontrola skutečného formátu (ne přípony), rozměrů, velikosti,
  limitů a bezpečné dekódování.
- Uložení do spravovaného úložiště RadimNexusu podle pravidel Storage (bezpečné cesty, atomické zápisy); profil ani
  operace nezávisí na externí cestě; originál uživatele se nemění, nepřesouvá ani nemaže; jedna kopie dat pro všechny
  profily a kroky.
- Metadata: interní ID (ne z názvu souboru), uživatelský název, kategorie, původní název, skutečný formát, rozměry,
  velikost, průhlednost, datum importu, otisk obsahu. Předdefinované kategorie (Logo, Vodoznak, Štítek, Ostatní),
  vlastní kategorie, pokud nejsou nepřiměřeně složité. Přejmenování nepoškodí odkazy.
- Identický obsah (SHA-256) rozpoznat, nabídnout opětovné použití, nevytvářet redundantní kopii. Perceptuální
  podobnost patří do IC-F.
- Správa: procházení, import, náhled (šachovnice pro průhlednost; ne výsledkový náhled IC-E), přejmenování, kategorie,
  hledání, filtr, technické informace, odstranění nepoužívaného, informace o použití.
- Před odstraněním kontrola referencí (uložené profily, výchozí profil, pracovní konfigurace, rozpracované změny,
  opakované kroky, probíhající dávky); používaný podklad zablokovat s důvodem; žádné tiše nefunkční profily ani
  automatické vyřazení kroků.
- Neměnnost obrazového obsahu pod ID (mění se jen metadata); jiná grafika = nový import.
- Integrita: poškozené, chybějící a nečitelné podklady rozpoznat; aktivní krok s nedostupným podkladem = srozumitelná
  chyba, žádná neúplná konverze ani výsledek bez grafiky vydaný za úspěch; kontrola před dávkou i během ní.

### 1.3 Profily, záloha a přenos (D2)

- Krok odkazuje na podklad stabilním interním ID, nikdy absolutní cestou; jeden podklad ve více profilech, krocích a
  dávkách; každý krok má vlastní parametry.
- Export profilu přenositelný na jiný počítač: nastavení, potřebná data a metadata, kontrola integrity, jednoznačné
  propojení; každý podklad jednou; ne celá knihovna; posoudit rozšíření formátu a limity; staré exporty zůstávají
  importovatelné.
- Import: validace profilu i podkladů a otisků, opětovné využití identického obsahu, přemapování referencí; kolize ID
  s jiným obsahem nikdy nepřepíše existující podklad (nová identita + přemapování); konflikt názvu bez změny odkazů;
  konzistence i při přerušení; žádný aktivní profil s neimportovanými podklady.
- Knihovna součástí globální zálohy (metadata, data, otisky, identita, reference); respektovat výběr komponent;
  obnova nesmí vytvořit nefunkční reference; žádný paralelní mechanismus.
- Obnova ve schválených režimech: čistý počítač, nahrazení, sloučení, shodné ID+obsah, shodný obsah/jiné ID, stejné
  ID/jiný obsah, konflikt názvu, přemapování referencí, chybějící a poškozený podklad, přerušení; nepoškodit místní
  profily mimo obnovu; zachovat plánování, validaci, konflikty, ochranné kopie, bezpečný zápis a zamykání.
- Kompatibilita: starší zálohy obnovitelné; profily bez grafiky beze změny chování; migrace jen z technického důvodu;
  starší sestavení neznámou grafickou operaci nesmí tiše ignorovat.

### 1.4 Operace Vložit grafiku (D3)

- Jeden univerzální krok pipeline pro všechny kategorie (ID instance, parametry, opakování, pořadí, zapnutí, validace,
  profil). Výběr podkladu z knihovny (název, náhled, kategorie, rozměry, přechod do správy); žádný přímý odkaz na
  externí soubor.
- Umístění: společný model 9 kotev a ovládací prvek 3 × 3 z IC-C; souřadnice vůči aktuálnímu vstupu operace.
- Velikost: původní; pevná šířka/výška v px; relativní (% šířky, výšky, kratší, delší strany obrázku); % původních
  rozměrů podkladu. Jednoznačně určit, který rozměr grafiky se počítá; zachování poměru výchozí, žádná implicitní
  deformace; různá rozlišení a orientace v jedné dávce.
- Odsazení vodorovné a svislé v px a %; reference % = příslušný rozměr nebo kratší strana (stejné odsazení bez ohledu
  na orientaci); u středu posun od středu; konzistentní dokumentovaný směr.
- Krytí 0–100 % (výchozí 100) násobí alfu podkladu; průhledné části zůstanou průhledné; korektní alfa kompozice
  (neprůhledný/poloprůhledný podklad, PNG s alfou, průhledný obrázek, nulové krytí, více operací).
- Převzorkování existujícím modelem filtrů (výchozí Lanczos); bez zbytečného převzorkování.
- Grafika mimo obrázek: výchozí odmítnutí, volitelně výslovné oříznutí; žádná neohlášená změna velikosti, kotvy ani
  plátna.
- Referenční scénář Black Friday (vlevo dole, šířka 30 % kratší strany, odsazení 3 % kratší strany, poměr zachován,
  krytí 100 %, uložení do profilu) na čtverci, výšce, šířce a různých rozlišeních; bez zakódované funkce.
- Více grafických operací; pořadí = pořadí kompozice; vložení kdekoli v pipeline.
- Engine dostane obrazová data jednoznačným bezpečným kontraktem, bez závislosti na knihovně, UI a cestách Prismu;
  PrismConversionService vyřeší reference před zpracováním; stabilní snapshot parametrů, identity a obsahu; žádné
  opakované dekódování stejného podkladu pro každý obrázek; paralelismus, vlastnictví objektů, thread safety,
  paměť, uvolňování a rušení; žádný sdílený mutovatelný obrazový objekt.
- Mimo IC-D: text, fonty, šablony s proměnnými, AI pozadí, vektorový editor, editor kompozic, animace, rotace,
  režimy prolnutí, efekty a stíny (budoucí návrhy).

### 1.5 Komprese na cílovou velikost (D4, RH-024)

- Maximální velikost (ne povinnost ji vyplnit), jednotky kB a MB s definovaným převodem, model v bajtech; běžná
  kvalita zůstává; část pevného závěru pipeline, ne řaditelný krok.
- Parametry: limit, minimální kvalita, volitelně maximální/počáteční kvalita, záložní zmenšení (výchozí vypnuto),
  chování při nesplnění; vše v profilu.
- Jen kodeky, kde to dává smysl (kandidáti JPEG, ztrátový WebP, AVIF); u bezztrátových nevytvářet falešný dojem;
  bez přechodu na ztrátový režim a bez změny formátu; dokumentovat podporu.
- Algoritmus: skutečná velikost zakódovaných dat, minimální kvalita, preference vyšší vyhovující kvality, pevný počet
  pokusů, determinismus, rušení, limity; nepředpokládat monotónnost ani optimalitu binárního hledání.
- Obrazové operace jen jednou; pokusy vždy z neznehodnoceného stavu, žádná řetězená rekomprese.
- Záložní zmenšení: výchozí vypnuto, poměr zachován, nikdy nezvětšuje, limity, omezené pokusy, minimální rozměr
  nebo měřítko; nad hotovým výsledkem včetně grafiky; skutečné rozměry evidovat.
- Nesplnitelný limit: A) uložit nejlepší s varováním (výchozí), B) neuložit a položku označit za neúspěšnou; u A
  nevydávat za splněné; u B nic nepublikovat; definovat výběr nejlepšího výsledku.
- Diagnostika ve výsledkovém modelu dávky (limit, velikost, kvalita, rozměry, pokusy, zmenšení, splnění, varování);
  CSV rozšířit, je-li třeba, a změnu dokumentovat; žádná samostatná historie.
- Publikovat jen finální výsledek; ochrana originálů, rezervace, kolize, atomická publikace, validace, úklid
  dočasných souborů, neurčitá publikace; žádný částečný soubor při chybě či zrušení.

### 1.6 Uživatelské rozhraní, Synapse, kvalifikace a organizace

- Správa knihovny jako samostatná pracovní část nebo panel uvnitř Prismu (přehled s náhledy, hledání, kategorie,
  import, informace, bezpečné odstranění, použití; použitelná i pro větší počet podkladů).
- Editor kroku „+ Vložit grafiku“ v editoru pipeline IC-C (podklad, náhled, režim a hodnota velikosti, reference,
  kotva 3 × 3, odsazení, jednotky, krytí, doplňující volby); zachovat Použít a Zrušit.
- RH-024 v sekci Formát; jasně oddělit běžnou kvalitu a maximální velikost; jen relevantní parametry; validace při
  nepodporovaném formátu, nikdy tiché ignorování.
- Stávající desktopový design RadimNexusu, společné prvky, tokeny, světlý i tmavý motiv; bez nového design systému a
  bez redesignu (ADX následuje po Prismu). Náhled jen samotného podkladu a souhrn parametrů; výsledkový náhled je IC-E.
- Synapse: implementace ve společném ImageProcessing, zpřístupnění jen v Prismu; Synapse nemění rozhraní, profily ani
  výchozí chování a nepřebírá nové volby.
- Kvalifikace podle kap. 10 zadání (knihovna, profily a zálohy, grafické operace s pixelovými testy, cílová
  komprese, výkon, regrese); rozsah podle AGENTS.md; kompletní kvalifikace Prismu až v IC-F.
- Dokumentace: tento dokument, PRISM_AUDIT, ROADMAP, IMAGE_PROCESSING_ARCHITECTURE, IMAGE_CONVERTER_USER_GUIDE,
  SETTINGS_PROFILES_BACKUP; přesný stav RH-026 a RH-024.
- Schváleno: celá etapa, dokumentace, průběžné commity a push na `feature/prism-modernization`, aktualizace
  `artifacts/current` po dokončení. Stav předání po každém bloku. Zastavit při zásadním architektonickém konfliktu,
  riziku pro data nebo překročení rozsahu. Neměnit verze, bez merge do `main`, bez force push. Ověřování jen na
  izolovaných datech. Mimo rozsah: IC-E, IC-F, RH-041, ADX, InfoCenter, System Tray, Scribe, nové moduly; K-03 až K-07
  v IC-E; žádné placeholdery. Po dokončení výstupní report (kap. 14 zadání) a zastavení kvůli review.

### 1.1 Schválené zadání IC-D7 – nálezy nezávislého review (8. 12. 2026)

Review přijímá architekturu knihovny, operace Overlay a cílové komprese; před uzavřením IC-D prověřit (referenční
commit `0726bf3`):

- **P2-01 Integrita podkladů při obnově a deduplikaci:** `PrismAssetMerge.Plan`, `ImageConverterAssetsTarget`,
  `ReadContent`, `WriteBlob`, `ImportAsync`. Manifest se správným otiskem, ale blob chybí, je poškozený, má jinou
  velikost, není čitelný nebo neodpovídá SHA-256, a záloha nese zdravou kopii – režimy Merge i Replace; totéž při
  opakovaném importu, importu balíčku, exportu profilu a globální záloze; změna stavu blobu mezi náhledem a provedením
  obnovy. Rozlišit identitu obsahu od fyzické dostupnosti a integrity; opravit bez změny identity, kde je to bezpečné,
  jinak odmítnout se srozumitelným vysvětlením. Zachovat atomické zápisy, ochranu referencí, zámky, revize, rollback
  a ochranu uživatelských dat. Regresní testy potvrzených chyb.
- **P2-02 Souhrnný limit dekódovaných podkladů:** paměť `ImageAsset`, `WithAssets`, `ResolveAssetsAsync`, souběžné
  dávky, retry a životní cyklus snapshotů. Přiměřený souhrnný limit podle existujících limitů enginu a Admission,
  kontrola před dekódováním, stejný podklad ve více krocích počítat a dekódovat jednou, bez neomezené globální cache;
  ověřit více velkých podkladů, opakované použití, souběh, zrušení, chyby, retry a programové použití; zdokumentovat.
- **P3-01 Nemonotónnost cílové komprese:** prověřit skutečné chování JPEG, WebP a AVIF; omezené doplňkové vzorkování
  jen s prokazatelným přínosem, jinak ponechat a přesně zdokumentovat omezení; zachovat limit pokusů, rychlost,
  minimální kvalitu, rozměry, determinismus, zrušení a politiky; odstranit tvrzení, že hledání nezávisí na monotónnosti.
- **P3-02 Překročení limitu jednotlivého pokusu:** pokus nad globálním limitem výstupu nemá ukončit hledání, lze-li
  bezpečně zkusit nižší kvalitu; rozlišit velikostní limit, chyby kodeku, I/O, zrušení a ostatní omezení; nikdy
  nepovolit překročení globálních limitů, nepublikovat dočasné výstupy; test se sníženým limitem a oběma politikami.
- **P3-03 Náhledy WebP a AVIF** v knihovně přes existující ImageProcessing a `ImageAsset`, s průhledností,
  šachovnicí, paměťovými limity, uvolňováním prostředků a oběma motivy; ne výsledkový náhled IC-E.
- **Doplňková kontrola:** kompatibilita záloh payload v3 se staršími, odmítnutí neplatných referencí, velikostní
  limity záloh, žádná tiše nefunkční obnova; import obyčejného profilu s grafickou operací bez podkladů nesmí vytvořit
  profil s neexistujícími referencemi bez validace nebo upozornění.
- **Dokumentace a úklid:** opravit úvodní stav tohoto dokumentu, zaznamenat výsledky review. Schválené odstranění
  `tests/RadimHub.ImageDownloading.Tests/--checks-only/` (jen omylem vytvořená testovací data), `artifacts/icd/build`
  a `artifacts/icd/publish` po ověření obsahu; zachovat logy, snímky, referenční data a důkazy; `artifacts/current`
  při úklidu neměnit.
- Testy podle AGENTS.md; při změně produkčního kódu aktualizovat Release win-x64 v `artifacts/current`. Commit a push
  na `feature/prism-modernization` schváleny; bez merge do `main`, bez změny verzí, bez IC-E, bez synchronizace
  s `main`. Po dokončení předložit výsledky a zastavit se.

## 2. Výchozí analýza (D0)

### 2.1 Engine a pipeline

- `ImageEditPipeline` (IC-B/IC-C) má uzavřenou hierarchii `ImageEditOperation` s typy `WhiteBorderTrim, Resize, Crop,
  AutoCrop, Canvas, Border` (výčet se rozšiřuje jen na konci), validaci i vypnutých kroků (`Problems`), predikci
  rozměrů a `Apply` nad jedním `MagickImage`. Limit 16 kroků.
- `ImageProcessor.ConvertCore`: preflight kontejneru → čtení s kontrolou varování → `AutoOrient` → `NormalizeColors`
  (sRGB) → pipeline → metadata → `ConfigureEncoding` → jeden zápis do `LimitedOutput` (max. 128 MiB). Kvalita je
  jediné číslo v `ImageConversionOptions`; žádná iterace kódování.
- Dekódování vstupu je čisté a znovupoužitelné (preflight, policy jen rastrových formátů JPEG, PNG, WebP, AVIF, TIFF,
  BMP, GIF; animace a > 8 bitů odmítnuty). Pro podklady proto **není potřeba nový dekodér**.
- `ImageBatchSettings` je neměnný snapshot dávky; `ImageConversionOptions`, `ImageResizeOptions` a
  `WhiteBorderTrimOptions` podle IC-C (kap. 3.1) **nedostávají nové vlastnosti** (kontrakt záloh Synapse a jeho allowlist).
- Výsledek položky: `ConvertedImage(Format, Width, Height, BytesWritten, Elapsed, Warnings)`; CSV export
  (`ImageBatchCsvExporter`) má pevný seznam sloupců.

### 2.2 Prism, profily, záloha a obnova

- Profil Prismu: rodina `ImageConverter/conversion`, payload v2 (`ConverterProfile`: `ConverterConversion`,
  `ConverterOperation[]`, `ConverterOutput`), striktní JSON (`UnmappedMemberHandling.Disallow`). IC-C rozšířil v2
  kompatibilně: nová pole se zapisují jen při použití, starší sestavení je odmítne.
- Knihovna profilů: `ProfileStore<T>` nad `DocumentFile` (otisk bajtů, zámek zapisovatele, temp + flush + move),
  sdílená brána zápisu `ImageConverterServices` (reentrantní, napojená na `RestoreGate`). Export jednoho profilu =
  obálka `radimhub-profile` v1 s jedním záznamem (striktní, bez možnosti přidat pole).
- Globální záloha: jeden JSON `radimhub-backup` v1 s SHA-256 těla; komponenta Prismu `ImageConverter` payload v2
  (pracovní koncept + rozložení + knihovna profilů), čte i v1. Limity: dokument 64 MiB, payload komponenty 32 MiB.
- Obnova: koordinátor s žurnálem; každý cíl (`IRestoreTarget`) plánuje kandidáta jako bajty, ověřuje revizi při
  aplikaci, vytváří ověřenou kopii originálu a umí návrat. Prism má dva cíle (`imageconverter.workspace`,
  `imageconverter.profiles`) nad `DocumentRestoreTarget`. Žurnál drží jen revize (otisky), ne kandidáty.
- `PrismConversionService` (IC-B B2) převádí profil na `ImageBatchSettings` a spouští dávku přes
  `ImageBatchTaskService` bez UI. Dávka používá snapshot nastavení (`Committed`).

### 2.3 Závěry pro návrh

1. Binární podklady se nesmějí ukládat do JSON profilu ani do dokumentu knihovny profilů; patří do samostatného
   spravovaného úložiště s vlastním manifestem.
2. Záloha i export musejí nést data podkladů; stávající formát záloh je JSON s limitem 32 MiB na komponentu, proto je
   nutný **limit velikosti knihovny** (kap. 3.2).
3. Restore cíle jsou dokumentové; knihovna potřebuje vlastní cíl, jehož revize je otisk manifestu a jehož kandidát
   nese manifest a chybějící data. Obsahově adresovaná neměnná data (název souboru = SHA-256) dělají zápis dat
   idempotentním a návrat stačí provést nad manifestem.
4. Cílová komprese patří do pevného závěru `ConvertCore` (po metadatech a nastavení kódování), ne mezi řaditelné kroky.

## 3. Architektonická rozhodnutí

### 3.1 Engine – podklad a operace Vložit grafiku

- **`ImageAsset`** (ImageProcessing, veřejný, neměnný): vzniká jen přes `ImageAsset.LoadAsync(bytes, limits)` (výsledek `ImageAssetResult` s chybou enginu), který použije
  stejný preflight, dekódování, kontrolu varování, orientaci a převod do sRGB jako konverze. Drží otisk SHA-256
  zakódovaných bajtů, skutečný formát, rozměry, příznak skutečné průhlednosti a dekódované pixely sRGB RGBA 8 bit
  v neměnném poli. Každá položka dávky si z nich vytvoří vlastní `MagickImage` (kopie pixelů) – žádný sdílený
  mutovatelný nativní objekt mezi pracovníky, žádné opakované dekódování souboru.
- **`OverlayOperation`** (typ `Overlay`, připojen na konec výčtu): `AssetId`, režim velikosti, hodnoty, reference,
  kotva (`CropAnchor`, 9 hodnot), odsazení X/Y s jednotkou a referencí, krytí, filtr (`ResampleFilter`, výchozí
  Lanczos), chování přesahu (`Reject` výchozí / `Clip`).
- Pipeline nese vyřešené podklady (`ImageEditPipeline.WithAssets`); rovnost pipeline dál porovnává jen kroky.
  Zapnutý krok bez podkladu je chyba konfigurace (`InvalidOptions`), konverze se nespustí.
  Kontrolu podkladů dělá jen validace před konverzí a před dávkou (`Validation.Pipeline(..., conversion: true)`);
  `Problems()`, `ValidateOptions` a `PredictSize` podklady nepotřebují, aby editor profilu a odhad rozměrů fungovaly
  i bez vyřešené knihovny. Odhad rozměrů krok Vložit grafiku propouští beze změny (plátno se nemění).
- Limity podkladu (`ImageAssetLimits`, volající je smí jen zpřísnit): soubor ≤ 4 MiB, strana ≤ 4096 px, ≤ 16 Mpx;
  vícestránkový soubor a animace se odmítají.
- Pevné volby (`ImageConversionOptions`, Synapse) operaci neznají; vzniká jen v pipeline.

**Velikost grafiky** (zaokrouhlení vždy `AwayFromZero`, minimum 1 px, poměr stran podkladu vždy zachován):

| Režim | Parametry | Výpočet |
| --- | --- | --- |
| Původní | – | rozměry podkladu |
| Pixely | šířka a/nebo výška | jen šířka → výška z poměru; jen výška → šířka z poměru; obě → největší velikost uvnitř boxu |
| Procenta obrázku | `Percent`, reference (šířka / výška / kratší / delší strana obrázku), měřený rozměr grafiky (šířka nebo výška) | měřený rozměr = `Percent` % reference, druhý z poměru |
| Procenta podkladu | `Percent` | obě strany = `Percent` % původních |

Deformace grafiky neexistuje. Filtr se uplatní jen při skutečné změně velikosti.

**Odsazení:** hodnota v px, nebo v % – vodorovná z šířky (svislá z výšky) obrázku, nebo obě z kratší strany.
Kladné odsazení u kotvy vlevo/nahoře posouvá dovnitř doprava/dolů, u kotvy vpravo/dole dovnitř doleva/nahoru,
u středu (osa) doprava/dolů od vypočteného středu. Záporné hodnoty posouvají opačně. Střed = `(W − w) / 2` celočíselně
(stejně jako `ImageGeometry.Offset`).

**Přesah:** výchozí odmítnutí, pokud by jakákoli část grafiky ležela mimo obraz (chyba položky s vysvětlením);
`Clip` výslovně ořízne přesahující část. Obraz ani plátno se nikdy nemění.

**Kompozice:** grafika s alfou vynásobenou krytím (`opacity / 100`) se skládá operátorem *Over* (standardní alfa
kompozice). Průhledná místa grafiky zůstávají průhledná; nulové krytí nic nezmění; obrázek s vlastní průhledností
dostane výslednou alfu podle *Over*.

### 3.2 Knihovna podkladů

- Umístění: `<data Prismu>\assets\library.json` (manifest, `DocumentFile`) a `<data Prismu>\assets\blobs\<sha256>.bin`
  (neměnná data, název = otisk obsahu). Cesty se odvozují jen z otisku; původní cesta uživatele se nikde neukládá.
- Manifest (striktní JSON, formát `radimnexus-prism-assets` v1): ID (GUID), název (unikátní bez ohledu na velikost
  písmen), kategorie, původní název souboru (jen název, bez cesty), formát, šířka, výška, velikost v bajtech,
  průhlednost, čas importu (UTC), SHA-256.
- Import: přečíst soubor (jen čtení, sdílený zámek), limit velikosti, `ImageAsset.Load` (skutečný formát, rozměry,
  dekódování), otisk. Shodný otisk → existující podklad (bez kopie). Jinak zápis dat (temp + flush + move bez přepsání,
  ověření otisku) a poté atomický zápis manifestu. Vše pod sdílenou bránou zápisu Prismu (blokovaná obnovou) a zámkem
  manifestu.
- Limity: soubor podkladu ≤ 4 MiB, rozměry ≤ 4096 × 4096 px a ≤ 16 Mpx, knihovna ≤ 200 podkladů a ≤ 16 MiB dat. Limit
  knihovny zajišťuje, že celá knihovna v Base64 (≈ 21,4 MiB) i s profily projde limitem payloadu zálohy (32 MiB).
- Kategorie: předdefinované Logo, Vodoznak, Štítek, Ostatní a vlastní text (1–40 znaků).
- Odstranění: kontrola referencí v knihovně profilů (všechny profily, tedy i výchozí a naposledy použitý), v uloženém
  pracovním nastavení, v živém konceptu otevřeného Prismu (poskytovatel registrovaný modulem) a v probíhajících dávkách
  (registr `PrismConversionService`). Používaný podklad se neodstraní; uživatel vidí, kde je použit.
- Integrita: data se při každém použití ověří proti otisku a dekódují; chybějící nebo poškozený podklad je hlášen
  u podkladu i u kroku a blokuje spuštění dávky. Osiřelá data (např. po pádu mezi zápisem dat a manifestu) se smažou
  při příštím zápisu do knihovny pod zámkem.
- Identita a fyzická kopie (IC-D7, review P2-01): identitou obsahu je otisk v manifestu; zda je kopie
  `blobs\<sha256>.bin` dostupná a neporušená (existuje, není odkaz, má evidovanou velikost a otisk), ověřuje zvlášť
  `PrismAssetLibrary.IsIntact`. `WriteBlob` neporušenou kopii ponechá, chybějící, poškozenou nebo nečitelnou nahradí
  atomicky ověřeným obsahem téhož otisku (identita se nemění); nelze-li soubor nahradit, selže s vysvětlením.
  Opakovaný import stejného obsahu i import balíčku profilu tak poškozenou kopii opraví bez změny ID a manifestu.
- Souhrn dekódovaných podkladů jedné konverze ≤ 32 Mpx (IC-D7, review P2-02, kap. 6.2).

### 3.3 Profil, snapshot dávky a kontrola referencí

- Nový typ kroku profilu `overlay` s parametry `ConverterOverlay` (včetně `assetId`). Payload zůstává **v2**
  (kompatibilní rozšíření jako v IC-C); profily bez grafiky jsou bajtově beze změny; starší sestavení neznámý typ ani
  pole nepřečte a profil odmítne (žádné tiché vynechání kroku).
- `PrismConversionService` před startem vyřeší všechny zapnuté grafické kroky: načte data z knihovny, ověří otisk a
  dekóduje je jednou (`ImageAsset`). Dávka dostane pipeline s vyřešenými podklady – snapshot nezávislý na pozdějších
  změnách knihovny i profilu. Chybějící/poškozený podklad = odmítnutí startu s důvodem. ID podkladů probíhající dávky
  jsou registrována do jejího dokončení.

### 3.4 Export a import profilu s podklady

- Profil bez grafiky se exportuje beze změny ve formátu `radimhub-profile` v1 (bajtově jako dosud).
- Profil s grafikou se exportuje jako **balíček** `radimnexus-prism-profile-package` v1: JSON s původním exportem
  profilu a seznamem použitých podkladů (metadata + data v Base64 + SHA-256), každý podklad jednou. Velikost je
  omezena limity knihovny.
- Import čte oba formáty. U balíčku ověří otisky a podklady stejně jako import do knihovny, pak je sloučí: shodný
  obsah → místní podklad (přemapování ID), nové ID → nový podklad, stejné ID s jiným obsahem → nové ID a přemapování,
  obsazený název → jednoznačný název s pořadovým číslem. Nejdřív se zapíše knihovna podkladů, profil až po jejím
  úspěchu; když import profilu selže, nově přidané a nepoužité podklady se odeberou. Profil tedy nikdy neodkazuje na
  neimportovaný podklad. Totéž platí pro centrální správu profilů (dekorátor `IProfileLibrary` Prismu).

### 3.5 Záloha a obnova

- Payload komponenty `ImageConverter` **v3** přidá `assets` (celá knihovna: metadata + data v Base64 + otisk). v1 a v2
  se dál obnovují (bez podkladů; knihovna zůstane beze změny). Starší sestavení payload v3 nepřečte a obnovu Prismu
  z něj odmítne už při přípravě (stejný mechanismus jako u v2).
- Třetí cíl obnovy `imageconverter.assets`: revize = otisk manifestu; kandidát = manifest + data všech podkladů, které
  výsledná knihovna přebírá ze zálohy (IC-D7: i těch, které místní manifest už eviduje); aplikace nejdřív zapíše data
  (neporušená místní kopie zůstane, chybějící nebo poškozená se nahradí – i když se poškodila až po náhledu), ověří
  každou takovou kopii a teprve pak zapíše manifest; jinak obnova selže a vrátí se. Náhled u podkladu s poškozenou
  kopií uvádí, že data budou obnovena ze zálohy. Návrat obnoví manifest z ověřené kopie (přidaná data zůstanou jako
  osiřelá a uklidí se; opravená kopie zůstává opravená).
- Sloučení (deterministicky, stejný výpočet sdílí cíle podkladů, profilů i pracovního nastavení): stejné ID a obsah →
  beze změny; stejný obsah pod jiným ID → místní podklad a přemapování odkazů; stejné ID s jiným obsahem → nové
  deterministické ID a přemapování; konflikt názvu → jednoznačný název; místní podklady se nikdy nemažou.
- Nahrazení: knihovna = podklady zálohy (spolu s profily a konceptem zálohy). Záloha bez podkladů (v1/v2) knihovnu
  nemění.
- Validace kandidáta profilů odmítne odkaz na podklad, který výsledná knihovna neobsahuje (žádné nefunkční reference).
- Import obyčejného exportu profilu (bez přenášených podkladů) s krokem `overlay` odmítne odkaz na podklad, který
  místní knihovna nemá, s vysvětlením (IC-D7); s podklady v knihovně se profil importuje.

### 3.6 Komprese na cílovou velikost

- **`ImageTargetSize`** (ImageProcessing): `MaxBytes`, `MinQuality`, `MaxQuality`, `AllowDownscale` (výchozí ne),
  `MinScalePercent`, `Policy` (`SaveBestWithWarning` výchozí / `Fail`). Patří do `ImageBatchSettings.TargetSize` a do
  přetížení `ConvertAsync`; `ImageConversionOptions` se nemění (Synapse).
- Podpora: JPEG, WebP ztrátový, AVIF. PNG, TIFF, BMP, GIF a bezztrátový WebP → validační chyba (nikdy tiché ignorování).
- Jednotky UI jsou desítkové: 1 kB = 1 000 B, 1 MB = 1 000 000 B; model drží bajty. Limit 1 000 B až limit výstupu
  enginu (128 MiB); kvalita 1–100, počáteční kvalita (`MaxQuality`, jinak kvalita konverze) ≥ minimální; měřítko 1–100 %.
- Algoritmus (D4, `ImageProcessor.EncodeToTarget`): úpravy, metadata a nastavení kódování proběhnou jednou; každý pokus
  kóduje vlastní klon hotového nezakódovaného obrazu do paměti (bez zápisu na disk, s limitem výstupu a rušením).
  1. Počáteční kvalita; vejde-li se, konec (výsledek je bajtově shodný s běžnou konverzí).
  2. Jinak minimální kvalita; nevejde-li se ani ta, plné rozlišení nevyhovuje.
  3. Jinak půlení intervalu mezi nimi. Uložený výsledek je vždy skutečně naměřené vyhovující kódování, ale půlení
     předpokládá, že velikost s kvalitou roste: u nemonotónního kodeku může minout vyhovující kvalitu mezi dvěma
     vyzkoušenými, výsledkem je tedy vysoká, ne vždy nejvyšší vyhovující kvalita (IC-D7, měření v kap. 6.2).
     Je-li minimální kvalita větší než limit nejvýše o 5 %, zkusí se ještě kvality minimum + 1, + 2 a čtvrtina
     intervalu; vyhovující se stane dolní mezí půlení.
  - Pokus větší než limit výstupu enginu se zahodí a počítá jako „příliš velký“, hledání pokračuje (IC-D7, P3-02);
    chyba kodeku, I/O a zrušení konverzi dál ukončí. Překročí-li limit všechny pokusy, neuloží se nic (`ResourceLimit`).
  4. Záložní zmenšení (jen při povolení): měřítko se odhadne z naměřené velikosti při minimální kvalitě
     (`měřítko · √(limit / velikost) · 0,95`), vždy nejméně o 10 % menší, nikdy pod `MinScalePercent`; poměr stran
     zachován (Lanczos), nikdy se nezvětšuje; v každém měřítku znovu kroky 1–3.
  5. Nejvýše 30 pokusů na obrázek. Stejný vstup a nastavení dávají stejné bajty.
- Nesplnění: nejlepší výsledek = nejmenší zakódovaná data ze všech pokusů (při shodě dřívější, tj. vyšší kvalita nebo
  větší měřítko). `SaveBestWithWarning` ho uloží s varováním a `Met = false`; `Fail` vrátí chybu `TargetSizeNotMet`
  a nic se nezapíše ani nepublikuje. Zmenšení je vždy uvedeno ve varování se skutečnými rozměry.
- Výsledek položky: `ConvertedImage.TargetSize` (`ImageTargetSizeReport`: limit, velikost, kvalita, rozměry, pokusy,
  měřítko, splněno). Publikuje se jen vybraný výsledek stejnou cestou jako běžný výstup (dočasný soubor, rezervace,
  kolize, atomická publikace). Vícestránkový výstup (TIFF) cílovou kompresi nepodporuje.
- CSV: pět nových sloupců na konci (`Cílová velikost B`, `Cíl splněn`, `Kvalita výsledku`, `Pokusy komprese`,
  `Měřítko komprese`); pozice dosavadních 35 sloupců se nemění.
- Profil: `ConverterConversion.TargetSize` (`ConverterTargetSize`, všechna pole vždy zapsána), zapisuje se jen při
  nastavení – profily bez něj jsou bajtově beze změny, starší sestavení profil s ním odmítne (neznámý člen). Validace
  profilu odmítne cíl u nepodporovaného formátu; `ConverterRules.Effective` ho u takového formátu zahodí.

### 3.7 Uživatelské rozhraní

- Správa knihovny je záložka **Grafika** nemodálního panelu rozšířených nastavení (D5 upřesnění: stejný panel, styl
  i chování v malém okně jako IC-C; samostatný druhý panel by se s ním přetahoval o plochu). Změny knihovny se ukládají
  hned a nejsou součástí pracovního konceptu – Zrušit je nevrací (uvedeno přímo v panelu). Seznam podkladů (vlastní
  vykreslení s akcentem modulu), náhled na šachovnici (průhlednost viditelná v obou motivech; IC-D7: všechny formáty
  knihovny převede engine mimo vlákno UI na omezené PNG nejvýše 480 × 300 px, GDI+ vidí jen to), detail (formát, rozměry, velikost, průhlednost, původní název, čas importu), import více
  souborů najednou s výsledkem po souborech, název a kategorie (textové pole s nabídkou předdefinovaných kategorií;
  rozbalovací pole s editací nesledovalo motiv), „Kde se používá“ a odstranění s potvrzením a kontrolou použití
  (včetně neuloženého konceptu otevřeného panelu).
- Krok „+ Vložit grafiku“ a tlačítko „Knihovna grafiky…“ v Úpravách obrazu. Prázdná knihovna krok nepřidá, otevře
  záložku Grafika s vysvětlením. Nový krok: 20 % kratší strany, vpravo dole, odsazení 3 % kratší strany. Editor vybrané
  instance: podklad, režim velikosti a jen jeho pole, volič kotvy 3 × 3 z IC-C, jednotky a reference odsazení, krytí,
  filtr (jen při změně velikosti), oříznutí přesahu, zapnutí kroku. Podklad, který v knihovně není, zůstane odkazem
  a editor i seznam kroků to uvádějí. Výběr podkladu se při Zrušit neobnovuje podle indexu (seznam patří knihovně),
  ale z obnovených kroků.
- Cílová komprese v záložce Formát a kvalita, jen pro JPEG, ztrátový WebP a AVIF: zapnutí, velikost s jednotkou kB/MB
  (převod zachová velikost, zobrazení s nejmenším počtem desetinných míst, které hodnotu nemění), nejnižší kvalita,
  volitelná nejvyšší kvalita (jinak posuvník), záložní zmenšení s nejmenším měřítkem a chování při nesplnění. Problém
  (např. minimum nad počáteční kvalitou) se vysvětlí u polí a zablokuje Použít (validace workspace zahrnuje cílovou
  velikost). Stav položky „Dokončeno · cílová velikost nesplněna“ a řádek diagnostiky v detailu výsledku.
- Ruční spuštění dávky s grafikou nejdřív asynchronně načte a ověří podklady (`ResolveAssetsAsync`, snapshot), během
  toho je úprava zamčená; dokončení běží vždy na vlákně UI a každou chybu ohlásí ve stavu. Bez grafiky se dávka
  spouští synchronně beze změny.

## 4. Implementační plán a bloky

Pořadí upraveno podle technických závislostí: engine podkladu a operace předchází knihovně (knihovna používá
`ImageAsset.Load` pro validaci importu) a profil s krokem předchází přenosu.

| Blok | Obsah | Ověření |
| --- | --- | --- |
| D0 | Analýza, rozhodnutí, tento dokument | revize dokumentu |
| D1 | Engine: `ImageAsset`, `OverlayOperation` (velikost, odsazení, kotvy, krytí, přesah, filtr), pipeline s podklady | pixelové testy, Black Friday, paralelismus, limity, rušení |
| D2 | Knihovna podkladů (úložiště, import, deduplikace, metadata, integrita, odstranění s kontrolou referencí); krok `overlay` v profilu; snapshot a registr v `PrismConversionService` | cílené testy knihovny, profilu a dávky bez UI |
| D3 | Export/import profilu s podklady; záloha v3 a cíl obnovy podkladů; kompatibilita | testy profilů, záloh a obnovy včetně konfliktů a přerušení |
| D4 | Cílová komprese v enginu, profilu a výsledcích dávky, CSV | testy hranic, politik, zmenšení, rušení, publikace |
| D5 | UI: správa knihovny, editor kroku, nastavení komprese | UI testy, vizuální kontrola Light/Dark, malé okno |
| D6 | Kvalifikace, dokumentace, Release win-x64 do `artifacts/current`, report | regresní sady dotčených konzumentů |

## 5. Stav předání

### 5.1 Dokončeno

- **D0:** studium dokumentace a kódu, analýza (kap. 2), architektonická rozhodnutí (kap. 3), plán (kap. 4).
- **D1 (engine):** `ImageAsset` (`src/RadimHub.ImageProcessing/ImageAsset.cs`) – načtení stejným preflightem,
  dekodéry, kontrolou varování, orientací a převodem do sRGB jako konverze, SHA-256, formát, rozměry, průhlednost,
  neměnné pixely RGBA, vlastní nativní kopie pro každé použití. `OverlayOperation` a výčty velikosti, reference,
  odsazení a přesahu (`ImageEditOperations.cs`), typ `Overlay` připojen na konec výčtu, validace v `Problems()`,
  kompozice `ImageTransforms.Overlay`, odhad rozměrů, popis pro reporty, `ImageEditPipeline.WithAssets` /
  `Assets` / `RequiredAssets`, kontrola podkladů před konverzí i před dávkou.
- **D2 (knihovna, profil, snapshot):** `PrismAssetLibrary` (`src/Modules/ImageConverter/ImageConverter.Module/PrismAssetLibrary.cs`)
  – manifest `assets\library.json` (striktní, `radimnexus-prism-assets` v1) a obsahově adresovaná data
  `assets\blobs\<sha256>.bin`; import souborů i obsahu (validace enginem, deduplikace SHA-256, jedinečné názvy
  s číslem, limity 200 podkladů / 16 MiB), přejmenování, kategorie (předdefinované i vlastní), ověřené čtení
  a dekódování, odstranění s kontrolou použití (všechny profily, `workspace.json`, živé koncepty otevřených Prismů,
  probíhající konverze; neověřitelné místo také blokuje), zámek `library.lock` a sdílená brána zápisu, úklid
  osiřelých dat při dalším zápisu. `PrismAssetUsage` (registr konceptů a konverzí) v `ImageConverterServices`.
  Krok profilu `overlay` (`ConverterOverlay`, payload v2), souhrn profilu (`GeometryText.Overlay`).
  `PrismConversionService.ResolveAssetsAsync` / `StartAsync` (snapshot dekódovaných podkladů), `Start` odmítne
  nevyřešené podklady a registruje použité podklady do konce dávky; workspace registruje svůj živý koncept.
- **D3 (přenos):** `PrismAssetTransfer.cs` – `PrismPortableAsset` (metadata + data Base64, kontrola velikosti
  a SHA-256), `PrismAssetMerge` (jeden deterministický výpočet sloučení pro cíle podkladů, profilů i pracovního
  nastavení; odvozené ID `DerivedId` pro stejné ID s jiným obsahem; přemapování odkazů; kontrola, že žádný profil
  ani koncept ze zálohy neodkazuje na podklad mimo výslednou knihovnu), balíček profilu
  `radimnexus-prism-profile-package` v1 (`PrismProfilePackage`, dekorátor centrální správy `PrismProfileLibrary`;
  profil bez grafiky se exportuje beze změny; import nejdřív podklady se zachováním volného ID, pak profil, při
  selhání odebrání přidaných podkladů), záloha Prismu **payload v3** s celou knihovnou (v2 se čte jako „bez
  podkladů“ a nesmí `assets` obsahovat; v1 jako dosud), třetí cíl obnovy `imageconverter.assets`
  (`ImageConverterAssetsTarget`: revize = otisk manifestu, kandidát = manifest + chybějící data, zápis dat před
  manifestem pod zámkem knihovny, návrat manifestu z ověřené kopie). Data ze zálohy se ověřují otiskem; dekódují se
  při použití (`LoadAsync`), data z balíčku profilu se dekódují už při importu.

- **D4 (cílová velikost, RH-024):** `ImageTargetSize`, `TargetSizePolicy`, `ImageTargetSizeReport`
  (`src/RadimHub.ImageProcessing/ImageTargetSize.cs`), hledání `ImageProcessor.EncodeToTarget`
  (`ImageProcessor.TargetSize.cs`) v pevném závěru `ConvertCore`, přetížení `ConvertAsync(..., targetSize, ...)`,
  `ImageBatchSettings.TargetSize` (validace v plánu dávky), `ImageErrorCode.TargetSizeNotMet` (připojen na konec),
  `ConvertedImage.TargetSize`, veřejná validace `ImageProcessor.ValidateTargetSize`, pět sloupců CSV na konci.
  Prism: `ConverterTargetSize` v profilu a pracovním nastavení, přenos do `ImageBatchSettings`, validace, `Effective`,
  souhrn profilu („soubor nejvýše 250 kB (kvalita 40–90, zmenšení až na 50 %, jinak chyba)“) a popis profilu v záloze.

- **D5 (UI):** `PrismAssetPanel.cs` (záložka Grafika), `ConverterSettingsPanel.Overlay.cs` (editor kroku a napojení
  knihovny), `ConverterSettingsPanel.Target.cs` (cílová velikost), úpravy `ConverterSettingsPanel` (pole, stav,
  obnova, Zrušit), `ConverterWorkspace` (napojení knihovny, registrace konceptu včetně otevřeného panelu, validace
  cílové velikosti, asynchronní načtení podkladů před dávkou, stav a detail výsledku). Popis v kap. 3.7.

- **D6 (kvalifikace a dokumentace):** regresní sady dotčených konzumentů (kap. 5.3), ROADMAP (RH-024 a RH-026
  implementovány, čekají na review), PRISM_AUDIT (doplnění po IC-D), IMAGE_PROCESSING_ARCHITECTURE (podklad,
  `OverlayOperation`, cílová velikost), IMAGE_CONVERTER_USER_GUIDE (krok Vložit grafiku, knihovna grafiky, omezení
  velikosti souboru, sloupce CSV), SETTINGS_PROFILES_BACKUP (krok `overlay`, `targetSize`, balíček profilu, záloha
  payload 3, cíl obnovy `imageconverter.assets`). Release win-x64 publikován do `artifacts/icd/publish` (kap. 5.3).

### 5.2 Rozpracováno a zbývá

- Nic; IC-D je uzavřena (kap. 7). Známá omezení zůstávají v kap. 5.4. IC-E se nezahajuje bez dalšího schválení.

### 5.3 Testy

- D0 nemění kód; testy nespuštěny.
- D1, nově naměřeno 8. 12. 2026 (Debug, `tests/RadimHub.ImageBatch.Tests`):
  - `--icd` (nová sada IC-D): 13/13 – načtení podkladu (PNG s alfou, JPEG, WebP, EXIF orientace, vlastní kopie
    bufferu), odmítnutí (prázdný, text, zkrácený, příliš velký, limity bajtů a pixelů, animovaný GIF, vícestránkový
    TIFF, rozšíření limitů, zrušení), tabulka režimů velikosti a kontrola nedeformace (> 200 případů), 9 kotev
    s odsazením v px a % (příslušná i kratší strana, zaokrouhlení, záporné hodnoty), pixelově přesné umístění
    obdélníku, přesná kopie pixelů v původní velikosti a vliv filtru, Black Friday na 7 rozměrech (čtverec, výška,
    šířka, liché a malé rozměry), krytí 0/50/100 a alfa kompozice (poloprůhledný podklad, průhledné části,
    průhledný a neprůhledný obrázek), přesah (odmítnutí, oříznutí, zcela mimo s upozorněním), více grafik a pořadí kompozice,
    krok za okraji, vypnutý krok bez podkladu, chybějící podklad, rovnost, popis, odhad, neplatné hodnoty (17 případů),
    24 paralelních konverzí a dávka se 4 pracovníky shodné se sekvenčním výsledkem, dávka bez podkladu odmítnuta
    před zpracováním, zrušení.
  - Regrese pipeline podle diffu (změny jen přidávají větve; stávající cesty se nemění): `--icc` 19/19,
    `--icb-pipeline` 3/3. Sestavení celého řešení (`RadimHub.slnx`) bez chyb a varování.
  - Neprovedeno: kompletní regresní sada (není důvod – sdílené cesty se nezměnily), UI testy (UI beze změny).
- D2, nově naměřeno 8. 12. 2026 (Debug, `tests/RadimHub.Tests`):
  - `--prism-icd` (nová sada): 9/9 – import (metadata, skutečný formát místo přípony, deduplikace, číslované názvy,
    originál beze změny a neuzamčený, žádná uživatelská cesta v manifestu), odmítnutí (SVG/text, šířka 4097 px,
    > 4 MiB, neplatný název, chybějící soubor, animovaný GIF, limit 200 podkladů), přejmenování a kategorie, striktní
    manifest (novější verze, neznámý člen, duplicitní název, otisk velkými písmeny, cesta jako původní název),
    integrita (poškozená, zkrácená a chybějící data, neznámé ID, konverze se nespustí), přerušený import a úklid
    osiřelých dat, blokace odstranění (profil i s vypnutým krokem, workspace, živý koncept, probíhající konverze
    i skutečná běžící dávka, nečitelná knihovna profilů), brána obnovy, profil s krokem (round trip, uložená podoba
    bez cesty, profil bez grafiky bez členu `overlay`, neplatné hodnoty i ve vypnutém kroku, neznámý typ kroku
    odmítnut, souhrn), konverze z profilu Black Friday na 3 orientacích se snapshotem nezávislým na přejmenování,
    odstranění kroku i podkladu, retry se snapshotem, neznámý podklad odmítnut.
  - Regrese podle diffu (profilový model, start konverze, konstruktor workspace): `--prism-conversion` 4/4,
    `--prism-pipeline` 9/9, `--prism-icc` 8/8, `--settings-imageconverter` 34/34. Sestavení celého řešení bez chyb.
- D3, nově naměřeno 8. 12. 2026 (Debug, `tests/RadimHub.Tests`):
  - `--prism-icd` nyní 16/16 (9 × D2 + 7 × D3): balíček profilu (každý podklad jednou, export bez grafiky bajtově
    beze změny, import na čistý počítač se zachováním ID, starý export, export s chybějícím podkladem odmítnut),
    konflikty importu (shodný obsah znovu použit, kolize ID s jiným obsahem → nové ID, obsazený název → číslo,
    pozměněná data, novější verze, chybějící podklad v balíčku – vše bez změny dat; selhání importu profilu odebere
    přidané podklady), záloha v3 a nahrazení na čistý počítač (manifest i data bajtově shodná, odkazy platné,
    podklady se vyřeší pro konverzi, opakovaná obnova nic nemění), sloučení (stejné ID+obsah, stejný obsah/jiné ID,
    stejné ID/jiný obsah s odvozeným ID, konflikt názvu, přemapování v profilu i konceptu, místní data beze změny,
    deterministický náhled), nahrazení odebere místní podklady (data uklidí další zápis), zálohy v2 knihovnu nemění
    v obou režimech, odmítnutí (data neodpovídají otisku, odkaz na chybějící podklad, nečitelná místní knihovna),
    přerušení po zápisu každého ze tří cílů → úplný návrat, změna knihovny po náhledu obnovu zastaví.
  - Upraveny testy citlivé na verzi payloadu a výčet cílů (legitimní důsledek v3): `PrismPipelineTests.Backup`
    (v2 bez `assets`, v3 s nimi, v4 nepodporovaná, v2 s `assets` odmítnuta), `IccPrismTests.Backup` (aktuální
    zachycení je v3), `ImageConverterCentralTests.Registration` (tři cíle obnovy).
  - Regrese: `--settings-imageconverter` 34/34, `--prism-pipeline` 9/9, `--prism-icc` 8/8,
    `--settings-composition` 22/22 (kompozice Shellu, celková záloha a obnova).

- D4, nově naměřeno 8. 12. 2026 (Debug):
  - `tests/RadimHub.ImageBatch.Tests --icd` 21/21 (13 × D1 + 8 × D4): validace (PNG, TIFF, BMP, bezztrátový WebP
    odmítnuty; hranice velikosti, kvality, měřítka, politiky; přesná minimální hranice přijata), splněný cíl při
    počáteční kvalitě je bajtově shodný s běžnou konverzí a limit je včetně, binární hledání (4 limity: zvolená kvalita
    ≥ požadované, o jedna vyšší kvalita byla vyzkoušena a nevešla se, uložené bajty = kódování při hlášené kvalitě,
    nejvýše 9 pokusů bez opakování, determinismus), nesplnitelný cíl (uložení nejmenšího s varováním / politika Fail
    bez zápisu), záložní zmenšení (bez povolení se nezmenšuje, poměr stran, minimální měřítko, nejvýše 30 pokusů,
    měřítko neroste), ztrátový WebP a AVIF, pipeline s úpravou: výsledek bajtově shodný s upraveným obrazem
    zakódovaným při zvolené kvalitě (úpravy proběhnou jednou), zrušení před a během hledání, dávka (splněná
    a nesplněná položka, politika Fail nepublikuje položku a ostatní ano, publikovaná velikost = hlášená, sloupce CSV).
  - Upraveny testy počtu sloupců CSV (35 → 40, legitimní důsledek nových sloupců): `D2Tests` (`--d2` 18/18),
    `CsvSafetyTests` (`--csv-safety` 12/12).
  - `tests/RadimHub.Tests --prism-icd` 17/17 (nový test profilu s cílovou velikostí: round trip, uložená podoba,
    absence členu bez nastavení, přenos do nastavení dávky, 7 neplatných kombinací, neznámá politika při importu,
    `Effective`, souhrn, jednotky). Regrese: `--settings-imageconverter` 34/34 (klasifikace polí enginu,
    `Effective`), `--prism-pipeline` 9/9 (CSV z Prismu).
  - Sestaveny všechny konzumenty enginu (Prism, ImageDownloading, ImageProcessing.Tests, Profiles.Tests, ShellProbe)
    bez chyb. Stávající cesta konverze bez cílové velikosti se nezměnila (nová větev před zápisem), proto
    neprobíhaly regresní sady enginu mimo IC-D a CSV.

- D5, nově naměřeno 8. 12. 2026 (Debug, `tests/RadimHub.Tests`):
  - `--prism-icd --ui` 21/21 (17 × D2–D4 + 4 × D5): cílová velikost (zobrazení jen pro ztrátové formáty včetně
    bezztrátového WebP, pole podle voleb, kB/MB a převod jednotky, vysvětlení problému, návrat hodnot po přepnutí
    formátu, obnova přesné hodnoty 1 234 B / 300 kB / 1,25 MB, shoda panelu s `ConverterRules.Effective`, Zrušit
    i po změně jednotky), knihovna (prázdná knihovna, import se souhrnem přidáno / stejný obsah / odmítnuto, originál
    beze změny, detail, přejmenování a kategorie, odmítnutý duplicitní název, použití, odstranění s odmítnutým
    a potvrzeným dotazem), editor kroku (výchozí hodnoty, pole podle režimu, px i % odsazení, krytí, přesah, text
    seznamu, procenta obrázku a podkladu, původní velikost, dvě nezávislé instance, vypnutí, přejmenování v knihovně
    přepíše text kroku, chybějící podklad, Zrušit odebere přidaný krok), workspace (neuložený koncept blokuje
    odstranění, Použít, dávka JPEG s grafikou a cílem 100 kB z UI: snapshot podkladu v požadavku, grafika v pixelech
    výstupu, cíl splněn, řádek v detailu, zdroje beze změny).
  - Vizuální kontrola (`--screenshots`, 12 snímků v `artifacts/icd/shots`, prohlédnuto): záložka Grafika, editor
    kroku (horní část i posunutá pole), cílová velikost, vše v Light a Dark, a nejmenší okno (panel přes celou plochu,
    patička a záložky dostupné). Nalezeno a opraveno: přetékající pruh záložek (záložka přejmenována na „Grafika“),
    rozbalovací pole kategorie s editací nesledovalo tmavý motiv (nahrazeno textovým polem s nabídkou), systémově modrý
    výběr seznamu podkladů (vlastní vykreslení s akcentem). Kontrola pořadí popisků a polí (`Fields`) prošla.
  - Opravená chyba nalezená testem: Zrušit konceptu obnovoval výběr podkladu podle indexu i po změně seznamu
    (výjimka `ArgumentOutOfRange`); pokračování asynchronního načtení podkladů běželo v testu mimo vlákno UI – nyní
    vždy přes `BeginInvoke`.
  - Regrese podle diffu (sdílený panel nastavení, stav položek, spuštění dávky): `--prism-icc --ui` 14/14,
    `--prism-pipeline` 9/9, `--prism-conversion` 4/4, `--settings-imageconverter` 34/34, `--image-batch-ui` 25/25,
    `--image-batch-retry` 5/5. Výchozí sada `tests/RadimHub.Tests` na kódu D5: 76/76.
- D6, kvalifikace, nově naměřeno 8. 12. 2026 (Debug, logy `artifacts/icd/d6-*.log`):
  - `tests/RadimHub.ImageProcessing.Tests` (výchozí sada enginu, všichni konzumenti `ImageProcessor`): 175/175.
  - `tests/RadimHub.ImageBatch.Tests --icb`: 17/17.
  - `tests/RadimHub.ImageDownloading.Tests --checks-only` (konzument enginu, konverze stahovaných obrázků): 8/8 sad.
  - `tests/RadimHub.ImageBatch.Tests` výchozí sada: 36 úspěšných, 3 neúspěšné – vše známé a nesouvisející:
    dva testy symbolických odkazů (Win32 1314, chybí oprávnění vytvářet symlinky; zdokumentováno už v IMAGE_CONVERTER
    fázích E1/E1A/E2) a „C3 module navigation“ („Registrace DragDrop se nezdařila“ – `AllowDrop` pracovní plochy na
    testovacím vlákně MTA; cesta registrace drag & drop se v IC-D nezměnila).
  - Neprovedeno: kompletní regresní sada celého RadimHubu (IC-D nemění Shell, kontrakty modulů ani ostatní moduly;
    jejich sestavení proběhlo v rámci publikace), dlouhodobé zátěžové a distribuční testy (nedotčené).
- Release win-x64 (D6): framework-dependent, ze zdrojů commitu `65f774f` (D5; po něm se měnila jen dokumentace).
  Příkaz: `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false
  --artifacts-path artifacts/icd/build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None
  -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/icd/publish`. Bez chyb a varování, lock soubory beze
  změny; 235 souborů, stejná sada jako dosavadní `artifacts/current`; `ProductVersion` `0.6.0+65f774f…` (Shell,
  Prism), ImageProcessing `0.1.1+65f774f…` – verze beze změny podle zadání. Sestavení se nespouštělo na skutečných
  uživatelských datech. Na jiném počítači je pro ruční test potřeba nové sestavení stejným příkazem.
  Po ukončení běžící instance uživatelem zkopírováno do `artifacts/current` (zrcadlení); 235 souborů, SHA-256 všech
  souborů shodné s `artifacts/icd/publish`, `RadimHub.Shell.exe` `ProductVersion` `0.6.0+65f774f…`.

### 5.4 Známá omezení

- Velikost grafiky v režimu Pixely je omezena limitem rozměrů enginu; výsledná grafika nad limit je chyba položky.
- Grafika zcela mimo obrázek při volbě oříznutí nic nevykreslí; konverze uspěje s upozorněním.
- Cílová velikost: každý pokus drží zakódovaná data v paměti (nejvýše vybraný a nejmenší výsledek současně) a kóduje
  celý obraz; u velkých obrázků a AVIF může hledání trvat řádově desítky pokusů × čas jednoho kódování. Vícestránkový
  výstup ji nepodporuje.
- Cílová velikost u nemonotónního kodeku (WebP, AVIF; inverze naměřeny do ≈ 3 %) nemusí najít nejvyšší vyhovující
  kvalitu (naměřeno nejvýše o 6 bodů níže u WebP grafiky); doplňkové kvality se zkoušejí jen při minimu nejvýše o 5 %
  nad limitem (kap. 6.2).
- Souhrn dekódovaných podkladů jedné konverze je omezen na 32 Mpx; souběžné dávky mají každá vlastní snapshot
  (bez sdílené cache), takže paměť roste s počtem současně běžících dávek s grafikou (nejvýše ≈ 122 MiB každá).
- Poškozenou kopii podkladu, který záloha nenese, obnova nemůže opravit; zůstane hlášena u podkladu a blokuje konverzi.
- Editor kroku nemá živý náhled umístění grafiky; výsledek ukáže konverze (náhled úprav není součástí IC-D).

### 5.5 Doporučený další krok

- IC-D je uzavřena. Další etapu (IC-E) zahájit jen po schválení. Na jiném počítači není pro navázání potřeba žádný
  artefakt; testy i sestavení se vytvoří ze zdrojů.

## 6. Nezávislé review a opravy IC-D7 (8. 12. 2026)

Review přijalo architekturu knihovny, operace Vložit grafiku a cílové komprese. IC-D7 prověřilo nálezy na referenčním
commitu `0726bf3` (zadání kap. 1.1). Commity: `e86786f` (P2-01, P2-02, obyčejný import profilu), `3895579` (P3-01,
P3-02), `2fe6667` (P3-03) a dokumentační commit s tímto stavem předání.

### 6.1 Výsledky nálezů

| Nález | Výsledek prověření | Oprava |
| --- | --- | --- |
| P2-01 obnova (Merge, Replace) | **Potvrzeno.** `PrismAssetMerge.Plan` rozhodoval o zápisu jen podle otisku v manifestu; chybějící, zkrácená, nahrazená, delší nebo prázdná kopie zůstala po obnově poškozená (tiše nefunkční obnova). | Kandidát nese všechna data, která výsledek přebírá ze zálohy; `WriteBlob` poškozenou kopii nahradí ověřeným obsahem bez změny identity; náhled opravu uvádí; manifest se zapíše až po ověření kopií. |
| P2-01 změna mezi náhledem a provedením | **Potvrzeno.** `Apply` zapisoval jen data určená náhledem. | Kopie poškozená po náhledu se opraví z dat kandidáta; nelze-li ji nahradit (soubor drží jiný program), obnova selže a vrátí se beze změny dokumentů. |
| P2-01 opakovaný import, import balíčku | **Potvrzeno.** Shodný otisk vrátil existující podklad bez kontroly kopie. | Opravu provede import téhož obsahu (ověřeného dekódováním) bez změny ID a manifestu; nenahraditelná kopie → import selže s vysvětlením. |
| P2-01 export profilu, globální záloha | **Vyvráceno.** `ReadContent` ověřuje velikost a otisk; poškozenou kopii export i záloha odmítnou se srozumitelnou chybou (nyní pokryto testem). | – |
| P2-02 souhrnná paměť podkladů | **Potvrzeno.** Až 16 kroků × 64 MiB ≈ 1 GiB dekódovaných dat na snapshot bez souhrnného limitu; snapshot po skončení dávky dál držely `LastBatchRequest` i každý řádek výsledků. | Limit 32 Mpx na snapshot (kap. 6.2), kontrola podle rozměrů v knihovně před dekódováním a znovu v enginu; uvolnění snapshotu po dávce. |
| P3-01 nemonotónnost | **Potvrzeno částečně** měřením (kap. 6.2): JPEG fotografie monotónní; WebP a AVIF inverze do ≈ 3 %; jen u AVIF grafiky hledání vrátilo „nesplněno“, ač vyhovující kvalita existovala. Zavádějící tvrzení o nezávislosti na monotónnosti bylo v kódu i dokumentaci. | Omezené doplňkové kvality jen při minimu nejvýše o 5 % nad limitem; tvrzení opravena; zbylá neoptimalita zdokumentována. |
| P3-02 pokus nad limitem výstupu | **Potvrzeno.** Pokus nad `MaxOutputBytes` vyhodil `ResourceLimit` a ukončil celé hledání. | Pokus nad limitem se zahodí a počítá jako příliš velký; ostatní chyby a zrušení konverzi dál ukončí; žádný pokus nad limitem se neuloží. |
| P3-03 náhledy WebP a AVIF | **Potvrzeno.** Náhled používal GDI+ (WebP, AVIF jen text) a dekódoval podklad v plné velikosti na vlákně UI. | Náhled všech formátů přes engine (omezené PNG mimo vlákno UI); bez nového dekodéru a bez výsledkového náhledu IC-E. |
| Záloha payload v3 | **Bez nálezu.** Kompatibilita v1/v2 a odmítnutí neplatných referencí pokrývají testy D3; limity záloh platí obecně (payload komponenty 32 MiB, dokument 64 MiB): knihovna 15,9 MB dala zálohu 22,8 MB a obnovila se celá. Tiše nefunkční obnova byla možná jen kvůli P2-01 (opraveno). | – |
| Obyčejný profil s grafikou bez podkladů | **Potvrzeno.** Import obyčejného exportu (bez podkladů) uložil profil s odkazem na neexistující podklad. | Import odmítne s vysvětlením (importovat balíček profilu nebo nejdřív přidat podklady); s podklady v knihovně projde. |

### 6.2 Rozhodnutí

- **Limit dekódovaných podkladů:** `ImageEditPipeline.MaxAssetPixels` = 32 000 000 px, tj. limit pixelů jednoho obrázku
  enginu (`ImageProcessingLimits.MaxPixels`), ≈ 122 MiB dat RGBA na snapshot. Vejde se jeden podklad největší velikosti
  (4096 × 4096 px) a další do ≈ 15 Mpx. Počítají se různé instance (`ReferenceEqualityComparer`); podklad použitý více
  kroky se dekóduje i počítá jednou. Kontrola: `PrismConversionService.ResolveAssetsAsync` z rozměrů v manifestu ještě
  před čtením a dekódováním; `ImageEditPipeline.WithAssets` (programové použití bez UI, `ArgumentException`)
  a `ValidateAssets` před konverzí (`ResourceLimit`). Dekódování dál prochází `EngineRuntime.Admission` (nejvýše dvě
  nativní operace současně). Žádná globální cache: snapshot žije s dávkou; workspace ho po dokončení uvolní (výsledky,
  CSV a retry drží jen kroky; retry načte podklady znovu); souběžné dávky mají každá vlastní omezený snapshot. Zrušení
  a chyba během načítání nevrátí žádný snapshot.
- **Měření cílové komprese** (`--icd-target-measure`, ImageBatch.Tests, log `artifacts/icd7/p3-01-measure*.log`):
  velikost při kvalitě 1–100 pro fotografii 640 × 480 a 1024 × 768, grafiku 640 × 480 a šum 320 × 240; přehrání
  hledání nad každou naměřenou velikostí a o bajt menší (minimum 20, 40, 60; start 90, u AVIF 80):

  | Formát | Inverze (nejvýše) | „Nesplněno“, ač kvalita existuje | Po doplnění | Nižší než nejvyšší vyhovující |
  | --- | --- | --- | --- | --- |
  | JPEG | fotografie 0; grafika 3 (0,49 %) | 0 | 0 | 0 |
  | WebP | fotografie 2–3 (0,35 %); grafika 28 (1,47 %) | 0 | 0 | až 20 prahů, nejvýše o 6 bodů |
  | AVIF | fotografie 0; grafika 34 (2,83 %); šum 6 (0,53 %) | 2 na každé minimum (grafika) | 0 (zachráněny oba) | až 8 prahů, nejvýše o 4 body |

  Doplnění (minimum + 1, + 2, + čtvrtina intervalu, jen při minimu nejvýše o 5 % nad limitem) prokazatelně zachránilo
  oba případy a ostatní hledání nezměnilo (počet pokusů beze změny, v zachráněných nejvýše o 2 vyšší). Neoptimalitu
  půlení u WebP (vyhovující, ale nižší kvalita) zadání nevyžaduje řešit; je zdokumentována.

### 6.3 Testy (nově naměřeno 8. 12. 2026, Debug, logy `artifacts/icd7`)

- Nové regresní testy reprodukující potvrzené chyby (na původním kódu by selhaly):
  - `tests/RadimHub.Tests` `--prism-icd`: obnova opraví 5 druhů poškozené kopie v režimech Merge i Replace (identita,
    manifest, reference, náhled), oprava pod místním ID při jiném ID ve záloze, beze změn při neporušené knihovně;
    poškození po náhledu (Merge, Replace); nenahraditelná kopie → `RolledBack` beze změny dokumentů a srozumitelná chyba,
    po uvolnění obnova projde; opakovaný import a import balíčku opraví kopii, export a záloha poškozenou kopii odmítnou;
    obyčejný profil s chybějícím podkladem odmítnut, s podkladem importován; limit 32 Mpx (33,2 Mpx odmítnuto i se
    smazanými kopiemi, tj. před čtením), sdílený podklad jednou, programové `WithAssets`, zrušení, uvolnění snapshotu;
    knihovna 15,9 MB → záloha 22,8 MB a úplná obnova. UI: náhledy PNG, WebP, AVIF, TIFF, GIF, JPEG, BMP (průhlednost,
    nezvětšení, velký podklad zmenšen na 480 × 240, poškozený podklad, rychlé přepínání, zavření během načítání);
    dávka z UI uvolní snapshot.
  - `tests/RadimHub.ImageBatch.Tests` `--icd`/`--icd7`: pokus nad limitem výstupu (cíl splněn, obě politiky, všechny
    pokusy nad limitem, zmenšení), doplňkové kvality na skutečné inverzi WebP (deterministicky, daleko nad limitem jen
    2 pokusy).
- Výsledky: ImageBatch `--icd` 23/23 (21 IC-D + 2 nové); RadimHub.Tests `--prism-icd --ui` 28/28 (23 bez UI včetně
  6 nových, 5 UI včetně nového); běh se snímky (před přidáním testu plné knihovny, který je jen testovací) 28/28.
- Regrese podle diffu: engine (`WithAssets`, `ValidateAssets`, cílová komprese) – RadimHub.ImageProcessing.Tests
  175/175, ImageDownloading `--checks-only` 8/8 sad, ImageBatch `--icb` 17/17 a `--icc` 19/19; modul (knihovna, obnova
  komponenty, workspace dávky, konverzní služba, panel knihovny) – `--settings-imageconverter` 34/34,
  `--prism-conversion` 4/4, `--prism-pipeline` 9/9, `--image-batch-ui` 25/25, `--image-batch-retry` 5/5,
  `--prism-icc --ui` 14/14.
- Vizuální kontrola (16 snímků `artifacts/icd7/shots`, prohlédnuto): knihovna s náhledem PNG, WebP a AVIF
  s průhledností na šachovnici v Light i Dark, ostatní obrazovky IC-D beze změny. Nalezeno a opraveno testem snímků:
  náhled spuštěný na stránce bez okna zůstal ve stavu „Načítám náhled…“ – načtení se nyní spustí při vytvoření okna.
- Neprovedeno: kompletní regresní sada RadimHubu a výchozí sada ImageBatch (změny enginu se mimo grafické kroky
  a cílovou kompresi omezují na kontrolu, která pro pipeline bez podkladů sčítá nulu; dotčené cesty pokrývají sady výše);
  testy po jednotlivých commitech A–C (ověřen finální stav, commity se liší jen rozdělením souborů).

### 6.4 Sestavení a úklid

- Release win-x64, framework-dependent, ze zdrojů commitu `2fe6667` (poslední změna kódu IC-D7). Příkaz jako v kap. 5.3
  s `--artifacts-path artifacts/icd7/build -o artifacts/icd7/publish`. Bez chyb a varování, lock soubory beze změny;
  235 souborů zkopírováno do `artifacts/current`, SHA-256 všech souborů shodné s publikací; `ProductVersion`
  `0.6.0+2fe6667…` (Shell, Prism), ImageProcessing `0.1.1+2fe6667…` – verze beze změny. Sestavení se nespouštělo na
  skutečných uživatelských datech. Na jiném počítači je pro ruční test potřeba nové sestavení.
- Úklid podle schválení: smazány `tests/RadimHub.ImageDownloading.Tests/--checks-only/` (ověřeno: nesledovaný výstup
  testového běhu ImageDownloading z IC-D D6, 318 kB, bez odkazů), `artifacts/icd/build` a `artifacts/icd/publish`
  (výstupy publikace `65f774f`, regenerovatelné). Zachovány logy a snímky `artifacts/icd` a `artifacts/icd7`.
  Při uzavření (kap. 7) smazány i `artifacts/icd7/build` a `artifacts/icd7/publish`.

## 7. Uzavření IC-D (8. 12. 2026)

- Nezávislé review IC-D7 dokončeno (referenční commit `3315ceb`); uzavření etapy schváleno. **RH-024** a **RH-026** jsou
  dokončené na pracovní větvi `feature/prism-modernization` (bez merge do `main`, bez vydání a bez změny verzí).
- Známá omezení zůstávají evidována v kap. 5.4 a 6.2: cílová komprese u nemonotónního WebP/AVIF nemusí najít nejvyšší
  vyhovující kvalitu; souhrn dekódovaných podkladů 32 Mpx na konverzi; každá souběžná dávka s grafikou má vlastní
  snapshot (bez sdílené cache); poškozenou kopii podkladu, který záloha nenese, obnova neopraví; editor kroku bez živého
  náhledu umístění (náhled úprav patří do IC-E); text, fonty, rotace a režimy prolnutí mimo rozsah.
- **Pro IC-F** evidováno (ROADMAP, řádek IC-F): kontrola souhrnných paměťových nároků souběžných dávek s grafikou
  a životního cyklu snapshotů podkladů v programovém `PrismConversionSession` (snapshot drží požadavek relace po dobu
  jejího života u volajícího; workspace ho po dávce uvolňuje, programové použití zatím ne).
- **Pro RH-041** (sledované složky) zapsány poznatky do sekce RH-041 v ROADMAP: řešení podkladů před každou konverzí
  s kontrolou integrity a limitu, omezení souhrnné paměti souběžných pravidel, uvolnění snapshotu po dávce a viditelné
  chyby (chybějící podklad, nesplněná cílová velikost).
- Úklid při uzavření: po ověření regenerovatelnosti (publikace shodná s `artifacts/current`, `build` jen bin/obj
  commitu `2fe6667`, bez odkazů) smazány `artifacts/icd7/build` a `artifacts/icd7/publish`. Zachovány logy, snímky,
  výsledky měření a důkazy v `artifacts/icd` a `artifacts/icd7`; `artifacts/current` beze změny.
- Uzavření mění jen dokumentaci; produkční kód, verze ani sestavení se nemění, testy se proto nespouštěly.
