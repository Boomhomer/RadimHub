# XML Feed Explorer – předání C1

Výchozí revize je `687c174d3ab1ed580b2114f5b86030aaa0635b18` na větvi `feature/xml-feed-mapping`. Oprava se týká katalogu a interpretace strukturálních statistik. [Cílené regrese](evidence/xml-feed-explorer-phase-c1/README.md)

| Nález | Výsledek C1 | Hranice pro D |
|---|---|---|
| C1-01 · Chronologie | Každý úspěšný commit akvizice přidělí UUID a pořadí feedu. Opakovaný obsah může sdílet profil. Posloupnost A/A/B/A/B má pět pozorování a tři změny. Pozdní analýza se zařadí na své původní místo a opraví sousední přechod ve stejné transakci. | Index má nést identitu akvizice, konkrétního obsahu a revize. Pro starší archiv postrádající pořadí lze zobrazit pouze původní doložená porovnání. |
| C1-02 · Schema Diff | Fingerprint a diff ignorují deklarace při výběru datových cest. URI zůstává součástí identity. Přechod uvnitř násobnosti N nese skutečné min/max a dotčená pole. U přímého nefiltrovaného dětského kroku nebo atributu lze porovnat počty na záznam s očekáváním pole. Filtrované a hlubší selektory posoudí kompatibilita. | Při rozhodování o indexaci použít výsledek pro potvrzenou revizi. Pozorovaná absence volitelného elementu zůstává informační a statistická nejistota zůstává součástí výsledku. |
| C1-03 · Objem IPC | Architektura vymezuje samostatné rozpočty pro disk, objem, čas a paměť budoucí indexační relace. Produkční RHM2 nadále používá omezené rámce, frontu a celkovou kvótu. | Implementovat neveřejný staging a jediné ověřené potvrzení, poté kvalifikovat hustý přenos přes 256 MiB a obnovu po chybě. |
| C1-04 · Audit | Potvrzená revize nese UUID profilu struktury, SHA-256 snapshotu, verzi algoritmu a čas potvrzení. Starší potvrzení je označeno jako historicky nedoložené. Editace libovolného předchůdce alokuje další číslo v rámci stejného ProfileId. Import uchovává místní souhlas, cizí revize vzniká jako koncept. | Před indexací zvlášť ověřit kompatibilitu s cílovým snapshotem. Historický audit je podkladem uživatelského rozhodnutí. |
| C1-05 · XPath | Dokumentace popisuje cenu jediného fallback selektoru pro celý záznam a odmítnutí nadměrného podstromu před materializací stromu. | O případné optimalizaci rozhodnout až podle problematického skutečného feedu. |

Migrace katalogu 3 → 4 zachovává původní definice, snapshoty, validátory, potvrzení a archiv historie. JSON verze 3 podporuje přenos chronologie na výslovnou volbu. Konflikt pořadí mezi nezávisle pokračujícími kopiemi téhož feedu odmítne celý import. [Úložiště](XML_FEED_STORAGE.md) · [Mapování a audit](XML_FEED_MAPPING.md) · [Návrh IPC pro D](XML_PROCESSING_ARCHITECTURE.md)

XmlFeeds obsahuje opravu před samostatným vydáním. Projektová verze zůstává 0.1.0 do schválení vydání. Formát katalogu a verze konfiguračního exportu se změnily samostatně. Předání končí nezávislým review.
