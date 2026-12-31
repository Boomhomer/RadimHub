# RadimHub.ImageProcessing 0.1.0

Interní .NET 10 knihovna bez WinForms, Shellu nebo modulových Contracts.
Windows x64, 8bitové SDR JPG/PNG/WebP/AVIF/TIFF/BMP a statický GIF. Image Converter používá společný
dávkový engine přes nevizuální adaptér TaskService. D1 připravuje pracovní
seznam a nastavení; D2 napojuje skutečnou dávku, průběh a reporty.
16bitové PNG se při čtení převede na 8 bitů na kanál; s průhlednou barvou (`tRNS`) se odmítne.
API nezpracovává PDF, animace, HDR ani jinou vyšší bitovou hloubku.

## Dávky — fáze C

### Materializované dávky a retry — D2

### Stabilní namespace kořenů — D2d

Výsledek naplánované dávky vrací immutable `RootMap`. Pro retry ji předejte
novému requestu; **null znamená novou dávku s novým namespace**, nikoli retry:

```csharp
var retry = new ImageBatchRequest(selectedOriginalInputs, currentSettings, allOriginalPaths)
{
    RootMap = previousResult.RootMap
};
```

Ponechte také původní ImportRoot každého souboru. RootMap obsahuje všechny
labely původní dávky včetně nevybraných a vazbu na scoped fyzickou identitu
adresáře; neobsahuje handles. Retry nepřiděluje nové labely, takže první
vybraná položka z druhého `photos` zůstane v `photos (2)`. Změněný / neznámý
kořen se odmítne, bez přepsání nebo fallbacku. Nevybrané kořeny není potřeba
znovu otevírat, jejich labely zůstávají rezervované datovým snímkem. Původní
mapa se vrací i při preflight error / cancel po vytvoření plánu. Selhání ještě
před vytvořením plánu mapu nevytvoří; host musí uchovat předaný kontext.

UI uchovává mapu s každým výsledkovým řádkem a neztrácí ji ani při retry v jiném
výstupním režimu. Tree retry chyb bez společného kontextu odmítne s důvodem;
uživatel může vybrat chyby jedné původní dávky nebo spustit novou úplnou dávku.
Podrobnosti a regresní SHA-256 jsou v [reportu D2d](../../docs/IMAGE_CONVERTER_PHASE_D2D.md).
CSV quoting není ochranou před Excel vzorci; politika se v D2d potichu nemění.
Ověření a návrh řešení uvádí [CSV / Excel návrh](../../docs/IMAGE_CONVERTER_CSV_EXCEL_PROPOSAL.md).

### Původní kontrakt D2

`ImageBatchInput.ImportRoot` označuje výslovný soubor s importním kořenem.
Nelze kombinovat s rekurzí nebo adresářem; relativní cesta nesmí uniknout
z kořene. Kořen se znovu připne a jeho skutečná identita určuje label výstupu.
Nepřidávají se jiné děti složky. Původní dvouparametrový konstruktor requestu
zůstává; nový třetí argument `protectedSources` přidá další originály do stejného
chráněného poolu bez konverze. UI sem předá všechny zbývající připravené zdroje,
takže retry nesmí přepsat ani nevybraný či nepodporovaný originál přes hardlink.
Chybějící ochranný soubor odmítne plán; neignoruje se bez důkazu identity.

`ValidateBeforeProcessing=true` před prvním zápisem kvalifikuje existující
předky cílů a znovu inspektuje všechny konverzní vstupy. Nezakládá adresáře;
konverze používá tytéž otevřené streamy. Chybné obrazové vstupy vrátí Failed,
ostatní se mohou zpracovat. Chyba plánu či cílové kvalifikace vrátí Error před
první konverzí. Kontrola headeru není úplný decode ani předběžný příslib ACL,
volného místa nebo dostupnosti TxF při pozdějším publikování.

ImageBatchProgress obsahuje počty Completed / Skipped / Failed / Canceled
a Checking. Odběratel je synchronní; jeho výjimka se vrací jako strukturovaná
chyba až po drainu. Finished=Total není oprávnění k Dispose: směrodatný je
návrat celé operace. UI adaptér poskytuje neměnný snapshot přes GetProgress.

