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

## 03B – Lokální publikace, receipt a externí simulace

[BackupFiles.V2](../src/RadimHub.Backup/BackupFiles.V2.cs) přidává interní publikaci vedle V1. [PrivateBackupDirectory](../src/RadimHub.Backup/PrivateBackupDirectory.cs) vyžaduje místní pevné NTFS a cílový adresář ve vlastnictví aktuálního účtu s chráněným ACL bez povolení dalších účtů kromě SYSTEM a Administrators. Drží skutečný řetězec adresářů pod handle bez sdílení mazání. `LocalBackupFile` používá jediný mechanismus pro identitu otevřeného souboru, skutečnou cestu, no-overwrite rename a omezenou dispozici pro úklid. Staging je nový soubor ve stejném adresáři. Tvrdý strop je menší z 10 GiB a dostupné kapacity po odečtení 2 GiB rezervy. Jde o předběžnou kapacitu této operace, ne o rezervaci blokující jiné programy.

Publikace dokončí ZIP, provede flush a ověří celý archiv nezávislou interní čtečkou. Pod původním otevřeným handle spočítá hash celého artefaktu, zapíše a flushne trvalý receipt záměru a provede rename bez přepsání. Následuje ověření skutečné publikované cesty, identity, délky a hashe a samostatný potvrzovací receipt. Oba receipty jsou malé, striktně čtené, bez volných cest a vytvářejí se bez přepsání. Dva kroky receipt/rename nejsou jedna transakce. [Win32 rename bez nahrazení](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_rename_info)

Rekonciliace po restartu pracuje s operation ID, kontroluje připravený a případný dokončený receipt a přijímá pouze přesný publikovaný artefakt po ověření identity, hashe a vnitřního ID. Záměr bez cíle automaticky nevydá. Nejasný nebo poškozený stav ponechá důkazy; staré soubory nemaže ani nenahrazuje. Opakování nepřepisuje cíl a může potvrdit již hotovou operaci. Úklid před trvalým záměrem maže jen ověřený vlastní staging pod handle. Přerušení procesu před záměrem může zanechat neúplný staging, který vyžaduje samostatné doložené rozhodnutí. Tato etapa nezavádí sken ani plošný úklid.

Externí větev má vlastní výsledek, operation ID a dvojici receiptů. Čte dokončený lokální zdroj se zakázaným sdílením pro zápis, streamuje do nového stagingu, ověří identický hash a použije stejnou publikaci. Kolize, zrušení nebo nejasné potvrzení externí kopie nemění lokální výsledek. Zkoušeno pouze mezi dvěma izolovanými lokálními adresáři.

**Ověření.** 18/18 cílených testů Backup. Publikační scénář pokrývá 11 řízených poruch, čtyři skutečná ukončení vlastního testovacího procesu a opakovanou rekonciliaci v nových procesech. Prošly simulace výpadku kapacity a finalizace ZIP, kontrola integrity před přesunem, zrušení po začátku zápisu a přenosu, odmítnutí přesměrovaného rodiče a nechráněného ACL, blokace změny názvu drženého adresáře, zámek, souběžná publikace, zachování sentinelu, cizí identita stejného obsahu, poškozené receipty a ztracené externí potvrzení. Log `artifacts/spb-v2-03/03B-publication.log`. P-02 je doloženo pro tento úzký lokální profil a procesové výpadky; ztráta napájení, další typy úložišť a provozní údržba neurčitých operací zůstávají podmínkami širší aktivace.

## Závěrečná kvalifikace a předání 03A/03B

### Produkční měření

V2 kvalifikace volala přímo produkční writer a interní směrovanou čtečku. Každý scénář zapisuje vlastní syntetická data do jednoho omezeného staging souboru. Po testu se soubor uvolní, fixture pro úklid nyní používá ověřenou identitu pod handle. Samostatný BCL reader ověřil počet fyzických položek a fyzicky uložené velikosti. Test běží místně, zdroje vznikají z 1 MiB bloku za běhu; limit 10 GiB, minimálně 12 GiB volných pro velký běh, timeout 15 min a bez druhé kopie. Před velkým během bylo volných `1 211 534 917 632 B`.

```powershell
dotnet build tests/RadimHub.Backup.Tests/RadimHub.Backup.Tests.csproj -c Release --artifacts-path artifacts/spb-v2-03/build -v quiet
New-Item -ItemType Directory -Force artifacts/spb-v2-03/test-work | Out-Null
$backupTestsDll = 'artifacts/spb-v2-03/build/bin/RadimHub.Backup.Tests/release/RadimHub.Backup.Tests.dll'
dotnet $backupTestsDll artifacts/spb-v2-03/test-work --v2-benchmark entries
dotnet $backupTestsDll artifacts/spb-v2-03/test-work --v2-benchmark large
```

