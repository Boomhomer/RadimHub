# SPB-V2-02 – Specifikace a kvalifikace prototypu Backup Format V2

Zadání schváleno 11. 12. 2026. Pracovní větev `feature/backup-v2` vychází z `origin/main` na `9cb6c0d`. Autoritativní podklady jsou [Backup V2](BACKUP_FORMAT_V2.md), [review](BACKUP_FORMAT_V2_REVIEW.md), [RH-077](CALENDAR_RH077.md) a [RH-048](ARCHIVE_TOOL_LITE.md). Platí schválená rozhodnutí B1–B8 v [jejich společném vyhodnocení](BACKUP_FORMAT_V2.md#vyhodnocení-nezávislého-review--schváleno-9-12-2026).

## Schválené zadání

| Blok | Výstup |
|---|---|
| 02A | Audit změn od `3396596`, inventář konzumentů, CAL-R07/R09 a kandidáti backendu včetně závislostí a licencí. |
| 02B | Návrhy identifikace, manifestu, kompatibility, kontraktů, lokální a externí publikace, stagingu a volitelných cílů. Příklady, invarianty a otázky k review. |
| 02C | Izolovaný, verzovaný a reprodukovatelný prototyp .NET ZIP s cíleným round-trip, streamingem, kompresí podle položky, kontrolou velikostí/SHA-256 a rušením. |
| 02D | Defenzivní syntetické fixtures a kontroly struktury, jmen, obsahu, rozpočtů a vlastnictví stagingu. |
| 02E | Kvalifikace fyzického kontejneru 10 GiB, položky nad 4 GiB, 10 000 položek a dodatečné RAM do 256 MiB. Nejprve ověřit kapacitu a prostředí. Změřit CPU, čas, průchodnost, kompresi, ZIP64 a dlouhý cancel. |
| 02F | Návrh režimů, plánování, retence, připnutí, migrace evidence, upozornění a nezávislé externí kopie. |
| 02G | Hranice sdílené infrastruktury a návaznost na Singularity s odůvodněním. |
| 02H | Výsledky, reprodukce, GO/NO-GO, rozhodnutí k review a návrh zadání SPB-V2-03. |

Bloky projdou postupně cíleným ověřením, aktualizací předání, samostatným commitem a ověřeným pushem. Schválen je fetch, případný pull, práce na této větvi a její průběžné či WIP commity a push. Rozsah zahrnuje dokumentaci a izolovaný prototyp se syntetickými daty v ignorovaném `artifacts/`. Produkční integrace, skutečné zálohy, plošná regrese, nové funkce modulů, subagenti, vydání, merge a zahájení 03 jsou mimo rozsah.

## 02A – Změny od referenčního auditu

| Nález | Změna a dopad pro V2 |
|---|---|
| BV2-01 | `BackupFormat.Decode` vyhodnocuje interval podporovaných verzí adaptéru. Kontejner V1 a jeho limity zůstávají. Čtečka obou formátů musí zachovat statusy neznámé komponenty a nepodporované verze. |
| BV2-04 | `BackupAdapter` přidal `MinimumPayloadVersion`, `Supports` a validaci s uloženou verzí. Prism a Calendar používají upgrady při validaci i obnově. Kompatibilní most V2 musí předat původní verzi i JSON a nesmí upgrade provést dvakrát na téže hodnotě. |
| BV2-07, BV2-08 | Obecný plánovač a cílový kontrakt mají stejný kód. Calendar nyní ověřuje dva cíle. Přeskočení změny se stále plánuje s revizí cíle, takže fyzicky nepřístupný druhý cíl bezpečně odmítne obnovu. Nový kontrakt musí modelovat rozhodnutí o účasti cíle před čtením jeho revize a zachovat ochrany účastnících se cílů. |
| BV2-12 | V produkční kompozici přibyl druhý cíl Calendaru. Kontrakt registru a počet registrovaných komponentových plánovačů se nezměnily. |

BV2-02/03/05/06/09/10/11 přebíráme z referenčního auditu podle nezměněných zdrojových kontraktů. Doložení změn: `git diff 3396596..9cb6c0d -- src/RadimHub.Backup src/RadimHub.Restore src/RadimHub.Storage src/RadimHub.Integration src/RadimHub.Shell/HubComponents.cs`. Relevantní historie: Prism `ce17136` a `a17e4c8`, Calendar `0985716` a `512ad86`.

### Produkční registrace a konzumenti

| ID zálohy | Adaptér, zápis / čtení payloadu | Registrované Restore targety |
|---|---|---|
| `Shell` | `ShellTransfer`, 1 / 1 | `shell.settings`, `shell.backup-schedule`. Lokální potvrzení externí cesty zůstává mimo přenosné nastavení. |
| `Rozcestnik` | `RozcestnikTransfer`, 1 / 1 | `rozcestnik.links`. Pathfinder používá původní ID a lokalitu dat, vlastní plán skládá uvnitř cíle. |
| `ImageConverter` | `ImageConverterTransfer`, 3 / 1–3 | `imageconverter.workspace`, `imageconverter.profiles`, `imageconverter.assets`. Zachovat upgrady a přenos reprezentace vlastních prvků; soubory v tomto JSON kontraktu nejsou obecné zdroje V2. |
| `XmlFeedExplorer` | `XmlFeedExplorerBackup`, 1 / 1 | `xmlfeedexplorer.catalog`, `xmlfeedexplorer.workspace`. `XmlRestorePlanner` je jediný registrovaný `IComponentRestorePlanner` a validátor společného kandidáta. Zachovat schvalování konkrétního fingerprintu volného textu a kontrolu chráněných kořenů. |
| `Kalendar` | `CalendarTransfer`, 2 / 1–2 | `kalendar.calendar` (poznámky a události), `kalendar.workspace` (preference). `CalendarRestorePlanner` je doménový plánovač uvnitř notes targetu. |

`HubComponents.Providers` skládá pět poskytovatelů a `ComponentRegistry` registruje adaptéry, cíle a plánovače nezávisle na otevřeném editoru. Celkem pět adaptérů, deset cílů a jeden registrovaný plánovač. Dílčí plánovače Prismu, Pathfinderu a Calendaru volají přímo jejich cíle. Plánovač aktualizací XML feedů pořizování záloh nespouští.

- Ruční export z `SettingsBackups` vybere komponenty a místní cestu, přes `TaskService` a `BackupEngine` publikuje ověřený soubor. Volitelná externí kopie následuje po lokálním úspěchu. Schválení obsahu XML se týká konkrétního snapshotu.
- Automatika `ShellComposition` → `ShellBackupScheduler` po otevření Shellu, časovačem a tlačítkem okamžité kontroly. `BackupScheduleStore` určuje komponenty, cadence, retenci a lokální potvrzení externí cesty. `AutomaticBackups` spravuje běh, evidenci, připnutí, ověřenou retenci a externí kopii; stav je čten také přehledem úložiště a domovské obrazovky. Automatika je na čistém profilu vypnutá.
- Interaktivní obnova `SettingsRestore` čte soubor, volí komponenty, Merge/Replace a řešení konfliktů, připraví `RestorePlanner.Preview` a předá potvrzený plán přes `SettingsRestoreRunner` do `ShellComposition.ApplyAsync` a `RecoveryLifecycle`. Koordinátor vlastní preflight, ochranné kopie, žurnál a rollback. Při startu `RecoveryStartup` zotavuje přerušenou operaci před otevřením editorů. Automatické spuštění obnovy ze zálohy nebylo v produkčních vstupních bodech nalezeno.

**CAL-R07.** Nečitelné preference nesou v payloadu V2 Calendaru `unreadable`. Poznámky se dál exportují. V kontejneru V2 má adaptér vydat strojově čitelné upozornění pro výsledek zálohy i náhled.

**CAL-R09.** Logicky poškozený, fyzicky čitelný soubor lze ponechat beze změny se známou revizí. Fyzicky nepřístupný soubor nedovolí bezpečně dokončit dnešní plán. Zachovat výchozí odmítnutí a nabídnout výslovný nový plán bez skutečně nezávislého cíle.

### Backend a licence

- `System.IO.Compression` je součástí runtime .NET se zdrojovou licencí MIT. Pro nový ZIP prototyp stačí existující .NET 10 bez nové NuGet nebo distribuční závislosti. XmlFeeds používá `ZipArchive` k výběrovému čtení ZIP, `ZipArchive` pro XLSX export a `ZipFile` pro XLSX vstup. Zkoušený runtime upřesní 02C–E. [Zdroj licence a runtime](https://github.com/dotnet/runtime/blob/v10.0.15/LICENSE.TXT)
- `SharpZipLib` 1.4.2 je přímo připnutý v XmlFeeds a používá se pro CRC32 a GZIP inflaci. Ověřený lokální nuspec uvádí MIT a .NET 6 asset bez dalších balíčkových závislostí. Starší varianta .NET Standard 2.0 deklaruje další dva balíčky. ZIP cesta XmlFeeds má vlastní preflight bez ZIP64; jeho přímé převzetí nestačí. [Připnutý NuGet balíček](https://www.nuget.org/packages/SharpZipLib/1.4.2)
- Balíčkové reference ani produkční volání SharpCompress, libarchive nebo 7-Zip nebyly v `src/` nalezeny. Jde o kandidáty RH-048 s rozdílným distribučním a licenčním profilem. Přesné artefakty a jejich licence patří do AT-A, pokud vyvstane potřeba dalšího backendu. [Kandidáti RH-048](ARCHIVE_TOOL_LITE.md#3-technologická-rešerše-a-rozhodnutí-at-a)

**Ověření 02A.** Statický diff, inventář registrací, vyhledání produkčních volání a kontrola NuGet lockfile a nuspec. Pouze dokumentace, takže bez nového běhu produkčních testů. Výsledky Calendaru uvedené v RH-077 se v této etapě nevykazují jako nově naměřené.

## 02B – Návrh obálky a kontraktů k review

Schválené principy jsou ZIP/ZIP64, čtení V1, nezávislé verze payloadů, pravidla B1–B8, Local First a zachování doménových a transakčních ochran. Následující jména, meze a rozhraní jsou pracovní návrh této etapy.

### Identifikace a manifest

Navržená přípona je `.rhbackup`. Rozpoznání v jednom otevřeném, seekovatelném souboru: běžný ZIP začínající lokální ZIP hlavičkou, s právě jedním kořenovým `manifest.json`, jehož `format` je `radimhub.backup` a `version` je podporované celé číslo. Obálka s identifikátorem a neznámou verzí dostane diagnostiku nepodporované verze. ZIP bez platného manifestu je odmítnut. JSON se předá stávající omezené a ověřující čtečce V1 podle jejího formátu. Po chybě zvolené větve se přechod do jiné větve nepovoluje. Přípona je pro dialog a evidenci.

```json
{
  "format": "radimhub.backup",
  "version": 2,
  "backupId": "f927f98f-b411-4e00-8293-b45e5f048275",
  "createdUtc": "2026-12-11T08:30:00Z",
  "kind": "manual",
  "scope": "custom",
  "components": [
    { "id": "Kalendar", "payloadVersion": 2, "payload": "data/00000001", "files": [] },
    { "id": "Example", "payloadVersion": 1, "payload": "data/00000002", "files": [
      { "id": "asset-17", "entry": "data/00000003" }
    ] }
  ],
  "entries": [
    { "name": "data/00000001", "size": 2, "sha256": "44136fa355b3678a1146ad16f7e8649e94fb4fc21fe77e8310c060f61caaff8a", "compression": "deflate" },
    { "name": "data/00000002", "size": 2, "sha256": "44136fa355b3678a1146ad16f7e8649e94fb4fc21fe77e8310c060f61caaff8a", "compression": "deflate" },
    { "name": "data/00000003", "size": 0, "sha256": "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", "compression": "store" }
  ],
  "warnings": [
    { "componentId": "Kalendar", "code": "calendar.layout.unreadable", "targetId": "kalendar.workspace" }
  ]
}
```

Ilustrace mapování používá `{}` (2 bajty) a prázdný binární soubor s reálnými SHA-256. Doménový validátor Calendaru samotné `{}` nepřijme. `kind` je `manual` nebo `scheduled`; `scope` je `configuration`, `complete` nebo `custom`. `backupId` je neprázdné UUID, čas je UTC. Manifest je objekt ve striktním UTF-8 bez BOM, s odmítnutím duplicitních a neznámých vlastností, neplatných typů a přesahů rozpočtu. Neznámé kódy upozornění se zobrazí jako obecné upozornění s kódem; výpočet výsledku a lokalizace patří volajícímu, bez textu převzatého z nedůvěryhodného manifestu.

- Komponenta zachovává stávající stabilní ID a porovnání `OrdinalIgnoreCase`. Položka je identifikovaná dvojicí komponenta + logické ID. Logické ID je navrženo jako ASCII token délky 1–64 se stejnou gramatikou a porovnáním jako ID komponenty. Doménová jména ani původní cesty se do fyzických názvů nepřenášejí.
- Fyzické názvy tvoří pouze `manifest.json` a `data/NNNNNNNN` s osmi dekadickými číslicemi a nenulovým pořadovým číslem. Přesná velikost písmen a rozdělovač `/` jsou součástí formátu. ZIP používá pouze běžné soubory (bez odkazů, adresářových položek a reparse pointů). Výstupní cesty stagingu se generují nezávisle na názvech vstupu.
- Komponenta deklaruje právě jeden JSON payload a nula či více souborů. Každá obsahová ZIP položka musí mít právě jednu deklaraci i právě jednu vazbu a každá vazba existující obsah. Doménové odkazy používají logická ID; adaptér kontroluje odkazy, kategorie, význam a konzistenci. Osiřelé a vícenásobně odkazované fyzické položky jsou chybou; bez implicitní deduplikace.
- `size` je nezáporný `long` v rozbalených bajtech, `sha256` je 64 malých hexadecimálních znaků. `compression` deklaruje Store (0) nebo Deflate (8) a souhlasí s fyzickou metodou. Nepoužívat šifrované nebo vícedílné archivy. Manifest se ověřuje strukturálně a pomocí ZIP CRC, datové položky rovněž SHA-256 a skutečně načtenými bajty. SHA-256 zajišťuje kontrolu integrity, nikoli autentizaci manifestu.
- Hranice čtení jsou explicitní pro fyzický soubor, centrální a lokální metadata, počet položek, velikost/hloubku manifestu a payloadu, skutečně rozbalené bajty, souběh a kapacitu stagingu. Prototyp může mít užší syntaktickou podmnožinu ZIP a vlastní testovací meze. Ochrana se uplatní ještě před vytvořením indexu ZIP v paměti.

### Capture, publikace a kompatibilita

Zachovat JSON adaptéry a jejich doménové DTO. Kompatibilní most exportuje JSON a verzi současného adaptéru do samostatné položky. Při čtení V1 a V2 projde uložený payload stejnou doménovou validací a případným upgradem s původním číslem verze. Komponenta s neznámou verzí či bez registrace má viditelný stav a nesmí být bez upozornění zařazena do obnovy. V1 zůstává čitelný pomocí stávajících limitů a pravidel; V2 netvoří náhradu za samostatnou výměnu JSON.

Volitelný poskytovatel souborů předá logické ID, délku, kompresní třídu a vlastněný stream z konzistentního zdroje, případně z neměnného snapshotu. Záznam logického ID a svázaná metadata vzniknou z téže revize. Číst jednou průběžně přes omezený buffer, počítat SHA a délku z týchž bajtů a při změně zdroje odmítnout celý výsledek nebo omezeně zopakovat capture komponenty. Adaptér zajišťuje soudržnost jednoho snapshotu. Globální časový bod je zaručen pouze s koordinací všech zdrojů.

Lokálně vytvořit jedinečný staged soubor na svazku cíle, dokončit ZIP, flushnout data, ověřit ze stabilního zdroje a publikovat bez přepsání. Pro evidence a externí přenos počítat celý kontejnerový hash streamovaně. Externí cestu potvrdit místně, kopírovat jen z ověřené lokální zálohy přes vlastní externí dočasný soubor a ověřit velikost a hash před/po publikaci podle doložených záruk svazku. Výsledek `local` a `external` má samostatné stavy; externí stav `uncertain` vyžaduje ověření skutečného cíle před opakováním. NAS a fyzické zotavení vyžadují pozdější kvalifikaci.

### Obnova a CAL-R09

Po importu jednoho stabilního souboru do soukromého místního stagingu validovat celý kontejner a materializovat jen zvolené kandidáty. Plán obsahuje ID operace, identitu a hash kontejneru, výběr komponent, režim, řešení konfliktů, seznam účastnících se a výslovně vynechaných cílů, doménové závislosti, původní revize a délky/hashe kandidátů. Staging je vlastněná krátkodobá zápůjčka s rozpočtem, možností zrušení a invalidací při změně plánu. Před prvním zápisem pod bránou znovu ověřit plán, zdroj, kandidáty, revize, kapacitu a ochranné kopie. Od chvíle předání důkazů žurnálu řídí jejich životnost zotavení; expirace náhledu je nesmí uvolnit. Pro vhodné kolekce kvalifikovat oba kroky řízené výměny složky dle B2 a všechny mezistavy.

Volitelnost cíle deklaruje výhradně doména, nikdy manifest. Při fyzicky nepřístupném `kalendar.workspace` nabídnout uživateli nový náhled s výslovnou volbou „Obnovit jen poznámky“. Nový plán vznikne před čtením vynechaného cíle a pouze po prokázání nezávislosti poznámek na preferencích. Vynechaný cíl nemá falešnou revizi ani prázdný kandidát. Nemá zápis, kapacitní rezervaci, ochrannou kopii, žurnálový záznam cíle ani rollback. Rozhodnutí, důvod a identita vynechaného cíle jsou v potvrzení a výsledku operace. Koordinátor odmítne závislý nebo povinný vynechaný cíl a při jakékoli změně výběru vyžádá nový potvrzený plán. Čitelný poškozený obsah zachová dnešní pravidla. Nový kontrakt kvalifikovat pro Merge/Replace, zámek, oprávnění, přesun a chybu po zápisu poznámek.

**Ověření 02B.** Křížová kontrola manifestu a kontraktů s B1–B8, inventářem 02A a požadavky CAL-R07/R09. Testy schématu a čtení fyzického archivu patří do 02C–E.

**K review.** Přípona a identifikátor; zmrazení schématu včetně kompresní metody, kódů upozornění a pravidel rozšíření; produktové rozpočty; garance stabilního zdroje a vlastnictví stagingu; cíle podporující opt-out a jejich doménové závislosti; ověření externí publikace. Prototyp má ověřit návrh, rozhodnutí se uzavřou s uživatelem.

## 02C – Izolovaný prototyp

[Zdroj prototypu](../prototypes/BackupV2/BackupV2.csproj) stojí mimo solution a používá pouze runtime .NET. Z kořene repozitáře v PowerShellu na Windows x64:

```powershell
dotnet build prototypes/BackupV2/BackupV2.csproj -c Release --artifacts-path artifacts/spb-v2-02/build -v quiet
dotnet artifacts/spb-v2-02/build/bin/BackupV2/release/BackupV2.dll roundtrip
```

Nově ověřeno na SDK 10.0.404 / runtime 10.0.15: build bez chyb a varování, tři kontroly PASS (manifest, shodné UTF-8 a binární bajty, kompresní volby, velikost/hash; zrušení zápisu a ověření po prvním bloku s úklidem). Zdrojový binární soubor se čte pod jedním handle, 128 KiB buffer se opakovaně používá pro obsah a SHA. Pouze malá fixture kontroluje shodu po úplném načtení výstupu. Cancel testy ověřují zánik pracovního adresáře. Každý běh vytváří vlastní jedinečný adresář a nové soubory v `artifacts/spb-v2-02/`; obsah archivů neovládá cesty. Sestavení prototypu zůstává pro další bloky.

Následující 02D doplní bezpečnostní preflight pro nedůvěryhodné kontejnery, přísnou validaci manifestu a negativní fixtures. Kladné testy 02C běží se syntetickými daty v kontrolovaném prostředí.

## 02D – Bezpečnost kontejneru

`dotnet artifacts/spb-v2-02/build/bin/BackupV2/release/BackupV2.dll security` spouští verzované malé, syntetické fixtures v [SecurityChecks](../prototypes/BackupV2/SecurityChecks.cs). Na stejném SDK/runtime nově prošlo 32 odmítnutí a jedna kontrola stagingu. Opakovaně prošly i tři kontroly 02C. Všechny pokusy o čtení porušeného archivu používají paměťové streamy bez extrakce.

- Před vytvořením indexu `ZipArchive` preflight kontroluje omezený centrální adresář, počet položek, fyzické rozsahy, vazbu na lokální hlavičky, názvy, velikosti, metody a příznaky. Povolený formát je úzká podmnožina seekovatelného ZIP writeru, s uloženým manifestem, Store/Deflate a bez komentářů, svévolných extra fields, odkazů, šifrování či více disků. ZIP64 syntaxi obsahuje kód, fyzická kvalifikace je v 02E.
- Kontroly odmítly chybějící a neplatný manifest, duplicitní klíče, chybné UTF-8, nepodporovanou verzi, duplicitní a kolidující ZIP názvy, traversal, absolutní i Windows problematické názvy, linkové atributy, chybějící a nedeklarovaný obsah, neplatné vazby, poškozený obsah a useknutý archiv, nesouhlas lokálních a centrálních metadat, Deflate64 a překročené rozpočty. Fixture s deklarovanou velikostí menší než reálný výstup ověřila odmítnutí při čtení bajtů.
- Při čtení Deflate používá prototyp samostatný fyzicky omezený vstup a veřejný `DeflateStream` bez velikosti převzaté z hlavičky. Délka se kontroluje v každém kroku a z přebytečného bloku se do výstupu nic nepíše. Tím bezpečnost závisí na skutečně vydaných bajtech. Spínač přísné validace Deflate je kvalifikován s připnutým runtime. Veřejné API neposkytuje spolehlivý důkaz, že dekodér spotřeboval každý komprimovaný bit včetně případných dodatečných dat uvnitř povoleného rozsahu. Tuto hranu znovu posoudit před produkcí. [Zdroj DeflateStream pro použitý runtime](https://github.com/dotnet/runtime/blob/v10.0.15/src/libraries/System.IO.Compression/src/System/IO/Compression/DeflateZLib/DeflateStream.cs)
- .NET 10 při čtení ZIP samo nekontroluje CRC. Prototyp ověřuje CRC bajtů uloženého manifestu, konzistenci údajů ZIP a velikosti/SHA-256 skutečného obsahu datových položek. Samostatný výpočet CRC datových položek a volba finálního API zůstávají k review. SHA-256 z nedůvěryhodného manifestu nepotvrzuje původ. [Chování .NET při čtení ZIP](https://learn.microsoft.com/en-us/dotnet/standard/io/zip-tar-best-practices)
- Staging má výhradně vygenerovaný adresář vytvořený bez přepsání, vlastní handle a evidenci vlastních souborů a nerekurzivní úklid. Lokální fixture ověřila konflikt velikosti písmen i odmítnutí reparse předka bez zápisu do adresáře, na který odkazoval. Windows test odkazu předpokládá možnost vytvořit symbolický odkaz (jako při tomto běhu). Prototyp předpokládá důvěryhodný pracovní kořen bez souběžného přepisování jeho adresářů stejným nebo privilegovaným uživatelem. Produkční ACL, ověření identity a cesty pod handle, zotavení po pádu a koordinace obnovy se tímto nekvalifikují.

## 02E – Výkon a ZIP64

### Prostředí a reprodukce

Windows x64 10.0.26300, Ryzen 7 2700X, SDK 10.0.404, runtime 10.0.15, pevný zdravý místní svazek NTFS. Pracovní adresář projde kontrolou reparse předků. Před prvním velkým během bylo volných `1 212 076 867 584 B`; před opakováním `1 201 339 449 344 B`. Každý běh 10 GiB vyžaduje alespoň 12 GiB volných pod stejným svazkem (jeden archiv a 2 GiB rezervy). Vstupy se generují průběžně z malého deterministického bloku, verifikace nikam neextrahuje. Seekovatelný omezený výstup zakazuje překročit 10 GiB. První běh strop korektně zastavil před zápisem koncového záznamu. Výpočet režie zohlednil další lokální ZIP64 hlavičku, poté se spustil celý scénář znovu. Selhání prvního výpočtu se do výsledků průchodnosti nezapočítává.

```powershell
Get-Volume -DriveLetter D | Select-Object DriveLetter,FileSystem,DriveType,HealthStatus,SizeRemaining
dotnet build prototypes/BackupV2/BackupV2.csproj -c Release --artifacts-path artifacts/spb-v2-02/build -v quiet
dotnet artifacts/spb-v2-02/build/bin/BackupV2/release/BackupV2.dll roundtrip
dotnet artifacts/spb-v2-02/build/bin/BackupV2/release/BackupV2.dll security
dotnet artifacts/spb-v2-02/build/bin/BackupV2/release/BackupV2.dll bench small | Tee-Object -FilePath artifacts/spb-v2-02/bench-small.log
dotnet artifacts/spb-v2-02/build/bin/BackupV2/release/BackupV2.dll bench entries | Tee-Object -FilePath artifacts/spb-v2-02/bench-entries.log
dotnet artifacts/spb-v2-02/build/bin/BackupV2/release/BackupV2.dll bench large | Tee-Object -FilePath artifacts/spb-v2-02/bench-large.log
```

Na jiném checkoutu upravit písmeno svazku příkazu Get-Volume. Spouštět sériově, po každém běhu ověřit `$LASTEXITCODE`. Surové výsledky jsou lokální `artifacts/spb-v2-02/bench-*.log`; Git přenáší tuto tabulku, zdroj a příkazy. Pracovní archivy se po skončení mažou z vlastních adresářů.

### Výsledky

Základna je working set a private bytes procesu po přípravě malého generátoru a GC před fází zápisu každého scénáře. Working set se vzorkuje každých 20 ms a kontroluje vůči procesnímu high-water mark. Private bytes zachycují vzorkované maximum. Obě metriky zahrnují běh .NET, pomocnou verifikaci a JIT, když se projeví jako přírůstek. Nezahrnují systémovou cache souborů. Zápis zahrnuje dokončení ZIP a flush na disk, čtení následuje bez vyprázdnění OS cache. CPU je součet času vláken procesu. Průchodnost používá rozbalené MiB za sekundu. Každý řádek je jeden cílený běh.

| Scénář | Bajtů ZIP | Zápis s / CPU s / MiB·s⁻¹ | Čtení a ověření s / CPU s / MiB·s⁻¹ | Max. dodatečný RSS / private MiB |
|---|---:|---:|---:|---:|
| Text Store, 64 MiB | 67 109 786 | 1,022 / 1,031 / 62,6 | 0,088 / 0,125 / 725,4 | 11,0 / 2,4 |
| Text Deflate, 64 MiB | 780 524 | 0,117 / 0,078 / 547,9 | 0,044 / 0,047 / 1 459,2 | 1,0 / 1,0 |
| GZIP Store, asi 67,5 MiB | 70 778 394 | 1,063 / 0,469 / 63,5 | 0,066 / 0,047 / 1 016,1 | 3,6 / 1,6 |
| GZIP Deflate, asi 67,5 MiB | 75 355 807 | 2,436 / 2,266 / 27,7 | 0,607 / 1,469 / 111,2 | 3,9 / 3,3 |
| 10 000 fyzických položek (9 998 souborů, payload, manifest) | 3 418 852 | 1,729 / 3,109 / 0,353 | 1,010 / 2,406 / 0,604 | 41,5 / 31,2 |
| Fyzických 10 GiB, dvě velké položky Store | 10 737 418 240 | 146,162 / 55,734 / 70,1 | 153,043 / 50,047 / 66,9 | 10,4 / 5,3 |

Fyzický archiv byl běžný NTFS soubor bez atributu komprese a bez sparse. Obě Store položky měly fyzicky více než 4 GiB, největší měla přesně 5 GiB. Strukturní kontrola potvrdila ZIP64 adresář i ZIP64 údaje obou položek a BCL index souhlasil s ověřenými rozsahy. Test s 10 000 položkami ověřil počet a metadata při malém objemu, kde ZIP64 ještě nebyl nutný. Dlouhé operace vyšly po požadavku na zrušení ve 256 MiB v čase 0,90 ms pro čtení a 0,43 ms pro zápis. Hodnoty jsou reakce ve zvoleném bodě progrese. Fáze před požadavkem trvala 2,547 s pro čtení a 0,991 s pro zápis. Vlastní stage adresáře byly uklizeny.

Deflate u syntetického textu použil přibližně 1,16 % velikosti původních dat. U vstupu tvořeného GZIP členy zvětšil archiv zhruba o 6,5 % a zvýšil CPU při zápisu. Tato dvojice podporuje B7 se Store pro již komprimovaný obsah. Výsledky syntetických scénářů nejsou univerzálními časy pro libovolná uživatelská data.

**Předběžné GO pro `System.IO.Compression` v omezeném profilu Backup V2.** Naměřené cíle 10 GiB, fyzická položka nad 4 GiB, 10 000 položek a nejvýše 256 MiB dodatečné RAM prošly. Produkční návrh musí vyřešit otevřené hranice z 02D. Zkouška nezahrnovala NAS, výpadek napájení, obnovu do uživatelských dat, alternativní verze runtime ani cizí archivy. Malé cílené kontroly 02C/02D znovu prošly na sestavení 02E; výpisy jsou v `artifacts/spb-v2-02/roundtrip.log` a `security.log`.

## 02F – Návrh režimů, plánování a retence

| Režim | Rozsah | Doporučená předvolba k rozhodnutí |
|---|---|---|
| Konfigurační | Nastavení Shellu a modulů, profily a explicitně označené malé strukturované položky. Zachovat stávající doménové vazby, např. profil Prismu a prostředky, které skutečně potřebuje. Poznámky Calendaru a katalog konfigurace Synapse mají v přehledu vlastní rozsah a stav capture. | Na nové instalaci ponechat automatiku vypnutou do opt-in. Po zapnutí předvolit tento režim každých 24 h, nejvýš 10 nepřipnutých, 1 GiB pro spravované zálohy tohoto plánu, návrh 64 MiB pro jeden konfigurační archiv. |
| Kompletní | Všechny položky, které vybraný modul deklaruje jako obnovitelné, včetně podporovaných binárních souborů. Povolené je celé konzistentní vydání nebo explicitní neúplný výsledek; při chybě povinné položky zálohu nevydat jako úplnou. | Výchozí pouze ruční. Volitelný dvoutýdenní plán po opt-in; nejvýš 3 nepřipnuté, 30 GiB pro tento plán s ověřením kapacity. |
| Vlastní | Výslovný výběr komponent a jimi deklarovaných kategorií; závislé položky zahrnout se souhlasem nebo odmítnout neúplný výběr. | Ruční jako výchozí. Automatický vlastní plán až s výslovnou volbou rozsahu, frekvence a rozpočtu. |

Kopie neuloženého konceptu, autosave žurnály, cache, dočasná data a libovolné externí soubory do režimů nevstupují. Náhled před spuštěním i výsledek uvádějí režim, seznam zahrnutých kategorií, vynechané kategorie, poslední publikovanou revizi a známé neuložené změny. Nedostupnost volitelné kategorie (např. CAL-R07) je strukturované upozornění a je viditelná i při obnově. Nečitelnost či chybějící oprávnění se nepopisuje jako úspěšný úplný export. Souhlas se zahrnutím volného textu XML zůstává svázaný s konkrétním snapshotem.

### Plánování a stav publikace

Jeden capture a místní publish job na profil přes existující koordinaci zapisovatelů a vlastnický lock evidence. Automatika používá TaskService a znovu vyhodnotí splatnost pod lockem. Po startu provést nejvýš jeden zmeškaný běh každého aktivního plánu, bez dohánění historie. Manuální okamžitý běh respektuje stejnou volbu rozsahu a kapacitní preflight. Přednost při souběhu má konfigurační plán, další plány řadit sériově; znovu ověřit kapacitu a revizi před startem. Při dočasné chybě zobrazit důvod a použít omezený odstup, návrh 15 min až 1 h; při potřebě schválení čekat na akci uživatele.

Lokální publikace má stav dokončeno, dokončeno s upozorněním, chyba nebo zrušeno. Jen nový ověřený lokální záznam posouvá termín dalšího capture. Externí výsledek je samostatný (nevyžádáno, čeká, kopíruje se, ověřeno, chyba, nejasný výsledek). Přenos lze bezpečně opakovat z existující lokální zálohy po ověření identity a hashe. Během přenosu držet zápůjčku proti retenci, při chybě ji uvolnit; nejasný výsledek nejprve rekoncilovat kontrolou cílového souboru. V cílovém adresáři se nemažou existující zálohy automaticky.

### Retence, připnutí a migrace

- Limity podle počtu *i* skutečné velikosti aktuálně ověřených místních souborů, návrh 32 GiB souhrnně ve správě automatických plánů. Před capture provést kapacitní preflight s odhadem výstupu, rozpočtem stagingu a navrženou rezervou 2 GiB volného disku. Zohlednit volné místo na svazku nezávisle na logickém součtu délek. Místní úspěch a bezpečně zapsaná evidence předcházejí retenci. Pokud bezpečná současná existence nové a staré zálohy nesplní tvrdý diskový rozpočet, běh zastavit s konkrétním důvodem.
- Spravované a nepřipnuté ověřené zálohy od nejstarší podle času a stabilního ID, v rámci politiky plánu. Zachovat alespoň poslední ověřenou zálohu dotčeného plánu. Připnuté vždy zachovat a zahrnout jejich bajty do kapacitního součtu; při vyčerpání rozpočtu požadovat rozhodnutí o připnutí nebo kapacitě. Ruční zálohy mimo automatický kořen a externí kopie do retence nevstupují. Každé odstranění zachová ověření identity, skutečné cesty a souboru pod handle, délky, hashe a vlastnictví. Cizí, nejisté, zamčené a poškozené soubory ponechat s diagnostikou. Kapacitní sdílení neimplikuje deduplikaci.
- Migrace evidence pod stávajícím lockem: striktně přečíst V1, uložit ověřenou ochrannou kopii původní evidence, zavést explicitní formát každého záznamu, `long` délku, zachovat ID, čas existující evidence, identitu, hash, pin a vazbu na starou pevně odvozenou cestu. Historické V1 označit jako původní režim se zachovaným rozsahem bez domýšlení úplnosti nebo časů jednotlivých souborů. Při souběžné změně revize nevydat migraci; atomicky publikovat nový záznam evidence a znovu jej načíst. Restart rozliší původní revizi, úspěšnou migraci a neurčitý stav podle uloženého důkazu. Návrat ke starému formátu až po ověření, že by neztratil nové V2 záznamy. Potvrzení externí cesty zůstává místní.
- Stávající aktivní plány zachovají cadence, pin, výběr a rozsah do rozhodnutí o přechodu. Neznámá či poškozená evidence se bez důkazů nepřepisuje a V1 nesmí po migraci automaticky smazat V2. Osiřelý soubor lze znovu připojit pouze s ověřitelným místním dokladem publikace, ne skenem podle názvu. Při pádu mezi smazáním a zápisem evidence znovu ověřit pod stejným lockem, co opravdu chybí a zda se identita cesty nezměnila.

**Ověření 02F.** Návrh porovnán s `BackupScheduleStore`, `ShellBackupScheduler`, `AutomaticBackups`, `LocalBackupFile` a B3/B4. Produkční implementace politiky a její testy patří do 06. K uživatelskému schválení předložit opt-in, výchozí režim, kategorie včetně Prismu a Calendaru, frekvence, meze, zacházení se stávajícími plány, chování při vyčerpání pinned kapacity a pravidla opakování externí publikace.

## 02G – Doporučená hranice sdílené infrastruktury

[RH-048 § 4 a 4.1](ARCHIVE_TOOL_LITE.md#41-technologická-návaznost-na-backup-v2-schváleno-9-12-2026) předpokládá ověřený provider, schopnosti podle formátu a bezpečnou práci s cizími archivy. V2 má doložený ZIP/ZIP64 na místním NTFS pro vlastní obálku. Obě části lze využít nezávisle na dostupnosti druhé.

| Schopnost | Využití a hranice |
|---|---|
| ZIP/ZIP64 metadata a streamované I/O | Sdílit čtení omezeného indexu, 64bitové velikosti, omezené rozsahy vstupu a výstupu, streamovací smyčku a jednotky progress/cancel. Dvě cesty v prototypu mají důvod: BCL writer/index a limitované čtení Deflate bez deklarované délky. Nejdříve ověřit, zda finální provider bezpečně pokryje obě role s menším množstvím vlastního parsing kódu. |
| Komprese po položkách | Sdílet volbu Store/Deflate a zdokumentované schopnosti backendu. Backup rozhoduje dle doménové kategorie a měření 02E, Singularity podle profilu a kvalitativních voleb uživatele. |
| Integrita | Sdílet kontrolovanou délku, inkrementální hash/CRC mechanismus a diagnostiku. Pro Backup je závazná vazba SHA-256 na manifest. Singularity ověřuje formátové CRC a stav dekomprese cizích dat podle schopností provideru. Samostatný test CRC všech položek je pro obecné ZIP čtení podmínka. |
| Názvy a cesty | Sdílet jen auditované stavební kameny pro bezpečné cesty a staging. Kanonické názvy `data/NNNNNNNN` patří V2. Singularity potřebuje vlastní politiku kódování, adresářů, kolizí, reparse a odkazů, vnoření, bezpečné extrakce a publikace na zvolený cíl. |
| Rušení | Společný token v I/O, preflight po omezených blocích, měřit reakci a ukončení vlastnictví. Worker či CLI potřebují samostatný důkaz omezení, přerušení a úklidu celého procesu. |

Doporučení pro 03 je udržet ZIP mechanismy interně za úzkou UI-nezávislou hranicí Backup, se samostatnou doménovou validací. Manifest, adaptéry, CAL-R07/R09, volba záloh, retence, externí výsledky a životnost Restore plánu zůstávají v doméně Backup/Restore. Pokud AT-A prokáže kompatibilní druhý konzument, preferovat jediný `RadimHub.ArchiveProcessing`, který již počítá s vlastníky archivních schopností. `RadimHub.Archiving` zůstává pracovní alternativou názvu. Případné vyčlenění přesunem existujícího kódu vyžaduje regresi skutečných konzumentů a samostatné rozhodnutí. Tato etapa žádný produkční projekt nepřidává.

### Kandidáti RH-048

- .NET 10 je předběžně zvolený pro vlastní ZIP V2. SharpZipLib 1.4.2 zůstává existující alternativou zejména pro kontrolované dekódování, pokud BCL nepůjde kvalifikovat v produkčním scope. Bez nového package reference v této etapě. Viz 02A a 02D.
- NuGet SharpCompress 0.50.12 deklaruje MIT a `net10.0` asset bez závislostí v nuspec. Starší cílové frameworky závislosti mají. Jde o možný provider pro širší potřeby RH-048, bez praktického porovnání v 02. [Balíček a závislosti](https://www.nuget.org/packages/SharpCompress/)
- Lokální Windows `tar.exe` hlásí bsdtar/libarchive 3.8.9 a verze jeho kodeků. To nedokládá vlastní redistribuovatelný artefakt projektu. Upstream zahrnuje BSD licenční varianty a distribuční closure závisí na zvoleném buildu. 7-Zip nebyl nalezen na PATH a jeho oficiální distribuce kombinuje LGPL s podmínkami pro části unRAR a BSD. Zvolit konkrétní artefakt, zdroj, verzi a notice případně v AT-A. [libarchive COPYING](https://github.com/libarchive/libarchive/blob/master/COPYING) · [7-Zip License](https://www.7-zip.org/license.txt)

**Ověření 02G.** Srovnání verzovaných schopností 02C–E s RH-048 § 3, 4, 4.1, 7 a AT-A; kontrola lokálních kandidátů, připnutého balíčku a upstream licencí. Doklady 02E se vztahují na zkoušený vlastní ZIP, místní NTFS a použitý runtime. Nový backend, odlišné formáty, cizí ZIP a publikaci do uživatelských cest musí AT-A kvalifikovat nezávisle. RH-048, RH-049 a RH-064 zůstávají v dosavadním schváleném stavu.

## 02H – Předání k nezávislému review

- 02A zachycuje jediný dotčený rozdíl sdíleného formátu po Prismu a rozšířený kontrakt Calendaru, včetně pěti produkčních registrací, deseti cílů a jednoho společného plánovače. 02B předkládá obálku, příklad mapování a bezpečné varianty CAL-R07/R09.
- 02C–E poskytují verzované kontroly a měření. **GO pro `System.IO.Compression` jako kandidáta pro vlastní Backup V2 ZIP/ZIP64**, v kombinaci s omezeným preflightem, streamováním v pevně vymezených fyzických rozsazích a aplikační verifikací. **Produkční schválení je otevřené.** Rozhodovací podmínky jsou bezpečné čtení včetně úplnosti Deflate/CRC, ochrana stagingu a bezpečná lokální publikace. NAS, výpadky, rollback a přenosné svazky vyžadují vlastní kvalifikaci.
- 02F doporučuje po opt-in automatický denní konfigurační režim a ruční úplné zálohy jako předvolbu. 02G doporučuje zatím interní archivní hranici a jediné případné vyčlenění do `RadimHub.ArchiveProcessing`, až bude ověřený druhý konzument.
- K rozhodnutí uživatele jsou formát včetně přípony, schéma a rozpočty, rozsah podpory ZIP metadat, volitelnost a nezávislost CAL-R09, upozornění a jejich terminologie, konfigurace automatických plánů a retence, podmínky případného vyčlenění, postavení RH-064 a prostředí pro externí kvalifikaci. Podrobné volby jsou v 02B, 02D, 02F a 02G.

### Návrh zadání SPB-V2-03

Po schválení směřovat k izolovanému produkčnímu kontejnerovému enginu. Nejprve uzavřít návrh manifestu a bezpečnostní profil archivu. Prověřit přísné ukončení Deflate, kontrolu CRC, zdvojený index z prototypu a hranici parseru na podporovaném runtime. Pokud veřejné API nezajistí požadované garance, porovnat s připnutým SharpZipLib na stejných fixtures a zdokumentovat důvod výběru.

1. Implementovat obsahovou detekci, omezenou čtečku V1 i V2, podporované verze payloadu Prismu a Calendaru a kompatibilní adaptér existujících JSON konzumentů. Připravit návrat strukturovaných upozornění CAL-R07 a jasný stav neznámých komponent. V1 zůstává čitelný se stávajícími revizemi a limity.
2. Oddělit konzistentní stream capture, hash a ověření souboru od publikace. Lokální publikaci kvalifikovat pod handle s vlastními oprávněními, rozpočtem, bezpečným dočasným souborem, flush a přesunem bez přepsání. Při selhání, zrušení nebo neurčitém stavu ověřit, že zachová existující zálohy i vlastní důkazy. Připravit strukturu nezávislého stavu externí kopie pro pozdější kvalifikaci.
3. Přenést cílené kontroly round-trip, bezpečnostních rozpočtů, kompatibility a chyb. Při změně backendu, cesty I/O či podmínek zopakovat dotčené části 02E. Sestavit skutečně dotčené konzumenty změněných kontraktů a ověřit Prism, Calendar a reprezentativní starší JSON payloady. Při nemožnosti doložit bezpečné čtení nebo publikaci zastavit před integrací.
4. Odložit doménové binární adaptéry, diskové Restore kandidáty a CAL-R09 apply do 04–05, automatiku a migraci evidence do 06, Shell UI do 07 a vzdálenou/distribuční kvalifikaci do 08. Uzavřít samostatným review kontejnerové hranice, výsledky a doporučením pro 04.

**Ověření 02H.** Zkontrolovány výstupy a návaznosti 02A–02G, reprodukční příkazy a oddělení nově naměřených výsledků od historických. Plošná regrese, sestavení Shellu, UI, obnova živých dat a produkční integrace neproběhly. Etapa mění pouze dokumentaci a samostatný prototyp, takže žádná komponenta nevyžaduje vydání nebo změnu verze.

## Schválené rozšíření 02I–02P

Uživatel výslovně schválil navazující kvalifikaci na `feature/backup-v2` od `50ec0dc`. Výchozí výsledky 02A–02H se přebírají podle platnosti pro konkrétní kód, runtime a prostředí.

| Blok | Schválený rozsah a výstup |
|---|---|
| 02I | Úplnost Deflate přes veřejná API, inkrementální CRC všech položek, revize preflightu a doložené doporučení backendu. |
| 02J | Hraniční a bezpečnostní fixtures, deterministické omezené mutace, rozpočty a bezpečnostní matice. |
| 02K | Izolovaná lokální publikace pod handle, fault injection, ochrana existujících prostředků a simulovaná externí kopie. |
| 02L | Obsahová detekce bez fallbacku, syntetická kompatibilita pěti produkčních kontraktů, verze Prismu a Calendaru, CAL-R07. |
| 02M | Diskoví kandidáti, plán a potvrzení, revize a vlastnictví, 64bitová kapacita a CAL-R09. |
| 02N | Izolovaný Merge/Replace kolekce, výměna složek, žurnál, selhání a zotavení v novém procesu. |
| 02O | Technická dekompozice 03–08, bezpečné mezistavy, kontrakty, reuse, migrace a plán kvalifikace. |
| 02P | Závěrečná kontrola důkazů, registr rizik, balíček pro nezávislé review a samostatná doporučení pro etapu 02 a zahájení 03. |

Zadání dovoluje pouze izolované prototypy, syntetické fixtures, cílená měření, statickou analýzu a vlastní testovací procesy. Produkční implementace, zálohy uživatele, Shell, změny verzí a AGENTS.md, merge, vydání a subagenti jsou mimo rozsah. Každý dokončený blok má cílené ověření, stav předání, samostatný commit a ověřený push. Rozhodnutí o produkční architektuře a zahájení 03 zůstává samostatnou uživatelskou bránou.

## 02I – Dokončení kvalifikace ZIP backendu

[DeflateMember](../prototypes/BackupV2/DeflateMember.cs) čte pouze fyzicky vymezený rozsah. SharpZipLib `Inflater(noHeader: true)` zpřístupňuje `IsFinished` a `RemainingInput`; čtečka vyžaduje platný poslední blok a konec právě na hranici deklarovaného rozsahu. Terminální výplňové bity posledního bajtu se posuzují podle dekodéru. Velikost výstupu se nadále vynucuje nezávisle na hlavičce. Nejde o nový dekodér. [Veřejný kontrakt Inflateru 1.4.2](https://github.com/icsharpcode/SharpZipLib/blob/v1.4.2/src/ICSharpCode.SharpZipLib/Zip/Compression/Inflater.cs)

[BackendChecks](../prototypes/BackupV2/BackendChecks.cs) na .NET 10.0.15 ověřil validní i prázdný stream, zastavení na fyzickém konci, odmítnutí useknutí, neplatného typu bloku a bajtu za finálním blokem. Srovnávací `DeflateStream` podporovaným API vrátil správný obsah i s dodatečným bajtem. Veřejné API nemá údaj o nenačteném zbytku interního bufferu. [Příručka ZIP pro .NET](https://learn.microsoft.com/en-us/dotnet/standard/io/zip-tar-best-practices)

CRC manifestu používá stejnou knihovnu jako data. Při čtení každého payloadu a binární položky počítá jediný průchod délku, SHA-256 a CRC32. Porušení CRC při korektním SHA i rozpor CRC mezi hlavičkami mají samostatné fixtures. BCL writer dál počítá ZIP CRC při zápisu. Ověření nadále zahrnuje omezený centrální adresář ještě před alokací indexu, kanonická jména, flagy, metody, lokální ZIP64 údaje a přesný soulad fyzických rozsahů bez mezer a překrytí. `ZipArchive` se při ověřování podruhé neindexuje; čtečka používá jediný již kvalifikovaný index a vlastní omezené rozsahy.

| Varianta | Výsledek porovnání |
|---|---|
| BCL writer a BCL reader s preflightem | ZIP64, streaming a bez balíčku. Čtení podle samotného BCL nedokládá přesný konec Deflate a .NET 10 při čtení ZIP samo nekontroluje CRC. |
| BCL writer a omezený preflight + SharpZipLib pro Deflate a CRC | Doporučený prototypový hybrid. Zachovává ZIP64 writer, transparentní ohraničení vstupu a kontrolu integrity v jednom průchodu. Přidává jednu připnutou závislost MIT již používanou v XmlFeeds a údržbu striktního parseru vlastního formátu. |
| SharpZipLib jako celý ZIP provider | Má ZIP64 API, ale automaticky nedokládá zde požadované limity indexu, fyzické shody a povolenou podmnožinu. Přechod celého writeru a readeru by vyžadoval vlastní kvalifikaci; nebyl potřeba. |

Z krátkého běhu `bench small` vyšlo čtení s verifikací 459,9 MiB/s text Store, 473,9 MiB/s text Deflate a 81,1 MiB/s GZIP Deflate, nejvýš 11,5 MiB dodatečného RSS. Měření je jeden průchod s cache a neumožňuje izolovat přesnou režii CRC oproti změně dekodéru. Měření 02E jsou historická pro předchozí čtečku. Fyzickou kvalifikaci a měření paměti aktuální cesty je třeba zopakovat jednou po stabilizaci bezpečnostního profilu. Pro Singularity je přenositelný ohraničený dekodér a CRC, obecný parser cizích ZIP vyžaduje vlastní kvalifikaci.

**Ověření.** Na Windows x64, SDK 10.0.404 / .NET 10.0.15, použít build z 02C a režimy `backend`, `roundtrip`, `security` a `bench small`. Build bez varování a chyb, backend PASS, 3 round-trip/cancel PASS, 34 odmítnutí + 1 staging PASS, všechna 4 malá měření PASS. Výpisy `artifacts/spb-v2-02/02I-*.log`.

## 02J – Hraniční a bezpečnostní kvalifikace

[BoundaryChecks](../prototypes/BackupV2/BoundaryChecks.cs) přidal akceptaci na společné přesné hranici a odmítnutí o jeden bajt či položku za každou jednotlivou hranicí. Nové strukturální scénáře ověřují překrytí, mezeru, nesouhlas počtu, flag šifrování, duplicitní manifest, záporný a extrémně velký ZIP64 offset, rozpor ZIP64 footeru a konflikt logických ID podle velikosti písmen. Malý umělý ZIP64 footer má i kladnou kontrolu. 02D a 02I dokládají nesoulad skutečně rozbalených bajtů, vazby, poškození jednotlivých dat, UTF-8 a přesný konec Deflate.

| Rozpočet | Místo vynucení a důkaz |
|---|---|
| Fyzický soubor, položky a centrální metadata | Před alokací indexu. Přesná velikost a limit minus jedna v 02J. |
| Manifest, payload a rozbalené bajty | Délka před alokací; při dekódování každé čtení včetně lookahead. Přesná hranice a příliš malý limit v 02J, přebytečná skutečná data v 02D. |
| Lokální staging | Pevný rozpočet zápisu a volné místo na každém svazku. Samostatná kvalifikace K a M; čtení J neextrahuje. |
| Souběh, doba, rušení | Jeden aktivní capture/publikace na vlastněný kořen a omezená práce mezi kontrolami tokenu. Zkoušky souběhu v K–N. Produkční doba a timeout I/O čekají na schválené prostředí. |

Deterministický test mutuje dvě pevné syntetické fixtures (Store a Deflate), nejvýš 8 KiB na vstup, 256 případů na seed `20261211, 19227, 504032`, 15 s kooperativního deadline a kontrola přírůstku high-water RSS do 64 MiB. Neočekávaná výjimka nebo změna ověřeného manifestu vrátí seed, iteraci a přesný malý vstup. Povolené mutace zachovaly ověřený sémantický manifest a integritu dat; nenastavují pravidla pro autentizaci nebo libovolný cizí ZIP.

**Ověření.** Build z 02C, režim `boundaries`. 768 případů, 754 odmítnuto, 14 přijato beze změny ověřeného obsahu, 0 neočekávaných, 0,036 s a přibližně 2,1 MiB přírůstek RSS. Všechny pevné hranice prošly. Jde o omezený mutační test. Výpis `artifacts/spb-v2-02/02J-boundaries.log`.

## 02K – Bezpečná lokální publikace

[Publication](../prototypes/BackupV2/Publication.cs) vytváří pod vlastněným kořenem nový staging soubor s handle pro čtení, zápis a rename, drží oba rodičovské adresáře bez sdílení mazání a ověřuje skutečnou cestu, typ a NTFS identitu. Po omezeném zápisu a dokončení ZIP následují flush, verifikace a SHA celého artefaktu. Tentýž handle provede rename bez nahrazení a ověří cestu, identitu, délku i hash publikovaného souboru. Úklid publikačních souborů ověřuje identitu a maže pod handle. Na NTFS platí test pro důvěryhodný pracovní kořen; finální produkční ACL a ochrana celého řetězce před přesuny vyžadují zvláštní kvalifikaci. [Win32 kontrakt rename](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_rename_info)

| Selhání nebo závod | Doložený výsledek |
|---|---|
| Po vytvoření, během zápisu, při finalizaci ZIP, před/po flush, před/po ověření, před rename | Žádná publikace, sentinel zachován, pouze vlastní staging uklizen. Výjimky u flush a přístupu jsou simulované. |
| Zrušení, omezení kapacity, poškození před ověřením | Stejný bezpečný výsledek. Skutečný disk se nezaplňoval. |
| Existující cíl, zamčený cíl vzniklý těsně před rename, cizí reparse cíl, dva souběžné pokusy | Nedojde k přepsání; souběh vytvoří jediný odpovídající výsledek. Symlink sentinel zůstal shodný. |
| Selhání po rename a po ověření externího cíle | Zachová se ověřitelný soubor a očekávaná identita/hash; zamčený soubor nedostane potvrzení; rekonciliace uspěje po uvolnění. |
| Selhání externího přenosu | Lokální výsledek zůstane ověřitelný; nový pokus kopíruje z ověřeného lokálního artefaktu a výsledný hash souhlasí. |

Navržený produkční kontrakt vrací oddělené výsledky local/external, u neurčitého výsledku uchová receipt s očekávanou cestou, identitou, velikostí a hashem. Retry znovu ověří již existující artefakt, aniž jej přepíše. Experiment drží receipt v paměti. Trvalý zápis záměru a rekonciliace po pádu, chování při ztrátě napájení, odpojeném NAS nebo nejistém skutečném výsledku SMB rename zde kvalifikované nejsou.

**Ověření.** Stávající build a režimy `publication`, `roundtrip` a `security` na místním pevném NTFS. 20 publikačních scénářů, 3 round-trip/cancel a 34 odmítnutí + 1 staging PASS. Lokální výpisy `artifacts/spb-v2-02/02K-*.log`.

## 02L – Kompatibilita V1 a V2

[Samostatný harness](../prototypes/BackupV2.Compatibility/Program.cs) volá veřejné produkční adaptéry proti vlastním kořenům. V1 zálohu skutečně vytvoří přes `BackupEngine.ExportManualAsync`. Syntetické starší obálky sestaví harness a ověří jejich integritu i doménový význam produkčním `BackupEngine.Validate`. V2 přenese původní JSON a uloženou verzi. Harness znovu předá hodnotu produkčním validátorům prostřednictvím jednorázové testovací obálky V1; produkční most nepotřebuje vyrábět V1 dokument.

| Kontrakt | Kvalifikovaný vzorek |
|---|---|
| Shell / Pathfinder | Reálně exportovaná konfigurace čistého profilu, komponentová ID a payload 1. |
| Prism | Skutečný payload 3 a cílené reprezentativní vzorky 1/2 odvozené od původní struktury nastavení, validace původní verze a status budoucí 4. |
| Synapse | Skutečné čtení syntetického uloženého workspace a chybějícího katalogu; stejný výstup a stejný doménový validátor po V2 přenosu. Databáze, vázaný souhlas volného textu a konflikty se přebírají jako existující doménové mechanismy; tento harness je znovu nekvalifikuje. |
| Calendar | Skutečný payload 2 s událostí a nečitelným workspace, syntetický payload 1 s poznámkou, odmítnutí již upgradované hodnoty vydávané za verzi 1, status budoucí 3, skutečný Restore preview obou podporovaných verzí. |
| Neznámá komponenta | Zachovaná identita, payload i status, bez povýšení na podporovanou. |

Směrování rozlišilo V1 označené suffixem V2 a V2 se suffixem JSON. Neznámý obsah má samostatnou diagnostiku; useknuté V1/V2 a nepodporované V1 zůstávají chybou vybrané větve. Produkční návrh má vybrat a validovat formát nad jediným stabilním handle. CAL-R07 v prototypu mapuje skutečný `unreadable` na `calendar.layout.unreadable`, nese komponentu a volitelný cíl a přečte upozornění pro náhled. Známý kód určí lokalizovaný text a neúplnost, neznámý kód dostane obecný text bez převzetí cizího sdělení. Skutečné UI ani produkční volání mostu se zde nekvalifikují.

```powershell
dotnet build prototypes/BackupV2.Compatibility/BackupV2.Compatibility.csproj -c Release --artifacts-path artifacts/spb-v2-02/compat-build -v quiet
dotnet artifacts/spb-v2-02/compat-build/bin/BackupV2.Compatibility/release/BackupV2.Compatibility.dll
```

**Ověření.** Build harnessu a jeho skutečných závislostí bez varování a chyb. Matice výše, routování a CAL-R07 PASS na .NET 10.0.15. Výpis `artifacts/spb-v2-02/02L-compat.log`.

## 02M – Diskové kandidáty obnovy

[DiskCandidate](../prototypes/BackupV2/DiskCandidate.cs) za omezeného streamovaného zápisu vytvoří vlastní soubor s délkou `long`, hashem, NTFS identitou, operací, plánem a expirací. Před použitím znovu ověří hash a skutečnou cestu pod otevřeným handle, který odmítá změny i smazání během čtení. Životnost pokrývá vlastnictví plánu, explicitní převod na zotavení a uvolnění pouze správnou recovery operací. Zkouška záměrně ponechává převod v paměti. Trvalou evidenci a crash chování řeší 02N samostatně. Bez aplikačního locku nelze považovat revize cíle z harnessu za transakční preflight.

[RestoreModel](../prototypes/BackupV2/RestoreModel.cs) váže potvrzení SHA-256 na identitu operace a plánu, zdroj, komponenty, Merge/Replace, konflikty, rozhodnutí o cílech, revize, doménové závislosti a kandidáta. Před použitím ověřuje aktuální zdroj, závislosti, oprávněnost opt-out a revize účastnících se cílů. CAL-R09 vytvoří nový výslovný plán pro samotné poznámky. Nepřístupné preference se v novém plánu nečtou, nedostanou kandidáta ani revizi a ve výsledku mají důvod vynechání. Bez souhlasu, u povinného cíle nebo při skutečné závislosti je pokus odmítnut.

Kapacitní model eviduje originál jako již obsazenou kapacitu, nového kandidáta, dodatečnou ochrannou kopii, staging a pomocné prostředky po jednotlivých svazcích. Rozlišuje volnou kapacitu a rezervu; bezpečně odmítá přetečení, chybějící údaje a rozdíl jednoho bajtu. Čísla nad 4 GiB jsou syntetická a ověřují aritmetiku, nikoli fyzický disk. Po přesunu na stejném svazku se jedna alokace počítá pouze jednou.

**Ověření.** Stávající build a režim `candidates`. PASS pro deset změn potvrzeného plánu, změnu obsahu i identity, zámek/chybějící kandidát, expiraci, zrušení, použití po uvolnění, předání zotavení, návratovou revizi, CAL-R09 a multi-volume kapacitu. Žádné skutečné uživatelské změny. Výpis `artifacts/spb-v2-02/02M-candidates.log`.

## 02N – Výměna kolekce a zotavení v novém procesu

[Izolovaný model](../prototypes/BackupV2/CollectionRecovery.cs) má jediný logický cíl se dvěma soubory a doménovou vazbou poznámek na ověřený index. Replace používá kompletní nový snapshot; ukázkový Merge skládá původní a přidaný záznam v kandidátu. Aplikace drží vlastní lokální zámek, ověřuje cestu, typ, NTFS identity, revize, dva očekávané soubory a volný prostor. Před prvním přesunem zapíše záměr přes flushnutý mezisoubor. Po každém přesunu zapíše další stav, před potvrzením ověří instalovaný kandidát a ochrannou kopii. Dvě přejmenování mají samostatné mezistavy. Ochrannou kopii drží až po potvrzení.

| Ověřená situace | Bezpečný výsledek |
|---|---|
| Pád před záměrem | Původní kolekce; obnovovací akce není potřeba. |
| Flush záměru bez jeho publikace | Blokace, oba původní prostředky i rozpracovaný žurnál se zachovají. |
| Publikovaný záměr před nebo po prvním přesunu | Původní kolekce zůstane nebo se obnoví pod doloženou identitou a hashem. Chybějící kandidát dovolí pouze návrat k ověřenému originálu. |
| Oba přesuny od začátku stavu `OldMoved` | Dokončení pouze s přesným kandidátem na živé cestě a ověřeným originálem v ochranné kopii. |
| Chybějící ochrana, stejný obsah s jinou identitou, poškozený žurnál, zámek, selhání rollbacku | Blokace a zachování dostupných důkazů. Po uvolnění zámku nebo odebrání simulované překážky lze obnovu znovu posoudit. |
| Změněná revize či neplatný kandidát před zápisy, souběh | Žádné přepsání originálu. Zámek dovolí jen jeden běh. |

[RecoveryChecks](../prototypes/BackupV2/RecoveryChecks.cs) ohraničuje vlastní dětský proces časem, čeká na konkrétní checkpoint, ukončí právě tento proces a spustí nový proces obnovy dvakrát. Kontroluje revize a obsahy originálu, nového stavu, ochrany a sousedního sentinelu. Doplněny jsou řízená výjimka, zrušení, fallback k originálu bez kandidáta a přijetí syntetického Merge. Při neurčitosti zachová prostředky obnovovací kód; testovací harness při úspěšné zkoušce uklidí pouze známá syntetická data. Doklad procesu a lokálního NTFS nepokrývá výpadek napájení, konkurenční externí zapisovatele, neprůkazné ACL nebo skutečný NAS.

**Integrace k návrhu.** `RestoreGate` a `RecoveryLifecycle` ponechat jako jedinou produkční koordinaci zapisovatelů a startovního zotavení. Rozšířit `RestoreCoordinator` o handler jednoho logického cíle kolekce a `RestoreJournal` o důkazy a mezistavy, až po schválení jeho kompatibilní změny a exit pravidel. `RestoreCapacity` získá 64bitový plán svazků z 02M, `VerifiedRecoveryCopy` bezpečný streamový přístup a důkaz ochrany kolekce. Experimentální žurnál se do produkce nekopíruje jako druhý zdroj pravdy.

**Ověření.** Stávající build a režim `recovery`. PASS 11 skutečných ukončení procesu s novým procesem a opakovaným recovery a 9 dalších scénářů. Lokální výpis `artifacts/spb-v2-02/02N-recovery.log`.

## 02O – Technická roadmapa produkčních etap 03–08

Schválené pořadí vychází z [Backup V2](BACKUP_FORMAT_V2.md#revidovaný-implementační-plán--osm-bloků). Následující rozdělení a aktivační brány jsou návrh podložený 02I–02N. Každý řádek popisuje samostatný cíl, závislost, invariant, ověření a podmínku review.

| Blok | Závislost a výstup v existujícím kódu | Akceptace, riziko a review |
|---|---|---|
| 03A Čtení | Po schválení 02P. `RadimHub.Backup`: stabilní route V1/V2, nový interní index V2 a limitovaný stream payloadu; V1 přes existující `BackupFormat`. | Obsahové routování bez fallbacku, ověřený ZIP64, přesný Deflate, délka/CRC/SHA v jednom toku, bezpečnostní a verzovací matice. Review parseru, závislosti a interoperability podporované obálky. |
| 03B Zápis a interoperabilita | Po 03A. `BackupEngine`, `BackupRegistry`, `BackupFiles`: přenos původních JSON verzí, strukturovaná upozornění, lokální artefakt a receipt, oddělený výsledek externí kopie. | Round-trip všech pěti adaptérů, CAL-R07, V1 limity, ověření pod handle, fault injection včetně trvalého receipt. Kontrola no-overwrite, retry a anti-reparse; bez zapnutí naplánovaného nebo ručního V2 ve veřejném Shellu. |
| 04A Capture souborů | Po 03B. `BackupRegistry`/ `ComponentRegistry`: opt-in konzistentní stream celého souboru, logical ID a vazby na JSON; první reprezentativní konzument. | Revize a zdroje soudržné při souběhu, celý soubor a validace referencí, žádné ztracené přílohy či snapshotted autosave. Ukázat návrh konzumenta před rozšiřováním frameworku a opakovat výkonnostní test jen dotčené cesty. |
| 04B Diskový náhled | Po 03A a smlouvě 04A. `RestorePlanner`, `TargetPreview`, `ComponentRestoreProjection`, `RestoreCapacity`: diskový kandidát, revize, plán, potvrzení a rozpis svazků. | Expirace, cancel, cizí soubory a kandidáti po restartu. Zachovat Merge/Replace, konflikty, `IComponentRestorePlanner` a validátor Synapse. Ukázat CAL-R09 opt-out v náhledu; bez apply této nové cesty. |
| 05A Transakční zápis | Po 04B. `RestoreGate`, `RestoreCoordinator`, `IRestoreTarget`, `RestoreJournal` a `VerifiedRecoveryCopy`: stejný koordinační tok, rozšířený handler diskového kandidáta a ochranné kopie. | Před prvním zápisem ověřit potvrzení, revize, kapacitu všech svazků a platnost obnovovacích důkazů. Současné formáty žurnálu číst; řízeně otestovat verze a mezistavy. Nezávislé bezpečnostní review. |
| 05B Kolekce a CAL-R09 | Po 05A. `RecoveryLifecycle` a `RestoreCoordinator`: výměna vhodného adresáře na stejném svazku, rollback a opt-out pro doménově nezávislý Calendar target. | Neodstraňovat poslední ověřený originál. Skutečné přerušení procesu, degradace, zamčené soubory a návrat po startu před editory. Zvlášť prověřit revize, závislosti a žádný recovery krok pro vynechaný cíl. Aplikační ochrany podmínkou aktivace V2 obnovy. |
| 06A Evidence a migrace | Po 03B, před retencí. `AutomaticBackups`, `LocalBackupFile`, `BackupScheduleStore`: V1/V2 záznamy, `long`, čas, hash, NTFS identita a pin. | Případná chyba migrace nechá ochrannou kopii i neznámou evidenci. Mixed retence bez přepsání záznamů, ověřená identita pod handle, původní čtečka V1. Schválit formát evidence, prověřit restart mezi publikací, evidencí a smazáním. |
| 06B Plán a retence | Po 05 a 06A. `ShellBackupScheduler` a `AutomaticBackups`: schválené režimy, plán, úlohy, local/external receipt, retence podle počtu a velikosti. | Souběh, opakování a omezení svazku, pin, cizí soubory, poslední použitelná záloha, ochranná kopie obnovy. Aktivovat až po prokázaném bezpečném čtení a obnově produkovaných záloh a schválení předvoleb. |
| 07A Expozice v nastavení | Po 05/06 podle aktivované funkce. `SettingsBackups`, `SettingsRestore`: rozsah, neuložené změny, varování a potvrzení. | Testy skutečné cesty ručního exportu, výběru a obnovy. Vizuální ověření změny podle designového standardu. CAL-R07 při capture/náhledu a explicitní volba CAL-R09. |
| 07B Diagnostika a životnost | Po 07A. `ShellComposition`, `RecoveryLifecycle`, TaskService: průběh, cancel, stavy a ukončení. | Bez falešného potvrzení při cancel nebo nejasném externím výsledku. Po pádu nejprve zotavení, potom editoři. Integrační a vizuální review. |
| 08A Reálné prostředí | Po 07. Lokální a externí publikace, kapacitní preflight, vztah k výkonu a obnovitelnosti na cílovém prostředí. | Skutečné SMB/UNC/NAS, přenosné svazky, plná kapacita, odpojení před/po publikaci a restart; oddělený rozsah podporovaných prostředí. Měřit produkční cesty s reprezentativními daty, neodvozovat SLA ze syntetického běhu. |
| 08B Kvalifikace a vydání | Po 08A a uzavření blokujících nálezů. | Kompletní regrese před vydáním, nezávislé review, aktuální Release build a výslovný souhlas s verzemi a merge podle AGENTS.md. |

### Mapa kontraktů a migrace

- **Backup a registrace.** Dnes `BackupFormat` a `BackupEngine` pracují s celým V1 JSON a `BackupAdapter` se staršími payload verzemi. 03A zavede jednotný vstup čtení, který vlastní jediný stabilní stream, hlídá rozpočty a vrací deskriptory payloadů, hashe a diagnostiku. Pro malé JSON ponechat verze, DTO a validátory. 03B přidá interní zápis V2 a ověřenou publikaci. Staré vstupní body V1 zůstanou dostupné, dokud jsou konzumenty potřeba. Binární poskytovatel 04A vrací čtecí oprávnění k jednomu konzistentnímu publikovanému snapshotu; jeho chyby mají vést k explicitnímu výsledku nebo nedokončení zálohy.
- **Staging a Restore.** Dnes `TargetPreview.Candidate` a `ComponentRestoreProjection` drží paměťovou hodnotu a `RestorePlanner` potvrzuje celý vstup. 04B oddělí neměnný descriptor stagingu (operace, plán, identita, hash, délka, svazek, expirace) od zápůjčky otevřeného kandidáta. Doplní variantu vedle funkční paměťové cesty. `VerifiedRecoveryCopy` a `RestoreCapacity` rozšířit po skutečných typech cílů. Smlouva 05 má v předem definovaném okamžiku předat vlastnictví recovery, nikdy nenechat plán zrušit důkaz patřící žurnálu. Recovery vrací dokončeno, vráceno nebo blokováno s konkrétním důvodem. Zmizí-li časem paměťová cesta, odstranění je možné až po ověření všech skutečných volajících.
- **Upozornění a provoz.** Capture vrací ID, stabilní kód, volitelný cíl a stav úplnosti. Prezentace řeší bezpečné překlady. Volitelnost cíle určuje produkční doména; potvrzení zahrnuje rozhodnutí uživatele a jeho závislosti. Parciální výsledek při externí publikaci má vlastní receipt a nepotlačí úspěch lokální kopie.
- **Bezpečné mezistavy.** Po 03 zůstává V2 pouze na interních/testovacích vstupech. Po 04 je možné připravit plán bez zápisu. Jednotlivé druhy V2 obnovy se zpřístupní až po kvalifikaci koordinace a recovery v 05 a napojení v 07. Retence nastoupí až po ověřené migraci v 06 a vlastní zásady pro poslední použitelnou zálohu. Externí kombinace prostředí se uvolní pouze po kvalifikaci v 08. Doménové validace, `RestoreGate`, stávající žurnál a `RecoveryLifecycle` zůstávají jedinými produkčními vlastníky svých rolí.
- **Reuse.** Využít výstupy I/J pro striktní ZIP a K pro lokální publikaci. Mechanismy vhodné pro Singularity oddělit interně podle 02G. Plochý doménový manifest, retence a obnova patří Backup/Restore. Případná větší konsolidace, jiný backend nebo náhrada `DocumentFile` u malých dokumentů jsou samostatná rozhodnutí.

**Kvalifikace a rozhodnutí.** Fixtures I/J/L lze přenést jako podklad pro kontraktové a bezpečnostní testy. Lokální failpointy K a M/N zopakovat na skutečném enginu a poškozených i starých žurnálech. Fyzický ZIP64, paměť a časy znovu změřit při změně backendu, cesty I/O, rozpočtu nebo prostředí. Reálné externí prostředí a Shell workflow nemají prototypový ekvivalent. Ztráta dat, neomezené čtení nebo falešně potvrzená integrita blokují dotčenou cestu. Omezený profil formátu může být přijat pouze explicitně a s diagnostikou. Podmíněné GO vyžaduje uzavíratelné podmínky s vlastníkem, nejpozdější etapou a odkazem na důkaz. Otevřený dluh bez vlivu na bezpečný mezistav lze odložit do doložené brány.

**Ověření.** Křížová kontrola skutečných deklarací a konzumentů `BackupAdapter`, `ComponentRegistry`, `RestorePlanner`, `IRestoreTarget`, `RestoreJournal`, `RestoreCapacity`, `VerifiedRecoveryCopy`, `RecoveryLifecycle`, `AutomaticBackups` a Shell vstupů z 02A. Blok obsahuje návrh a důkazy 02I–02N; jeho zdrojové testování náleží jednotlivým budoucím etapám.

## 02P – Konsolidace důkazů a rozhodovací brána

Stav „prokázáno“ v této matici platí v kvalifikovaném rozsahu izolovaného prototypu. Produkční implementace vyžaduje samostatné převzetí zkoušek. Toto je vlastní kontrola autora, viz [balíček pro nezávislé review](BACKUP_FORMAT_V2_02_REVIEW_KIT.md).

| Požadavek / riziko | Důkaz a hranice | Stav pro 02 / dopad na etapu 03 |
|---|---|---|
| B1, B5, B7 – celý soubor, ZIP64 a rozpočty | 02C, 02E, 02I/J, měření níže. Store/Deflate, 10 GiB fyzicky, 10 000 položek, process RSS bez OS cache. | Prokázáno na místním NTFS. Produktové meze zůstávají k rozhodnutí. |
| ZIP struktura, Deflate, délka, CRC a SHA | [ZIP preflight](../prototypes/BackupV2/ZipPreflight.cs), [dekodér](../prototypes/BackupV2/DeflateMember.cs), `backend`, 34 odmítnutí v `security`, `boundaries` 768 mutací. Ověřen úzký formát writeru, přesný konec rozsahu a limity, odmítnutí dvojznačných metadat. | Prokázáno pro zvolený profil; širší ZIP, jiné metody, nereprodukované runtime a záměrný původ manifestu nejsou součástí podpory. Vyžaduje nezávislé review hranice před 03. |
| V1/V2, CAL-R07 a původní verze | [Harness adaptérů](../prototypes/BackupV2.Compatibility/Program.cs), stavy pěti komponent, Prism 1–3, Calendar 1–2, Calendar náhled. | Částečně prokázáno. Přímý produkční most, úplná semantika konfliktů, XML schvalování katalogu a Shell UI náleží následným etapám. |
| Local First a externí oddělení | `publication`, 20 scénářů. Lokální Windows handle, výměna bez přepsání, zamčené cíle, simulace dvou lokálních svazkově shodných adresářů. | Částečně prokázáno. Trvalý receipt, ACL a publikace 03; infrastruktura NAS a nejistý vzdálený výsledek až před externí aktivací. |
| Kandidát, plán, kapacita a CAL-R09 | `candidates`, ověření identity, deset změn potvrzení, zámek, souběh vlastnictví, explicitní opt-out, syntetická 64bitová kapacita. | Částečně prokázáno. Produkční revize se musí znovu ověřit pod RestoreGate. Vlastnictví se přenese na existující recovery s trvalým důkazem v 04–05. |
| B2 – kolekce a rollback | `recovery`, 11 skutečných ukončení procesu a 9 dalších scénářů. Jeden syntetický cíl na NTFS s ochranou identity a dokladem v žurnálu. | Částečně prokázáno. Staré produkční žurnály, externí zapisovatelé, oprávnění a ztráta napájení vyžadují kvalifikaci dle 05/08. |
| B3–B4 – neuložené změny, plánování a retence | Návrhy 02B/F/O, kontrola stávajících mechanismů. Bez implementace politiky. | Návrh, provozně neprokázáno. Schválit předvolby a migraci před 06. |
| B6, B8 a Singularity | Inventář 02A, hranice 02G/O. Kontejner umí binární snapshot; nový DB adaptér ani druhý konzument dosud nevznikly. | Konkrétní DB snapshot a další provider neaplikovatelné na tuto kvalifikaci. Podmínka produkční integrace Mastermindu trvá. |

### Nově naměřená fyzická kvalifikace

Změna čtečky v 02I změnila nároky a verifikaci. 02E zůstává historickou hodnotou, současný důkaz je tento běh po 02L. Od `58693e6` se zdroj writeru, parseru, dekodéru a benchmarku nezměnil. Režimy `bench entries` a `bench large` byly znovu spuštěny z odděleného build výstupu, na stejném Windows NTFS / .NET prostředí s `1 211 886 878 720 B` volnými před velkým během. V době delšího běhu probíhala i práce na navazujícím prototypu; časy jsou pozorování za daných podmínek, ne izolované srovnání rychlosti dvou dekodérů.

| Scénář | Zápis s / CPU s / MiB·s⁻¹ | Čtení a ověření s / CPU s / MiB·s⁻¹ | Dodatečný RSS / private MiB |
|---|---:|---:|---:|
| 10 000 fyzických položek | 1,911 / 3,578 / 0,319 | 0,865 / 2,156 / 0,706 | 37,7 / 25,7 |
| 10 737 418 240 bajtů, dvě Store položky nad 4 GiB | 148,631 / 63,609 / 68,9 | 183,670 / 73,250 / 55,8 | 9,9 / 5,6 |

Velká položka měla přesně 5 GiB. Strukturní test potvrdil ZIP64 adresář i obě velké položky. Dlouhé operace po požadavku v 256 MiB vyšly za 0,95 ms při čtení a 0,40 ms při zápisu, odečteno od kooperativního kontrolního bodu. RSS vychází z procesního high-water mark, private bytes jsou vzorkované; metodika 02E. Malá kompresní čísla z 02I se přebírají pro stejnou čtecí a zapisovací cestu. Historické 02E nedokládá současnou režii verifikace.

Protokoly pod `artifacts/spb-v2-02/` se Gitem nepřenášejí. SHA-256 uložených protokolů: `02P-bench-entries.log` `795c8640c0222be03aee24ce8e270f789af0716e23447d2ee1133dc11e29b67b`, `02P-bench-large.log` `4e64948983b8a853fd1fe3f787f6e402cd27adff1f84309134a518edf6b1a72b`.

### Registr zbývajících rozhodnutí a rizik

| Priorita / ID | Zbývající riziko a možný dopad | Mitigace a nejpozdější brána |
|---|---|---|
| Vysoká P-01 | Příliš široká interpretace ZIP/Deflate může přijmout nekonzistentní data nebo zdrojový tlak. Prototyp je kvalifikován pro omezeného writera. | Nezávislé review preflightu a dekodéru, potvrzení podporovaného podmnožinového formátu, rozpočtů a závislosti před 03. Nové konstrukce kvalifikovat zvlášť. |
| Vysoká P-02 | Lokální race/reparse nebo stav po ztrátě receipt může vést k falešnému potvrzení či smazání cizího souboru. | Před veřejnou publikací dokončit produkční ACL, handle ochranu cesty, trvalý receipt a restarty s ověřením identity v 03B. |
| Vysoká P-03 | Chybná vazba kandidáta a žurnálu nebo předčasný úklid může zničit poslední důkaz recovery. | Před aktivací produkční obnovy potvrdit transakční smlouvu, revize a nezávislý fault-injection review v 04–05; nesmí vzniknout druhý produkční žurnál. |
| Vysoká P-04 | Nesprávný CAL-R09 opt-out může rozbít doménové vazby nebo zatajit neúplnost. | Uživatel schválí politiku opt-out, Calendar potvrdí nezávislost cílů. Před aktivací 05B/07A ověřit Merge/Replace, změny cíle, potvrzení a rollback. |
| Vysoká P-05 | Nejasná externí publikace, mount nebo limit svazku může vykázat kopii bez ověřených dat. | Aktivaci uvolnit jen pro kvalifikované kombinace v 08A. Do té doby stačí ověřený lokální přechod a samostatný externí status. |
| Střední P-06 | Nová evidence může změnit retenci nebo vyřadit poslední obnovitelný soubor. | Uživatel schválí režimy, limity, migraci, frekvence a pinned chování před 06. Zkoušky smíšené evidence a ochrany pod handle před aktivací. |
| Střední P-07 | Opětovný upgrade nebo rozdílná představa úplnosti může změnit význam V1/V2. | Ve 03 testovat skutečný přímý most, validační pořadí a CAL-R07. Schéma a příponu schválit před zmrazením implementace. |

**Závěrečné ověření.** Na Windows 10.0.26300, SDK 10.0.404 / .NET 10.0.15 prošly cílené Release buildy obou prototypových projektů bez chyb a varování. Po finálním sestavení znovu prošly `roundtrip`, `backend`, `security`, `boundaries`, `publication`, `candidates`, `recovery` a harness `BackupV2.Compatibility`. Důkazy a reprodukce jsou v 02C, 02E, 02L a review kitu. Neběželo produkční UI, plošná regrese, skutečné externí prostředí ani test napájení. Rozsah odpovídá izolovanému prototypu a využitým produkčním kontraktům. Po verifikaci byl proveden `dotnet clean` pouze pro tři prototypové build výstupy; zůstaly lokální protokoly. Změny jsou omezeny na dokumentaci a prototypy, žádná verze ani vydání není potřeba.

**GO pro technickou připravenost SPB-V2-02 k nezávislému review.** Doporučený backend je BCL ZIP writer, úzký preflight a SharpZipLib 1.4.2 pro kontrolovaný Deflate a CRC. **CONDITIONAL GO pro zahájení SPB-V2-03** v interním rozsahu 03A/03B, až po nezávislém review P-01, potvrzení bezpečnostního profilu, schématu a rozpočtů a samostatném souhlasu uživatele. P-02 musí být uzavřeno před veřejnou publikací. Dořešení živé obnovy, automatické retence a externího prostředí lze odložit za popsané brány právě proto, že v mezistavu 03 zůstávají tyto cesty neaktivní.

## Stav předání

SPB-V2-02I–02P dokončeny a připraveny k nezávislému review. Výchozí SHA `50ec0dc`; revize 02I–02O jsou v [review kitu](BACKUP_FORMAT_V2_02_REVIEW_KIT.md). Konečná revize 02P je commit tohoto předání na `feature/backup-v2`. Nové buildy jsou po úklidu nutné pro reprodukci. Zbývají samostatné rozhodovací a aktivační brány P-01 až P-07. Doporučený další krok je nezávislé review prototypu a výslovné rozhodnutí uživatele o omezeném 03.
