# G6.2 – správce produktových obrázků

Správce je pracovní dialog XML Feed Exploreru. Otevírá se z detailu
záznamu, běžného a hromadného vyhledávání a obohacování G4. Využívá
společné pojmenování, stahování a `ImageProcessor`. `ExplorerOperations`
ohlásí dávku do `TaskService` a do správce předává průběh a výsledky.
Image Converter má nadále svoji pracovní plochu a vlastní předvolby.

## Zdroj a pracovní snapshot

Vyhledávání může předat vybrané záznamy, stránku nebo omezené procházení
dostupných shod. Používá stále tutéž připnutou relaci. G4 nabízí navíc celý
výsledek relace a celý dostupný výsledek aktuálního filtru. Adaptér vybere
sémantická pole podle jejich GUID v aktuálním schématu. Dílčí indexová
evidence se promítá do stavu produktu. Přechod na jinou generaci je možné
provést novým dotazem ve zdrojové ploše.

G4 přenáší vybrané URL, zdrojový feed, číslo vstupního řádku, pravidlo
výběru, konflikt, úplnost a identitu připnutého záznamu. Sjednocená hodnota
nese skutečné přispěvatele dané URL. Při chybějícím automatickém výběru
jsou doložené kandidáty zobrazitelné jako nevybrané a vyžadují jednotlivé
schválení. U `SelectedSource` navíc zůstávají dostupné hodnoty vybrané
relací. Hromadný výběr kandidáty před individuálním potvrzením nezařazuje.

EAN zůstává řetězec a interní kód se převezme například ze vstupního
sloupce `Interní kód`. Vlastní sloupce mají stabilní tokeny
`{Custom:Column1}`, `{Custom:Column2}` a podobně podle původního pořadí.
Vstupní řádky se stejným EAN tvoří samostatné produktové výstupní skupiny.
Snapshot je oddělený od katalogu. Po sestavení nepotřebuje další čtení
indexu ani vlastní pin. Změny pořadí, výběru a role jsou lokální pro tento
dialog. Provenance obsahuje zdrojovou roli před úpravou.

## Náhled a stahování

Otevření správce neprovádí síťový přenos. Explicitní náhled předává URL
stejnému HTTP transportu jako dávka. Po validaci vytvoří maximálně
720 × 720 PNG. Správce zobrazuje formát, rozměry, bajty, počet stran,
průhlednost podle dostupnosti a úroveň validace. Přepnutí položky zruší
nepotřebný přenos. Dokončený náhled se zobrazí jen v původním výběru.
Paměťová cache má nejvýše šest náhledů a 12 MiB komprimovaných PNG.
Originál náhledu se po vytvoření PNG uvolní. Následující dávka znovu
stáhne URL a výsledek sváže se skutečně použitými bajty a SHA-256.

Výsledky, změna hlavního obrázku, ruční výběr, označení všech schválených
položek, přepnutí rolí a číselné šablony používají tentýž snapshot.
Hlavní obrázek je nejvýše jeden. Vyřazení položky ponechává její pozici
pro číslování. Dialog zobrazuje reprezentativních dvacet názvů, s příponou
podle zvoleného výstupu nebo s údajem, že ji určí obsah. Nastavení
předvoleb zahrnuje síť, formát, kvalitu, kompresi, rozměry, pozadí, metadata,
pojmenování, složky, kolize a duplicity. Verzovaný JSON předvolby obsahuje
konfiguraci, žádostem a výsledkům patří vlastní pracovní stav.

Opakování použije pouze vybrané chyby, původní konfiguraci a požadavky.
Výsledky dříve dokončených požadavků zůstávají v přehledu. Neověřená
publikace se automaticky neopakuje. Manifest G5 nabízí CSV a XLSX,
textové identifikátory a volitelnou provenanci. Zdrojová URL v manifestu
obsahuje pouze autoritu. Výsledek drží zvlášť hash a velikost originálu
i vyrobeného výstupu. Zobrazení místního rastrového výsledku znovu
ověří jeho hash a vytvoří čitelný náhled uvnitř modulu.

## Formáty a kodeky

