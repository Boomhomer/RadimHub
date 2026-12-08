# IC-C – Prism Geometry & Advanced Settings

**Stav: C0–C4 hotovo, čeká na review.** Pracovní větev `feature/prism-modernization`, bez merge do `main` a bez změny verzí.

Etapa modernizace Prismu (Image Converter) navazující na uzavřenou etapu IC-B ([PRISM_IC_B.md](PRISM_IC_B.md)).
Referenční uzavírací commit IC-B je `afa40f8`, poslední změna produkčního kódu IC-B `2862e7d`. Audit:
[PRISM_AUDIT.md](PRISM_AUDIT.md), roadmapa: [ROADMAP.md](ROADMAP.md).

## 1. Schválené zadání (8. 12. 2026)

Rozsah: **RH-003, RH-005, RH-006, RH-028, RH-051** a oprava **F-10**.

### 1.1 Principy

- Nové geometrické funkce jsou operace pipeline z IC-B: pevná příprava a závěr, řaditelné operace s vlastními
  parametry instance, opakování, zapnutí/vypnutí, validace posloupnosti, limity mezivýsledků. Žádná globální geometrie.
- Služba zůstává nezávislá na UI (`PrismConversionService`), s atomickou publikací, ochranou originálů a rezervacemi.
- Rozlišovat změnu rozměrů, ořez, plátno, okraje a výplň. Žádné duplicitní algoritmy. Limit 16 operací zůstává.

### 1.2 Požadavky

- **RH-005 – změna rozměrů:** zachovat režimy None, Fit, Width, Height, Percentage, Pad, FillCrop a volbu
  AllowUpscale. Nově nejkratší strana; přesná šířka × výška s volbou zachování poměru; cílový poměr stran se strategiemi
  zachování obsahu / ořez / doplnění / výslovná deformace. Deformace jen výslovnou volbou. Poměr bez rozlišení musí mít
  definovaný výpočet. Předvolby 1:1, 4:3, 3:2, 16:9, 5:4, 2:3, 3:4, 9:16 jsou jen číselné zadání. Konzistentní
  zaokrouhlování, minimum 1 px, kontrola přetečení a limitů před alokací. Zákaz zvětšování nezakazuje zvětšení plátna.
  Konflikty dokumentovat, neplatnou konfiguraci nevydávat za úspěch.
- **RH-051 – převzorkování:** filtr je parametrem instance změny rozměrů ve sdíleném ImageProcessing; výchozí Lanczos
  beze změny výsledků; v UI nápověda (fotografie, zmenšování, zvětšování, pixel art). Synapse beze změny rozhraní,
  nastavení, výchozího algoritmu i profilů; regresně ověřit.
- **RH-006 – ořez:** ruční číselný ořez (okraje, obdélník X/Y/Š/V, poměr stran s kotvou; px i %), souřadnice vůči
  vstupu operace, počátek vlevo nahoře, definovaný převod procent; neplatná konfigurace bez tichého posunu.
  Automatický ořez: legacy bílý ořez zachovat přesně; nově jednobarevné okraje, referenční barva, tolerance, odsazení,
  průhledné okraje. Průhledné okraje se nepovažují za bílé. Bezpečné chování u jednobarevných a průhledných obrázků,
  nikdy nulové rozměry. Bez AI. Grafický editor ořezu není součástí IC-C (do roadmapy jen jako návrh pro IC-E).
- **RH-028 – plátno, okraje, výplň:** operace Plátno (přesně / relativně / v % / poměr stran bez deformace; u menšího
  plátna výslovně ořez nebo odmítnutí). Okraje: 4 strany, px a %, sdílené funkce plátna. Devět kotev v jednom modelu,
  volič 3×3, výchozí střed. Výplň průhledná / bílá / černá / vlastní barva s alfou; alfa se zachová až do kódování.
  Pozadí JPEG je parametr formátu, ne operace; výchozí chování zůstává. **F-10** reprodukovat, opravit a pokrýt testem.
- **Model:** nové typy v `ImageEditPipeline` se stabilními ID a názvy typů; spustitelné v dávce, přes
  `PrismConversionService` i bez otevřené záložky. Pad a FillCrop beze změny interpretace. Predikce rozměru přesná, kde to
  jde, jinak „neznámá“. Validovat i vypnuté operace; limity před alokací i po každém kroku; neoslabovat preflight.
