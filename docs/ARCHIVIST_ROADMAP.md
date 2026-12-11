# Archivist – migrační plán (návrh)

Stav 11. 12. 2026: neaktivní karta v Shellu je dokončena. Port ani technický audit dosud nezahájeny; plán níže je návrh etap, nikoli schválení implementace. Priorita neurčena, SPB-V2-02 zůstává nejbližší prioritou.

## Referenční aplikace

[PostcardCollector 1.7.0](https://github.com/Boomhomer/Archivist/tree/fd444d55fcd99ce651bce45f0a8c3390479b8642) je samostatná webová aplikace, referenční pracovní zdroje, nikoli původní distribuční ZIP. README uvádí Node.js lokální server, origin-dependent úložiště prohlížeče, import vlastního JSON a Leaflet z CDN. Skutečné katalogy, obrázky a zálohy nejsou v Git. [Changelog](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/Changelog.md) popisuje galerii, sbírky, filtry, mapy, slovník míst, statistiky, typově adaptivní detail, součásti a strany dokumentů a Wishlist včetně zdroje a poznámky. Při označení za získané se zdroj a poznámka zachovají.

## Cíl a hranice

Přenést stávající funkce do nativního modulu C#/.NET/WinForms v RadimNexusu; nejprve funkční parita, nikoli nové funkce. Původní aplikace zůstane provozní referencí. ID placeholderu Archivist; finální datové a integrační kontrakty až po auditu. Nezavádět nový runtime ani databázi bez odůvodnění. Zohlednit [Backup V2](BACKUP_FORMAT_V2.md) a [designový standard](MODULE_DESIGN_GUIDELINES.md).

## Požadavky na kompatibilitu katalogu (podklad pro audit)

- AR-DAT-01–03: import existujícího JSON 1.7.0, úplné mapování polí, zachování ID.
- AR-DAT-04–07: zachování relativních vazeb a originálů obrázků, Unicode, validace a bezpečné vyhodnocení cest.
- AR-DAT-08–12: report importu, ochrana nezměněného originálu, požadovaný zpětný export kompatibilní s 1.7.0, verzování a zachování neznámých polí. Přesné hranice zpětné kompatibility ověřit.
- AR-DAT-13–16: zachovat kořenové sekce katalogu, typy dokumentů, hierarchii součástí/stran a možnost připojit existující adresář obrázků.
- AR-DAT-17–20: regenerovatelné náhledy, GPS a směr pohledu, styly/parametry tisku a sémantický round-trip.
- Doménový model navrhovat jako obecnou katalogovou položku, nikoli pouze pohlednici. Typy z referenčního changelogu: postcard, correspondenceCard, photograph, invoice, letter. Zachovat i typově specifická skrytá metadata, Wishlist, vazby na kolekce a tagy.
- Soukromý katalog uživatele a originály obrázků neukládat do Git. Pro kvalifikaci připravit syntetické fixtures a místně ověřit reprezentativní skutečný export. Přesná struktura, normalizace, chybějící soubory a kompatibilita vyžadují audit zdrojů a dat; toto není ověřený importní kontrakt.

## Návrh etap

| Blok | Obsah |
| --- | --- |
| AR-00 | Referenční repo připraveno; připnout ověřený commit a inventář zdrojů. |
| AR-01 | Audit JS, persistence, datového kontraktu, obrazových vazeb, map a tisku; baseline funkční parity. |
| AR-02 | Cílová architektura, reuse, storage, licence a rizika. |
| AR-03 | Datový model, import/export 1.7.0, nedestruktivní migrace a round-trip fixtures. |
| AR-04 | Nativní modul a registrace Shellu na pracovní větvi. |
| AR-05 | Funkční port katalogu, sbírek, filtrů, detailu, Wishlistu, míst, statistik a ostatních auditovaných funkcí. |
| AR-06 | UI, obrazové náhledy, mapy a tisk podle výsledku auditu. |
| AR-07 | Nastavení, profily, Backup V2 a bezpečná obnova dat i médií. |
| AR-08 | Parita, kompatibilita, výkon, vizuální a bezpečnostní kvalifikace. |
| AR-09 | Integrace a vydání po samostatném schválení. |

## Stav předání

Dokončena pouze neaktivní karta v main (commit `0c0da6aa54f53890c6178f519fd42f8d13123015`) a tento plán. Podrobné zdrojové a datové audity, importní testy, výběr storage a implementace neprovedeny. Další krok AR-01 až po schválení; nepřeskakovat ověření dat. Viz [záznam karet](RADIMNEXUS.md#rozšíření-sekce-připravujeme--11-12-2026).
