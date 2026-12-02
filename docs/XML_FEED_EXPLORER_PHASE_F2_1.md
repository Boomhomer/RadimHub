# XML Feed Explorer – F2.1 Integration Hardening

Review F2 našlo dvě chyby v integraci se Shellem. Zrušení hromadného požadavku mohlo zastavit aktualizaci, na kterou čekal jiný požadavek. Otevírání detailů a další běžné čtení metadat zároveň přidávalo do globální historie samostatné položky.

## Vlastnictví a rušení

`UpdateScheduler.EnqueueRequest` získá pod zámkem jeden zájem o každý deduplikovaný ticket ve vybraném rozsahu. Původní `Enqueue` nadále zakládá samostatnou práci s životností do dokončení nebo explicitního zrušení. Stejné API používá automatika plánovače.

- Zrušení úlohy v Shellu uvolní jen její zájem. Sdílený ticket pokračuje pro ostatní zájemce i pro samostatnou práci naplánovanou backendem.
- Po uvolnění posledního zájmu o ticket vytvořený pouze pro sledované požadavky plánovač žádá o zrušení a poslední požadavek čeká na skutečný konec práce. Další požadavek může dostat nový ticket, když se původní už ruší.
- Akce **Zrušit vybranou úlohu** v sekci Úlohy ruší přímo ticket v plánovači. Všichni jeho sledovatelé dostanou uložený výsledek backendu. Shell označí celý požadavek za zrušený, pokud jej uživatel zrušil nebo pokud se zrušily všechny jeho tickety.
- Registrace zájmu, uvolnění a zrušení používají stejný zámek jako deduplikace. Dokončený výsledek se zachová i při pozdním zrušení. Při ukončení modulu plánovač stále čeká na skutečný konec vlastní práce.

## Životní cyklus čtení

`ExplorerOperations.Read` spouští dotaz mimo UI vlákno a modul eviduje pouze skutečně probíhající operace. Běžné čtení už nevytváří položky v `TaskService`. Aktualizace, indexace, údržba a další významné akce zůstávají evidované v Shellu. Chybu při čtení zobrazuje příslušná část modulu.

Ukončení modulu zastaví příjem nových čtení a počká na běžící dotazy. Probíhající synchronní dotaz SQLite může doběhnout a zrušení se uplatní při návratu. Pokračování v UI ověřuje životnost obrazovky i aktuálnost výběru nebo požadavku.

## Ověření a předání

Cílené scénáře používají malá syntetická XML, izolovaný katalog a publikovaný Shell s izolovaným workerem. Rozsah a výsledky jsou v [evidenci F2.1](evidence/xml-feed-explorer-phase-f2-1/README.md). Vizuální evidence a kvalifikace nezměněných funkcí vycházejí z [F2](evidence/xml-feed-explorer-phase-f2/README.md), [F1.1](evidence/xml-feed-explorer-phase-f1-1/README.md), [F1](evidence/xml-feed-explorer-phase-f1/README.md) a [E1](evidence/xml-feed-explorer-phase-e1/README.md).

Lokální Release pro Windows x64 je v `artifacts/current/RadimHub.Shell.exe`. F2.1 je oprava integračního chování k technickému review a samostatné vydání této etapy nebylo plánované.
