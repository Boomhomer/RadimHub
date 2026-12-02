# XML engine – veřejné API a garance fáze A

Nedůvěryhodné XML přijímá produkční RadimHub.XmlWorker. WorkerClient před odesláním bajtů ověří přiřazení k Windows Job Object. Host kontroluje omezenou odpověď proti vlastnímu SHA-256. Během validace lze číst předběžné jméno kořene a počet odeslaných bajtů z WorkerProgress. Volající vlastní vstup až do dokončení vrácené úlohy. [Protokol RHB1](XML_FEED_EXPLORER_PHASE_B.md) · [Životnost a timeout B1](XML_FEED_EXPLORER_PHASE_B1.md)

### Produkční protokol fáze C

RHM2 rozšiřuje hranici B1-05 pro operace Structure, Preview a Extract. Worker vrací profilové cesty, vybrané záznamy a výsledek kompatibility polí pomocí omezených rámců. Host porovná souhrn se skutečně přijatými výsledky a ověří hash proti nezávislému čtení vstupu. Původní RHB1 obsluhuje akvizici. Následující pravidla platí také pro konzumenta ve fázi D. [Formát, životnost a kvóty RHM2](XML_FEED_MAPPING.md)

- Hlavička spojí verzi, režim operace, výzvu, očekávanou identitu snapshotu a rozpočty obou stran. Požadavek na mapování musí mít omezený počet polí, délku výrazů a pravidla pro materializaci záznamu.
- Profil přenášet v omezených dávkách. ID cesty svázat s druhem uzlu, namespace URI a lokálním názvem v rámci téže odpovědi. Limitovat hloubku, počet unikátních cest, délku jmen, počet zpráv i jejich souhrnnou velikost.
- Mapované hodnoty přenášet po fragmentech s identitou záznamu, pole a pořadím výskytu. Ověřit návaznost, ukončení hodnoty a hranice UTF-8. Kontrolovat délku rámce před alokací, počet záznamů, bajty na hodnotu, na záznam i na celou odpověď. Pomalý příjemce musí zpomalit producenta bez neomezené fronty.
- Všechny mezivýsledky patří rozpracované generaci. Publikace vyžaduje povolené pořadí rámců, shodu výzvy, počtů a hashe snapshotu, korektní závěr, EOF a úspěšný exit. Překročení limitu, neznámá verze, neúplná odpověď nebo zrušení ukončí job a rozpracovanou generaci. Review a testy hranic protokolu předcházejí jeho použití v hostiteli.

### Indexační protokol RHI1

RHI1 používá pro indexační operaci samostatný požadavek, omezený slovník cest a předběžné záznamy. RHB1 nadále obsluhuje akvizici. RHM2 zachovává souhrnný strop 256 MiB pro interaktivní operace. Indexační relace má 64bitové čítače a vlastní konečné limity vstupu, výstupu, rámců, záznamů a hodnot. Fronta pojme osm zpráv. Pomalý zápis do SQLite přes ni přibrzdí příjem z pipe a následně worker.

Host zkontroluje výzvu, pole, pořadí výskytů, profil, počty, nezávislý SHA-256, konec přenosu a skutečný exit procesu v jobu. Teprve potom může staging získat stav Ready. RHI1 využívá stejný izolovaný proces pro generickou extrakci i potvrzený MappingSink. Přesné limity, životnost a měření jsou součástí [specifikace indexu](XML_FEED_INDEXING.md) a [evidence D](evidence/xml-feed-explorer-phase-d/README.md).

Úspěšný RHI1 průchod vytvoří jednu sadu strukturálních statistik. Katalog váže indexační algoritmus 1 na profilovací algoritmus 1 a předá statistiky, identitu akvizice, hash a potvrzenou mapovací revizi stejné funkci C1 jako mapovací protokol RHM2. Ověřenou generaci může Update Engine předat po restartu nebo při opožděném dokončení. Dokončenost přenosu a kompatibilita mapování mají odlišný význam. Strukturální režimy neposuzují kompatibilitu konkrétní revize.

Při selhání indexace host rozlišuje `XmlRejected`, `IncompatibleMapping`, zrušení a technickou příčinu. Rámec Failure může kromě dosavadního řetězcového kódu nést omezené pole diagnostik první nekompatibility. Host ověřuje identitu pole proti plánu, povolený důvod a počet. Uživatelův text se v diagnostice nepřenáší. Starší worker může dodat pouze kód. Diagnostiky polí vyžadují odpovídající host a worker. Selhání kteréhokoli z nich ukončí staging před publikací. [Kontrakt generací a historie](XML_FEED_INDEXING.md)

Worker pro indexační algoritmus 2 předává s každým výsledkem 64 hexadecimálních číslic SHA-256. Otisk vzniká během stejného průchodu jako strukturální statistika. Host vyžaduje párovanou verzi workeru. [Pravidla otisku a sdílení](XML_FEED_INCREMENTAL_INDEXING.md)

