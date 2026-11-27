# Evidence C1

Cílený běh `c1` z 27. 11. 2026 na Windows x64 používá Release sestavení testovací aplikace a skutečného XML workeru. Syntetické XML a katalogy vznikají ve vlastním dočasném adresáři pod artifacts/xml-feeds/runs. [Výstup testovacího procesu](checks.txt) · [Předání a rozhodnutí pro D](../../XML_FEED_EXPLORER_PHASE_C1.md)

| Kontrola | Co test skutečně ověřuje |
|---|---|
| Chronologie | Pět samostatných lokálních akvizic A/A/B/A/B. Test zadrží ověřený výsledek třetí akvizice do dokončení páté a poté jej doručí dvakrát. Kontrolují se přesné dvojice UUID pro přechody 2→3, 3→4, 4→5 a poslední úspěch feedu. Šestá akvizice s jiným hashem a ekvivalentní strukturou přidá profil a pozorování při stejném počtu změn. |
| Statistika a diff | Změna prefixu a přidání XML deklarace při stejném URI, změna samotného URI, min 2→1 a max 2→3, růst počtu záznamů, nepovinná cesta. Přímé pole s maximem 2 je odlišeno od pole s maximem 4 a pole filtrovaného predikátem. |
| Audit | Explicitní potvrzení proti staršímu profilu až po odstranění jeho XML. Aktuální snapshot je zároveň nekompatibilní. Dvě editace revize 1 vytvoří revize 2 a 3 a zachovají identitu pole. Cizí tvrzení v záloze nepřepíše lokální důkaz. |
| Záloha | Opakovaný import JSON 3 reprodukuje chronologii, kontexty revizí i odvozené přechody. Cizí revize je koncept a síťová výjimka vyžaduje lokální souhlas. Chybný hash v pozorování vrátí také dřívější změnu skupiny v téže transakci. |
| Migrace | Fixture rekonstruuje schéma 3 s úspěšnou akvizicí, skupinou, zdrojem, validátorem, potvrzenou revizí bez podkladu a archivním porovnáním. Kolize názvu při čtvrtém CREATE ověří rollback dřívějších DDL a verze schématu. Po odstranění konfliktu úspěšná migrace uchová data a začne s prázdnou chronologií. Test dále obnoví archiv ze zálohy verze 2 a odmítne katalog s verzí 5. |

## Reprodukce z kořene repozitáře

```powershell
$build = 'artifacts/xml-feeds-c1/build'
foreach ($item in @(@('src/RadimHub.XmlWorker','worker'), @('tests/RadimHub.XmlFeeds.Tests','tests'))) {
    dotnet restore $item[0] -r win-x64 --locked-mode -p:SelfContained=true --artifacts-path $build
    if ($LASTEXITCODE) { throw 'Restore failed' }
    dotnet publish $item[0] -c Release -r win-x64 --self-contained --no-restore --artifacts-path $build -o ("artifacts/xml-feeds-c1/" + $item[1])
    if ($LASTEXITCODE) { throw 'Publish failed' }
}
$worker = (Resolve-Path artifacts/xml-feeds-c1/worker/RadimHub.XmlWorker.exe).Path
& ./artifacts/xml-feeds-c1/tests/RadimHub.XmlFeeds.Tests.exe c1 $worker
if ($LASTEXITCODE) { throw 'C1 checks failed' }
```

Rozsah odpovídá změnám při potvrzení akvizice, ukládání analýzy, výpočtu diffu a obnově katalogu. Běh používá malé dokumenty a lokální SQLite. Výkon katalogu s dlouhou historií a náklady na její retenci vyžadují samostatné měření. Velké benchmarky fáze C měří extrakci a IPC, jejichž implementace se v C1 nezměnila. Tyto benchmarky, úplné sady předchozích fází a stávající moduly se neopakovaly. C1 předkládá nové funkční výsledky.
