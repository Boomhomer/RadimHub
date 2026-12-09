# Návrh společné knihovny ImageProcessing

Stav: návrh z fáze A byl schválen a implementován ve fázi B v samostatné
knihovně [RadimHub.ImageProcessing](../src/RadimHub.ImageProcessing/README.md).
Skutečné kontrakty, omezení a ověření popisuje [report B](IMAGE_ENGINE_PHASE_B.md).
Podrobné návaznosti,
testy a akceptace jsou v [plánu](IMAGE_CONVERTER_PLAN.md).

Fáze C přidává UI-neutral `ImageBatchEngine` do téže knihovny a nevizuální
`ImageBatchTaskService` do modulu. Konkrétní identity, bounded frontu, publikaci
a podporované prostředí popisuje [report C](IMAGE_ENGINE_PHASE_C.md).
Bezpečný explicitní overwrite používá izolaci TxF na místním NTFS; nedostupnost
znamená odmítnutí bez fallbacku. C4 omezuje tuto závislost pouze na nahrazení
již existujícího místního cíle: Skip/Number a nový cíl pod Overwrite transakci
nevytvářejí. C4a–C4c a dostupné loopback testy popisuje [report C4](IMAGE_ENGINE_PHASE_C4.md).
C4d zůstává otevřená pro vzdálený server a výpadkové scénáře; veřejný engine
nemá kvalifikovaný remote profil. Neurčitý výsledek se označuje
PublicationUncertain, bez automatického cleanup/retry. Platformní omezení
i otevřená LGPL distribuční podmínka z B zůstávají výslovné.

## Projekty a reference

```text
RadimHub.Shell → stávající Core, Contracts, ImageConverter.Module, Rozcestnik.Module
ImageConverter.Module → Contracts + RadimHub.ImageProcessing
FileDownloader.Module (budoucí) → Contracts + RadimHub.ImageProcessing
PdfTools.Module (budoucí) → Contracts + RadimHub.ImageProcessing
RadimHub.ImageProcessing → ověřený Magick.NET-Q8-x64 + RadimHub.FileNaming (IC-E3, bez UI a závislostí)
```

`src/RadimHub.ImageProcessing/RadimHub.ImageProcessing.csproj` bude mít
`TargetFramework=net10.0` a `UseWindowsForms=false`, explicitně po importu
stávajícího Directory.Build.props. Nesmí odkazovat na Contracts (obsahují
WinForms), Shell, Core ani žádný modul. Neměnné vstupní/výstupní typy patří do
této knihovny. MagickImage a další nativní typy zůstanou interní.

Výjimka z dosavadního pravidla „modul → pouze Contracts“ se omezuje na přímou
referenci na tuto knihovnu. Modulové API 1 se nemění, žádný runtime registr,
dynamické pluginy nebo obecný refaktoring Shellu. Knihovna je bez UI, zatím
podporuje pouze Windows x64 kvůli zvolené nativní distribuci. Ve fázi B je nutné
explicitně ošetřit architekturu procesu hostitele a x64 publish (případná změna
PlatformTarget je integrace závislosti, nikoli změna modulového API).

Probe fáze A zůstává samostatný experiment mimo produkční solution. Ve fázi B
jsou knihovna a její testovací projekt součástí solution; Image Converter má
přímou referenci, která přenáší runtime assets a notices. Shell ani jeho projekt
se nemění. Windows x64 je kontrolováno při použití enginu; publish používá RID
win-x64. Knihovna má RuntimeIdentifiers=win-x64 pro stabilní locked restore
v běžném buildu i při explicitním publish RID.

## Návrh API

Implementované veřejné podpisy (token má také default hodnotu):

```csharp
Task<ImageInspectionResult> InspectAsync(Stream input, CancellationToken token);
Task<ImageInspectionResult> InspectFileAsync(string inputPath, CancellationToken token);
Task<ImageConversionResult> ConvertAsync(
    Stream input, Stream output, ImageConversionOptions options, CancellationToken token);
Task<ImageConversionResult> ConvertFileAsync(
    string inputPath, string outputPath, ImageConversionOptions options, CancellationToken token);
```

