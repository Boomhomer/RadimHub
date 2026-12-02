# Evidence XML Feed Exploreru F6

Testovací startup hook používá publikovaný `artifacts/current/RadimHub.Shell.exe`, dočasný izolovaný katalog a malé syntetické feedy. Druhý proces otevře tentýž izolovaný katalog pro ověření perzistence. V datech snímků jsou pouze syntetické produkty a ukázkové adresy. [Zdrojový commit sestavení](https://github.com/Boomhomer/RadimHub/commit/0a2ca79726c28fa835fad6295a626576a5804aeb)

## Cílené průchody

Oba procesy publikovaného Shellu skončily úspěšně. Prošlo sedm skupin ověření pracovních ploch a následný průchod s obnovením a resetem rozložení.

| Oblast | Ověření |
| --- | --- |
| Sidebar, motivy a okna | Sedm sekcí v obou motivech, aktivní navigace, čitelná hlavička, předělání rozložení v menším okně. Kontrola kompatibility hlavičky v Rozcestníku a Image Converteru. |
| Knihovna a historie | Filtr skupiny, viditelnost sloupce přes nabídku záhlaví, 87 pokusů včetně shodného času, čtyři stránky a návrat na novější stranu. Kurzor akvizic ověřen na dvou po sobě jdoucích záznamech. |
| Prohlížeč XML | 25 a 10 záznamů na stránku, přechod na záznam 11, výběr stromu v tmavém motivu, skrytí stromu a tabulka strukturálních statistik. |
| Mapování | Rozložení editoru, potvrzený profil, náhled hodnot a diagnostiky, samostatné skrytí zdroje a náhledu. |
| Hledání | Dialog rozsahu, typovaná geometrie kopie po přesunu sloupce, doložený pár hodnot a galerie s rozdílnou násobností. 602 vstupů včetně duplicit a nul, sbalení a návrat vstupu, režim Jen shody, menší plocha 900 × 650 px. |
| Nastavení a životní cyklus | Samostatný restart Shellu, poměr příčky, šířka a pořadí sloupců, viditelnost, stránka prohlížeče, skupina a vybraný feed, návrat k výchozímu rozložení. Schéma 1, neznámé schéma a poškozené JSON. Zachování připnuté generace při změnách plochy a uvolnění po dokončení rušené obnovy. |

## Snímky publikovaného sestavení

| Snímek | Motiv | Skutečné DPI |
| --- | --- | ---: |
| [Knihovna](screenshots/01-knihovna.png) | Světlý | 96 |
| [Historie na starší stránce](screenshots/02-historie-starsi-strana.png) | Světlý | 96 |
| [Prohlížeč XML](screenshots/03-prohlizec-xml.png) | Tmavý | 96 |
| [Strukturální statistiky](screenshots/04-statistiky.png) | Tmavý | 96 |
| [Mapovací editor](screenshots/05-mapping-editor.png) | Tmavý | 96 |
| [Globální výsledky](screenshots/06-globalni-vysledky.png) | Světlý | 96 |
| [Sémantické hodnoty](screenshots/07-semanticke-hodnoty.png) | Světlý | 96 |
| [Hromadné hledání](screenshots/08-hromadne-hledani.png) | Světlý | 96 |
| [Kompaktní okno](screenshots/09-kompaktni-okno.png) | Světlý | 96 |

Oba dostupné monitory používají 96 DPI (100 %). Okno se mezi nimi přesunulo během průchodu. Na 100 %, 125 %, 150 % a 200 % se samostatně simulovala geometrie hlavičky a velikost písma. Vyšší nativní DPI a screenshot z něj zůstávají k ověření. Kompaktní snímek dokládá skutečnou menší velikost okna na 96 DPI.

## Převzatá evidence

F6 přebírá ověřené scénáře katalogu a izolovaného workeru z F2.1, úplnosti z F3.1, ochrany mapovacích revizí z F4.1 a schránky včetně vložení do Excelu z F5.1. Nové průchody se zaměřily na dotčené pracovní plochy a sdílenou hlavičku. Plošné regrese, jiné funkce ostatních modulů, benchmarky, úplná sada schránky a opakovaná kvalifikace dodavatelských feedů byly mimo rozsah. [F2.1](../xml-feed-explorer-phase-f2-1/README.md) · [F3.1](../xml-feed-explorer-phase-f3-1/README.md) · [F4.1](../xml-feed-explorer-phase-f4-1/README.md) · [F5.1](../xml-feed-explorer-phase-f5-1/README.md)

## Reprodukce

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/xml-feed-explorer-f6/build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/current
dotnet build tests/RadimHub.XmlFeedExplorer.F2 -c Release --artifacts-path artifacts/xml-feed-explorer-f6/hook
$env:RADIMHUB_F6_EVIDENCE = (New-Item -ItemType Directory -Path artifacts/xml-feed-explorer-f6/verified -Force).FullName
$env:DOTNET_STARTUP_HOOKS = (Resolve-Path artifacts/xml-feed-explorer-f6/hook/bin/RadimHub.XmlFeedExplorer.F2/release/RadimHub.XmlFeedExplorer.F2.dll).Path
Start-Process artifacts/current/RadimHub.Shell.exe -WindowStyle Hidden -Wait
$env:RADIMHUB_F6_RESTART = '1'
Start-Process artifacts/current/RadimHub.Shell.exe -WindowStyle Hidden -Wait
Remove-Item Env:DOTNET_STARTUP_HOOKS, Env:RADIMHUB_F6_EVIDENCE, Env:RADIMHUB_F6_RESTART
```