- **Kompatibilita:** kompatibilní rozšíření profilů v2 bez další migrace; žádná tichá změna významu polí; existující
  profily dávají stejné výsledky; starší sestavení nové hodnoty odmítne, neignoruje je; žádná paralelní knihovna profilů.
- **RH-003 – organizace nastavení:** zachovat editor pipeline; logicky oddělit obrazové operace / výstupní formát
  (kodeky a pozadí) / metadata / výstup; parametry v kontextu vybrané instance (dva kroky změny rozměrů = dva nezávislé
  editory); nemodální panel uvnitř workspace s jasně odlišenou pracovní konfigurací, uloženým profilem, neuloženými
  změnami, použitím a zrušením; dávka používá neměnný snapshot. U-04: zpřístupnit skryté parametry jen pro relevantní
  formát. Vzhled podle stávajícího designu RadimNexusu, bez nového design systému a bez ADX. Ergonomie: klávesnice,
  jednotky, validace u parametrů, DPI, malé okno.
- **Náhledy:** jen předpokládaný rozměr, nebo „neznámý“. Výsledkový náhled patří do IC-E.
- **Kvalifikace:** referenční obrázky; ověřovat umístění, oblasti, barvy, alfu a pixely; bitová ekvivalence výchozího
  nastavení; vizuální kvalifikace; testy neoslabovat. Plná kvalifikace až v IC-F.
- **Dokumentace:** tento dokument, PRISM_AUDIT, ROADMAP, IMAGE_PROCESSING_ARCHITECTURE, IMAGE_CONVERTER_USER_GUIDE,
  dokumentace profilů a záloh; skutečné stavy RH požadavků.

### 1.3 Organizace a omezení

- Schváleny průběžné commity a push na `feature/prism-modernization` a aktualizace `artifacts/current` po dokončení.
  Stav předání aktualizovat po každém bloku. Zastavit se při zásadním architektonickém konfliktu, riziku pro data nebo
  překročení rozsahu.
- Neměnit verze komponent. Neprovádět merge do `main`. Nepoužívat force push. Neměnit pořadí schválených kapitol.
  Při ověřování sestavení neprovádět migraci skutečných uživatelských dat; pro spuštění aplikace použít izolovaná data.
  Nezahajovat IC-D bez dalšího schválení.
- Mimo rozsah: IC-D/E/F, RH-041, ADX, InfoCenter, System Tray, Scribe, K-01, K-02, K-08, K-09, K-10 (K-03 až K-07
  zůstávají v IC-E). Žádné placeholdery.
- Po dokončení výstupní report (kap. 16 zadání) a zastavení kvůli review.

## 2. Výchozí analýza (C0)

### 2.1 Současný stav

- Engine: `ImageResizeMode { None, Fit, Width, Height, Percentage, Pad, FillCrop }`, `CropAnchor { Center, TopLeft,
  BottomRight }`, `RgbaColor`. `ImageTransforms.Resize` používá napevno `FilterType.Lanczos`; Pad je
  `Extent(…, Gravity.Center, barva)`; FillCrop ořezává podle tří kotev s posunem `excess / 2` pro střed.
- `ImageTransforms.Trim`: pixel je pozadí, pokud je plně průhledný, nebo plně krytý a všechny kanály ≥ práh;
  bez obsahu se obraz nemění, odsazení se omezí na hranice obrazu.
- `ScaledSize`: zaokrouhlení `AwayFromZero`, FillCrop přes přesný racionální strop; bez povolení zvětšení Fit a Pad
  faktor omezí na 1, přesné režimy (Width, Height, Percentage, FillCrop) zvětšení odmítnou chybou.
- Pipeline IC-B: `WhiteBorderTrimOperation`, `ResizeOperation(Id, ImageResizeOptions, Enabled)`; Prism sbalí výchozí
  pořadí (bílý ořez → změna rozměrů s výchozími ID) do pevných voleb `ImageConversionOptions`.
- Profil Prismu v2: `ConverterOperation(Id, Type, Enabled, Resize, Trim)`, typy `whiteBorderTrim` a `resize`; výčty jako
  řetězce. Prism, Profiles i Backup čtou JSON s `UnmappedMemberHandling.Disallow` a povinnými parametry konstruktoru:
  **starší sestavení neznámé pole i neznámý řetězec výčtu odmítne** – to je mechanismus požadovaného odmítnutí.
