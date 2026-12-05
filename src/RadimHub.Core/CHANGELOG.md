# RadimHub.Core

## 0.2.0 – 2026-12-05

- `ShellSettingsStore` ukládá nastavení Shellu přes bezpečné úložiště Storage, s kontrolou revize a volitelně přes sdílenou bránu zápisů. Přidává čtení, validaci a serializaci nastavení pro zálohu a vyřazení úložiště po obnově.
- `TaskService` přidává sledované úlohy s výsledkem a detailem, čekání na jejich dokončení a pozastavení úloh vybraných modulů před obnovou.
- Nový volitelný parametr konstruktoru `ShellSettingsStore` mění binární signaturu. Konzumenti se musí znovu přeložit.

Starší verze nemají záznam změn.
