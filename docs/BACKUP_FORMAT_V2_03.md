# Backup Format V2 – interní implementace 03A a 03B

Uživatel schválil zahájení 11. 12. 2026 od `f5b2e8d3d34a40e0275b0cc2f97c3bd49e059c0d` na `feature/backup-v2`. Podklady jsou [schválený směr](BACKUP_FORMAT_V2.md), [kvalifikace 02](BACKUP_FORMAT_V2_02.md) a [review kit](BACKUP_FORMAT_V2_02_REVIEW_KIT.md). P-01 se pro interní práci odkládá; zůstává branou před stabilním formátem a veřejnou aktivací.

## Schválený rozsah

- 03A zavede interní směřování podle obsahu, striktní V2 čtení, kontrolu fyzických struktur a manifestu, streaming a verifikaci. Zachová V1 a provozní volající. Produkční bezpečnostní fixtures a ověření jsou branou 03B.
- 03B zavede interní writer, most skutečných JSON adaptérů a CAL-R07, lokální publikaci bez přepsání, trvalý receipt, rekonciliaci a izolovanou simulaci externí kopie. Cílené produkční regresní testy, fault injection, restart a nové měření relevantní streaming cesty.
- Shell, plánovač a veřejná obnova používají V1. Další etapy 04–08, binární doménové providery, živá obnova V2, retence a migrace, reálné externí cíle, moduly a verzování jsou mimo rozsah. Schváleny průběžné commity a push pouze na tuto pracovní větev.

## Pracovní bezpečnostní profil

V2 používá `.rhbackup` pro pojmenování, obsahový identifikátor `radimhub.backup` a verzi 2. ZIP/ZIP64, právě jeden uložený `manifest.json`, kanonické `data/NNNNNNNN`, Store a Deflate. SHA-256 a ZIP CRC ověřují integritu; původ manifestu neověřují. Veřejný formát a produktové meze zůstávají k samostatnému rozhodnutí.

| Omezení | Pracovní hodnota |
|---|---:|
| Fyzická délka souboru | 10 GiB |
| Součet skutečně rozbalených bajtů včetně manifestu | 10 GiB |
| Datové položky | 10 000 + 1 manifest |
| Centrální metadata | 2 MiB |
| Manifest | 4 MiB, hloubka 16 |
| Jednotlivý JSON payload | 1 MiB, hloubka 48 |
| Komponenty a upozornění | 64 a 1 024 |

Předalokace pouze po ověření délky a počtu; lokální hlavička má pevný formát, 13b název, nejvýš 20 B ZIP64 extra údajů a případný 20b deskriptor. Tvrdé testované hodnoty vycházejí z 02D/J a nejsou nastavením produktu.

## 03A – Interní čtečka a produkční bezpečnostní regrese

[BackupEngine](../src/RadimHub.Backup/BackupEngine.cs) získal interní vstup `ReadInternalAsync`. [BackupContentReader](../src/RadimHub.Backup/BackupContentReader.cs) čte z jednoho místního pevného NTFS handle se zakázaným sdílením pro zápis a smazání, ověřenou identitou a jménem pod handle. Směruje po ZIP či JSON signatuře bez fallbacku; chybový kód interního čtení odlišuje neznámý formát, verzi, strukturu, limit, integritu a doménovou validaci. Veřejný V1 běh zachovává původní čtečku, volající i diagnostiku.

[ZIP preflight](../src/RadimHub.Backup/V2/ZipPreflight.cs) je přenos jednoho omezeného indexu z 02. Kvalifikuje vazbu lokální a centrální struktury, přesné fyzické rozsahy a ZIP64, odmítá zakázané názvy, příznaky a metody. [V2Reader](../src/RadimHub.Backup/V2/V2Reader.cs) ověří každý manifestový vztah a veškerý deklarovaný obsah včetně nepoužitých a prázdných položek. Deflate používá ohraničený vstup a konečný stav dekodéru. CRC, SHA a délka se kontrolují v jedné smyčce; malý JSON se posílá existujícímu doménovému validátoru až po ověření. Výsledek bez neověřených dat nese deskriptory, kompatibilitní statusy a volitelně jeden vybraný JSON payload. Zrušení, I/O a poškození nemění žádná živá data.