- `ConverterConversion` už nese `JpegBackground`, `JpegProgressive`, `AvifSpeed`, `GifColors`; panel je nezobrazuje
  (U-04) a přenáší je beze změny.
- Rozšířená nastavení jsou modální okno nad skrytým panelem (U-05, `ConverterWorkspace.Layout.cs` `OpenAdvanced`).

### 2.2 Synapse (XML Feed Explorer)

Synapse používá `ImageConversionOptions`, `ImageResizeOptions`, `CropAnchor` a `WhiteBorderTrimOptions` (dialog
nastavení obrázků produktů, ImageDownloading, `XmlBackupContract`). Kontrakt záloh má allowlist vlastností
`ImageResizeOptions` „Mode Width Height Percent AllowUpscale Anchor PaddingColor“ ověřovaný testem
`--settings-xml-export`. Volby Synapse validuje `ImageProcessor.ValidateOptions` (`Validation.Options`).
Dialog Synapse nabízí režimy výčtem konkrétních hodnot, ne `Enum.GetValues`.

### 2.3 F-10 – reprodukce

`ImageTransforms.Resize` volá pro Pad `Extent(W, H, Gravity.Center, …)` bez ohledu na `Anchor`. Profil s režimem
Doplnit a kotvou „Vpravo dole“ tedy umístí obsah do středu. UI kotvu u Doplnit nenabízí, model ji ale nese.
Reprodukce je součástí testů C1 (pixelová kontrola umístění).

### 2.4 Fakta ze sondy Magick.NET 15.1.0 (lokálně, `artifacts/icc/probe`)

- K dispozici jsou filtry `Lanczos`, `Mitchell`, `Catrom`, `Triangle`, `Point`.
- `Gravity.Center` umístí obsah s posunem `floor(excess / 2)` – shodně s vlastním výpočtem kotvy.
- `Extent(MagickGeometry(-x, -y, W, H), barva)` umístí obsah na (x, y); kladné souřadnice geometrie ořezávají.
- Průhledná výplň po `Alpha(Set)` zůstane průhledná (roh `#00000000`, obsah zachován).

## 3. Architektonická rozhodnutí

### 3.1 Sdílené typy a Synapse

- `ImageResizeOptions`, `WhiteBorderTrimOptions` a `ImageConversionOptions` **nedostanou nové vlastnosti** (kontrakt
  záloh Synapse a jeho allowlist zůstávají beze změny).
- Výčty se rozšiřují jen připojením hodnot na konec: `ImageResizeMode` + `Cover`, `Stretch`, `AspectRatio`;
  `CropAnchor` + `Top`, `TopRight`, `Left`, `Right`, `BottomLeft`, `Bottom` (devět kotev v jednom modelu).
- Pevná cesta (`Validation.Options`, tedy Synapse a ImageDownloading) nové režimy i kotvy **odmítne**. Přijímá je jen
  validace kroků pipeline. Synapse tak nemůže novou hodnotu přijmout ani tiše ignorovat; jeho výsledky se nemění.
- Filtr převzorkování je vlastností kroku pipeline, ne sdílených voleb: pevná cesta i Synapse dál používají Lanczos.

### 3.2 Změna rozměrů (RH-005, RH-051, F-10)

`ResizeOperation` dostane vlastnosti s výchozími hodnotami (`Filter = Lanczos`, `Ratio`, `Fit`, `PadAnchor`). Režimy:

| Režim | Význam | Zákaz zvětšení |
| --- | --- | --- |
| None, Fit, Width, Height, Percentage, FillCrop | beze změny interpretace | beze změny |
| Pad | beze změny výpočtu; v pipeline umístění podle `PadAnchor` (F-10) | beze změny (plátno se smí zvětšit) |
| Cover | nejmenší měřítko, při kterém obraz pokryje W × H; bez ořezu. „Nejkratší strana N“ = Cover N × N | faktor omezen na 1 (jako Fit) |
| Stretch | přesně W × H bez zachování poměru – výslovná deformace | zvětšení v kterékoli ose bez povolení odmítnuto |
| AspectRatio | cílový poměr a : b se strategií (níže) | podle odpovídajícího režimu |

**Cílový poměr stran.** Poměr `a : b` (kladná konečná čísla, `a / b` v rozsahu 1 : 100 až 100 : 1). Volitelně jeden cílový
rozměr: šířka W (pak `H = round(W · b / a)`), nebo výška H (pak `W = round(H · a / b)`). Strategie (`Fit`):

