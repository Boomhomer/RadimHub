# Archivist Migration Kit (AR-01 až AR-03)

Migrační nástroj a podklady k [auditu](../../docs/ARCHIVIST_AUDIT.md) a [AR-03](../../docs/ARCHIVIST_AR03.md). Reference: `Boomhomer/Archivist`, commit `fd444d55fcd99ce651bce45f0a8c3390479b8642` (PostcardCollector 1.7.0). Nic z této složky není v Shellu ani v produkčním sestavení.

Všechna data jsou zde smyšlená. **Skutečný export, obrázky, databáze prohlížeče ani jejich reporty sem nepatří.**

| Soubor | Obsah |
| --- | --- |
| `cli/` | Nástroj `archivist-migration.exe` nad knihovnou [Archivist.Data](../../src/Modules/Archivist/Archivist.Data) |
| [PARITY.md](PARITY.md) | Matice funkční parity: zdroj, vstup, výstup, ověřovací scénář, stav |
| [DATA_CONTRACT.md](DATA_CONTRACT.md) | Datový kontrakt JSON 1.7.0, normalizace, ztráty a pokrytí AR-DAT-01 až 20 |
| `fixtures/typical.json` | Typický katalog: všech pět typů, součásti, kolekce, Wishlist, štítky, tisk, slovník. Import a export v 1.7.0 ho vrátí bajtově shodný |
| `fixtures/legacy-array.json` | Starý tvar a tvar „Export výběru“: holé pole, štítky jako text, záznam bez ID |
| `fixtures/edge-cases.json` | Duplicitní, číselná a chybějící ID, neznámá pole a typy, sdílené klíče obrázků, nebezpečné cesty, Unicode NFC/NFD |
| `fixtures/edge-cases.export.json` | Náš export téhož katalogu pro 1.7.0 |
| `fixtures/normalization.json` | Hodnoty, které 1.7.0 při načtení mění, pro kontrolu výpisu ztrát |
| `fixtures/paths.json` | 33 relativních cest s očekávaným verdiktem |
| `expected/*.1.7.0.json` | Skutečný výstup původní aplikace, `ui-baseline` je chování jejího UI |
| `tools/fixtures.js` | Deterministicky vytvoří fixtures, volitelně objemový katalog |
| `tools/baseline.js` | Spustí původní import a export 1.7.0 v Node bez prohlížeče |
| `tools/ui-baseline.js` | Zaznamená chování UI 1.7.0 v odděleném profilu prohlížeče |
| `tools/browser.test.js` | Záchrana obrázků ze skutečné databáze 1.7.0 v odděleném profilu |
| `tools/inspect.js` | Anonymní souhrn exportu: jen počty |
| `tools/probe.cs` | Historické experimenty AR-02 |

Použito Node 24.23.0 a .NET SDK 10.0.405. Všechny příkazy se spouštějí z kořene repozitáře v PowerShellu.

## Syntetický průchod

```powershell
dotnet build -c Release migration/archivist/cli
$tool = "migration/archivist/cli/bin/Release/net10.0-windows/archivist-migration.exe"
$work = "$PWD\artifacts\archivist-demo"; New-Item -ItemType Directory -Force $work | Out-Null

& $tool analyze migration/archivist/fixtures/edge-cases.json                       # nic nezapisuje, vypíše planId
& $tool apply migration/archivist/fixtures/edge-cases.json --plan <planId> --target "$work\katalog"
& $tool verify "$work\katalog"
& $tool export-native "$work\katalog" --target "$work\kopie"
& $tool export-legacy "$work\katalog"                                              # jen výpis ztrát a exportId
& $tool export-legacy "$work\katalog" --out "$work\pro-1.7.0.json" --accept-losses <exportId>
```

