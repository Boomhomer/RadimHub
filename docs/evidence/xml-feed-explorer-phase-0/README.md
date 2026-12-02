# Evidence – XML Feed Explorer, fáze 0

Měření z 27. 11. 2026 na Windows 11 Pro x64 build 26200, Intel Core i7-10510U (8 logických CPU), 16 942 501 888 B fyzické RAM. Repozitář a data na D:, lokální SATA HDD WDC WD10SPZX-08Z10. SDK 10.0.403, Release self-contained win-x64, Microsoft.NETCore.App 10.0.14. Spuštěno bez zvýšených oprávnění. Jde o měření na vývojovém stroji se standardní systémovou cache a souběžnou aktivitou; funkční kontrola jednotlivých zápisů mohla souběžně zatížit disk.

## Reprodukce z kořene repozitáře

Pracovní adresáře na NTFS mají atribut Compressed. Syntetická dlouhá pole mají vysokou komprimovatelnost. Udávané velikosti jsou logické bajty souborů. Prostředí a obsah mohou výrazně ovlivnit diskovou propustnost.

```powershell
$project = 'tests/RadimHub.XmlProcessing.Probe'
$build = 'artifacts/xml-probe/build'
$publish = 'artifacts/xml-probe/verified'
dotnet restore $project -r win-x64 --locked-mode -p:SelfContained=true --artifacts-path $build
if ($LASTEXITCODE) { throw 'Restore failed' }
dotnet publish $project -c Release -r win-x64 --self-contained --no-restore --artifacts-path $build -o $publish
if ($LASTEXITCODE) { throw 'Publish failed' }
$probe = Join-Path $publish 'RadimHub.XmlProcessing.Probe.exe'
& $probe check
if ($LASTEXITCODE) { throw 'Checks failed' }
foreach ($size in 1000,1000000,10000000,50000000,100000000,600000000,1000000000) {
    & $probe $size
    if ($LASTEXITCODE) { throw "Failed at $size bytes" }
}
```

[Strojové výsledky měření](results.jsonl) mají jeden JSON objekt na velikost. [Funkční kontrola](checks.json) obsahuje identitu nativní knihovny a časy transakcí a zrušení. Každá velikost používá nový proces a privátní dočasný adresář. Po dokončení se vygenerované XML, databáze a její sidecary odstraní. Publikovaný apphost spouštět z kořene repozitáře kvůli omezení místa pro syntetická data. Rozšířený test 2 GB nebyl součástí této série.

## Metoda a význam sloupců

Výkonová série běžela z prvního Release publish. Následné změny doplnily samostatný kontrolní režim, zpřesnily ověřování pracovních cest a úklid po výpisu výsledku. Generátor, čtecí smyčka, databázový zápis, dotazy, časované úseky i závislosti série jsou stejné jako v konečném projektu. Funkční JSON pochází ze závěrečného publikačního sestavení.

- Desítkové KB/MB/GB. UTF-8 dokument má přesnou délku, stabilní pořadí a osmimístný klíč, opakovaná pole u každého třetího záznamu, namespace, smíšený obsah a dlouhý text. Konec je doplněn legálním whitespace. Zhruba 8 KiB textu na záznam pro větší velikosti. Generování nepatří do času parsování.
- PreviewMs měří od vstupu do čtecí funkce do kompletního prvního záznamu s klíčem a titulkem. Nezahrnuje spuštění programu, generování, stažení, kopii nebo vykreslení UI. parseMs zahrnuje SHA-256, čtení textu po částech a projekci záznamu do EOF. MBps je počet bajtů dělený časem průchodu.
- profilePassMs je celý druhý průchod navíc s internováním strukturálních cest. Rozdíl časů průchodů nelze interpretovat jako čistý CPU čas analýzy. indexMs je třetí průchod od vytvoření schématu po commit indexu (klíč B-tree, titulek FTS5). Tělo není indexované. Jedna transakce měří propustnost tohoto fixture, produkční návrh počítá s více omezenými dávkami.
- baseline je počáteční working set, peakWorkingSet je OS high-water mark celého procesu včetně generátoru, runtime, SQLite i dotazů. Rozdíl je konzervativní ukazatel dodatečné rezidentní paměti. Nejde o velikost managed heapu.
- dbBytes a sidecarBytes jsou velikosti DB a součtu WAL/SHM po commitu při otevřeném spojení. Vstupní dočasný snapshot má přesně bytes. Časové maximum všech pracovních souborů se nesamplovalo.
- exactMs a ftsMs jsou jednotlivé ověřené dotazy na první identifikátor nad právě vybudovanou DB. Měří vytvoření příkazu a získání jednoho výsledku na otevřeném spojení. Jedno měření na velikost, bez percentilů a simulace uživatelského souběhu. Test necharakterizuje plný obecný index ani studený start na síťovém zdroji.
- individualMs a batchMs používají 500 dvojic insertů do records a search. V první variantě jsou samostatné SQL příkazy v autocommitu, ve druhé společná transakce. cancelMs měří od požadavku z jiného vlákna po pozorované ukončení pracovní úlohy včetně rollbacku a uzavření spojení. Kontrola následně ověří počet původních záznamů.
- Obnova po pádu používá samostatný proces ukončený po zápisu necommitnutého ukazatele. Nové spojení ověřuje původní generaci a integrity_check. Test plného média vynutí SQLITE_FULL limitem max_page_count a znovu otevře DB. Fyzický výpadek disku nebyl simulován.

## Kontrola distribuce a závislostí

PE hlavičky apphostu, coreclr.dll i e_sqlite3.dll uvádějí Machine = 0x8664 (AMD64). Ověřený publikační adresář má 197 souborů a 82 869 083 logických bajtů.

Apphost z publikovaného adresáře skutečně otevřel databázi, vytvořil FTS5 i trigram a provedl kontrolní dotazy. Balíček obsahuje e_sqlite3.dll (1 978 880 B, SHA-256 B7385D722C83FB52142A00477A726723745916D22A555711EE89834C1111FB2E). Microsoft.Data.Sqlite a .Core 10.0.15 mají dle nuspec licenci MIT. SQLitePCLRaw core, bundle_e_sqlite3, provider.e_sqlite3 a lib.e_sqlite3 2.1.13 uvádějí Apache-2.0. Samotný SQLite engine je public domain. Přesné verze a contentHash jsou v packages.lock.json. Při distribuci zahrnout licence a upstream notices, před každým vydáním znovu zkontrolovat nativní source ID a advisory databáze. [Microsoft – balíčky a provider](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/custom-versions) · [SQLite FTS5](https://sqlite.org/fts5.html) · [SQLite copyright](https://sqlite.org/copyright.html)

Restore s auditováním všech tranzitivních závislostí na úrovni low prošel. Dotnet list package --vulnerable --include-transitive nad obnoveným projektem z nuget.org nehlásil známý zranitelný balíček. Samostatný test na čisté VM bez vývojářských nástrojů patří do H. Sonda nepřidává závislost žádné současné komponentě.
