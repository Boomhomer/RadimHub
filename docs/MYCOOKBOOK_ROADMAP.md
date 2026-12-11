# MyCookbook – migrační plán (návrh)

Stav 11. 12. 2026: neaktivní karta v Shellu je dokončena. Nativní port ani technický audit dosud nezahájeny; bloky níže jsou plán k review. Priorita neurčena, SPB-V2-02 zůstává nejbližší prioritou.

## Referenční aplikace

[MyCookbook](https://github.com/Boomhomer/MyCookbook/tree/65a6440ae9684936398aa8051c7329bce9452a85) – Flutter prototyp osobní kuchařky, verze `0.11.1+33`, Dart SDK ^3.12.2, Windows SQLite přes sqflite_common_ffi. [README](https://github.com/Boomhomer/MyCookbook/blob/65a6440ae9684936398aa8051c7329bce9452a85/README.md) a [pubspec.yaml](https://github.com/Boomhomer/MyCookbook/blob/65a6440ae9684936398aa8051c7329bce9452a85/pubspec.yaml) jsou výchozí podklady, nikoli úplný audit.

## Zachovávaný rozsah

- Seznam, detail a editor receptů, šablony detailu a režim vaření; ingredience a postup jako seznam nebo sekce.
- Volné i strukturované ingredience, množství, jednotka, název, poznámka; dočasný přepočet číselných množství podle porcí, bez přepisování původního receptu nebo volného textu.
- Lokální databáze surovin, kategorie, vlastní nutriční hodnoty na 100 g, 100 ml nebo kus; konzervativní výpočet s pokrytím a hodnoty na 100 g hotového jídla pouze se zadanou výslednou hmotností. Neodhadovat chybějící údaje.
- CSV import surovin a šablona, zachování původu a přeskočení duplicit podle ID či názvu bez přepsání ručních hodnot.
- Světlý/tmavý/systémový motiv, barevné palety a vzhled ikon kategorií; adaptace do společného designu po auditu.
- Plánování vaření je popisek budoucí karty, nikoli důkaz existující funkce ani schválení nového plánovače. Nové funkce odložit do doby funkční parity.

## Data a migrace

Stávající aplikace používá `mycookbook.sqlite`, relativní cesty `media/recipes/<recipeId>/<imageId>.jpg` a vedle databáze složku media; portable režim používá také `mycookbook.lock`. JSON export/import je přenosový a zálohovací formát. Samotná databáze nestačí pro kompletní přenos obrázků. Při střídání počítačů původní aplikace vyžaduje uzavření a dokončení synchronizace; současný zápis z více počítačů nepodporovat.

Cílem je nativní C#/.NET/WinForms modul s nedestruktivní migrací a funkční paritou, nikoli přímé sdílení živé databáze mezi starou a novou aplikací. Zachování SQLite a relativního media layoutu je kandidát k ověření, nikoli uzavřené rozhodnutí. Audit musí ověřit schémata, migrace, identitu, vazby, formát JSON a rozsah exportu médií, lock a konzistentní snímek. Původní data zachovat, import provádět do oddělené pracovní kopie, s validačním reportem a kontrolou round-trip. Produkční zálohování DB a médií navázat na [Backup V2](BACKUP_FORMAT_V2.md); nepředpokládat bezpečný export živé SQLite kopírováním jediného souboru. Soukromá data a receptové fotografie mimo Git.

## Návrh etap

| Blok | Obsah |
| --- | --- |
| CB-00 | Audit referenční aplikace a testů, inventář funkcí a dat. |
| CB-01 | Cílová architektura, reuse, storage a závislosti. |
| CB-02 | Datové modely a SQLite kontrakt po ověření schémat. |
| CB-03 | Repository a doménové služby. |
| CB-04 | Nutriční výpočty, jednotky, škálování porcí a fixtures. |
| CB-05 | Média a relativní cesty. |
| CB-06 | Import/export, migrace a ověření zpětné kompatibility. |
| CB-07 | Modul Shellu, registrace a vizuální standard. |
| CB-08 | Domovská plocha a seznam receptů. |
| CB-09 | Detail a prezentační šablony. |
| CB-10 | Editor receptu a sekce. |
| CB-11 | Suroviny, CSV, organizace receptů podle auditované parity. |
| CB-12 | Režim vaření. |
| CB-13 | Nastavení, profily, Backup V2 a obnova. |
| CB-14 | Funkční parita, migrace, výkon a vizuální kvalifikace. |
| CB-15 | Integrace a vydání po schválení. |

## Stav předání

Dokončena pouze neaktivní karta v main (commit `0c0da6aa54f53890c6178f519fd42f8d13123015`) a tento plán. Audit zdrojů, datových schémat a testů, rozhodnutí o storage, prototyp ani port neprovedeny. Další krok CB-00 po samostatném schválení. Viz [záznam karet](RADIMNEXUS.md#rozšíření-sekce-připravujeme--11-12-2026).
