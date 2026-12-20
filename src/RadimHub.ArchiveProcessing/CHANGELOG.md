# RadimHub.ArchiveProcessing

## 1.0.0 – 2026-12-20

První produkční vydání UI-nezávislého ZIP/ZIP64 enginu pro Singularity (RH-048).

- Bezpečný preflight ZIP/ZIP64 (EOCD, centrální a lokální hlavičky, datové descriptory, ochrana proti path traversal, rezervovaným názvům Windows, ADS, kolizím a symlink/reparse pointům).
- Ověřené streamované čtení a tvorba ZIP/ZIP64 (Store/Deflate) s vlastní kontrolou CRC32, rozbalené délky a rozpočtů a atomickou publikací bez přepisování.
- Bezpečná extrakce na lokální NTFS přes izolovaný staging s ověřením NTFS identity (`Volume+Index`), průběžným append-only NDJSON žurnálem zotavení v2 a bezpečným odložením konfliktů (`DeferConflict`).
- Čtení z lokálních svazků včetně výměnných disků; zápis výhradně na lokální pevný NTFS.
- Zdokumentované omezení `AT-B-RV-02`: `.NET 10 DeflateStream` nevrací pozici z 8 KiB read-ahead bufferu.