- **Contain – zachování obsahu:** obraz se vejde do W × H (jako Fit); výstup má poměr vstupu. Vyžaduje cílový rozměr –
  bez něj by krok nic neměnil, takže je konfigurace odmítnuta.
- **Crop – ořez:** s rozměrem jako FillCrop W × H s kotvou; bez rozměru největší výřez poměru a : b uvnitř obrazu
  (měřítko 1, kotva).
- **Pad – doplnění:** s rozměrem jako Pad W × H s kotvou a výplní; bez rozměru nejmenší plátno poměru a : b obsahující
  obraz (měřítko 1).
- **Stretch – deformace:** s rozměrem jako Stretch W × H; bez rozměru se ponechá šířka nebo výška tak, aby se druhý
  rozměr zmenšil (nikdy nezvětšuje) – rozměry shodné s výřezem strategie Crop.

Bez cílového rozměru: pokud `w / h > a / b`, je vnitřní box `round(h · a / b) × h` a vnější `w × round(w · b / a)`;
jinak vnitřní `w × round(w · b / a)` a vnější `round(h · a / b) × h`. Vnitřní box se omezí na rozměr vstupu, vnější na
alespoň rozměr vstupu, oba na minimum 1 px. Krok se za běhu převede na odpovídající konkrétní režim, takže výpočty
nejsou duplicitní. Předvolby poměrů jsou v UI jen číselné zadání.

**Kotvy.** Jedna funkce posunu pro všechny operace: vodorovně Left = 0, střed = `excess / 2` (celočíselně, pro záporný
přesah symetricky), Right = `excess`; svisle obdobně. Pro tři původní kotvy je výsledek shodný s dnešním FillCrop.
Pro Pad se středem engine dál volá původní `Gravity.Center` (bitová shoda); ostatní kotvy používají `Extent` s posuny.

**F-10 a kompatibilita.** Pole `Anchor` u Pad nikdy nemělo účinek a profily ho mohou nést s libovolnou hodnotou (UI ho
skrývalo). Proto se jeho význam **nemění**: umístění doplnění je nová vlastnost kroku `PadAnchor` (výchozí střed),
v profilu pole `padAnchor` zapisované jen pro jinou kotvu než střed. Původní `anchor` zůstává uložen beze změny, takže
existující profily i pracovní konfigurace se načtou, zapíšou a převedou bajtově i pixelově stejně. Pevné volby (Synapse)
zůstávají centrované a `PadAnchor` neznají. (Původní návrh v C0 – přepsat skrytou kotvu na střed – byl během C1 nahrazen,
protože ztrácel uloženou hodnotu; test klasifikace nastavení SPB-07C.1 to správně odhalil.)

**Filtry (RH-051).** `ResampleFilter { Lanczos, Mitchell, Bicubic, Bilinear, NearestNeighbor }` → Magick `Lanczos`,
`Mitchell`, `Catrom` (Catmull-Rom), `Triangle`, `Point`. Filtr se uplatní jen při skutečné změně rozměrů (Fit/Width/…,
Cover, Stretch, AspectRatio); čisté posuny plátna a ořezy převzorkování nepoužívají.

### 3.3 Nové operace (RH-006, RH-028)

| Typ (`ImageEditOperationType` / JSON) | Parametry | Predikce |
| --- | --- | --- |
| `Crop` / `crop` | režim Okraje (L, T, R, B) / Obdélník (X, Y, Š, V) / Poměr (a : b + kotva); jednotka px nebo % | přesná |
| `AutoCrop` / `autoCrop` | režim Jednobarevné okraje (referencí je levý horní pixel) / Referenční barva / Průhledné okraje; tolerance 0–255; odsazení px | neznámá |
| `Canvas` / `canvas` | režim Přesně (W × H) / Relativně (±px) / Procenta / Poměr stran; kotva; výplň RGBA; menší plátno: Odmítnout / Oříznout | přesná |
| `Border` / `border` | 4 strany, px nebo %; výplň RGBA | přesná |

- Procenta: vodorovné hodnoty se vztahují k šířce vstupu operace, svislé k výšce; `px = round(hodnota · rozměr / 100)`
  (`AwayFromZero`). Souřadnice obdélníku mají počátek vlevo nahoře.