Cíl nesmí existovat, nástroj nic nepřepíše. Kódy ukončení jsou v [AR-03](../../docs/ARCHIVIST_AR03.md#5-ar-03b--tok-importu).

## Testy

```powershell
dotnet build -c Release tests/RadimHub.Archivist.Tests
$tests = "tests/RadimHub.Archivist.Tests/bin/Release/net10.0-windows/RadimHub.Archivist.Tests.exe"
& $tests "$work"
node --test migration/archivist/tools/inspect.test.js

# Výkon, zapíše dočasně asi 2 GB
node migration/archivist/tools/fixtures.js volume 10000 "$work\v10000.json"
& $tests "$work" --bench
```

Testy s původní aplikací potřebují `$ref`, kopii referenčního commitu **mimo tento repozitář**. Prohlížeč se spouští s novým prázdným profilem v dočasné složce, nikdy s profilem uživatele, a na jiném portu než 8000.

```powershell
node migration/archivist/tools/fixtures.js                                         # fixtures se nesmějí změnit
node migration/archivist/tools/baseline.js $ref migration/archivist/fixtures/edge-cases.json "$work\edge.json"                # shoda s expected/edge-cases.1.7.0.json
node migration/archivist/tools/baseline.js $ref migration/archivist/fixtures/edge-cases.export.json "$work\export.json"       # shoda s expected/edge-cases.export.1.7.0.json
$env:ARCHIVIST_REF = $ref; node --test migration/archivist/tools/browser.test.js
node migration/archivist/tools/ui-baseline.js $ref "$work\ui.json" "$work\snimky"    # shoda s expected/ui-baseline.1.7.0.json
```

`baseline.js` nahrazuje úložiště prohlížeče, DOM a zpracování obrázků zástupnými funkcemi a zafixuje čas a náhodná ID. `ui-baseline.js` stahuje mapovou knihovnu z `unpkg.com` stejně jako původní aplikace, dlaždice map nenačítá.

## Souhrn skutečného exportu

Vyžaduje souhlas uživatele (R5). Nástroj soubor jen čte a nic neukládá. Vypíše počty, nikdy hodnoty, ID ani cesty.

```powershell
node migration/archivist/tools/inspect.js "C:\cesta\k\exportu.json"
```

Čísla popisují, co katalog **deklaruje**. Zda obrázky opravdu existují, ukáže až následující postup. Přepínač `--field-names` navíc vypíše názvy neznámých polí. Ty mohou být soukromé.

## Budoucí záchrana skutečných obrázků

Spustit až po výslovném souhlasu uživatele (R5). Nic se nemaže ani nemění v původní aplikaci, prohlížeči ani složce obrázků. `$safe` musí být složka na místním disku **mimo Git repozitář** a s dostatkem místa pro celou sbírku.

1. V původní aplikaci uložte aktuální katalog tlačítkem **Export vše**. Data prohlížeče nemažte a nezakládejte novou sbírku.
2. Ukončete server původní aplikace (Ctrl+C v jeho okně), aby se uvolnil port 8000, a **zavřete všechny její záložky a okna**. Otevřená záložka pracuje dál i bez serveru a může databázi měnit. Nástroj takovou změnu pozná a export označí jako neúplný (`valueChangedMeanwhile`, `keysChangedMeanwhile`), stačí ho pak zopakovat do nové složky.
3. Spusťte export. Vypíše adresu začínající `http://localhost:8000/`.

   ```powershell
   $safe = "D:\ArchivistZachrana"; New-Item -ItemType Directory $safe | Out-Null
   & $tool browser-export --target "$safe\prohlizec"
   ```

4. Adresu otevřete **ve stejném prohlížeči a profilu**, ve kterém aplikaci používáte, a klepněte na **Spustit kopírování**. Pokud jste aplikaci otevírali jinou adresou, například `127.0.0.1`, databáze se nenajde a výsledek bude `UNKNOWN`. To neznamená, že obrázky neexistují.
5. Ověřte kopii, projděte složku obrázků a spojte všechny zdroje:

   ```powershell
   $export = "$safe\export.json"                                                   # kopie souboru z kroku 1
   & $tool browser-verify "$safe\prohlizec"
   & $tool disk "D:\cesta\ke\slozce\obrazku" --out "$safe\disk.json"
   & $tool concordance $export --disk "$safe\disk.json" --browser "$safe\prohlizec" --out "$safe\konkordance.json"
   & $tool analyze $export --concordance "$safe\konkordance.json" --details "$safe\analyza.json"   # vypíše planId včetně obrázků
   & $tool apply $export --plan <planId> --target "$safe\katalog" --concordance "$safe\konkordance.json"
   ```

   Číslo plánu zahrnuje i připojené porovnání obrázků. Číslo z analýzy bez něj neplatí a `apply` ho odmítne.

   Pokud katalog obsahuje staré absolutní cesty, přidejte ke `concordance` volbu `--remap "C:\stara\slozka"`.

6. Původní aplikaci lze znovu spustit. Data prohlížeče ponechte, dokud uživatel nevyřeší konflikty a chybějící obrázky.

Výpis v konzoli obsahuje jen počty. Soubory v `$safe` obsahují soukromá data a nesmějí do Gitu ani do chatu.
