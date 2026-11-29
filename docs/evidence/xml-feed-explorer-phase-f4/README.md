# Evidence XML Feed Exploreru F4

Snímky zachycují klientské plochy publikovaného sestavení Release Windows x64 při 120 DPI. Pořídil je test běžícího Shellu v izolovaném katalogu se syntetickými XML dokumenty. Světlý a tmavý editor používají stejné vazby a ukázková data. Spustitelné sestavení odpovídá [implementačnímu commitu 929f997](https://github.com/Boomhomer/RadimHub/commit/929f9976063152e128d47e84eb49ea0edd86b930).

| Obrazovka | Snímek |
| --- | --- |
| Společné sémantické schéma a závislosti pole | [01 · Schéma](screenshots/01-semanticke-schema.png) |
| Mapovací profily registrovaných feedů | [02 · Profily](screenshots/02-mapovaci-profily.png) |
| Vizuální editor ve světlém motivu | [03 · Světlý editor](screenshots/03-editor-svetly.png) |
| Vizuální editor v tmavém motivu | [04 · Tmavý editor](screenshots/04-editor-tmavy.png) |
| Ruční selektor s podmínkou a `[last()]` | [05 · Vazba](screenshots/05-detail-vazby.png) |
| Původní a interpretovaná hodnota | [06 · Náhled](screenshots/06-puvodni-a-namapovane-hodnoty.png) |
| Strukturální změny a dotčená vazba | [07 · Rozdíly](screenshots/07-strukturni-zmeny.png) |

## Nové cílené ověření

Cílená sada katalogu a všechny čtyři kombinované průchody v publikovaném Shellu prošly.

| Průchod | Pokrytí |
| --- | --- |
| Katalog a migrace | Návrat po chybě DDL, následná migrace v6 → v7 a zachování feedu, skupiny, snapshotu, strukturálního profilu, starého identifikátoru pole a aktivního indexu |
| Společné schéma a revize | Jednorázové založení, nové skupiny a pole, změna pořadí, přesun, přejmenování, ochrana závislostí, archivace a neměnnost potvrzené revize |
| Mapování a worker | Přetažení atributu a elementu s jmenným prostorem přes události WinForms editoru, vytvoření pole na volné ploše, přijetí návrhu bez potvrzení, vnořený selektor s podmínkou, opakování a vícehodnotová galerie |
| Náhled a klíč | Skutečný worker v izolovaném procesu, přesné ordinaly, původní a transformované hodnoty, zachované počáteční nuly, složený klíč a samostatné nastavení aktualizační politiky |
| Historie a přenos | Výběr historického snapshotu, nalezení dotčené vazby, blokování potvrzení nekompatibilní konfigurace, JSON round-trip a řešení konfliktů |
| Životní cyklus | Nahrazení rozpracovaného náhledu při změně snapshotu, zrušení práce, přepnutí feedu, uzavření editoru a modulu, světlý a tmavý motiv a zmenšení editoru |

### Omezený zkoušený vzorek skutečných feedů

| Feed | Velikost | Ověřené mapování |
| --- | ---: | --- |
| A · UTF-16 LE, struktura bez jmenného prostoru | 288 170 B | SKU a název byly neprázdné ve čtyřech ze čtyř zvolených záznamů |
| B · UTF-8, struktura s jmenným prostorem | 22 098 244 B | Stejné identifikátory cílových polí pro SKU a název, navíc galerie a vnořené parametry. Všechna čtyři pole byla neprázdná ve čtyřech ze čtyř zvolených záznamů |

Test otevřel dva již dostupné soubory pomocí místního přístupu F3.1 jen ke čtení. Worker zpracoval jejich strukturu a čtyři konkrétní ordinaly. Výstup obsahuje standardní velikosti a agregované počty. Dodavatelské hodnoty, lokální cesty a katalogy jsou mimo evidenci. Reálná data se neindexovala.

## Převzaté výsledky a hranice ověření

Kvalifikace akvizice, mapovacího workeru, indexu a plánovače zůstává v evidenci [B1](../xml-feed-explorer-phase-b1/README.md), [C1](../xml-feed-explorer-phase-c1/README.md), [D1](../xml-feed-explorer-phase-d1/README.md) a [E1](../xml-feed-explorer-phase-e1/README.md). Životní cyklus Shellu a prohlížeče vychází z [F2.1](../xml-feed-explorer-phase-f2-1/README.md) a [F3.1](../xml-feed-explorer-phase-f3-1/README.md).

Rozsah F4 zahrnuje nový katalogový model, nové obrazovky, přímé použití mapovacího enginu a vazbu klíče na stávající indexátor. Úplná regrese RadimHubu, ostatní moduly, distribuční testy, velké benchmarky, opakování referenčního měření F3 a kvalifikace všech dodavatelů se nespouštěly. Vizuální průchod běžel na dostupném displeji s 125% měřítkem. Ostatní fyzické konfigurace DPI v tomto průchodu nebyly ověřeny.

## Reprodukce syntetických scénářů

Příkazy spusťte z kořene repozitáře. Release build vznikne v `artifacts/current`. Testy a katalog důkazů používají ignorovaný adresář `artifacts/xml-feed-explorer-f4`.

```powershell
dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/xml-feed-explorer-f4/build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/current
dotnet build tests/RadimHub.XmlFeeds.Tests -c Release -r win-x64 --artifacts-path artifacts/xml-feed-explorer-f4/test-build -p:RestoreLockedMode=true
& artifacts/xml-feed-explorer-f4/test-build/bin/RadimHub.XmlFeeds.Tests/release_win-x64/RadimHub.XmlFeeds.Tests.exe f4 artifacts/current/XmlWorker/RadimHub.XmlWorker.exe
dotnet build tests/RadimHub.XmlFeedExplorer.F2 -c Release --artifacts-path artifacts/xml-feed-explorer-f4/hook-build
$env:RADIMHUB_F4_EVIDENCE = (New-Item -ItemType Directory -Path artifacts/xml-feed-explorer-f4/verified -Force).FullName
$env:DOTNET_STARTUP_HOOKS = (Resolve-Path artifacts/xml-feed-explorer-f4/hook-build/bin/RadimHub.XmlFeedExplorer.F2/release/RadimHub.XmlFeedExplorer.F2.dll).Path
Start-Process artifacts/current/RadimHub.Shell.exe -WindowStyle Hidden -Wait
Remove-Item Env:DOTNET_STARTUP_HOOKS, Env:RADIMHUB_F4_EVIDENCE
```
