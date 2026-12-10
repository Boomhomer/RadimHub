# HV-01J – Paritní evidence Harvesteru

Výchozí Python `f23e2f1e6ee7dd28963e20384fda2a238d32b7ce`. Kit `1866f3040a096847f0d970272ec5f3f0d436e3bd`. Dne 10. 12. 2026 přímý `git ls-remote` FileDownloadu potvrdil obě stejné reference. Historický `b1a42e6` je superseded snapshot, rozdíl jednoho commitu popisuje HV-00A. Každý z 253 zdrojů má `csharp_status=not_started`. Matice níže je návrh evidence pro postup, žádná kolonka netvrdí kvalifikovanou nativní paritu. [Audit reference](../migration/harvester/AUDIT.md) · [Katalog](../migration/harvester/source_catalog.json)

## Záznam a přechody

Budoucí implementační větev drží repozitářový verzovaný soubor evidence se záznamy klíčovanými `(kind, id)`, oddělený od neměnného převzatého kitu. Úložiště může být JSONL nebo JSON dle potřeby diffů. Jeden autoritativní seznam počátečních SourceId se importuje z katalogu, počátečních 10 RuleId z `parity_rules.json`. Fixture assety musí být syntetické či schválené a redigované.

| Pole | Povinný obsah |
| --- | --- |
| `kind, id, catalogRef, wave, adapterId, ruleRefs` | `source`/ `rule`, stabilní ID, commit a digest vstupní verze katalogu, cílový podblok, produktový typ, aktuální implementační strategie. |
| `pythonRef, pythonSourceSymbols, pythonEvidence` | Git SHA, routa a parser/transport symboly, přenositelný nebo původní test, výsledek, fixture digest a datum. Dokumentovat případ konfliktu v očekávání. |
| `csharpRef, fixtures, automatedCases, result` | Git SHA hodnoceného portu, identita archivovaných fixtures, pozitivní a negativní routing, expected pořadí/typy/filtrace/fallback, prostředí a výsledek testu s odkazem na důkaz. Proces kvalifikace ukládá zdrojový SHA bez závislosti na self-reference metadat ve stejném commitu. |
| `status, deviates, limits` | `NotStarted → Implemented → OfflineQualified → Qualified` s možným `Blocked`/ `Stale`. `QualifiedWithException` vyžaduje schválenou výjimku a zbytkové riziko. `deviates` nese HV-D ID a rozdíl, `limits` omezení provideru, regionu či distribuce. |
| `live` | Stav `NotRun`, `Verified`, `Unavailable` nebo `Blocked`, datum, region, veřejný/auth scope, runtime verze a sanitizovaný důkaz. Live a offline evidence mají rozdílné významy. |

Port může postoupit podle evidence rozpoznání, odmítnutí podobné URL, referenčního výstupu, zachování source order/rola a potvrzeného behavioru fallbacku. Sdílený extractor důkaz může pokrýt behavior více profilů, jestliže záznam jmenuje shodné vstupní schéma, parser/override konfiguraci a behavior witness. Každý profil dokládá vlastní routing, každá odlišnost samostatný behavior test. Dílčí commit uzavírá jen doložené profily včetně zbytkových mezer. Platí také pro případy veřejného a soukromého režimu téhož zdroje, browser/HTTP fallback a regionální kroky. [Rozsah převzatých testů](../migration/harvester/TEST_COVERAGE.md)

## Deset výchozích pravidel