- Ruční ořez mimo obraz nebo s nulovým výsledkem **selže chybou**; výřez se nikdy tiše neposouvá ani nezmenšuje.
- Automatický ořez: pixel je pozadí, pokud se každý kanál RGBA liší od reference nejvýše o toleranci (režim Průhledné:
  alfa ≤ tolerance). Průhledný pixel tedy není „bílý“. Pokud je celý obraz pozadí, obraz zůstane beze změny a výsledek
  nese varování. Legacy `WhiteBorderTrimOperation` zůstává samostatně a beze změny chování; skenování hranic je sdílené.
- Plátno a okraje sdílejí jednu funkci (`ImageGeometry.Extend`: `Extent` s posunem z kotvy); výsledný rozměr se ověří
  proti limitům před alokací. Plátno a okraje obsah nemění: skládají se operátorem `Copy`, takže průhledná místa obsahu
  zůstanou průhledná. **Doplnit (Pad) zachovává historické chování**: `Extent` skládá obsah přes barvu výplně, takže
  průhledná místa obsahu převezmou barvu výplně – platí pro střed i pro novou kotvu (zjištěno sondou v C2, test).
  Výplň s alfou < 255 zapne alfa kanál; alfa zůstane až do kódování. JPEG pak průhlednost složí na pozadí JPEG
  (parametr formátu, výchozí bílá), formáty s alfou ji zachovají.
- Validace (i vypnutých kroků): konečná čísla, rozsahy, % ≤ 100, součet protilehlých okrajů ořezu < 100 %, platné
  výčty a barvy, rozměry plátna v limitech, kombinace režimu a jednotky.

### 3.4 Profil Prismu (kompatibilní rozšíření v2)

- Bez nové verze payloadu a bez migrace. Nová pole se zapisují jen při nevýchozí hodnotě (`filter`, `padAnchor`,
  `ratio`, `fit`; parametry nových operací v samostatných vlastnostech `crop`, `autoCrop`, `canvas`, `border`).
  Profil, který nové funkce nepoužívá, je bajtově stejný jako v IC-B.
- Starší sestavení (IC-B) profil s novými funkcemi odmítne díky `UnmappedMemberHandling.Disallow` a striktním výčtům.
  Ověřit testem proti sestavení IC-B (`artifacts/icc/icb-build`, lokální kopie).
- Sbalení na pevné volby se použije jen u výchozího pořadí bez funkcí IC-C (`PadAnchor` střed, filtr Lanczos, žádné
  nové režimy ani kotvy).

### 3.5 Organizace nastavení (RH-003, U-04, U-05)

- Nemodální panel ukotvený ve workspace místo modálního okna. Pracovní konfigurace vs. uložený profil: indikace
  neuložených změn, tlačítka Použít a Zrušit; dávka dostane neměnný snapshot při spuštění.
- Sekce: Úpravy obrazu (seznam kroků + editor vybrané instance podle typu) / Formát (kodek, kvalita, pozadí JPEG,
  progresivní JPEG, rychlost AVIF, barvy GIF – jen pro relevantní formát) / Metadata / Výstup.
- Volič kotvy 3 × 3 a výběr barvy s alfou jako znovupoužitelné ovládací prvky modulu v existujícím designu.
- **Upřesnění v C3:** panel je složený jednou a ukotvený vpravo v pracovní ploše (v úzkém okně zabere celou plochu,
  seznam se vrátí po zavření). Seznam, načítání i spuštění dávky zůstávají dostupné; dávka bere vždy *použité*
  nastavení (`Committed`), nikdy rozpracovaný koncept. Základní nastavení v postranním panelu (formát, kvalita,
  umístění výsledků) upravují tentýž koncept – formát určuje, které parametry U-04 panel ukáže – a Zrušit je vrátí
  také. Přepínání a ukládání profilů čeká na Použít nebo Zrušit. Během dávky je obsah panelu jen pro čtení a Použít
  je zakázané s vysvětlením. Esc = Zrušit, Ctrl+Enter = Použít (fokus v panelu). Zavření záložky a obnova dat jsou
  při otevřeném panelu odmítnuty stejně jako dříve u dialogu.

## 4. Implementační plán a bloky

