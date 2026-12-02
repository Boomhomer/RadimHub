# XML Feed Explorer – předání fáze E1

E1 navazuje na schválený commit `25f60a8ea966aad5fccf402394b1a37571bf6c1b` na větvi `feature/xml-feed-updates`.

| Nález | Vypořádání | Omezení |
|---|---|---|
| E1-01 · Diskové rozpočty | HTTP adaptér vyhodnotí validátor a odpověď před vytvořením stagingu. Ověřené 304 s kompatibilním indexem využije Skip i při vyčerpaném rozpočtu pracovního prostoru. Limit přenosu se uplatní před prvním zápisem těla a v průběhu přenosu. Reindex a údržba mají samostatné kontroly. Audit rozlišuje nedostatek prostoru na svůj vlastní zápis. | Rezerva pro audit a údržbu je kontrolní minimum 64 KiB. SQLite a systém dál rozhodují o skutečné alokaci. Nový lokální soubor se zpracovává jako tělo až do ověření bajtů. |
| E1-02 · Souběžná změna zdroje | Automatický pokus při spuštění převezme jeden časovaný signál a při zahájení kontroly potvrdí pouze tento signál. Novější oznámení zůstane čekat. Test změnil soubor během indexace, přidal několik dalších signálů a ověřil následnou automatickou aktivaci i souběžnou ruční kontrolu. | FileSystemWatcher slouží jako upozornění a signály žijí v paměti instancí plánovače. Po restartu lze kontrolu obnovit spouštěčem Open, Interval nebo ručně. |
| E1-03 · Zrušení retence | Token prochází z plánovače do mazání členství, hodnot a postingů. Úklid mezi dávkami uchovává Deleting a opakovatelné záměry. Test zastavil StopAsync po potvrzené dávce a ověřil Current, samostatné Cleanup a dokončení při recovery. Připnuté i aktivní výsledky zůstaly čitelné. | Rozpracovaná transakční dávka nebo checkpoint doběhne na bezpečnou hranici. Zrušení údržby může dočasně ponechat více uložených dat podle dostupné kapacity a pinů. |
| E1-04 · IPC | Návrh otisků a přenosu vyžádaných hodnot je zdokumentován pro pozdější protokolovou práci. | Protokol RHI1 stále posílá celé extrahované záznamy včetně shodných hodnot. |

[Provozní rozhraní a rozpočty](XML_FEED_UPDATES.md) · [Cílené testy](evidence/xml-feed-explorer-phase-e1/README.md)

## Budoucí optimalizace IPC

Worker může v prvním omezeném rámci poslat verzi algoritmu, otisk, pořadí, identitu kanonické cesty, statistické počty a údaje potřebné pro detail. Host rozhodne o opětovném použití pouze proti ověřené kompatibilní generaci. Vrátí požadavky na těla v oknech s omezeným počtem záznamů a bajtů. Worker potřebuje konečnou zásobu čekajících těl. Pomalý host musí zastavit další produkci přes backpressure. Oddělená řídicí cesta pro požadavky a zápočet oken musí umožnit další postup i při plném výstupním bufferu. Pokud ověření shody selže nebo nelze dodržet limity protokolu, bezpečnou cestou zůstává úplný přenos záznamů.

Host má validovat příslušnost požadavků i odpovědí k jednomu běhu, posloupnost bez mezer, identitu, délky a očekávané počty. Shodné tělo může při přesunu vyžadovat nový omezený detail nebo nové mapování jeho cest a výskytů. Verze otisku musí pokrývat význam namespace URI, celá relevantní data a původní i interpretované hodnoty. Shoda vzorku nebo zkráceného detailu nestačí. Worker má dál zpracovat celé XML v izolaci bez přístupu ke katalogu. Host má před Ready vyžadovat nezávislý SHA-256 snapshotu, úplný profil, všechny slíbené části, celkové počty, konec streamu a úspěšné ukončení workeru. Budoucí kvalifikace má porovnat časy, objem IPC a nejhorší případ paměti při přetížení a zrušení. Schválený model sdílených těl se pro tuto změnu dá využít přímo.

## Změněné soubory

- `src/RadimHub.XmlFeeds/` · Archives.cs, FeedAcquirer.cs, FeedUpdates.cs, IndexCatalog.cs, IndexMaintenance.cs, Sources.cs, UpdateScheduler.cs.
- `tests/RadimHub.XmlFeeds.Tests/` · HttpChecks.cs, Program.cs, UpdateHardening.cs.
- `docs/` · XML_FEED_EXPLORER_PHASE_E1.md, XML_FEED_EXPLORER_PLAN.md, XML_FEED_STORAGE.md, XML_FEED_UPDATES.md, evidence/xml-feed-explorer-phase-e1/README.md.

E1 je cílená provozní oprava knihovny XmlFeeds a jejích testů. Samostatné vydání komponent není součástí tohoto předání. Verze zůstávají beze změny. Po pushi následuje nezávislé review.
