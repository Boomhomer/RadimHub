# RadimHub.ImageProcessing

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
