# Harvester

## 0.1.0 – 2026-12-31

První vydání (RH-078): stažení produktových podkladů podle tabulky z Excelu.

- Vložení tabulky přes Ctrl+V: SORT_KOD, EPREL a libovolný počet odkazů. Nuly na začátku kódů zůstanou a odkaz schovaný pod textem se přečte. Řádky se stejným kódem se spojí.
- Kontrola před stažením: neplatné odkazy, chybějící údaje, nepodporované weby a výběr ze dvou různých čísel EPREL.
- EPREL: energetický štítek jako JPG a český infolist v PDF.
- Celé galerie značek Amica, Beko, Bosch, ETA, Gorenje, Haier, Hisense, Hoover, Indesit, LG, Liebherr, Lord, Mora, Samsung, Siemens, Teka a Whirlpool. Dále přímé odkazy na obrázky a automatické hledání galerie na ostatních webech, označené ke kontrole.
- Obrázky JPG s delší stranou nejvýš 1000 px, oříznutým bílým okrajem a názvy podle pořadí v tabulce.
- Výsledek u každého produktu s důvodem chyby, zrušení, opakování nedokončených a kopie nepodporovaných řádků pro INPUT.xlsx.
- Kontrola podporovaných webů v Nastavení, spouští se ručně.
- Seznam a výsledky přečkají zavření aplikace. Seznam a nastavení jsou součástí Backup V2.