| Formát | Originál | Náhled a konverzní vstup | Výstup a volby |
| --- | --- | --- | --- |
| JPEG | Ověřené pixely, bajtové uchování | Ano pro podporovaný 8bitový JPEG | Kvalita 1–100, výchozí 90, progresivní volba, neprůhledné RGB pozadí |
| PNG | Ověřené pixely, bajtové uchování | Ano pro podporované statické varianty | Bezztrátová komprese 0–9, alfa |
| WebP | Ověřené pixely, bajtové uchování | Statický VP8/VP8L | Ztrátová kvalita 1–100 nebo samostatná bezztrátová volba |
| AVIF | Ověřené pixely, bajtové uchování | Podporovaný statický 8bitový SDR | Kvalita 1–100 a rychlost 0–9 |
| TIFF | Ověřené pixely všech podporovaných stran | Náhled první strany. Zvolená strana, celý TIFF nebo výslovné rozdělení | LZW, ZIP/Deflate nebo bez komprese. Rozdělení používá zvolený výstupní formát. |
| BMP | Ověřené pixely, bajtové uchování | Podporovaný DIB | Stávající kódování BMP, bez volby bitové hloubky |
| GIF | Ověřené pixely až 32 snímků, zachování animace | Statický GIF | Statický GIF, až 256 barev |
| HEIF | Ověřený kontejner a rámování HEVC | Údaje z kontejneru, nedostupná konverze a náhled | — |
| ICO | Ověřené vložené PNG nebo nekomprimované DIB | Největší bezpečně ověřený vložený PNG | Jedna ikona 16, 24, 32, 48, 64, 128 nebo 256 px, vložený PNG |
| SVG | Bezpečný statický vektor, bajtové uchování | Omezená řízená rasterizace | Výběr podporovaného rastrového výstupu |

Kvalita je parametr kodéru. UI jej povolí pro JPEG, ztrátový WebP a AVIF.
PNG komprese nemění pixely. AVIF bezztrátový režim se v tomto kroku
nezpřístupňuje. Vícestránkový TIFF lze zachovat, kódovat do TIFF nebo
vybrat konkrétní stranu. Rozdělené strany dostávají deterministický suffix
`_p001` a další. Report u každé strany uchová výsledek publikace a hash.
Animovaný GIF lze uložit beze změny. Statický
výstup z něj vyžaduje jinou bezpečně definovanou volbu snímku.

Konverze postupuje od validace a dekódování přes EXIF orientaci,
volitelný ořez prázdného okraje, Lanczos změnu rozměrů, plátno, metadata
a kódování. JPEG pozadí se aplikuje na alfa kanál při kódování. Nastavení
umí původní rozměry, nejdelší stranu, šířku, výšku, ohraničující obdélník,
plátno a výplň s ořezem. Zvětšování je samostatná volba. Konvertovaný
výstup se kontroluje podle formátu a rozměrů a získá samostatný SHA-256
před publikací. Při selhání konverze se zobrazí chyba. Výchozí režim
originálu neprovádí obrazové operace. SMB zůstává odmítnuté před přenosem.

## Bezpečná SVG rasterizace

Používá stávající Magick.NET / ImageMagick distribuci a její přiložené
licenční informace v `src/RadimHub.ImageProcessing/ThirdPartyNotices`.
Postup používá G6.1 validaci a druhé omezené čtení stejného streamu.
Přijímané prvky se převádějí na typované příkazy `Drawables` pro aktuální
rastrové plátno. ImageMagick nedostává SVG dokument, CSS, cestu ani URL.
K dispozici je průhledné plátno, stejný poměr stran nebo roztažení,
explicitní rozměry a odvození z viewBox. Číselné transformace se skládají
a kontrolují. Implementace podporuje běžné základní tvary, číselné
transformace a přímočaré, kvadratické a kubické úseky cest.

Bezpečná podmnožina stále odmítá lokální reference, gradienty, clipPath,
CSS `style`, připojené styly, fonty a externí obsah. Další omezení
rasterizace zahrnují eliptické oblouky v cestě a skupinovou neprůhlednost.
Pro některé takové kresby je dostupný originál podle pravidel G6.1.
SVG vyžadující zakázané konstrukce se odmítnou při validaci originálu.

Rasterizace má nejvýše 2048 × 2048 pixelů, 256 vykreslených tvarů a
1024 úseků na cestu. G6.1 dále omezuje XML, hloubku a celkovou geometrii.
Rozpočet času se kontroluje mezi tvary a před a po kódování. Probíhající
nativní volání může skončit až na svém přirozeném bodu návratu. Engine
čeká na jeho skutečný konec, drží admission a uvolní vlastní streamy.

## Rozpočty

Pracovní snapshot zahrnuje nejvýše 1000 záznamů, 3000 obrázků, 4 Mi
UTF-16 kódových jednotek a 30 s mezi dokončenými čteními záznamu.
Náhled má limit originálu 8 MiB a 16 milionů pixelů. Dávka přebírá síťové
a obrazové limity G6.1. Konvertovaný soubor nebo sada rozdělených stran
má strop 32 MiB. Nativní
konverze i validace sdílejí admission pro dvě operace. Dávka drží až
256 MiB sdílených podkladů mezi okny, až jeden originál a jeden výstup
na pracovníka v aktivním okně a dvě dočasné kopie při právě probíhající
publikaci. Oddělené jsou omezené pomocné streamy nativní konverze.
Zrušení se hlásí jako dokončené po ukončení pracovníků, již publikované
soubory a jejich výsledky zůstávají evidované.

[Nové testy, měření, omezení a snímky](evidence/xml-feed-explorer-phase-g6-2/README.md).
