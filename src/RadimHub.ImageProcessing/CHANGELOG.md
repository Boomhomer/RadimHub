# RadimHub.ImageProcessing

## 0.5.1 – 2027-01-02

- JPEG s daty navíc za koncem obrázku se načte, dosud se odmítal. Taková data přidávají některé editory a weby a prohlížeče je přeskakují. Neúplný JPEG se odmítne dál. Platí pro všechny moduly.

## 0.5.0 – 2026-12-31

- 16bitové PNG se při čtení převede na 8 bitů na kanál, dosud se odmítalo. Výstup zůstává 8bitový. 16bitové PNG s průhlednou barvou (`tRNS`) se dál odmítne. Změnu využívá Harvester i Prism.

## 0.4.0 – 2026-12-25

- Veřejný jednotný inicializátor `ImageRuntime.EnsureInitialized()` sdílený mezi Prismem, Heritage i Synapse (`PLAT-F02`): společná bezpečnostní politika ImageMagicku (`policymap`, `Thread=1`, `map=0`, zakázané delegáty/filtry/`@*`) se stropem `NativeMaxDimension = 40 000` (pro Heritage) a zachováním aplikačních limitů Prismu (`32 768 px`) i Synapse (`16 384 px`) nezávisle na pořadí otevření modulů; doplněno povolení kodeků `BMP3` a `HEIF`.

## 0.3.0 – 2026-12-18

Etapa **PRISM-PC (Performance & Capacity)**:

- **Sjednocené kapacitní stropy:** výchozí limity zvýšeny na 1 GiB vstup, 2 GiB výstup, 250 Mpx a 32 768 px na stranu s kontrolovanou 64bitovou aritmetikou ve validaci, preflightu i pipeline (včetně ochrany `BMP int.MinValue` a více snímků). Formát WebP má explicitně vynucený kodekový limit 16 383 px.
- **Oddělený náhled a spooling bez RAM kopií:** oddělené `ImageProcessingLimits.PreviewDefault` (512 MiB / 256 MiB / 100 Mpx / 32 768 px); `EncodeToTarget` a `ImagePreviewRenderer` používají dočasné soubory (`TemporaryFile`) místo držení zakódovaného souboru v `MemoryStream`.
- **Adaptivní rozpočet prostředků (`ResourceBudget`) a nativní konfigurace:** dynamické stropy `Memory` (256 MiB–4 GiB) a `Disk` (256 MiB–8 GiB s 2 GiB rezervou volného místa) nastavené jednou při startu bez souběžných závodů; malé operace (≤ 16 Mpx a ≤ 64 MiB) běží souběžně (2–4), velké operace se serializují výlučně napříč konzumenty (Prism, náhledy, `SvgRasterizer`, Synapse). Bezpečnostní politika ImageMagicku (`map=0`, zakázané delegáty/filtry/`@*`, `Thread=1`, `ListLength=32`) zůstává zachována; přidán úklid osiřelých cache složek (`.owner.lock`).
- **Diagnostika a zachování přísnějších konzumentů:** srozumitelné české chybové zprávy rozlišují limit vstupu/výstupu, rozměru, pixelů, kodeku WebP, RAM, diskové cache, poškozený vstup a plný disk. Přísnější limity `RadimHub.ImageDownloading` / Synapse (64 MiB / 32 MiB / 16 384 px / 32 Mpx) zůstávají beze změny.
- **Zbývající omezení:** WebP 16 383 px (limit VP8/libwebp), skutečná proveditelnost extrémních rozměrů závisí na dostupné fyzické RAM a volném disku (rezerva 2 GiB), `Thread=1` zachováno pro stabilitu špičky paměti.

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
