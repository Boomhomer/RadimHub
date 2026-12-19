# AR-01 a AR-02 · Archivist Migration Kit

Podklady k [auditu a návrhu architektury](../../docs/ARCHIVIST_AUDIT.md). Reference: `Boomhomer/Archivist`, commit `fd444d55fcd99ce651bce45f0a8c3390479b8642` (PostcardCollector 1.7.0). Nic z této složky není v solution, v Shellu ani v produkčním sestavení.

| Soubor | Obsah |
| --- | --- |
| [PARITY.md](PARITY.md) | Matice funkční parity: zdroj, vstup, výstup, ověřovací scénář, stav |
| [DATA_CONTRACT.md](DATA_CONTRACT.md) | Datový kontrakt JSON 1.7.0, normalizace, ztráty a pokrytí AR-DAT-01 až 20 |
| `fixtures/typical.json` | Typický katalog: všech pět typů, součásti, kolekce, Wishlist, štítky, tisk, slovník. Import a export v 1.7.0 ho vrátí bajtově shodný |
| `fixtures/legacy-array.json` | Starý tvar a tvar „Export výběru“: holé pole, štítky jako text, záznam bez ID |
| `fixtures/edge-cases.json` | Duplicitní, číselná a chybějící ID, neznámá pole a typy, sdílené klíče obrázků, nebezpečné cesty, Unicode NFC/NFD |
| `fixtures/paths.json` | 33 relativních cest s očekávaným verdiktem |
| `expected/*.1.7.0.json` | Skutečný výstup původní aplikace pro obě problémové fixtures |
| `tools/fixtures.js` | Deterministicky vytvoří fixtures, volitelně objemový katalog |
| `tools/baseline.js` | Spustí původní import a export 1.7.0 v Node bez prohlížeče |
| `tools/inspect.js` | Anonymní souhrn skutečného exportu: jen počty a názvy polí |
| `tools/probe.cs` | Izolované experimenty v C#: round-trip, cesty, úložiště, média |

Všechna data jsou smyšlená. Skutečný katalog, obrázky ani jejich výpisy sem nepatří.

## Reprodukce

Použito Node 24.23.0 a .NET SDK 10.0.405. `REF` je kopie referenčního commitu mimo tento repozitář, `OUT` libovolná dočasná složka.

```powershell
cd migration/archivist/tools
node fixtures.js                                                        # fixtures se nesmějí změnit
node baseline.js $REF ../fixtures/edge-cases.json $OUT/edge.json        # shoda s expected/edge-cases.1.7.0.json
dotnet run -c Release probe.cs -- roundtrip ../fixtures/edge-cases.json $OUT/import.json
node baseline.js $REF $OUT/import.json $OUT/back.json                   # 1.7.0 přečte výsledek, 18 záznamů zůstane
dotnet run -c Release probe.cs -- paths ../fixtures/paths.json
node fixtures.js volume 3000 $OUT/v3000.json
dotnet run -c Release probe.cs -- storage $OUT/v3000.json $OUT/db
dotnet run -c Release probe.cs -- media 1000 500 $OUT/media              # zapíše 488 MiB, po měření smazat
```

`baseline.js` nahrazuje úložiště prohlížeče, DOM a zpracování obrázků zástupnými funkcemi a zafixuje čas a náhodná ID. Ověřuje tedy import, normalizaci a export, nikoli UI ani práci s obrázky.

## Souhrn skutečného exportu

```powershell
node migration/archivist/tools/inspect.js "C:\cesta\k\exportu.json"
```

Nástroj soubor jen čte a nic neukládá. Vypíše počty a názvy neznámých polí, nikdy hodnoty, ID ani cesty.
