# Evidence fáze A

[Automatické kontroly](checks.txt) · [Šest měřicích běhů](results.jsonl) · [Vyhodnocení](../../XML_FEED_EXPLORER_PHASE_A.md)

## Reprodukce

Spouštět z kořene repozitáře na Windows x64. Stejně jako cílené testy obrazového enginu používá tento projekt spustitelný testovací harness. Selhání kontroly vrací nenulový exit code.

```powershell
dotnet build tests/RadimHub.XmlProcessing.Tests -c Release --artifacts-path artifacts/xml-engine/build
if ($LASTEXITCODE) { throw 'Build failed' }
$exe = './artifacts/xml-engine/build/bin/RadimHub.XmlProcessing.Tests/release/RadimHub.XmlProcessing.Tests.exe'
& $exe
if ($LASTEXITCODE) { throw 'Checks failed' }
foreach ($size in 50000000,600000000,1000000000) {
    foreach ($shape in 'dense','sparse') {
        & $exe bench $size $shape
        if ($LASTEXITCODE) { throw "Failed at $size $shape" }
    }
}
```

## Podmínky a metodika

27. listopadu 2026, Windows 11 Pro build 26200, Intel Core i7-10510U, 16 942 501 888 B RAM, lokální SATA HDD WDC WD10SPZX-08Z10. SDK 10.0.403, Microsoft.NETCore.App 10.0.14, Release x64. Pracovní adresář na NTFS má atribut Compressed. Velikosti jsou přesné desítkové bajty. Generátor tvoří dobře komprimovatelný ASCII obsah v UTF-8 a běží před měřením. Každá kombinace používá nový proces a nový privátní soubor otevřený s DeleteOnClose. Stejný otevřený handle zajišťuje stabilní identitu v rámci všech pěti průchodů. Na disku zůstávají malé JSON řádky. OS cache nebyla vyprazdňována, priorita a zátěž stroje nebyly řízené. Jde o jednorázová měření pro rozhodnutí o architektuře.

- **dense** obsahuje vnořenou skupinu a mnoho krátkých záznamů s textem před a za prázdným elementem s atributem, zhruba 1 KiB těla.
- **sparse** používá namespace, textový identifikátor a CDATA s 16 KiB na záznam. Kód s názvem item a číselným pořadím je výhradně v generátoru a ověřovací sondě.
- **PreviewMs** končí callbackem End prvního celého záznamu. Zahrnuje spuštění čtecího volání, nevykresluje UI. **profileMs** zahrnuje validaci, hash, statistiky a běžnou první stránku do EOF. **MBps** odpovídá logickým bajtům děleným časem tohoto průchodu.
- **prepareMs** je celý druhý průchod s řídkým výběrem tří pořadí. **navigation** pak obsahuje tři nezávislé Resolve od začátku s ověřením hashe do EOF. Každý výsledek se shoduje s výsledkem z připravené stránky a ověřuje se také ID ve vrácené hodnotě. **cachedMicroseconds** je průměr 10 000 volání FindCached pro již připravený uzel, bez ceny přípravy nebo UI.
- **profilePeakWorkingSet** a **peakWorkingSet** jsou procesní maxima OS po profilování a po všech průchodech (včetně generátoru/runtime). **replayAllocated** a **cachedAllocated** měří alokované managed bajty na volajícím vlákně, postupně uvolnitelné GC. Jedná se o kumulativní počet na průchod, resp. průměr na volání, nikoliv množství živých objektů. Tři záložky drží 240 UTF-16 jednotek textu plus adresy, objekty a strukturální profil. **auxiliaryDiskBytes** je dodatečné místo potřebné pro navigaci, vstupní XML je započteno samostatně v size.
- Plnou cenu vzdáleného čtení, UI, budoucího persistentního indexu a přenosu přes IPC tato čísla nepokrývají.

## Kontrola paměťové izolace

Windows harness vytvoří anonymní Job Object a nastaví ProcessMemoryLimit na 192 MiB s JOB_OBJECT_LIMIT_PROCESS_MEMORY a JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE. Důvěryhodný apphost čeká na standardní vstup, rodič mu předá XML až po úspěšném připojení do jobu. První dítě úspěšně analyzuje malý vstup. Druhé dostává po 64 KiB komentář s tělem 128 MiB; alokace parseru je zamítnuta a samostatný proces vrátí vyhrazený kód 77 pro OutOfMemoryException. Třetí dítě čeká na dokončení XML v otevřené pipe. Po 250 ms rodič zavře job a ověří ukončení do pěti sekund. Test má i oddělený 60s watchdog pro běžící případ. Limit OS se vztahuje na commit procesu. Z těchto kontrol nelze odvodit časovou garanci kooperativního volání knihovny v hostitelském procesu. [Microsoft – význam limitů jobu](https://learn.microsoft.com/en-us/windows/win32/api/winnt/ns-winnt-jobobject_basic_limit_information)

Test extrémních tokenů zaznamenává čtecí pozici paměťového vstupu při odmítnutí. Je to indikátor read-ahead, nikoliv odhad přesné vnitřní velikosti alokace ani bajtový lokátor. Žádné hodnoty zdrojového XML se do evidence nezapisují.