SharpZipLib 1.4.2 je připnuta stejně jako v XmlFeeds; balíček deklaruje MIT, kompatibilní asset bez dalších balíčků. NuGet v kontrolovaném výpisu neoznačil tuto verzi jako dotčenou zveřejněným známým problémem; starší verze mají samostatná upozornění. Při distribuci zachovat hlášení licence. Použitá API jsou CRC a Inflater, bez extrakčních pomocníků. [NuGet metadata](https://www.nuget.org/packages/SharpZipLib/1.4.2) · [Advisories projektu](https://github.com/icsharpcode/SharpZipLib/security/advisories)

### Ověření a reprodukce 03A

```powershell
dotnet build tests/RadimHub.Backup.Tests/RadimHub.Backup.Tests.csproj -c Release --artifacts-path artifacts/spb-v2-03/build -v quiet
New-Item -ItemType Directory -Force artifacts/spb-v2-03/test-work | Out-Null
dotnet artifacts/spb-v2-03/build/bin/RadimHub.Backup.Tests/release/RadimHub.Backup.Tests.dll artifacts/spb-v2-03/test-work
dotnet build src/RadimHub.Shell/RadimHub.Shell.csproj -c Release --artifacts-path artifacts/spb-v2-03/consumers -v quiet
```

Na Windows x64, místním NTFS, SDK 10.0.404 / .NET 10.0.15, oba buildy bez chyb a varování. 16/16 testů včetně stávajících V1 scénářů. 768 deterministických mutací produkčního readeru, 753 odmítnutých a 15 se stejnou ověřenou sémantikou. Hranice všech rozpočtů, nezávislé CRC/SHA/délka, předčasný konec i přebytek Deflate, ZIP64 footer, extrémní offsety, SHA nepoužité položky, změna struktury, vlastnictví handle a cancel prošly. Fyzický produkční ZIP64 s výkonem se ověří společně s writerem. Log `artifacts/spb-v2-03/03A.log`. P-01 zůstává k nezávislému review před schválením stabilního formátu a jakoukoli veřejnou aktivací.

## 03B – Checkpoint writeru a JSON kompatibility

[V2Writer](../src/RadimHub.Backup/V2/V2Writer.cs) používá BCL writer, sekvenční capture po komponentách, 128 KiB buffer, kontrolovanou délku zdroje, SHA-256 zapsaných bajtů a deterministické pořadové názvy. Omezuje fyzický výstup, rozbalená data i manifest. Nepublikuje přímo. Pro budoucí binární tok nabízí interní popis celého streamu s délkou; adaptéry této etapy zůstávají JSON.

`BackupAdapter` zachovává stávající veřejné overloady. Nový overload předává upozornění ze stejné snímkové hodnoty jako exportovaný payload. Calendar mapuje existující stav `unreadable` na `calendar.layout.unreadable` s volitelným cílem; interní výsledek má příznak neúplnosti, žádný lokalizovaný text z archivu. Na straně čtení se původní payload a verze předají skutečnému validátoru. Při nepodporované verzi nebo neznámé komponentě zůstává stav viditelný.

**Ověření.** 17/17 cílených testů Backup včetně Store/Deflate, prázdné položky a cancel. Samostatný [harness](../tests/RadimHub.Backup.Compatibility.Tests/Program.cs) ověřil skutečný V1 export, produkční V2 writer/reader a sémantiku všech pěti adaptérů, Prism 1–3, Calendar 1–2, CAL-R07, neznámé a nepodporované stavy, Calendar náhled a nezávislé BCL přečtení výstupu. Pro reprodukci sestavit `tests/RadimHub.Backup.Compatibility.Tests/RadimHub.Backup.Compatibility.Tests.csproj` s `--artifacts-path artifacts/spb-v2-03/compat-build`, poté spustit `dotnet artifacts/spb-v2-03/compat-build/bin/RadimHub.Backup.Compatibility.Tests/release/RadimHub.Backup.Compatibility.Tests.dll artifacts/spb-v2-03/test-work`. Oba buildy bez chyb/varování; `03B-writer.log` a `03B-compat.log` v `artifacts/spb-v2-03/`. Scénář 10 000 položek prošel. Probíhá fyzická kvalifikace 10 GiB ze stejné produkční I/O cesty v odděleném sestavení.

## Stav předání

03A `b790780` a 03B writer/kompatibilita ověřeny a uzavřeny. Následuje interní lokální publikace, trvalý receipt, rekonciliace a simulace externí kopie. Veřejné vstupy zůstávají V1. Fyzický benchmark aktuálního writeru a readeru běží pod `artifacts/spb-v2-03/`.
