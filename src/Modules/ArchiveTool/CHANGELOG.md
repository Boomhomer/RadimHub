# Singularity (ArchiveTool)

## 1.1.0 – 2026-12-27

Nové rozložení modulu. Archivy, profily ani zálohy se nemění.

- **Komprimovat a Rozbalit:** seznam je uprostřed, nastavení v panelu vpravo a hlavní tlačítko pevně dole v panelu. Během úlohy je na jeho místě Zrušit úlohu.
- **Karta pod seznamem** ukazuje, co a kde vznikne, průběh a výsledek. V Prohlížet a Ověřit jsou v ní i akce.
- **Profily:** uložení, nový, duplikování, přejmenování a smazání jsou v nabídce „…“. Smazání se nejdřív zeptá, neuložená změna se označí „Upraveno“.
- **Prázdný seznam** vybízí k přetažení a nabízí tlačítka pro přidání.
- **Úzké okno:** nastavení se skryje pod tlačítko Nastavení a hlavní akce zůstane po ruce.
- Vlastní ikony stránek, akcí a stavů. Seznamy a dialogy mají v tmavém režimu tmavé i záhlaví.
- Po dokončení nebo zrušení úlohy a po otevření archivu zůstane klávesnice v modulu.

## 1.0.1 – 2026-12-25

- Přechod archivních operací na `ITaskService.StartTracked` s přesným výsledkem `WorkResult` (`PLAT-F04`) a sjednocení blokování při bezpečném ukončování Shellu (`PLAT-F01`).

## 1.0.0 – 2026-12-20

První produkční vydání nativního ZIP/ZIP64 modulu Singularity (RH-048).

- Čtyři pracovní stránky: Komprimovat, Rozbalit, Prohlížet a Ověřit nad jediným UI-nezávislým enginem `RadimHub.ArchiveProcessing` 1.0.0 (ZIP/ZIP64, Store a Deflate).
- Úrovně komprese Bez komprese, Rychlá, Normální (výchozí) a Vysoká; dávky, kolize (Nepřepsat, Přeskočit, Číslovat), drag & drop skutečných souborů/složek s odmítnutím virtuálních položek.
- Virtualizované prohlížení archivů bez držení zámku souboru, detekce externí změny archivu, explicitní výběr kódové stránky CP852/CP437 s živým náhledem u legacy archivů.
- Jednotné spouštění mimo UI vlákno přes `ITaskService` se zrušením i během přípravy a přesným výsledkem pro každý vstup dávky.
- Profily `CompressProfile` a `ExtractProfile` a volitelná integrace do Backup V2 se sanitizací strojových cest.
- Trvalý průběžný žurnál zotavení extrakce (v2 NDJSON) s ověřením identity NTFS (`Volume+Index`), opakovatelným zotavením po pádu a bezpečným odložením konfliktních záznamů bez ztráty obsahu.
- Původní procedurální vektorová identita (`SingularityArtwork`) v Light i Dark motivu.
- Zdokumentované omezení `AT-B-RV-02`: `.NET 10 DeflateStream` nevrací pozici z 8 KiB read-ahead bufferu (CRC32 a rozbalené délky jsou vždy plně ověřeny).