### Knihovna XML enginu

Knihovna RadimHub.XmlProcessing 0.1.0 používá net10.0 a System.Xml. Přijímá bajtový stream v aktuální pozici a půjčuje si jej na dobu synchronního volání. Funguje i bez Seek. Vlastník zodpovídá za stabilitu bajtů během čtení a za zavření streamu. Hash označuje skutečně přečtené bajty včetně BOM. Engine nepřistupuje k souborům či síti, nezapisuje do vstupu a vrací dokončený výsledek až po ověření celého dokumentu.

| Veřejné API | Použití a význam |
|---|---|
| XmlEngine.Analyze | Validace, SHA-256, profil a stránka v jediném průchodu. Volitelné XmlLimits, PageRequest, IXmlEventSink, Action<long> pro počet přijatých bajtů a CancellationToken. Spouštět na pracovním vlákně. |
| IXmlEventSink.Begin / Characters / End | Párové události pro všechny druhy uzlů včetně atributů a prázdných elementů. Rozsah znaků platí pouze během callbacku. Vlastní sink může hodnotu postupně ukládat či zpracovávat. Události před EOF jsou předběžné. |
| NodeKind / NodePath / NodeAddress | Druh, kanonický klíč, URI a lokální jméno, pořadí výskytu dané cesty od 1 v pořadí otevření. Element, atribut, deklarace namespace, text, whitespace, CDATA, komentář, PI a XML deklarace mají samostatné druhy. |
| XmlAnalysis / PathStatistics | Hash, logická velikost, počet uzlů, profil, kandidáti a dokončené náhledy. Chybné XML nebo kvóta vrací XmlProcessingException s bezpečným kódem; XmlRejected má pozici, pokud ji parser zná. I/O chyby, výjimky sinku a zrušení se propagují volajícímu. |
| PageRequest / PreviewNode | Offset od 0 mezi uzly odpovídajícími volitelné kanonické cestě, Count 0–1024. Pro řídký výběr lze zadat Occurrences od 1, cestu a nulový offset. Stránka vrací pořadí dokumentu, prefix přímého textu a příznak zkrácení. |
| NodeLocator / XmlNavigation | Lokátor spojuje hash a NodeAddress. Resolve přehraje celý předaný snapshot a ověří hash před vydáním náhledu. FindCached vrací odpovídající náhled z ověřené stránky nebo null při chybějícím uzlu; odlišný hash způsobí SnapshotMismatch. |

```csharp
using var source = File.OpenRead(snapshotPath);
var analysis = XmlEngine.Analyze(source, page: new PageRequest(0, 20), cancellation: token);
foreach (var node in analysis.Page)
{
    var locator = new NodeLocator(analysis.Sha256, node.Address);
    // locator lze uchovat vedle ID generace. Při Resolve otevřít odpovídající snapshot od začátku.
}
```

## Identita a profil

Klíč je sekvence segmentů `/Kind:UL:URI NL:Name` (bez mezery mezi URI a NL). UL a NL jsou invariantní desítkové délky v UTF-16. Díky délkám lze v URI bezpečně použít lomítko i dvojtečku. Vnější identita nezávisí na pořadí prvního výskytu. Prefix elementu se do klíče nezapisuje. Neprefixovaný atribut má prázdné URI. Namespace deklarace tvoří samostatné uzly a jejich názvy popisují vazbu prefixu.

Každý otevřený rodič drží počty přímých dětí podle cesty. Při jeho dokončení se aktualizují min/max a počet rodičů obsahujících cestu. Jmenovatel je celkový počet výskytů rodičovské cesty (u kořene jeden dokument). Pokud někdy dítě chybělo, minimum je nula. Empty znamená nulový přímý znakový obsah a žádný podřízený element. WhitespaceOnly je neprázdný obsah tvořený XML mezerami bez podřízených elementů. Nonempty zahrnuje také kontejnery. Atributy a komentáře se do textu elementu nepřičítají. Scope hodnoty elementu zahrnuje jeho přímý text, whitespace a CDATA v pořadí, v jakém přicházejí.

Vzorky jsou omezené prefixy normalizovaných hodnot. Typ unknown/integer/decimal/boolean/text/container/mixed je heuristika, původní hodnota zůstává textem. Čísla se odhadují invariantně, zkrácená hodnota má konzervativní typ text. Opakovaní sourozenci (Maximum > 1) určují kandidáty. U dokumentu bez opakování může volající zvolit libovolnou elementovou cestu včetně kořene. Citlivé hodnoty se mohou nacházet v samotných výsledcích; diagnostika enginu je neloguje.

## Navigace a zachování kontextu