| RuleId | Důkaz z kitu a pozdější C# brána |
| --- | --- |
| `input.xlsx` | `input.xlsx`; HV-07 navíc clipboard a real Excel, přesnost a konflikty vstupu. |
| `input.fail-log` | `input.retry`; HV-07 a HV-09 legacy import, typově omezený retry a nulový únik URL. |
| `transport.retry-and-limit` | `http.retry`, `http.limit`; HV-02 policy testy včetně Retry-After a přerušení. |
| `transport.dedup` | `dedup.key`, `dedup.batch`; HV-02/HV-08 scope, fan-out a odmítnutí cross-session dedup. |
| `publication.gallery-names` | `gallery.partial`, `dedup.batch`; HV-06/HV-09 determinismus, hlavní slot a nouzové dokončení. |
| `publication.archive-paths` | `archive.zip`, `archive.parent_component`, `path.names`; HV-02/HV-04 bezpečné rozpočty a stav archivů. |
| `image.product-jpeg` | `image.rgba`; HV-06 geometrie, pixels, formát a rozšířený korpus. |
| `eprel.documents` | `eprel.independent`; HV-05 konflikt a dva nezávislé dokumenty. |
| `workflow.progress-cancellation` | `gallery.partial`, `http.retry`; HV-08 deterministické progress, drain a uložení výsledku. |
| `workflow.authentication-and-redaction` | Statický audit HV-R06; HV-04/HV-09/HV-10 izolace relace, DPAPI, restore a test zachycení tajného obsahu. |

Přenosná sada obsahuje navíc routing/galerie Shopify a Shoptet. Její 15/15, původních 483/484 a 13/13 nástrojových testů jsou převzaté výsledky. HV-R07 je vysvětlený historický negativní test Samsung SK. C# zkouší pozitivní SK/AT a negativní jiné nesprávné routy. Změna původního Python testu má samostatné schválení. HV-R08 se uzavírá jen evidencí každého portu. HV-R09 je technicky uzavřen ve FileDownload preflightu, zůstává povinný pro budoucí měření. [Nálezy review](../migration/harvester/REVIEW_FINDINGS.md)

## Kontrolní požadavky HV-01L

Evidence HV-11 odkazuje na regresní výsledky ImageDownloading a Synapse (HV-R10), měření skutečného pracovního počítače (HV-R11), preflight a úplné browserové balení (HV-R12), obnovu pracovního seznamu na jiném PC (HV-R13) a zkoušku návazných nástrojů SORT (HV-R14). Schválené odchylky zapisovat s HV-D ID a příslušným důkazem. [Registr nálezů](HARVESTER_DECISIONS.md#stav-nálezů-hv-r01-až-hv-r14)

## Synchronizace katalogu před vlnou

1. Zjistit skutečný remote tip schválené větve FileDownloadu a porovnat s posledně rozebraným SHA. V existujícím autorizovaném referenčním checkoutu ověřit čistotu produkčních souborů a preflight HV-R09, nebo pro samotný audit použít read-only Git informace. Projít log a diff relevantních Python modulů, manifestů, konfigurace, testů a změn závislostí. Živý STS/credential materiál se nevkládá do dokumentace.
2. Ke každému rozdílu eviduj katalogové SourceId/RuleId, důsledek, dotčené fixture a odpovědnost. Nový profil dostane ID, přejmenování zachová ID, odkloněná či odstraněná služba tombstone a schválení. Starý důkaz u nedotčeného mechanismu odkazuje na původní SHA a doložený invariant, změněný záznam se označí `Stale` do nové kvalifikace. Když remote tip zůstává stejný, zápis obsahuje nula nových změn.
3. Pro aktualizaci reference samostatně schválit změny. V FileDownloadu použít toolkit podle README a MIGRATION_PLAN, přegenerovat kandidáty katalogu a očekávaných výstupů, projít behavior diff, znovu provést nástrojový preflight a přepočítat manifest. Původní převzatý kit se v HV-01 zachovává.
4. Před HV-11 stanovit finální SHA a pravidlo pro novější opravy, uzavřít nebo explicitně schválit každý stale/blocked případ. Release evidence obsahuje testované C# SHA a win-x64 distribuční artefakt, verze runtime, manifest podporovaných schopností, neověřené živé režimy, odchylky a souhlas s vydáním/merge. [Roadmapa, § 4.1](HARVESTER_ROADMAP.md#41-závazná-pravidla-postupné-migrace-schváleno-10-12-2026)
