# XML Feed Explorer – Module Foundation & UI Shell

F1 navazuje na schválený E1 v commitu `1809ed532aa85735d69ca5b4f5ec9a7659612947`.
Shell registruje `XmlFeedExplorerModule` s ID `XmlFeedExplorer`, API 1 a verzí
odvozenou z `RadimHub.XmlFeedExplorer.csproj`. Modul je WinForms adaptér nad
Contracts, Controls a XmlFeeds. XmlWorker běží jako izolovaný proces a spolu
s hostem používá XmlProcessing ze stejného sestavení projektu.

## Pracovní plocha

Jantarový profil používá sdílenou identitu a vektorový motiv dokumentu, XML
tagu a lupy pro domovskou kartu, subtilní pozadí záhlaví navigace a kompaktní
značku. Navigace používá FluentButton a neutrální paletu Controls. Změna
motivu invaliduje kresbu a přebarví stávající ovládací prvky.

Pracovní plochy mají samostatné komponenty v pořadí Přehled, Knihovna,
Prohlížeč XML, Mapování, Vyhledávání, Analýza a Úlohy. Přehled čte počet
registrovaných feedů, aktivních generací, aktuálních a zastaralých feedů a stav
fronty. Tabulka ukáže nejvýše osm posledních dokončených výsledků, jeden na feed.
Aktuálnost používá stejnou definici jako `UpdateStatus`. Aktivní generace může
zůstat dostupná i po selhání aktualizace. Její dostupnost a aktuálnost jsou
samostatné údaje. Katalogový dotaz čte metadata feedů, generací a pokusů v jedné
transakci. Stav fronty pochází ze živého plánovače a obnovuje se spolu s přehledem.

Ostatní sekce ukazují označení připravované funkce a její účel. Kontextové
panely mají místo uvnitř budoucích pracovních sekcí a přibudou s konkrétními
funkcemi. Stavová lišta Shellu eviduje úlohu otevření katalogu. Přehled ukazuje
stav automatických aktualizací a jejich výsledky z E1.

## Inicializace a životní cyklus

- Při prvním zobrazení vytvoří modul přes TaskService jednu sledovanou úlohu.
  Token úlohy a ModuleContext.Lifetime se propojí pro `UpdateScheduler.OpenAsync`.
  Ten provede migrace katalogu, kontroly SQLite, obnovu akvizic, indexu a auditu
  a počáteční retenční údržbu. Text načítání používá stav bez procent.
- Při chybě lze otevření zopakovat ve stejném modulu. Dřívější neúspěšný pokus
  zůstává evidovaný v historii úloh Shellu.
- Přepnutí do jiného modulu skryje existující UserControl. Plánovač dál přijímá
  události podle uložených politik. Jeden odběr Progress nastaví příznak pro UI
  časovač. Přehled čte databázi mimo UI vlákno nejvýše jedním souběžným čtením.
  Časovač se zastaví při skrytí Přehledu a nové čtení proběhne při jeho návratu.
- Při zavření čeká Shell na sledované úlohy. Modul pak zastaví obnovování,
  zruší práci přes token životnosti, odpojí Progress a spustí StopAsync mimo
  UI vlákno. Vrácený Task zahrnuje ukončení plánovače, poslední čtení a zápis
  nastavení. Shell při vypršení limitu zachová prostředky a další zavření
  čeká na stejný cleanup.

`ModuleContext.DataDirectory` používá standardní cestu
`%LOCALAPPDATA%/RadimHub/Modules/XmlFeedExplorer`. Vedle dat katalogu a stagingu
je `workspace.json` se schématem 1 a poslední aktivní sekcí. Zápisy probíhají
postupně a nahrazují soubor za pomoci dočasného souboru ve stejném adresáři.
Neplatný nebo novější formát se zachová. Barevný motiv dodává Shell.

## Windows x64

Shell zůstává framework-dependent podle standardu E2. Samostatný
`XmlWorker/RadimHub.XmlWorker.exe` má přiložené běhové prostředí .NET.
WorkerClient při spuštění vyčistí prostředí potomka, takže worker se obejde
bez vyhledávání runtime podle nastavení hostitele. SQLite a knihovny XmlFeeds
patří mezi závislosti hostitele.

Lokální sestavení pro testování je v `artifacts/current/RadimHub.Shell.exe`.
[Příkazy, výsledky a snímky](evidence/xml-feed-explorer-phase-f1/README.md)

F1 je kandidát pro uživatelské testování. Modul deklaruje počáteční verzi 0.1.0.
Shell má novou registraci a balení, XmlFeeds přidává čtecí projekci a XmlWorker
má nový způsob balení. Změny tvoří integrační etapu před schválením samostatného
vydání. Vydání a licenční kvalifikace celé distribuce patří do etapy H.
[Roadmapa](XML_FEED_EXPLORER_PLAN.md)
