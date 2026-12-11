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
- Balíčkové reference ani produkční volání SharpCompress, libarchive nebo 7-Zip nebyly v `src/` nalezeny. Jde o kandidáty RH-048 s rozdílným distribučním a licenčním profilem. Přesné artefakty a jejich licence patří do AT-A, pokud vyvstane potřeba dalšího backendu. [Kandidáti RH-048](ARCHIVE_TOOL_LITE.md#4-technický-návrh)

**Ověření 02A.** Statický diff, inventář registrací, vyhledání produkčních volání a kontrola NuGet lockfile a nuspec. Pouze dokumentace, takže bez nového běhu produkčních testů. Výsledky Calendaru uvedené v RH-077 se v této etapě nevykazují jako nově naměřené.

## Stav předání

02A dokončen. 02B–02H čekají. Další krok je dopsat návrh smlouvy manifestu a plánování obnovy. Pro audit stačí Git, místní sestavení a artefakty nejsou potřeba. Commit tohoto bloku lze dohledat příkazem `git log --oneline -- docs/BACKUP_FORMAT_V2_02.md`.
