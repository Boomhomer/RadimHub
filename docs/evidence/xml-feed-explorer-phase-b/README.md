# Evidence fáze B – akvizice a distribuce

[Kontrolní běh](checks.txt) · [Měření produkční cesty](results.jsonl) · [Interpretace a limity](../../XML_FEED_EXPLORER_PHASE_B.md)

## Reprodukce z kořene repozitáře

Windows x64, uživatelský účet, .NET 10 SDK pro sestavení. Spouštěné apphosty jsou self-contained. Testovací proces vytváří pro každý běh vlastní adresář pod artifacts/xml-feeds/runs a po dokončení odstraní vlastní syntetické vstupy, katalogy i cache.

```powershell
$build = 'artifacts/xml-feeds/build'
foreach ($project in 'src/RadimHub.XmlWorker','tests/RadimHub.XmlFeeds.Tests') {
    dotnet restore $project -r win-x64 --locked-mode -p:SelfContained=true --artifacts-path $build
    if ($LASTEXITCODE) { throw 'Restore failed' }
    $out = if ($project -like 'tests*') { 'artifacts/xml-feeds/tests' } else { 'artifacts/xml-feeds/worker' }
    dotnet publish $project -c Release -r win-x64 --self-contained --no-restore --artifacts-path $build -o $out
    if ($LASTEXITCODE) { throw 'Publish failed' }
}
$tests = './artifacts/xml-feeds/tests/RadimHub.XmlFeeds.Tests.exe'
$worker = (Resolve-Path artifacts/xml-feeds/worker/RadimHub.XmlWorker.exe).Path
& $tests check $worker
if ($LASTEXITCODE) { throw 'Checks failed' }
foreach ($size in 50000000,600000000,1000000000) {
    & $tests bench $worker $size
    if ($LASTEXITCODE) { throw "Benchmark failed at $size bytes" }
}
```

## Testované situace

| Oblast | Důkaz |
|---|---|
| Katalog | Otevření nové instance se stejnými daty, přejmenování stejného UUID, odstranění skupin a feedů, unikátní výběr, round-trip JSON. Neplatná reference vrátí i dřívější změnu skupiny v rámci importu. SQLite vrátí skutečný SQLITE_FULL při max_page_count, změněná hodnota se neuloží. Poškozený soubor a verze 9 zůstanou zachovány. |
| Souběh a soubory | Dva souběžné požadavky se shodnými bajty vytvoří jediný snapshot. Explicitní zákaz fallbacku, u povoleného fallbacku záznam SourceId, času zdroje a důvodu. Stejný čas dvou kandidátů ve složce vybere ordinal jméno. Pokus o otevření zapisujícího handle během aktivního kopírování Windows odmítne. |
| HTTP | Skutečný lokální TCP server posílá 200, 304, 302, 503, neúplnou odpověď a zpožděné tělo. Ověřená cache aktivuje oba validátory, odstraněná cache vyvolá úplný přenos. Test zahrnuje nečinnost, celkový timeout, explicitní důvěru pro loopback a kombinaci URL s lokálním fallbackem. |
| TLS a tajemství | Dva lokální TLS originy. Běžná systémová důvěra odmítne testovací certifikát. Následný test použije vlastní trust store jen pro tento testovací handler a stále ověřuje identitu serveru. Basic/Bearer dorazí na první server, na schváleném druhém chybí Authorization. Neschválený origin je odmítnut. Ověřeny oddělené tajné části URL, DPAPI round-trip, nepřítomnost canary v běžném exportu a ciphertextu. |
| Archivy | Nejednoznačný ZIP, přesný výběr i nebezpečně vypadajícího názvu jako neprůchozího klíče, limit počtu položek, poškozené ZIP CRC. GZIP s BOM, poškozené a chybějící zakončení, vnořená data, limit poměru a obou délek. |
| Obnova | Reálný podproces skončí kódem 93 během validace, další otevření spatří Running a recovery jej označí Interrupted. Osiřelý staging zmizí. Samostatná simulace pending značky ověří úklid publikovaného, necommitnutého objektu. Poškozený cache soubor se opraví z ověřené kopie. |
| Worker | Self-contained publikovaný worker zpracuje skutečné XML. Obří 128MiB komentář pod 192MiB OS limitem končí vyhrazeným kódem pro odmítnutou alokaci. Samostatné děti v testu vracejí neúplné odpovědi, nadlimitní délku, chybný digest, data navíc nebo čekají na timeout/cancellation. Host uzavírá job a čeká na exit. |