Options jsou neměnné records s validací celku: čtyři formáty; formátově
specifické quality/compression/lossless; resize mode, width/height/percent,
AllowUpscale (default false), Fill/Crop anchor (center), padding/background;
WhiteBorderTrim (default off, threshold, safety padding); metadata policy;
target sRGB. Od IC-B (B3) lze místo pevných voleb rozměrů a ořezu předat
`ImageEditPipeline` – uspořádaný seznam typovaných kroků (`WhiteBorderTrimOperation`,
`ResizeOperation`, stabilní ID, zapnutí, nejvýše 16), validovaný před konverzí,
s kontrolou limitů po každém kroku; pevné volby pak musí být vypnuté. Příprava
(dekódování, orientace, sRGB) a závěr (metadata, kódování, validace) zůstávají
pevné. Viz [PRISM_IC_B.md](PRISM_IC_B.md), kap. 4. Žádné WinForms Color/Bitmap — barva jako vlastní RGBA value type.
JPEG quality 1–100, PNG compression 0–9, WebP lossy/lossless; AVIF pouze lossy
v nabídce první verze. Hodnoty quality se mezi formáty nesrovnávají.

Inspection vrací skutečný formát, rozměry, počet obrazů, zdrojovou bitovou
hloubku, alfa/barevný prostor, profil a podporovanost s důvodem. Conversion
vrací status, naměřené rozměry/velikost/dobu a případné warnings, bez nativního
objektu. Chyby mají kód (UnsupportedFormat/Animation/BitDepth, InvalidOptions,
InvalidImage, MissingColorProfile, ResourceLimit, Io, Collision…), srozumitelný
text a technický kontext. Cancellation je `OperationCanceledException` svázaná
s požadovaným tokenem; dávka z ní vytvoří stav Canceled. Úspěch není vrácen před
skutečným skončením kódu a uvolněním vlastněných prostředků.

Rozšíření IC-E (Prism, RH-023, RH-025, RH-045, RH-042; všechna aditivní, výchozí cesty beze změny):

- IC-E1: `ImagePreviewRenderer` s `ImagePreviewRequest` a `ImagePreviewKind` (Original, Result, StepInput) vrací
  `ImageRenderedPreview` – výsledek zakódovaný stejnou cestou jako dávka a zpětně dekódovaný pro zobrazení (zmenšený
  nad 4 Mpx); nic nezapisuje, chyby vrací jako výsledek, zrušení vyhazuje výjimku.
- IC-E2: `CropGeometry` (`Area`, `FromArea`) a `ImageCropArea` převádějí ruční ořez mezi parametry kroku a obdélníkem
  ve skutečných pixelech vstupu kroku (grafický editor v Prismu).
- IC-E3: `ImageBatchSettings.Naming` (`ImageOutputNaming`: šablona `FileNameTemplate` z FileNaming, počátek a počet
  číslic, datum dávky) a `ImageBatchInput.Ordinal`; názvy se tvoří při plánování před konverzí, `{Width}`/`{Height}` jen
  s předem známými rozměry (jinak odmítnutí předem). `null` zachovává dosavadní názvy.
- IC-E4: `ImageBatchEngine.PreviewAsync` vrací `ImageBatchPreview` (plánované cíle, kolize, rozměry, chyby) bez zápisu
  a bez rezervací (`OutputPlanning` v režimu bez rezervace); následná dávka plánuje znovu.

IC-F: plánovač výstupů (`OutputPlanning.Assign`) při politice Skip přeskočí položku, jejíž volný název mezi kontrolou
a rezervací zarezervovala jiná běžící operace (dřív ji očísloval); Number a Overwrite v této situaci číslují jako
dosud. Interní háček `BatchTestHooks.BeforeReserve` umožňuje tento souběh testovat deterministicky. Měření IC-F:
snímek podkladů relace žije jen s relací; souběžné dávky s grafikou nemají souhrnný strop spravované paměti (každá
nese vlastní snímek), nativní práci omezuje globální admission 2 sdílená náhledy i konverzemi.

IC-E6 (RH-074) přidalo aditivně `ImageSourceItem.LastWriteUtc`: čas poslední změny souboru zjištěný při inspekci
katalogem (null u položky bez inspekce). Prism ho ukládá do pracovního seznamu, aby po obnově poznal změněný zdroj;
metadata katalogu ani tato hodnota nejsou oprávněním ke konverzi (dávka každý vstup znovu kontroluje).

## Streamy, nativní prostředky a dočasné soubory

- Caller streamy knihovna nikdy nezavírá. Caller je nesmí během operace měnit,
  přepozicovat ani dispose. Operace začíná na aktuální pozici a může ji posunout;
  po úspěchu ani chybě se neslibuje její obnova. Pro preflight a decode se vrací
  na interně zapamatovaný začátek, ne automaticky na absolutní pozici nula.
- Nevyhledávatelné vstupy budou jednou streamovány do privátního omezeného
  dočasného souboru; samostatný limit bytes a zrušení už při spoolování.
  Žádné implicitní načtení celého vstupu do byte[] / MemoryStream. Seekable
  vstup musí po dobu preflight/decode představovat stejné bajty.