Resolve ověřuje identitu i při navádění na první uzel, takže celkový čas je O(bajty dokumentu). Všechny předchozí deklarace, BOM, změny prefixu i atributy xml:lang/space/base procházejí čtečkou v původním kontextu. Náhled obsahuje prefix hodnoty, nikoliv přenositelný samostatný XML fragment. Jazyk nebo base URI se do náhledu nesyntetizují; spotřebitel událostí může udržovat jejich zděděný stav. Přesné lexikální znaky, konce řádků a původní prefixy uchovává bajtový snapshot. Podporována jsou kódování, která dokáže dekódovat XmlReader v procesu hostitele.

Předem známá vzdálená pořadí lze zachytit jedním PageRequest.Occurrences v jednom průchodu a vracet je bez dalšího I/O. Paměť roste s rozpočtem stránky a profilu, dodatečné místo na disku je nulové. Při minutí cache je nutný nový průchod. Byte seek podle FileStream.Position nelze použít kvůli read-ahead a kontextu XML. Trvalý index fragmentů by vyžadoval transkódování nebo přesné hranice a obnovu zděděných atributů. Fáze A tuto cenu nevyžaduje.

## Bezpečnostní rozpočty

Výchozí XmlLimits dovolují 2 GiB vstupních bajtů, 2³¹ znaků dokumentu, 128 úrovní elementů, 256 atributů, 16 Mi UTF-16 jednotek na hodnotu, 4096 na název. NameTable omezuje 16 384 přidaných jmen a 1 Mi znaků, strukturální slovník 8192 cest a 4 Mi znaků jejich úplných kanonických klíčů. Limit událostí 100 milionů zahrnuje otevření, zavření a předání každého bloku hodnoty. Výchozí vzorek má 80 znaků, nejvýše tři různé prefixy na cestu. Nastavení je politikou důvěryhodného volajícího. Výstupní kolekce a paměť spotřebovanou callbacky musí omezovat i konzument.

Bajtový limit zastaví další předání parseru (detekce nadlimitního vstupu může přečíst jeden další bajt). Internování kontroluje délky a rozpočet před přidáním do vlastní tabulky. Cesty se kontrolují před uložením úplného klíče. XmlReader ale může předem materializovat atomický token. Počet atributů, hloubku, délku přijaté hodnoty a počty uzlů kontrolujeme po návratu parseru. Zakázané DTD, nulový resolver a vypnutá validace brání externímu načítání. XmlRejected zahrnuje také parserem odmítnutou znakovou kvótu.

Cancellation se kontroluje před čtením vstupu, mezi událostmi a bloky 4096 znaků. Při zrušitelném volání adaptér předává token ReadAsync a na pracovním vlákně počká na dokončení. Synchronní práce parseru v již naplněném bufferu, vlastní callback ani stream ignorující token nemají pevnou maximální latenci. Pro nedůvěryhodné vstupy musí host omezit pracovní proces. Ověřený protokol předává bajty pipou až po přiřazení workeru do Windows Job Object s tvrdým limitem committed memory a KILL_ON_JOB_CLOSE. Při vypršení lhůty zavře rodič job a ověří ukončení. Verze A dodává přenositelnou knihovnu a testovatelnou referenci tohoto workeru; distribuce a napojení do hostitele zůstávají integrační podmínkou. [Ověření nálezů](XML_FEED_EXPLORER_PHASE_A.md)

## Mapování a kvóty

MappingRules ověří a přeloží selektory před zpracováním XML. MappingSink používá události XmlEngine a drží přímý text nebo text včetně potomků podle pole. Podmínka podle hodnoty potomka a last() spouštějí omezený XPath 1.0, až když události celého vybraného záznamu projdou rozpočtem. Chyba kvóty zneplatní celý předběžný výstup. Povoleny jsou pouze konstrukce popsané v gramatice. [Mapovací API](XML_FEED_MAPPING.md)

## Životní cyklus a síť

ModuleHost vytváří adresář a volá Initialize při prvním otevření. Domů skryje instanci. Každý dlouhý přenos, indexace i export poběží přes context.Tasks.Start s ID XmlFeedExplorer, token propojit s Lifetime, hlásit průběh s omezenou frekvencí. Vlastní seznam dokončení je nutný, Start vrací Guid. Ukončení zastaví plánovač, odmítne nové operace, zruší práci a vrátí jeden sdílený Task pokrývající rollback, zavření streamů a dokončení úloh. Dvousekundové čekání hostitele může vypršet; pokračující cleanup nesmí použít již zrušený pracovní token. Dispose až po dokončení. UI aktualizovat na UI vlákně.

Síťové adaptéry ověřují TLS, čas připojení i nečinnosti, délku a povolená schémata při každém redirectu. Nepřenášet autentizaci na nový origin. HTTP bez šifrování pouze explicitně pro veřejný vstup bez tajemství. U uživatelem zadaných intranetových a UNC zdrojů vyžadovat explicitní volbu důvěryhodného cíle, automatický refresh nesmí rozšířit povolené cíle. Omezený souběh a kvóty mají platit i pro celý dávkový výběr.

[Datový model, aktualizace a úložiště](XML_FEED_STORAGE.md)
