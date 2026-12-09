# RadimHub.ImageProcessing

## 0.2.0 – 2026-12-09

- Pipeline obrazových operací s pevnou kostrou a řaditelnými úpravami; geometrie (rozměry, ořez, automatický ořez, plátno, okraje), filtry převzorkování pro každou změnu rozměru (IC-B, IC-C).
- Vkládání grafických podkladů a cílová velikost souboru s omezeným počtem pokusů (IC-D).
- `ImagePreviewRenderer` a `PreviewAsync`: náhled skutečného výsledku stejnou cestou jako dávka; šablony výstupních názvů přes RadimHub.FileNaming; plán dávky bez zápisu (IC-E).
- Oprava (IC-F, F-01): politika Přeskočit při souběžné rezervaci stejného názvu jinou běžící operací položku přeskočí; dřív ji očíslovala a vznikl soubor navíc. Číslovat a Přepsat beze změny.

## 0.1.1 — oprava, 2026-12-03

- Varování zjednodušeného XML parseru ImageMagicku (`xml-tree.c`) při čtení XMP
  už neznamená poškozený vstup. Platné XMP s historií úprav z Photoshopu
  (`stEvt:changed="/"`) dřív vedlo k odmítnutí jinak bezvadného PNG. Ostatní
  varování nativního enginu zůstávají chybou. Zachovávané XMP se dál načítá
  bezpečným parserem .NET a skutečně neplatné XML se odmítne.

## 0.1.0 — C4a–C4c, otevřená C4d, 2026-11-17

- Oddělené schopnosti čtení/publikace, scoped identity, UNC normalizace a pevné
  mapování výstupu; case-sensitive aliasy se neztrácejí textovou deduplikací.
- Nové cíle pod Skip/Number/Overwrite bez TxF; transakce pouze pro existující
  místní NTFS cíl. Hotové encoded bytes se přebírají přes vlastní handle.
- Explicitní PublicationUncertain, zákaz nebezpečného cleanup/retry a zachování
  skutečného TaskService lifetime. Ochrana i před neověřeným single-file save.
- Native alternativy nebyly přijaty jako fallback. Skutečný SMB loopback lab
  nenahrazuje vzdálenou kvalifikaci; produkční remote profil zůstává uzavřený.
- C4 není dokončená a UI D nevzniká; verze ani nativní kodek se nemění.

## 0.1.0 — doplnění fáze C, 2026-11-17

- Neměnná dávka, soubory/složky/rekurze, Windows file ID a deduplikace aliasů.
- Tři režimy výstupních složek, Skip/Number/explicitní Overwrite, ochrana všech
  zdrojů, bounded fronta a dva výchozí pracovníci, skutečně awaitovaný cancel.
- Handle-based temp/publikace; explicitní Overwrite používá izolaci TxF na
  místním NTFS bez nebezpečného fallbacku. Platformní omezení viz report C.
- Obnovení nativního progress monitoru před encode pro kooperativní rušení.
- Žádné UI, downloader ani PDF renderer; LGPL native rebuild zůstává neověřený.

## 0.1.0 — fáze B, 2026-11-17

- UI-independent net10.0 knihovna s Magick.NET-Q8-x64 15.1.0.
- Bounded preflight JPG/PNG/WebP/AVIF, odmítnutí animací, vyšší bitové hloubky,
  nepodporované HDR/barevnosti a kontejnerových struktur.
- EXIF auto-orient, ICC/sRGB, CMYK s profilem, alfa, JPEG kompozice, metadata/GPS.
- Sedm resize režimů bez implicitního upscale, volitelný ořez světlých okrajů.
- File/stream API, kooperativní cancel se skutečným native lifetime, bounded
  spooling a atomické vytvoření nového cíle bez overwrite.
- Produktové a štítkové presety, shared-native resource policy, notices
  a doložený LGPL distribuční model s inventurou zdrojů.
- Žádná dávková fronta, konverzní UI, downloader nebo PDF rendering.