- Výstupní stream je pracovní cíl calleru. Při chybě/zrušení může obsahovat
  neúplná data a knihovna neslibuje rollback libovolného streamu. Caller jej
  publikuje teprve po úspěchu. Streamová API nepovažovat za atomický file save.
  Ověřit i výstup pouze pro zápis a nevyhledávatelný výstup; podle požadavků
  kodeku použít omezený vlastní spool, nebo vrátit předem jasnou validační chybu.
- File API otevře vstup jako skutečný soubor, porovná identitu s cílem a
  pracuje s CreateNew temp v cílovém adresáři. Následuje dokončení zápisu,
  flush a atomické přejmenování bez přepsání. Temp se uklidí v finally až po
  skutečném návratu enginu. Výchozí chování je nikdy nepřepsat cíl.
- V C přibude politika číslování a explicitního overwrite se znovuověřením
  kolizí a všech zdrojů dávky. Atomický publisher z B se znovu použije;
  částečně zapsaný temp nesmí poškodit původní existující cíl. Identita zdrojů
  vyžaduje kanonické cesty i Windows file ID pro hardlinky/reparse aliases,
  nikoli pouze porovnání textových cest. Závody s externími změnami adresářů
  je nutné vyřešit při návrhu publisheru a ověřit v C, ne slíbit bez testů.
- Každá operace má vlastní MagickImage; žádný sdílený měnitelný obraz mezi
  pracovníky. Všechny obrazy, profily/pixel views s IDisposable a vlastní
  streamy jsou v using/finally. Caller streamy do finally/dispose nepatří.

## Preflight a pořadí operací

1. Validovat options, vstupní/výstupní stream capabilities a cestu. Detekovat
   signaturu a povolit pouze JPG/PNG/WebP/AVIF, nepoužívat neověřenou příponu.
   Soubor otevřít přes stream; nepředávat nedůvěryhodný řetězec jako speciální
   ImageMagick pseudo-cestu typu `https:`, `@file` nebo `label:`.
2. Omezený header/container preflight, bezpečná 64bitová aritmetika šířka × výška,
   vlastní limit pixelů a počtu obrazů. PNG IHDR depth a acTL; WebP anim flag / ANIM;
   AVIF brands + image/sequence vlastnosti. MagickImageInfo kolekce je užitečná,
   ale sama nestačí: A prokázala jediný snímek u APNG. AVIF s primary still +
   sekvencí může preferovat primary still; takový kontejner musí být odmítnut,
   i když reader vrací jednu položku. Nepoužívat FrameCount=1 jako způsob detekce.
3. PNG >8 bitů a AVIF >8 bitů v Q8 odmítnout před pixelovým decode. Kontrola
   dekódované `Depth` sama ztrátě nezabrání: Q8 může uvádět 16, ale držet 8bitové
   samples. HDR / transfer characteristics PQ/HLG odmítnout bez schváleného
   color/tone-mapping postupu. Preflight musí být bounded i při škodlivém kontejneru.
4. Decode, zachytit warnings i exceptions; poškozený částečně dekódovaný JPEG
   není tichý úspěch. EXIF AutoOrient ještě před jakýmkoli výpočtem rozměrů.
5. TransformColorSpace do sRGB podle embedded ICC (nikoli pouhé přiřazení
   ColorSpace). Neprofilovaný RGB má dokumentovaný předpoklad sRGB;
   neprofilovaný CMYK má standardně jasnou chybu. Případný explicitní fallback
   profil vyžaduje zvolenou a zdokumentovanou politiku, ne odhad beze zprávy.