| Blok | Obsah | Ověření |
| --- | --- | --- |
| C0 | Analýza, sonda, rozhodnutí, tento dokument | revize dokumentu |
| C1 | Engine: kotvy, filtry, Cover/Stretch/AspectRatio, F-10; model a profil Prismu pro změnu rozměrů | ImageProcessing, pixelové testy, bitová ekvivalence, Synapse, XML kontrakt, profily |
| C2 | Engine: Crop, AutoCrop, Canvas, Border; predikce; profil, záloha a obnova; odmítnutí starším sestavením | cílené testy enginu, profilů, záloh, dávky |
| C3 | UI: nemodální panel, editory podle instance, volič kotvy, barva, U-04 | UI testy, vizuální kontrola Light/Dark, DPI, malé okno |
| C4 | Kvalifikace, dokumentace, Release win-x64 do `artifacts/current`, report | regresní sady dotčených konzumentů |

## 5. Stav předání

### 5.1 Dokončeno

- **C0:** analýza, sonda Magick.NET, architektonická rozhodnutí (kap. 2–3), commit `0cca920`.
- **C1 – změna rozměrů a převzorkování:** `ImageResizeMode` + Cover, Stretch, AspectRatio; `CropAnchor` + 6 kotev
  (devět v jednom modelu); `ResampleFilter`, `AspectFit`, `AspectRatio`; `ResizeOperation.Filter/Ratio/Fit/PadAnchor`;
  `Validation.Resize` (pevná cesta nové hodnoty odmítá); `ImageGeometry` (posun kotvy, vnitřní/vnější box poměru,
  převod poměru na konkrétní režim, filtry); F-10 opraven pro kroky pipeline (`PadAnchor`), pevné volby beze změny.
  Profil Prismu: `filter`, `padAnchor`, `ratio`, `fit` jen při nevýchozí hodnotě; sbalení na pevné volby jen bez funkcí
  IC-C; české texty kroků (`GeometryText`). Panel: nové režimy jen v nabídce (plné editory v C3).
- **C2 – ořez, automatický ořez, plátno, okraje:** `CropOperation`, `AutoCropOperation`, `CanvasOperation`,
  `BorderOperation` (`ImageEditOperations.cs`), sdílené skenování hranic s legacy bílým ořezem (`Bounds<T>`, `CropTo`),
  varování při nenalezeném obsahu, přesná predikce (kromě automatického ořezu), popisy pro CSV. Profil: typy `crop`,
  `autoCrop`, `canvas`, `border` s parametry zapisovanými jen u svého kroku; kontrola úplnosti kroku.

### 5.2 Rozpracováno a zbývá

- **C3 – hotovo:** editory kroků Ořez (okraje / obdélník / poměr, px a %), Automatický ořez, Plátno, Okraje a
  doplňky změny rozměrů (předvolby poměru, strategie, cílová strana, filtr s nápovědou, kotva Doplnit); přepínač
  „Použít tento krok“; volič kotvy 3 × 3 (šipky, myš, přístupný název) a výběr výplně (bílá / černá / průhledná /
  vlastní barva s krytím; pozadí JPEG bez průhlednosti); U-04: progresivní JPEG, pozadí JPEG, rychlost AVIF, počet
  barev GIF jen pro svůj formát; předpokládaný rozměr, u automatického ořezu „neznámý“; nemodální panel (kap. 3.5).
  Tlačítko nového ručního ořezu je „+ Ruční ořez“, aby se nepletlo s „+ Ořez“ (bílé okraje, IC-B).
- Opravy nalezené v C3: (1) skryté rozbalovací seznamy, jejichž okno vznikne až po zobrazení stránky, WinForms
  přesune v kolekci ovládacích prvků – popisky a pole se rozházely; panel si drží zamýšlené pořadí a po každé změně
  viditelnosti ho obnoví (test kontroluje, že každé pole má nad sebou svůj popisek); (2) řádek rozvržení workspace
  má pevně 100 %, aby panel při velkém měřítku nepřesáhl okno; (3) titulek panelu má vlastní písmo – dřívější
  verze uvolňovala zděděné písmo a další otevření modulu hlásilo „Parameter is not valid“.
- **C4 – hotovo:** dokumentace (PRISM_AUDIT – doplnění po IC-C; ROADMAP – stavy RH, etapa IC-C, návrh grafického
  editoru ořezu pro IC-E; IMAGE_PROCESSING_ARCHITECTURE – kroky a geometrie; IMAGE_CONVERTER_USER_GUIDE – panel,
  kroky, výplň, kompatibilita profilů; SETTINGS_PROFILES_BACKUP – rozšíření v2 bez migrace), vyhodnocení verzí
  (kap. 5.6), sestavení do `artifacts/current` (kap. 5.5).