| Scénář | Fyzický ZIP | Zápis + flush s / CPU s / MiB·s⁻¹ | Čtení + verifikace s / CPU s / MiB·s⁻¹ | Přírůstek RSS / private MiB |
|---|---:|---:|---:|---:|
| 10 000 položek včetně manifestu | 3 418 865 B | 1,799 / 4,094 / 0,339 | 0,932 / 2,750 / 0,655 | 44,8 / 29,3 |
| ZIP64 se dvěma Store položkami nad 4 GiB, největší 5 GiB | 10 737 418 240 B | 232,032 / 91,594 / 44,1 | 170,583 / 74,766 / 60,0 | 14,6 / 7,4 |

Přírůstek procesního RSS je rozdíl high-water mark proti základu po přípravě a GC; private bytes jsou vzorkované po 20 ms. Průchodnost používá rozbalené bajty bez manifestu. Běh zahrnul flush a OS cache následujícího čtení; při fyzickém velkém běhu probíhala také práce na publikačním mechanismu. Časy nejsou izolované srovnání s 02P ani výkonnostní limit aplikace. Měření kvalifikuje produkční cestu streamování, ZIP a verifikace. Celý 10GiB publikační tok včetně dalších hash průchodů a receiptů nebyl měřen; produkční část publikace je ověřena samostatnými menšími fixtures.

Lokální výpisy v `artifacts/spb-v2-03`: `bench-entries-final.log` SHA-256 `c3619ce32986ec0f8eccfa197fee0e8aa8eff778cffa847fc05880c7981035f2`, `bench-large.log` SHA-256 `7ff85240e27d79e616a92f282eecfa73a02116240061c795065cd48a029d5c69`. Na jiném počítači je nutný nový build. Historická měření 02 zůstávají u svého prototypu.

### Regrese a hranice akceptace

- Nově proběhly cílené Release buildy Backup.Tests, skutečné kompatibility pěti modulů, Restore.Tests a Shellu s jeho závislostmi, bez chyb a varování. `Backup.Tests` 18/18, produkční kompatibilitní harness PASS, cílená V1 Restore regrese 4/4. Spustit stejný build Restore.Tests s `--artifacts-path artifacts/spb-v2-03/restore-tests` a poté:

  ```powershell
  dotnet artifacts/spb-v2-03/restore-tests/bin/RadimHub.Restore.Tests/release/RadimHub.Restore.Tests.dll artifacts/spb-v2-03/test-work --only Selective Preview Stale Unselected
  ```
- Veřejný V1 export, plánování a výběrová obnova mají pozitivní regresní důkazy. Ve veřejném Shellu, scheduleru, RestorePlanneru ani registracích nebylo nalezeno volání nových interních metod. Produkční UI, živý V2 apply a plošná aplikační regrese nejsou součástí tohoto rozsahu. Build výstupy této etapy byly vyčištěny přes `dotnet clean` ve vlastních složkách; protokoly zůstaly lokálně. `artifacts/current` se v této etapě nepublikuje.
- Produkční změna zatím nemění veřejně dostupnou funkci. Případné vydání změny po aktivaci bude vyžadovat samostatné posouzení verzí. Čísla verzí nebyla změněna.

| Riziko | Stav na konci 03 |
|---|---|
| P-01 | Cílená vlastní technická kontrola proběhla. Nezávislé review preflightu, Deflate a pracovního profilu zůstává otevřené před stabilizací schématu a veřejnou aktivací. |
| P-02 | Doložen omezený soukromý lokální NTFS profil včetně no-overwrite a crash rekonciliace. Pro širší provoz zbývá kvalifikace oprávnění a úložišť, výpadek napájení a politika ruční správy neurčitých operací. |
| P-07 | Produkční čtečka, writer, historické payloady a CAL-R07 mají cílené důkazy. Vyžadují pokračující review při změně veřejného schématu, doménového plánování a případného UI. |
| P-03/P-04 | Binární poskytovatelé, diskové Restore kandidáty, transakční apply, rollback a CAL-R09 jsou samostatné kroky 04–05. |
| P-05/P-06 | Reálný NAS a přenosná úložiště, automatika a migrace evidence nebo retence vyžadují své etapy 06–08. |

**Interní 03A/03B – GO v kvalifikovaném rozsahu.** **Připravenost pro 04A/04B – CONDITIONAL GO** po samostatném zadání a potvrzení smluv pro konzistentní zdroje, diskový staging a kandidáty. **Veřejná aktivace V2 – NO-GO v této etapě.** Nezávislé review zůstává odloženou branou.

## Stav předání

03A a 03B hotové v interním rozsahu. Výchozí SHA `f5b2e8d3d34a40e0275b0cc2f97c3bd49e059c0d`, ověřené implementační checkpointy `b790780`, `89ce4c7`, `04134ea`; konečný SHA je commit tohoto předání ověřený proti `origin/feature/backup-v2`. Testy a mezery jsou uvedeny výše. Před reprodukcí je potřeba nový build, lokální logy jsou pod `artifacts/spb-v2-03/`. 04A/04B nezačaly, další práce vyžaduje samostatné zadání.