6. Volitelný bílý ořez (před resize, alfa se nesmí zaměnit za světlý obsah),
   bezpečný padding, pak jeden ze sedmi resize režimů. Zachovat poměr stran,
   výchozí fit bez upscalingu/ořezu; konfliktní požadavky odmítnout. Při změně
   velikosti otestovat správné zacházení s alfou, aby nevznikaly tmavé halo hrany.
   *Doplnění IC-C:* v řaditelné pipeline (`ImageEditPipeline`, nejvýše 16 kroků) jsou typy kroků
   `WhiteBorderTrim`, `Resize`, `Crop`, `AutoCrop`, `Canvas`, `Border`. Krok změny rozměrů má navíc režimy
   `Cover`, `Stretch`, `AspectRatio`, filtr převzorkování (`ResampleFilter`, výchozí Lanczos) a kotvu
   doplnění `PadAnchor`; kotvy jsou jeden model o 9 hodnotách (`CropAnchor`, rozšířený jen na konci). Pevné
   volby (`ImageConversionOptions`, Synapse) nové hodnoty odmítají a dávají bitově shodné výsledky jako dřív.
   Geometrie sdílí `ImageGeometry` (posun z kotvy, poměr stran, kontrola limitů před alokací); plátno a okraje
   skládají obsah operátorem `Copy` (průhlednost obsahu zůstane), Doplnit zachovává historické skládání přes
   výplň. Validace kontroluje i vypnuté kroky. `PredictSize` je přesná pro všechny kroky kromě ořezu bílých
   okrajů a automatického ořezu (výsledek „neznámý“). Automatický ořez bez nalezeného obsahu nechá obraz beze
   změny a přidá varování. Skrytá barva zcela průhledných pixelů se v automatickém ořezu nikdy neporovnává:
   vůči průhledné referenci rozhoduje jen alfa (≤ tolerance), zcela průhledný pixel nikdy neodpovídá viditelné
   referenci (IC-C5, P3-02). Ořez na poměr stran bez cílového rozměru je čistý výřez v měřítku 1 (ověřeno v IC-C5).
   *Doplnění IC-D:* typ kroku `Overlay` (`OverlayOperation`, připojen na konec výčtu) vkládá rastrový podklad
   `ImageAsset`. Podklad vzniká jen přes `ImageAsset.LoadAsync` stejným preflightem, dekódováním, kontrolou varování,
   orientací a převodem do sRGB jako konverze (limity ≤ 4 MiB, ≤ 4096 px, ≤ 16 Mpx, volající je smí jen zpřísnit);
   drží SHA-256 zakódovaných dat a neměnné pixely RGBA, každé použití si vytvoří vlastní nativní kopii (bez sdíleného
   stavu mezi pracovníky). Pipeline nese podklady (`WithAssets`, `RequiredAssets`); zapnutý krok bez podkladu je
   `InvalidOptions` před konverzí i před dávkou, rovnost pipeline podklady ignoruje. Velikost grafiky (původní, px,
   % obrázku podle reference, % podkladu) vždy zachová poměr stran podkladu, kotva 9 hodnot, odsazení px nebo %
   (příslušné nebo kratší strany) míří od okraje dovnitř, krytí násobí alfu, skládání operátorem *Over*. Přesah je
   ve výchozím stavu chyba, oříznutí jen výslovně; grafika zcela mimo obraz při oříznutí přidá varování. Plátno
   se nemění, `PredictSize` krok propouští. *IC-D7:* dekódované podklady jedné pipeline mají souhrnný limit
   `ImageEditPipeline.MaxAssetPixels` = 32 Mpx (limit pixelů jednoho obrázku, ≈ 122 MiB RGBA; stejná instance ve více
   krocích se počítá jednou), kontrolovaný ve `WithAssets` a `ValidateAssets`; volající, který zná rozměry (Prism),
   ho ověří ještě před dekódováním. Engine podklady necachuje; snapshot žije s požadavkem.
7. JPEG kompozice do zvoleného pozadí; WebP/PNG/AVIF zachování alfa. Upravit
   metadata: default odstranit EXIF/IPTC/XMP/GPS a obnovit potřebné barevné
   informace (Strip by jinak odstranil také ICC). V režimu Preserve odstranit
   nebo normalizovat orientaci a neplatné rozměrové tagy; politiku GPS v tomto
   režimu výslovně popsat uživateli. Výchozí režim GPS nezachovává.
8. Encode, zkontrolovat token i po nativní operaci a po zápisu, publikovat
   výhradně úspěšný kompletní soubor. *Doplnění IC-D (RH-024):* volitelná cílová velikost (`ImageTargetSize`,
   `ImageBatchSettings.TargetSize`, přetížení `ConvertAsync`) jen pro JPEG, ztrátový WebP a AVIF. Úpravy proběhnou
   jednou; každý pokus kóduje vlastní klon hotového obrazu do paměti: počáteční kvalita, minimální kvalita, pak
   půlení intervalu (uložený výsledek je vždy naměřené vyhovující kódování; půlení předpokládá růst velikosti
   s kvalitou, u nemonotónního WebP/AVIF tedy nemusí najít nejvyšší vyhovující kvalitu; při minimu nejvýše o 5 % nad
   limitem zkusí ještě tři vyšší kvality – IC-D7); pokus nad limitem výstupu enginu se počítá jako příliš velký
   a hledání pokračuje;
   volitelné zmenšení odhadem z naměřené velikosti (poměr zachován, nikdy nezvětšuje, minimum měřítka); nejvýše
   30 pokusů, deterministicky. Nesplnění: nejmenší výsledek s varováním, nebo `TargetSizeNotMet` bez zápisu.
   Diagnostika `ConvertedImage.TargetSize`; CSV dávky má pět sloupců na konci. Vícestránkový výstup ji nepodporuje. PNG může standardní ICC sRGB nahradit
   platným sRGB chunkem; to není ztráta barevné informace. Pokud je požadován
   přesný ICC payload, A ověřila png:preserve-iCCP pro čtení i zápis.

