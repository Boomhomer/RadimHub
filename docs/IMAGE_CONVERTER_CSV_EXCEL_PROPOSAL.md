# CSV a Excel — návrh po D2d

Aktualizace E1a: uživatel schválil výchozí variantu A bez raw režimu a XLSX.
Fail-closed kontrola je implementovaná a ověřená v
[reportu E1a](IMAGE_CONVERTER_PHASE_E1A.md). Následující text zachycuje původní
návrh a historický probe D2d; současný probe nejprve ověří odmítnutí exporterem
a neškodnou srovnávací fixture pro Excel sestaví samostatně v testu.

**Stav: prověřeno a navrženo; změna produkční CSV politiky není součástí opravy
labelů D2d.** Hodnoty ani 34sloupcové schéma se bez rozhodnutí nemění. Současné
CSV není bezpečné automaticky otevírat jako důvěryhodný excelový dokument.

## Ověřený problém

CSV quoting řeší hranice polí, nikoli jejich interpretaci jako vzorců. Toto
rozlišení popisují [OWASP WSTG](https://wstg.owasp.org/latest/4-Web_Application_Security_Testing/07-Injection/21-CSV_Injection/)
a [CWE-1236](https://cwe.mitre.org/data/definitions/1236.html). Nedůvěryhodný
text může pocházet z názvu souboru, chyby nebo warnings. Potenciální spouštěče
zahrnují `=`, `+`, `-`, `@`, počáteční řídicí znaky a některé fullwidth varianty;
záleží také na klientovi a locale.

Na tomto počítači byl proveden skutečný COM probe Excelu **16.0, build 20527**.
Vytvořil prázdnou novou soukromou instanci, ověřil její PID proti již běžícím
procesům, zakázal makra / events / update links a používal jen `=1+1` v syntetickém
CSV v TEMP. Žádné DDE, externí odkazy, makra ani uživatelské sešity se neotevíraly.
Své sešity zavírá bez uložení a ukončuje pouze vlastní ověřenou instanci.

| Otevření stejného CSV | HasFormula | Hodnota |
| --- | --- | --- |
| Workbooks.Open, ReadOnly | true | `2` |
| OpenText, UTF-8 / středník / General | true | `2` |
| OpenText, všechny sloupce explicitně Text | false | doslova `=1+1` |

Původní CSV se při průzkumu nemění; ověřují se SHA-256 před / po. Probe se
spouští samostatně `dotnet run --project tests/RadimHub.Tests -c Release
--no-build -- --csv-excel-probe`; není povinnou součástí přenosných regresí.
Konkrétní JSON a bezpečný aritmetický CSV vzorek jsou v
[evidenci D2d](evidence/image-converter-d2d/README.md). Výsledek je omezený na
tento Excel a způsob importu, nikoli záruka všech tabulkových aplikací.

## Doporučené bezpečné řešení bez změny hodnot

Navrhuji oddělit datové CSV od dokumentu určeného k přímému otevření v Excelu:

1. **Výchozí fail-closed CSV:** před publikací kontrolovat každou výslednou
   dekódovanou textovou hodnotu (ne jen už escapovaný řádek). Při rizikovém
   prefixu vrátit strukturovanou chybu s číslem řádku / názvem sloupce. Nic
   nepublikovat a žádnou hodnotu neměnit. Dosavadní bezpečný no-replace publisher,
   limity, TaskService a cleanup zůstávají. Detekce musí být konzervativní také
   pro úvodní whitespace / controls / BOM a fullwidth varianty; normalizace může
   sloužit pouze k analýze, nikdy k neohlášené změně exportované hodnoty.
2. **Případný původní datový export jen výslovným opt-in:** pojmenovat jej jako
   raw CSV a jasně uvést, že není určen k přímému otevření dvojklikem. Zachovat
   přesné hodnoty a neprezentovat quoting jako ochranu před vzorci. Volba raw
   exportu nesmí být implicitní fallback po odmítnutí bezpečného exportu.
3. **Pro pohodlné přímé otevření a přesné hodnoty samostatně schválit textově
   typovaný XLSX:** všechny nedůvěryhodné texty uložit jako skutečné textové
   buňky, nikdy jako formula element. Původní řetězce včetně `=...`, počátečních
   nul a diakritiky musí zůstat stejné. Jde o nový formát, proto samostatný
   rozsah / testy a případné posouzení závislosti; v D2d se nezavádí.

Fail-closed CSV je malá doporučená další oprava; není univerzální ochranou
před všemi budoucími interpretacemi Excelu. Pro přesný bezztrátový přenos teď
existuje ověřený postup **Data → Z textu/CSV → explicitně všechny sloupce Text**.
Microsoft popisuje volbu textového typu při importu v
[Text Import Wizard](https://support.microsoft.com/en-us/excel/text-import-wizard?ad=us&rs=en-us&ui=en-us).
Jde o vědomý importní postup uživatele, nikoli ochranu samotného CSV při dvojkliku.

## Co se nesmí vydávat za bezztrátové řešení

Automatický apostrof, TAB, mezera nebo wrapper `="..."` mění data či vytváří
vzorec. OWASP upozorňuje na rozdíly mezi konzumenty, ukládání / znovuotevření
a na to, že prefixovaný TAB zůstává součástí hodnoty
([CSV Injection](https://owasp.org/www-community/attacks/CSV_Injection)). Pokud by
byl zvolen zobrazením orientovaný escape režim, musí mít samostatnou viditelnou
volbu, popsanou reverzibilní transformaci a testy; nelze jej potichu přidat do
stávajícího datového CSV.

Před implementací výše uvedené politiky je třeba schválit raw opt-in a případný
XLSX rozsah. Minimální testy: všechny textové sloupce, rizikové prefixy za
whitespace / controls / BOM, fullwidth varianty, uvozovky / středníky / CRLF,
beze změny běžných hodnot, odmítnutí bez finálního souboru, úklid temp a zachování
existujících dat. Excel General / Text test musí používat jen neškodnou aritmetiku
a samostatně rozlišit skutečné ověření od čistě syntetického parser testu.