Testy nevyžadují síť mimo loopback. Kontrola důvěry UNC je automatizovaná. Na stroji byly dostupné pouze lokální disky C: a D:, takže nebyla provedena fyzická kvalifikace mapování ani odpojení SMB serveru. Nedostatek místa byl vynucen v transakci SQLite. Fyzické zaplnění disku při zápisu stagingu ani přerušení napájení nebyly součástí běhu.

## Měření

27. 11. 2026, Windows 11 Pro build 26200, i7-10510U, 16 942 501 888 B RAM, lokální SATA HDD WDC WD10SPZX-08Z10. Pracovní cesta na NTFS s kompresí, přirozená OS cache, bez řízení zátěže a bez percentilů. Každý běh vytvořil přesně 50 000 000, 600 000 000 nebo 1 000 000 000 syntetických bajtů UTF-8 s BOM a záznamy s přibližně 8 KiB dobře komprimovatelného textu. Generování a závěrečná nezávislá kontrola hashe původního souboru leží mimo měření.

Měří se skutečný přechod od spuštění AcquireAsync k návratu po commitu. stagedMs zahrnuje čekání na lease, recovery, načtení definice, zápis začátku, kopii a flush. validationAndIpcMs obsahuje spuštění omezeného workeru, přenos všech dat, nezávislý hash na obou koncích, XmlEngine.Analyze a čekání na exit. publicationMs měří zbytek do úspěšného návratu. workerRootMs označuje první předběžný náhled od začátku úlohy. hostPeakWorkingSet je maximum procesu hostitele včetně generátoru, nikoli součet s workerem ani jeho commit. snapshotBytes je logická velikost finálního objektu. Výsledky z dřívějších fází nejsou započteny.

Trojice měření proběhla po doplnění samostatných událostí Staged/Verified. Následná úprava připnutí mapovaných jednotek při ukládání definice a diagnostiky chyb nezměnila počet průchodů, bajty IPC, parser ani způsob publikace úspěšného lokálního vstupu. Registrace feedu probíhá před začátkem měření. Cílené funkční kontroly se provedly z finálního sestavení.

## Závislosti a rozsah

Locked restore a přímé spuštění obou Windows x64 publish adresářů. Host načetl e_sqlite3.dll se SHA-256 B7385D722C83FB52142A00477A726723745916D22A555711EE89834C1111FB2E. Worker má projektovou závislost pouze na XML enginu. SQLite ani přístup do katalogu nepotřebuje. Host používá připnutý Microsoft.Data.Sqlite 10.0.15, SQLitePCLRaw 2.1.13, System.Security.Cryptography.ProtectedData 10.0.0 a SharpZipLib 1.4.2. SharpZipLib s licencí MIT slouží ke kontrole ukončení DEFLATE a CRC, které jsou nezbytné pro kontrolu úplnosti GZIP. Audit přímých i tranzitivních NuGet balíčků XmlFeeds z nuget.org nehlásil známou zranitelnost.

Nové kontroly pokrývají hostitele, jeho SQLite a archivní závislosti, DPAPI a skutečnou hranici workeru. Zdrojové soubory XmlProcessing, existující moduly i jejich distribuční cesta jsou shodné se schválenou revizí A. Jejich samostatné matice, SQLite benchmark fáze 0, kvalifikace celého Shellu ani čistá Windows VM se neopakovaly.