`ImageBatchCsvExporter.SaveAsync` přijímá neměnné řádky se zdrojem, výsledkem
a použitým nastavením a doplňující chráněné cesty. UTF-8 BOM, CRLF, středník,
všech 34 polí v uvozovkách, zdvojené vnitřní uvozovky, zachované nové řádky.
Původní rozměry / bajty jsou výslovně označené jako údaje z importu; výsledné
rozměry / bajty / doba pocházejí z konverze. Zápis je omezený na 64 MiB,
streamovaný do drženého temp ve stejném adresáři, flush a stejný guarded
no-replace publisher jako obrázky. Cíl musí být nový .csv v podporovaném
existujícím adresáři. Nikdy nepřepisuje ani předchozí report; nevyžaduje TxF.
Neúplný temp se uklidí přes vlastní handle. Při neurčité publikaci platí původní
pravidla C4, bez automatického cleanup či retry. Produkční SMB zůstává zakázané.
Export ani UI retry nezavádějí vlastní alternativní publikační algoritmus.

Pro přípravu seznamu slouží `ImageSourceCatalog.ScanAsync(inputs, progress, token)`.
Vrací neměnné popisy zdrojů (cesta, importní kořen, bajty, inspekce / chyba)
a počet fyzických duplicit. Znovu používá BatchPlan, jeho source locks, limity,
procházení a C4 kvalifikaci, bez vytváření výstupních adresářů nebo publikace.
Neplatný plán odmítne celý import; chyby inspekce jednotlivých existujících
souborů zůstanou u položek. Limit je 20 000; zrušení vyhazuje OCE až po cleanup.
Při dalším přidávání může host znovu předat stávající materializované soubory
a nové vstupy; vyřazené děti složky tak nepřidává zpět.

`ReadPreviewAsync(path, token)` stejným plánovačem bezpečně otevře jediný zdroj
a předá jej existujícímu konvertoru: orientace / sRGB, PNG Fit 640 × 420,
bez zvětšování, nejvýše 8 MiB zakódovaných bajtů. Nejde o plný decode všech
řádků, o publikaci ani o povolení nekvalifikovaného SMB. Všechny operace host
eviduje přes TaskService. `ImageProcessor.ValidateOptions` sdílí čistou
validaci s hostem; UI nevytváří vlastní pravidla geometrie.
Snímek katalogu není oprávněním k budoucí konverzi: dávka musí znovu otevřít,
naplánovat a ověřit všechny zdroje. Integraci popisuje
[report D1](../../docs/IMAGE_CONVERTER_PHASE_D1.md).

Host musí evidovat a awaitovat celou operaci včetně plánování a cleanup:

```csharp
var request = new ImageBatchRequest(
    [new ImageBatchInput(sourceFolder, Recursive: true)],
    new ImageBatchSettings {
        OutputDirectory = outputFolder,
        CollisionPolicy = BatchCollisionPolicy.Number,
        Conversion = ImageConversionPresets.ProductPhoto
    });
ImageBatchResult batch = await new ImageBatchEngine().RunAsync(request,
    cancellationToken: token);
```

Výchozí policy je Skip, dva pracovníci a fronta 8. Snímky vstupů/nastavení jsou
neměnné. Deduplikace používá Windows file ID; všechny zdroje jsou otevřené
a chráněné před prvním výstupem. Batch file API podporuje místní NTFS s běžnými
case-insensitive cílovými adresáři. TxF potřebuje pouze nahrazení již existujícího
místního NTFS cíle. Skip/Number i nový cíl pod Overwrite fungují bez TxF;
pozdní kolize nového cíle nezapíná replace. Nedostupnost TxF odmítne pouze
existující overwrite. Podrobnosti: [report C](../../docs/IMAGE_ENGINE_PHASE_C.md)
a [aktuální report C4](../../docs/IMAGE_ENGINE_PHASE_C4.md).
Výsledek vrací Canceled a stavy všech naplánovaných položek; dokončené soubory
zůstávají dokončené i při pozdějším zrušení dávky. Chyba plánu je `batch.Error`
a žádné výstupy; jednotlivé chyby jsou v `batch.Items`.

C4a–C4c oddělují schopnosti operací, scoped identity a UNC/mapované názvy.
**C4d zůstává otevřená:** produkční engine zatím nemá kvalifikovaný vzdálený
profil a dávkové SMB operace bezpečně odmítá. Interní loopback lab není povolení
libovolného NAS. Čtení case-sensitive místního zdroje je možné, pokud se při
plánování neobjeví nerozlišitelné cesty s různými ID; takový plán se nevynechá
potichu. Výstup nadále vyžaduje ověřená pravidla jmen.

