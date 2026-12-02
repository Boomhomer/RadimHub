# G6.1 – společný engine stahování obrázků

`RadimHub.ImageDownloading` přijímá dávku produktových požadavků, omezuje
síťové přenosy, validuje originály a publikuje soubory. `RadimHub.FileNaming`
řeší šablony, číslování a adresářové komponenty bez sítě a souborových operací.
`RadimHub.ImageProcessing` poskytuje preflight, dekodér s limity a bezpečné
publikování. Jeho stávající konverzní kontrakt zůstává stejný. Existující
`ProductImageSource` a `SearchImage` obsluhují dosavadní náhledy samostatně.
Shell distribuuje nové knihovny bez změny UI a bez závislosti enginu na Shellu,
WinForms, XML katalogu či `TaskService`.

## Kontrakt

```csharp
using RadimHub.FileNaming;
using RadimHub.ImageDownloading;

var settings = new ImageDownloadSettings(
    Naming: new(Template: "{SKU}_{EAN}", Fallback: "InternalId",
                Layout: ImageDirectoryLayout.SupplierProduct),
    Collision: DownloadCollision.Conflict);

await using var engine = new ImageDownloadEngine(settings);
var batch = await engine.DownloadAsync(
    [new("row-17-main", "https://cdn.example/product-image",
         new(ProductId: "row-17", Ean: "000042", Sku: "Lamp", InternalId: "A42"),
         Supplier: "Ateliér", Role: ImageRole.Main, Provenance: new("import", "17"))],
    outputRoot, progress, cancellationToken);
```

`ImageDownloadSettings.Validate()` kontroluje konfiguraci verze 1. Engine
přijímá jednu aktivní dávku na instanci, mezi dávkami opět používá HTTP klienta.
Před přijetím se ověřuje rozpočet, jednoznačná ID a kopírují vlastní hodnoty a
provenance. Navazující host může použít `IDownloadedImageProcessor` nad
publikovaným originálem. G6.1 originál zachovává a postprocessing nespouští.

`ImageDownloadProgress` hlásí stavy po ID a souhrn přenesených bajtů,
aktivních spojení a hotových, přeskočených, chybných a zrušených položek.
Přenos průběžně hlásí známou délku, pokud ji HTTP transport poskytl. Sdílený
přenos hlásí průběžné bajty pod ID prvního požadavku, fáze a koncový stav má
každý požadavek. Zprávy mohou přicházet z více pracovníků. Budoucí konzument
`TaskService` může použít `Finished / Total` a má vyčkat na dokončení
`DownloadAsync`, které zahrnuje ukončení pracovníků a úklid jejich handle.
`DisposeAsync` zruší aktivní dávku a vyčká na ni před uvolněním klienta.
Již potvrzené výstupy zůstávají po zrušení evidované jako dokončené.

`ImageDownloadBatch.Results` je v pořadí vstupu. Výsledek podle dostupnosti
obsahuje skutečný formát, rozměry, snímky, úroveň validace, velikost, SHA-256,
počet pokusů, dobu, cestu, vazby duplicit a provenanci. `PublishedOwnFile`
vyjadřuje nově publikovaný soubor. Stav `ExistingIdentical` znamená ověřený
dříve existující soubor. `PublicationUncertain` zachovává nejistý výsledek
procesu publikace bez automatického opakování.

## Formáty originálů

Formát a přípona vycházejí z obsahu. Hlavičky HTTP a název URL slouží pouze
k transportu. Uvedené schopnosti náhledu a převodu se týkají existujícího
ImageProcessing a jeho podporovaných variant.

| Originál | Přípona | Validace, rozměry a snímky v G6.1 | Náhled / dekódování / konverze ve stávajícím enginu |
| --- | --- | --- | --- |
| JPEG | `.jpg` | Kontejner, ukončený scan, 8bitové pixely, profil, jeden obraz | Ano pro podporovaný JPEG. Bez MPO. |
| PNG | `.png` | Chunks, CRC, pixely a profil, jeden obraz | Ano do 8 bitů. Bez APNG. |
| WebP | `.webp` | RIFF a VP8/VP8L, dekódované pixely, jeden obraz | Ano pro statický WebP. |
| AVIF | `.avif` | BMFF, vazby položek, deklarované rozměry a dekódování pixelů | Ano pro podporovaný statický 8bitový SDR AVIF. |
| TIFF | `.tif` | Řetězec IFD, součet pixelů a dekódování každé stránky, nejvýše 32 | Ano do 8 bitů. Náhled první stránky, export stránek dle dosavadního enginu. |
| BMP | `.bmp` | Podporovaný DIB, rozměry a dekódované pixely | Ano pro podporované DIB varianty. |
| GIF | `.gif` | Rozměry plátna i snímků, dekódování všech až 32 snímků, zachování animace | Statický GIF ano. Animovaný se v G6.1 uchová, konverzní vstup jej nadále odmítá. |
| HEIC / HEIF | `.heic` | **Kontejner a rámování HEVC.** Lokální obrazové extenty, 8bitová konfigurace, VPS/SPS/PPS, rozměry, výřez a NAL jednotky. Bez sekvencí a dělených obrazových extentů. | Stávající engine nenabízí HEIF náhled, dekódování ani konverzi. Úroveň `Container` nedokládá dekódovatelnost každého pixelu. |
| ICO | `.ico` | Adresář a úplnost každé položky, dekódování vložených PNG nebo velikost nezkomprimovaných 32bitových DIB pixelů a masky, nejvýše 32 položek | Specializovaná validace G6.1. Stávající engine nemá ICO v náhledu ani konverzi. |
| SVG | `.svg` | `SafeSvg` pro omezenou podmnožinu statických prvků. Volitelné rozměry z explicitní velikosti viewportu. | Validace XML. Náhled, vykreslení a konverze SVG jsou mimo tuto etapu. |