### 5.3 Testy C1+C2 (nově naměřené 8. 12. 2026)

- **Nové:** `RadimHub.ImageBatch.Tests --icc` 15/15 (F-10 – 9 kotev pixelově; pevné volby centrované a nové hodnoty
  odmítnuté; FillCrop 9 kotev; Cover/Stretch/zákaz zvětšení/zaokrouhlení; poměr stran 11 případů s predikcí; neplatné
  a vypnuté kroky, limit 100 : 1; 5 filtrů – rozdílné výsledky, nejbližší soused bez míchání barev, Lanczos krok =
  pevné volby; popisy; ruční ořez px/% a poměr s kotvou; chyby ořezu bez posunu; automatický ořez – shoda s legacy
  bílým ořezem, tolerance, odsazení, průhlednost ≠ bílá; jednobarevný a průhledný obrázek s varováním; plátno 9 kotev,
  relativní, %, poměr, odmítnutí/ořez menšího plátna, limity; okraje px/%, vlastní barva s alfou, pozadí JPEG,
  zachování alfy WebP/TIFF, skládání Pad vs. plátno/okraje; dávka s 5 kroky). `RadimHub.Tests --prism-icc` 8/8
  (profil IC-B bajtově beze změny i po průchodu modelem, nová pole jen při použití, nekonzistentní hodnoty odmítnuty,
  tvar záznamu IC-B nové hodnoty odmítá, texty, kroky C2 round trip, záloha a obnova, dávka přes
  `PrismConversionService` bez obrazovky Prismu).
- **Bitová shoda s IC-B:** lokální referenční program (`artifacts/icc/reference`) převedl 1224 kombinací (3 vstupy ×
  6 formátů × bílý ořez × 12 nastavení rozměrů včetně Pad s kotvami a FillCrop × pevné volby / `FromOptions` / ručně
  sestavené kroky) jednou s `RadimHub.ImageProcessing.dll` ze sestavení IC-B (`2862e7d`) a jednou s IC-C: **všech
  1224 SHA-256 shodných** (opakováno po C2).
- **Skutečné sestavení IC-B** (`artifacts/icc/icb-build`, kopie `artifacts/current` ze `2862e7d`) čte payloady
  zapsané testem: profil bez funkcí IC-C přijme, **všech 12** profilů s funkcemi IC-C (6 variant kroku změny rozměrů,
  4 nové typy, vypnutý krok) odmítne `InvalidDataException` (`artifacts/icc/oldbuild`).
- **Regrese konzumentů:** `RadimHub.ImageProcessing.Tests` 175/175; `RadimHub.ImageBatch.Tests` výchozí sada 36/39
  (stejná 3 známá nesouvisející selhání jako v IC-B: oprávnění k symbolickým odkazům 2× a registrace DragDrop),
  `--c4` 21/21, `--icb` 17/17, `--icb-pipeline` 3/3; `RadimHub.ImageDownloading.Tests --checks-only` (Synapse) 8/8 na
  prázdném adresáři (první běh na adresáři po předchozím běhu selhal 6× na `IdenticalExistingContent` – vlastnost
  testu, ne změny); `RadimHub.Tests` `--prism-pipeline` 9/9, `--prism-conversion` 4/4, `--settings-imageconverter`
  34/34, `--settings-integration` 13/13, `--settings-xml-export` 12/12 (allowlist `ImageResizeOptions` beze změny),
  `--image-workspace` 28/28, `--image-batch-ui` 25/25, `--image-batch-retry` 5/5.
- Během C1 test SPB-07C.1 odhalil, že původní návrh (přepsat skrytou kotvu Pad na střed) ztrácí uloženou hodnotu;
  nahrazeno vlastností `PadAnchor` (kap. 3.2), test beze změny prošel.

### 5.4 Sestavení a další krok

### 5.4 Testy C3 (nově naměřené 8. 12. 2026)