Položka s `ImageErrorCode.PublicationUncertain` je Failed: není jisté, zda server
publikoval. Nesmazat temp/finální cestu ani automaticky neopakovat Number.
Diagnostika obsahuje možná umístění; při nedostupném serveru nelze slíbit
okamžitý úklid. TaskService tuto chybu neoznačí jako prosté Canceled.

## Jednotlivé obrazy

```csharp
var processor = new ImageProcessor();
var options = ImageConversionPresets.ProductPhoto;
ImageConversionResult result = await processor.ConvertFileAsync(
    inputPath, newOutputPath, options, cancellationToken);
if (!result.Succeeded)
    Console.WriteLine($"{result.Error!.Code}: {result.Error.Message}");
```

Budoucí downloader může předat stream:

```csharp
await using Stream download = await GetInputStreamAsync(cancellationToken);
await using Stream workingOutput = CreateOwnedWorkingStream();
var result = await processor.ConvertAsync(download, workingOutput,
    ImageConversionPresets.EnergyLabel, cancellationToken);
// Publikovat workingOutput lze teprve po result.Succeeded.
```

Ukázka jen vymezuje hranice; knihovna nestahuje soubory a nezakládá caller
streamy. Budoucí PDF renderer předá až bitmapový stream stránky, nikdy PDF.

## Kontrakt vstupů, výstupů a chyb

- `InspectAsync` ověří kontejner a native ping; nenahrazuje úplný pixelový
  decode v `ConvertAsync`. Výsledek Inspect popisuje jediný podporovaný obraz,
  rozměry načteného obrazu a po normalizaci EXIF orientace, zdrojovou hloubku,
  alfu, orientaci a barevné info. AVIF kontejnerové transformace může provést
  už native reader; neaplikují se podruhé.
- Caller streamy zůstávají otevřené i při chybě/zrušení. Začíná se na aktuální
  vstupní pozici; source/destination nesmějí odkazovat na stejná data a caller
  je během operace nesmí měnit. Obnova jejich pozice není garantována.
- Seekable vstup má omezený relativní view. Non-seekable se jednou spooluje do
  privátního DeleteOnClose souboru. Celý obraz se nepřenáší jako managed byte[].
- Výstup může být write-only/non-seekable. Encode nejprve dokončí vlastní
  omezený spool a pak jej kopíruje calleru. Při chybě tohoto kopírování může
  caller stream obsahovat část výsledku; není to atomická file publikace.
- File API otevře source bez sdílení zápisu/delete. Existující destination
  odmítne, včetně source/hardlink aliasu. Temp ve stejném cílovém adresáři,
  flush(true), File.Move bez overwrite. Závod o jméno má jednoho vítěze.
  Jde pouze o vytvoření nového cíle; další politiky nabízí dávkové API C.
  Výstupní adresář se také připne a ověří; neověřený remote save se nepovoluje.
- Chyba vrací `ImageProcessingError` s kódem, českým textem a případným
  technickým detailem. Wanted cancel vyhazuje OperationCanceledException
  s předaným tokenem; kontroluje se také po návratu native operace a I/O.
  Task se nedokončí a owned prostředky se nedisposují dříve, než skutečně
  skončí používaná práce. File.Move je commit point; pozdější cancel hotový
  soubor neodstraňuje.

## Obrazové parametry

Options a vnořené options jsou neměnné records. Kvalita 1–100 (mezi formáty
nesrovnatelná), PNG compression 0–9, WebP lossy/lossless s exact transparent RGB,
AVIF lossy s interním speed 8. JPEG používá neprůhledné zvolené pozadí, default
bílé. PNG/WebP/AVIF/TIFF zachovají alfu; resize používá alpha-aware Lanczos.

Režimy: None; Fit do max. šířky/výšky; přesná Width; přesná Height; Percentage;
Pad na přesný canvas; FillCrop se středovou kotvou. Default nepřidává upscale
ani crop. Fit/Pad bez AllowUpscale nechá obsah nejvýše původní; přesné režimy
vyžadující zvětšení vrátí InvalidOptions. Pad může zvětšit canvas bez zvětšení
obsahu. Limity se kontrolují i na mezilehlé resize rozměry. Žádné tiché
ignorování konfliktních width/height/percent nastavení.

WhiteBorderTrim je default off, threshold 250 a padding 2 px. Ořez vynechá
plně průhledné pixely a neprůhledné pixely se všemi RGB >= threshold.
Částečně průhledné pixely se počítají jako obsah. Pokud ořez žádný obsah
nenajde, zachová původní rozměry.
Ořez předchází resize; padding je původní obsah uvnitř mezí původního obrazu.