Maximální rastrový rozměr je 16 384 a pracovní limit 32 milionů pixelů.
Existující globální admission omezí nativní dekódování na dvě souběžné
operace. Použije se stejná nativní politika kodeků, 192 MiB paměti, 512 MiB
diskové cache, maximálně 4 MiB barevného profilu, 8 MiB metadat a 4 096
strukturálních položek. Všechny přijaté originály se publikují byte-for-byte.

### SVG

`XmlReader` zakazuje DTD, externí resolver, processing instructions a externí
entity. Povolené prvky jsou SVG kořen, skupiny, jednoduché geometrické objekty
a textové popisy. Atributy jsou explicitně povolené podle názvu a hodnoty.
Zakázané jsou `script`, event handlery, `foreignObject`, vkládané obrázky,
`href` včetně XLink, externí styly, fonty, CSS `url()` a import. Konzervativní
podmnožina odmítá i lokální reference a SVG se stylesheetem. SVG validátor
nemá síťový výstup a dokument zůstává ve vstupních bajtech.

Rozpočty jsou 4 MiB vstupu, 1 Mi znaků, hloubka 32, 2 048 XML uzlů,
32 atributů na uzel, 8 192 znaků na atribut a 8 192 číselných operací
geometrie. Validace se týká bezpečné struktury a limitů. Výsledek
nepředstavuje důkaz vizuálního vykreslení všech geometrických atributů.

## Síť, fronta a rozpočty

Výchozí je HTTPS s běžným ověřením TLS. Volbu `AllowPublicHttp` lze
zapnout pro veřejné HTTP bez query. HTTPS přesměrování na HTTP je zakázané
i v tomto režimu. Při překročení hranice autority se původní query
nepřenáší do nového požadavku. Každý hop vytváří čistý GET bez cookies,
autentizace, proxy a automatického přesměrování. Serverem výslovně zadané
nové HTTPS URL s jeho vlastním query je podporováno. Běžné výsledky uvádějí
pouze autoritu URL, bez cesty, query a fragmentu.

Produkční `ConnectCallback` vyhodnocuje nové DNS odpovědi a odmítá celý
návrh, pokud obsahuje privátní nebo speciální adresu. Konkrétní ověřená
IP adresa se použije přímo pro TCP socket a ověří se jeho skutečný peer.
Validace probíhá při každém novém spojení včetně spojení na CDN. Již
otevřená spojení drží ověřeného peera a mají rezervovanou životnost dvě
minuty. Lokální a nepovolené protokoly a doslovné neveřejné adresy se
odmítají před připojením. Interní dodavatelské sítě jsou blokované.

| Parametr | Výchozí | Maximum |
| --- | ---: | ---: |
| Požadavky v dávce | 10 000 | 20 000 |
| Souběžné přenosy / na hostname | 4 / 2 | 8 / 8 |
| Timeout spojení / pokusu | 10 s / 30 s | 30 s / 120 s |
| Opakování po prvním pokusu | 2 | 3 |
| Minimální prodleva před opakováním | 250 ms | 5 s |
| Přesměrování | 5 | 8 |
| Přijatý obrázek po HTTP dekompresi | 32 MiB | 64 MiB |

Rozpočet metadat dávky je 16 milionů UTF-16 kódových jednotek. URL
má nejvýše 8 192 znaků a HTTP hlavičky nejvýše 32 KiB. Přenos čte bloky po
64 KiB, kontroluje známou délku i skutečně přijaté bajty po dekompresi a
proudově počítá SHA-256. Zrušení ukončí čtení, připojování i čekání na
opakování. Opakování se týká přechodných síťových selhání, timeoutů a HTTP
408, 429, 500, 502, 503 a 504. Zvyšuje se prodleva se složkou jitteru,
`Retry-After` se dodrží maximálně do 15 s. Při delším požadavku serveru
se pokus neopakuje. Chybný certifikát, permanentní HTTP stav a neplatný
obraz se neopakují.