- **Nové:** `RadimHub.Tests --prism-icc --ui` 15/15 (8 modelových z C2 + 7 UI: editory čtyř nových kroků po
  instancích, vypnutý neplatný krok hlášen, limit 16; změna rozměrů – všechny režimy v nabídce, filtr a nápověda,
  Lanczos ve výchozím pořadí zůstává pevnými volbami, kotva Doplnit, poměr stran; volič kotvy – klávesy, hranice,
  myš, přístupnost; výplň s krytím; JPEG bez alfy; U-04 viditelnost pro 7 formátů a obnova; předpokládaný rozměr
  / neznámý; nemodální panel – koncept vs. použité, dávka se snapshotem, Esc, Ctrl+Enter, neplatný koncept,
  odmítnutí zavření a obnovy; snímky ve světlém a tmavém motivu včetně nejmenšího okna).
- **Upravené na panel místo dialogu a znovu spuštěné:** `--image-redesign` 19/19 (včetně měřítek 100–200 % a
  malých oken), `--prism-pipeline` 10/10, `--fluent-tabs` 1/1, `--settings-imageconverter` 34/34 (zmrazení při
  otevřeném panelu), `--module-design` – viz níže.
- **Regrese:** `--image-workspace` 28/28, `--image-batch-ui` 25/25, `--image-batch-retry` 5/5, `--prism-conversion` 4/4,
  `--module-design` 15/16 (jediné selhání viz níže; snímek záložky Výstup v panelu prošel).
- **Vizuální kontrola:** snímky `artifacts/icc/shots-c3` (lokální, Git je nepřenáší) – formát JPEG, poměr stran,
  každý nový krok, nejmenší okno; Light i Dark. Rozložení, popisky, kontrast a dosažitelnost Použít/Zrušit v pořádku.
- **Známé nesouvisející selhání:** `--module-design` „UI: sidebar … Workspace header version is stale“ – test
  kontroluje hlavičku Pathfinderu (Rozcestník) a shell; diff C3 mění jen modul ImageConverter a jeho testy.

### 5.6 Vyhodnocení verzí (bez změny podle zadání)

- **RadimHub.ImageProcessing** (0.1.1): nové veřejné typy a operace, rozšířené výčty a filtry → doporučení **MINOR**.
- **ImageConverter / Prism** (0.6.0): nové editory, nemodální panel, U-04, kompatibilně rozšířený profil →
  doporučení **MINOR** (spolu s nevydaným IC-B).
- **Shell, Profiles, Backup, Synapse (ImageDownloading, XmlFeedExplorer):** kód beze změny → vydání nevyžadují.
- Verze ani CHANGELOG se neměnily; vydání a merge do `main` jsou rozhodnutím uživatele.

### 5.5 Sestavení a další krok

- `artifacts/current`: Release win-x64, framework-dependent, ze zdrojů commitu `17bb3f8` (C4; po něm se měnila jen
  dokumentace). Příkaz: `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false
  --artifacts-path artifacts/icc/build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None
  -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/icc/publish`, poté zkopírováno do `artifacts/current`.
  Build bez chyb a varování, lock soubory beze změny; 235 souborů, stejná sada jako sestavení IC-B; SHA-256 všech
  souborů v `artifacts/current` shodné s výstupem publikace; `ProductVersion` nese `+17bb3f8…` (Shell 0.6.0, Prism
  0.6.0, ImageProcessing 0.1.1 – verze beze změny podle zadání).
- Sestavení se po publikaci nespouštělo na skutečných uživatelských datech (zadání: žádná automatická migrace ostrých
  dat; IC-C navíc formát dat nemigruje). Aplikace se během kvalifikace spouštěla jen v testech s izolovanými
  dočasnými daty. Ruční ověření v aplikaci zůstává na uživateli / review.
- Na jiném počítači je potřeba nové sestavení (Git `artifacts/` nepřenáší).
- Lokální pomocné výstupy v `artifacts/icc` (`build`, `publish`, `probe`, `reference`, `oldbuild`, `icb-build`,
  `dl-root*`, `shots-c3`, logy) nejsou potřeba k navázání; jsou regenerovatelné nebo jde o doklady testů.
- Neprovedeno: kompletní regresní sada RadimHubu (nejde o vydání; rozsah testů odvozen z diffu, kap. 5.3–5.4),
  fyzický přechod mezi monitory s různým DPI (ověřeno jen logickým měřítkem 100–200 %).
- **Doporučený další krok:** review IC-C; poté rozhodnutí uživatele o vydání verzí (5.6) a merge do `main`.
  IC-D nezahajovat bez dalšího schválení.