EXIF AutoOrient probíhá před geometrií. Embedded ICC se transformuje do sRGB;
RGB/Gray bez profilu mají zdokumentovaný předpoklad sRGB, linear RGB/Gray
se transformují. CMYK bez profilu se odmítá. AVIF PQ/HLG a nepodporovaná
neprofilovaná nclx barevnost se odmítají, nikoli přeznačují na sRGB.

Default Remove odstraní EXIF/IPTC/XMP/GPS a obnoví skutečný cílový sRGB profil.
Preserve zachová EXIF bez staré geometrie a thumbnail. PreserveGps=false
odstraní GPS a MakerNote, vynechá XMP/IPTC s explicitním warningem, aby se
v alternativních metadatech neschovaly souřadnice. PreserveGps=true je výslovný
opt-in: zachová GPS i XMP/IPTC, odstraní staré XMP geometry/orientation údaje.
Neznámé profily/8BIM se nezachovávají. PNG se sRGB ICC ukládá s preserve-iCCP.

## Limity a životnost

Default vstup 64 MiB, výstup 128 MiB, 32 MP, 16384 px na stranu, ICC 4 MiB,
metadata 8 MiB, kontejnerové položky 4096. Options `ImageProcessingLimits` mohou
tyto limity pouze zpřísnit. Velký nekomprimovaný obrázek může dosáhnout limitu
vstupních bajtů dříve než limitu pixelů; limit se netýká pouze paměti decode.
AVIF má navíc nejvýše 32 obrazových itemů a součet jejich deklarovaných pixelů
nejvýše čtyřnásobek hlavního obrazu (započítávají se i grid/alpha/thumbnail).
Tím se omezuje práce skrytá za malým hlavním obrazem; složité soubory nad tento
rozpočet se odmítnou i tehdy, když každý jednotlivý item limit splňuje.

Native inicializace je jednorázová, policy má map=0, Memory 192 MiB, Disk
512 MiB, Thread 1 a list length 32. Cache limity nejsou tvrdý limit procesu.
Dvě procesová admission místa omezují počet současných živých operací.
Knihovna nemá autonomní background službu ani fire-and-forget práci. Dávka má
vlastní awaitovanou bounded queue. Caller musí při ukončení awaitovat všechny
operace; modul je eviduje přes TaskService.
Process-wide config/cache adresář žije do exit; owned work spools do konce
konkrétní operace. Crash může zanechat procesový adresář v TEMP, knihovna
nesmetá cizí ani předchozí uživatelská data.

Preflight fail-closed odmítá neznámé kritické PNG chunky, komprimované AVIF
metadata, externí datové reference, šifrování a neznámé essential AVIF
properties (včetně dosud neimplementovaného clap). Nejde o univerzální AVIF
editor. Podporované kontejnerové podmnožiny mají skutečné pozitivní i negativní
testy. Změna enginu nebo rozšíření formátu vyžaduje jejich nové ověření.

[Distribuce a LGPL](../../docs/IMAGE_PROCESSING_DISTRIBUTION.md),
[technický report B](../../docs/IMAGE_ENGINE_PHASE_B.md).

### TIFF, BMP a GIF

Kontejner určuje signatura. Pro klasický TIFF kontrolujeme oba pořadníky bajtů, hlavní řetězec IFD, počet stránek, součet pixelů a BitsPerSample před dekódováním v Q8. Vícestránkový výstup TIFF respektuje volby transformací jednotlivých stránek a kompresi None/LZW/Zip. Streamové API s jediným výstupem požadavek na rozdělení odmítne. Dávkový engine publikuje jednotlivé stránky stejným chráněným postupem jako samostatné obrázky. `PageOutputs` obsahuje již publikované soubory i při neúplném zpracování. GIF podporuje jednu stránku a binární alfu. BMP používá běžné Windows DIB hlavičky.

[Soupis sestavení libheif](../../docs/evidence/image-converter-e1b/heif-library-members.txt) obsahuje dekodér libde265. Aplikační kontrola kontejneru dnes přijímá AVIF. Pro HEIC/HEIF je třeba odděleně kvalifikovat dekódování HEVC na čistém Windows, licence a distribuci kodeku, orientaci, bitovou hloubku a vícesnímkové kontejnery. Ověřený AVIF používá stávající balíček. Pro 16bitové pracovní TIFF by byla nutná samostatná kvalifikace enginu Q16 a jeho paměťových limitů.