Fronta seskupí přesně stejné vstupní řetězce URL. Zpracovává okna o počtu
pracovníků a publikuje mezi okny v deterministickém pořadí první URL,
uvnitř skupiny v pořadí vstupu. Platí omezení na hostname i na každém
přesměrování. Tím je počet živých úloh omezený a pomalá položka může
zdržet nejbližší okno. Pracovní soubory mají strop velikosti obrázku krát
počet pracovníků plus dvě kopie nejvýše jednoho právě publikovaného
obrázku. Strop tedy činí 192 MiB výchozí a 640 MiB maximální, s odděleným
omezením nativní cache. Velikost již publikovaných souborů závisí na dávce.

## Názvy, kolize a duplicity

Šablona přijímá `{EAN}`, `{GTIN}`, `{PN}`, `{MPN}`, `{SKU}`, `{InternalId}`,
`{ProductId}` a `{Custom:nazev}`. Kombinace s konstantními oddělovači je
explicitní. Při chybějící hodnotě může celý kmen nahradit explicitně zvolený
fallback. Pokud chybí i fallback, vrátí se `InvalidName` s diagnostikou.
Původní vstup, rozvinutý kmen a bezpečný název jsou dohledatelné. NFC,
nahrazení zakázaných znaků, ochrana zařízení Windows a zkrácení na 120
znaků komponenty probíhají deterministicky.

Podporované struktury jsou společná složka, složka produktu, složka
dodavatele a dodavatel / produkt. Výchozí číslování je hlavní bez čísla,
galerie od `_1`. `Width: 2, NumberMain: true` dává `_01`, `_02` a `_03`.
`Width: 3` dává hlavní bez čísla a galerii `_001`, `_002`. Explicitní
pořadí rezervuje místo před spuštěním. Chybějící pozice se přidělují po
vstupním pořadí do volných pozic. Číslování zachovává mezery po chybách
a vyřazených duplicitách. Pro `Unspecified` se používají pravidla galerie.

Výchozí konflikt vrátí rozhodnutí konzumentovi. Další volby jsou
přeskočení cíle, unikátní přípona ` (n)` a výslovné přepsání kompatibilního
existujícího cíle. Výsledek aktuální dávky je rezervovaný proti dalšímu
přepsání i pro odlišný vstup po normalizaci názvu. Při závodu u nového cíle
řeší konflikt Win32 no-replace a zvolená politika.

Stejná URL sdílí jeden přenos bez změny velikosti písmen nebo pořadí
parametrů v klíči. SHA-256 propojí stejný obsah i z rozdílných URL.
Výchozí pravidlo zachovává samostatný soubor pro každý pojmenovaný
produktový výstup. Volitelné `SkipIdentical` vynechá shodnou galerijní
položku téhož produktu a dodavatele, pokud už byl dříve v pořadí skupin
doložen použitelný hlavní nebo galerijní výstup. Hlavní obrázek se tímto
pravidlem nevynechává. Výsledky zachovávají ID obou položek a cílovou cestu.

## Publikace a hranice etapy

Výstupní kořen je explicitní absolutní cesta. Engine připne adresáře
a odmítá reparse body. Dočasný soubor je vytvořen exkluzivně a držen za
handle. Po validaci se obsah ze stejného handle zkopíruje do dočasného
souboru v cílovém adresáři, flushne a přesune pomocí `BatchPublication`.
Nový cíl používá no-replace, přepsání existujícího cíle používá stávající
NTFS transakci s kontrolou identity. Úklid odstraňuje vlastní mezivýstupy
podle handle. Zamčený soubor, chyba validace a chyba cíle zachovají původní
soubor i nesouvisející data.

Podporovaný produkční cíl je místní case-insensitive NTFS na Windows x64.
Výslovná UNC nebo mapovaná cesta prochází stejným ověřením úložiště.
Produkční publikace na SMB je **blokovaná do kvalifikace**. Stávající
lokální SMB lab má izolovanou autorizaci a nezakládá podporu vzdálených
serverů. HEIF má úroveň validace kontejneru. Další známá omezení jsou
bezpečné podmnožiny formátů a pořadí oken popsané výše.

Schválené požadavky G6.2 pro případnou integraci jsou zachování originálu
ve výchozím nastavení, volitelná konverze existujícím ImageProcessing,
kvalita ztrátové komprese 1–100 s výchozí 90, formátové parametry komprese,
bezpečná SVG rasterizace s rozměry, zachování průhlednosti nebo výslovné
pozadí, změna rozměrů a ořez společným enginem s pevným Lanczosem.

[Testy, strojová evidence a reprodukce](evidence/xml-feed-explorer-phase-g6-1/README.md).