## Resource policy a rušení

ResourceLimits, inicializace/policy a temp directory jsou stav nativního enginu
pro celý proces. Nesmí se přepínat podle jednotlivé položky nebo modulu.
Knihovna je inicializuje jednou pod zámkem s jednotnou procesovou konfigurací;
neslučitelné další požadavky musí odmítnout, nikoli globální konfiguraci přepsat
za chodu jinému modulu. Probe mění limity pouze v oddělených procesech.

Výchozí návrh z měření A: dva pracovníci, max. 32 MP / 16384 px na stranu,
cache Memory 192 MiB, map 0, Disk 512 MiB, vlastní max-input/profile/spool limity.
Jde o počáteční kandidáty k ověření v B/C, nikoli o garanci maximální paměti
procesu. `Area` je hranice pro spill na disk, ne odmítnutí pixelů. Kodeky mohou
alokovat mimo cache. Balíček není OpenMP varianta; ResourceLimits.Thread=1
a webp:thread-level=false nezaručují jediný thread uvnitř všech delegates.
Případný tvrdý limit RAM/času a okamžité přerušení opaque kodeku vyžadují
samostatný worker proces, což by byla architektonická změna k dalšímu rozhodnutí.

Probe doložil pre-cancel, zrušení async stream I/O a kooperativní progress
callback v nativním resize a AVIF zápisu. Nemá být vyvozena konstantní latence
uvnitř volání libheif/aom. Token ověřovat před/po operacích a v progress callbacks
nastavovat Cancel; z callbacků nevyhazovat výjimky přes native boundary. Nevázat
dispose na pouhé dokončení WaitAsync/timeoutu. Dávka musí čekat na všechny
pracovníky a jejich callbacky; teprve pak může vrátit výsledek.

## Napojení fronty a TaskService ve fázi C

UI-neutral batch types a bounded runner mohou být v knihovně; knihovna nesmí
znát ITaskService. Modul spustí jedinou sledovanou operaci přes
`context.Tasks.Start(..., async (token, progress) => await batch.RunAsync(...))`.
Uvnitř runner await všech pracovníků. Preview/preflight běžící na pozadí musí
být rovněž evidované nebo zahrnuté do vlastního awaitovaného ShutdownAsync.
Žádné async void nebo fire-and-forget úlohy. Nastavení jsou snapshot při startu.
Navigace modulů neukončuje práci. Shell se při dlouhém native návratu zachová
podle stávajících ochran, žádné oslabování CanDispose/IsQuiescent.

## Připravenost pro další moduly

D2 rozšiřuje obecné dávkové modely o materializovaný ImportRoot a samostatné
ProtectedSources. Plánovač znovu ověří kořeny, nepustí relativní únik ani
změněnou složku a drží také originály mimo konverzní podmnožinu (retry).
Volitelný preflight před konverzí používá tytéž připnuté streamy a kvalifikaci
úložiště; UI nepřebírá tuto logiku. CSV report je datový export dávkových modelů
bez znalosti obrazovky, s původním publisherem a striktním no-replace.
Veřejné podpisy a omezení jsou v [API README](../src/RadimHub.ImageProcessing/README.md).
Žádný nový projekt, reference na UI, modulové API ani systémová služba nevzniká.

D2d přidává datový kontext RootMap pro již naplánovanou dávku. Původní fyzická
identita kořene a jeho přidělený label jsou neměnné a znovu ověřené při retry;
ochranné soubory již nepřidělují výstupní labely. Konkrétní opravu, důkazy
a samostatný návrh Excel CSV politiky popisuje [report D2d](IMAGE_CONVERTER_PHASE_D2D.md).

- Produktové fotografie: JPG, bílé pozadí, WhiteBorderTrim threshold 250 + 2 px,
  fit do 1000 × 1000, bez upscalingu, quality 90.
- EPREL štítek: vstupní stream od downloaderu, JPG, bílá, quality 80, no resize.
- Informační list PDF: engine se nepoužije. Budoucí PDF Tools nejprve samostatně
  vyrenderuje stránku; obrazová knihovna přijme bitmapový stream. V tomto zadání
  nevzniká renderer, downloader ani jejich závislosti.
