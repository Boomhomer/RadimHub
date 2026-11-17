# C4 — kompatibilita úložišť a omezení závislosti na TxF

**Stav: technický návrh ke schválení, bez implementace.**
Datum: 17. listopadu 2026. Základ: schválená C1–C3, commit
`b1d3b7f0b901aebc21b0b6655c57e857e758c4b9`, větev
`feature/image-converter-0.2.0`. Tento dokument nemění platné chování enginu.
Implementace C4 začne až po výslovném schválení. D zůstává samostatně uzavřená.
Dosavadní mechanismy a jejich důkazy jsou v [reportu C1–C3](IMAGE_ENGINE_PHASE_C.md).

## 1. Doporučené rozhodnutí

Doporučuji **variantu A: oddělit požadavky na čtení, vytvoření nového výsledku
a nahrazení existujícího cíle**. Nezavádět nový obecný storage framework ani
neměnit obrazový engine, frontu, nastavení dávky nebo modulové API.

- Povolovat SMB zdroje podle skutečně dostupných identit a zámků, bez podmínky
  místního NTFS. Podporovat UNC i již mapovaný disk stejné uživatelské relace.
- Skip a Number publikovat přes vlastní dokončený temp a rename bez nahrazení
  na konkrétně ověřených SMB úložištích. Identifikaci zdroje, zámky a ochranu
  celé dávky zachovat. Nedostatek schopnosti zápisu neblokuje čtení do jiného cíle.
- **Overwrite s dosud neexistujícím cílem nevyžaduje TxF.** Použít stejný
  no-replace postup; když někdo mezitím cíl vytvoří, bezpečně odmítnout tuto
  publikaci. Nepřepnout automaticky na přepis nově vzniklého cíle.
- Nahrazení existujícího cíle povolit pouze backendu, pro který je doložená
  ochrana zdrojů i závodu o identitu cíle. Nejmenší první změna zachová dnešní
  ověřenou cestu TxF **jen pro tuto operaci na místním NTFS**. Na SMB ji odmítne,
  zatímco čtení a podporované vytváření nových výsledků budou dál dostupné.
- Podporované netransakční alternativy posoudit v izolovaných testech po
  schválení C4. Nahradit TxF teprve po doložení stejných garancí; žádný fallback
  na slepé přepsání. Tato analýza sama takovou náhradu neprokazuje.

**Varianta B — úplné odstranění TxF:** pokud je cílem nulová závislost již v C4,
lze odstranit transakční publisher a prozatím odmítat nahrazení existujícího
cíle i na místním NTFS. Vytvoření nového cíle pod politikou Overwrite zůstane
možné bez TxF. To zachovává bezpečnost dat, ale odebírá již schválenou funkci;
proto tuto změnu nedoporučuji provést bez výslovného přijetí této ztráty.

Varianta A odstraňuje **zbytečné** vyžadování TxF při pouhém vytváření souboru
a ruší plošné omezení na NTFS. Neslibuje odstranění posledního odůvodněného
použití TxF bez rovnocenné náhrady.

## 2. Nalezená místa omezení

| Soubor / chování C1–C3 | Dopad | Záměr C4 |
| --- | --- | --- |
| `WindowsFileSafety.FinalPath` odmítá UNC a jiný FS než NTFS | Blokuje také čtení, které nepotřebuje transakce | Oddělit získání cesty od rozhodnutí o podporované operaci |
| `DirectoryPins.Pin/PinNode` vyžaduje lokální case-info všude | Chybějící remote query znamená odmítnutí celé cesty | Oddělit zdrojové a cílové požadavky; chybějící query není důkaz case-insensitivity |
| `Identity(Volume, Low, High)` bez domény serveru | Nelze bez dalšího považovat stejná čísla z různých serverů za tutéž věc | Doplnit rozsah identity a vazbu na otevřený handle |
| `_seenPaths` přeskočí textový alias před otevřením | Na case-sensitive serveru by mohl skrýt odlišný soubor | Fyzickou identitu ověřovat před rozhodnutím o neověřeném textovém aliasu |
| `BatchTemporary` vytváří transakci pro každý Overwrite | TxF je nutný i při prázdném cíli | Nejdříve běžný vlastní temp; transakční cestu použít pouze při bezpečném nahrazování existujícího cíle |
| `BatchPublication` a `BatchTemporary.Dispose` předpokládají jednoznačný výsledek rename | Při ztrátě odpovědi SMB nemusí být znám stav serveru | Rozlišit potvrzený výsledek od neurčité publikace před cleanup |

`SafeFiles.FullPath` již přijímá běžné UNC cesty; nelze opravu zúžit na odstranění
jednoho zákazu v `FinalPath`. Zákaz zařízení, ADS, nebezpečných segmentů a
přímého vstupu speciálních device cest zůstane zachovaný.

## 3. Cesty, identity a zdroje

### 3.1 Oddělení tří informací

Interně rozlišit uživatelskou cestu, cestu použitelnou pro konkrétní Win32
operaci a identitu otevřeného objektu. Z interního výsledku
`\\?\UNC\server\share\...` nevytvářet chybnou cestu pouhým odstraněním
prvních čtyř znaků. Ošetřit kořen share, diakritiku, dlouhé názvy i existující
mapování. Mapování převést pomocí `WNetGetUniversalNameW` a potvrdit skutečně
otevřeným handle; nepřipojovat disky, nepřebírat hesla ani měnit uživatelské
mapování. WNet převádí pojmenování, neprokazuje fyzickou identitu. [S1]

`GetFinalPathNameByHandleW(FILE_NAME_NORMALIZED)` může na SMB selhat kvůli právům
k předkům, přestože soubor lze číst. Varianta `FILE_NAME_OPENED` může poskytnout
jméno, ale nesmí být vydávána za důkaz vyřešených aliasů. Pro zdroj je rozhodující
držený read handle a identita; náročnější publikace může být kvůli neověřenému
adresáři odmítnuta. Síťové share nemají běžnou lokální volume GUID cestu. [S2]

### 3.2 Fyzická identita

Základ nadále tvoří file ID + identita svazku, rozšířené o ověřenou doménu
úložiště/serveru. Dokumentace omezuje jedinečnost běžného file ID na jeho
prostředí; nulové/nepodporované ID se nesmí používat jako společná identita. [S3]
Nepoužít obsahový hash, délku ani datum jako náhradu identity. Nezaměňovat
aplikační file ID se SMB identifikátorem konkrétního otevření.

První povinná kvalifikace: mapped + UNC téhož SMB exportu ukazují na tutéž
drženou identitu; rozdílné soubory nejsou deduplikovány. Doménu identity nelze
odvozovat jen z písmene disku nebo jen z porovnání čísel Volume/FileId z různých
serverů. Alternativní DNS/IP jméno, druhý share téhož svazku a DFS vyžadují
doložené ztotožnění, ne odhad podle názvu nebo DNS. `FileRemoteProtocolInfo`
pomůže určit provider/protokol, ale samo neposkytuje obecný důkaz takové
ekvivalence. [S4]

**Odlišná doména identity není důkaz odlišných dat.** Například tentýž místní
soubor dostupný současně přímo a přes SMB loopback/share může mít odlišné
pojmenování domény. Při porovnávání potřebujeme vztah „stejná doména“,
„prokazatelně oddělená úložiště“, nebo „neznámý vztah“. Pro existující overwrite
musí být možné vyloučit alias se všemi zdroji, i když jsou na jiném zdánlivém
úložišti. Neznámý vztah proto může odmítnout tento overwrite i na místním NTFS;
samotný TxF nespraví chybné porovnání source identit. Skip/Number takový závod
o nahrazení existujícího source objektu nemají díky serverovému no-replace.
Stejnou neznalost nelze skrýt při slibování fyzické deduplikace mixed plánu.

Neověřitelnou identitu neskrýt úspěšnou deduplikací podle textu. Dotčené
identity-dependent plánování/aliasovou operaci odmítnout s důvodem; negarantovat
automaticky podporu všech DNS/DFS aliasů jen proto, že funguje jeden SMB share.
Zachovat pravidlo C: pokud nelze bezpečně sestavit celý požadovaný plán a chránit
všechny jeho zdroje, nezačít publikovat jeho dílčí výsledky. To není plošný zákaz
daného typu úložiště: jiný ověřitelný plán nebo čtení do podporovaného cíle může
být dostupné. Nezavádět tiché vynechávání problematických zdrojů.

### 3.3 Zámky a case pravidla

Všechny zdroje otevřít před prvním výstupem pro čtení bez sdílení zápisu/delete;
držet je do ukončení všech pracovníků. Zákaz přepsání zahrnuje deduplikované
aliasy. Předky a případné reparse uzly chránit podle zvolené operace. Schopnost
vynutit tyto zámky musí projít skutečným testem z druhého procesu/klienta.
Samotná informace „SMB“ nebo „NTFS na serveru“ nestačí.

`ERROR_INVALID_PARAMETER`/nepodporované case-info není totéž jako odpověď
„case-insensitive“. Windows textové porovnání zůstává OrdinalIgnoreCase;
nesmí potichu sloučit různé ID za stejně porovnávanými cestami. Cílové úložiště
musí mít prokázaná odpovídající pravidla jmen. Neověřená case pravidla mohou
omezit publikaci či konkrétní kolizi, nikoli automaticky každé čtení obrázku.

## 4. Skip / Number a vytvoření nového cíle bez TxF

Znovu použít stávající streamový převod a princip handle-based publisheru:

1. Ověřit zdroje celé dávky a požadavky konkrétního cílového adresáře. Runtime
   dotazy a případné omezené owned zkoušky jsou součástí sledované dávky;
   nikoli nová background služba. Destruktivní kvalifikační testy patří jen do labu.
2. Vytvořit vlastní `CREATE_NEW` temp přímo v cílovém adresáři; ponechat vlastněný
   handle. Ověřit vazbu na správný parent a share. Žádný temp na jiném svazku
   následovaný kopírováním do finálního názvu.
3. Dokončit encode, kopírování, flush a kontrolu tokenu. Finální jméno dosud
   neexistuje nebo patří dřívějšímu cíli; nemůže ukazovat na rozepsaný výsledek.
4. Publikovat rename přes handle s `ReplaceIfExists=false`. Pro SMB držet temp
   a cíl ve stejném adresáři; prověřit podobu jména pro Windows redirector,
   nepřenášet slepě buffer pro lokální cestu do vlastního SMB paketu. Ve wire
   formátu je `RootDirectory` pro síťovou operaci nulový. [S5, S6]
5. Potvrzená kolize: Skip přeskočí; Number znovu prověří další jméno. Kontrola
   `Exists` je pouze optimalizace, nikoli zámek. In-process gate nenahrazuje
   serverové vynucení no-replace proti druhému procesu/klientovi.
6. Při potvrzeném neúspěchu uklidit jen vlastní nepublikovaný temp. Nikdy
   `CopyFile` do finálního jména, in-place zápis, delete původního cíle, ani
   cross-volume copy/delete fallback.

Windows dokumentuje SetFileInformationByHandle také pro SMB 3 a no-replace
rename odmítající existující jméno. To je podklad pro návrh, **nikoli důkaz
správné implementace libovolného NAS**. [S5, S6] Podporu publikace uvolnit až
pro skutečně ověřenou kombinaci provider/server/share a runtime schopností.
První povinný profil navrhuji Windows SMB 3.x export na NTFS; další konkrétní
Samba/NAS profil lze kvalifikovat stejnou sadou. Samotné číslo dialektu není
certifikát všech potřebných vlastností.

### 4.1 Ztracená odpověď a úklid

Možné stavy publisheru: **dosud nepokusil publikovat**, **potvrzeně
nepublikováno**, **potvrzeně publikováno**, **výsledek neurčitý**. U prvních
dvou lze mazat vlastní temp; u potvrzeného úspěchu se nemaže; u neurčitého
výsledku se nejprve musí bezpečně zjistit, co server provedl.

Závěr návrhu: po přerušení spojení může rename na serveru uspět, ačkoli klient
nedostal potvrzení. SMB má vlastní replay/recovery pravidla; aplikační opakování
Number není jejich bezpečnou náhradou. [S7] Proto po neurčité chybě:

- nehlásit Completed, prosté Canceled ani potvrzený rollback; použít Failed
  s rozlišitelným `PublicationUncertain` a popisem možného výsledku;
- **nevolat automaticky Discard na původním handle**, který už může označovat
  právě publikovaný soubor; nemazat naslepo původní temp path ani finální jméno;
- neopakovat publikaci pod jiným číslem, aby nevznikl druhý výsledek po prvním
  nepozorovaném úspěchu; nerestartovat ztracený read stream potichu od nuly;
- případné dohledání provést pouze uvnitř sledované operace a na základě
  důvěryhodné identity/živého nebo prokazatelně obnoveného handle. Hash není
  oprávnění cizí soubor smazat. Po restartu serveru nezaměňovat znovupoužité ID
  za důkaz původního vlastnictví;
- nelze-li při nedostupném serveru stav bezpečně určit, uvést zbývající možné
  umístění vlastního temp/výsledku a důvod neprovedeného cleanup. Žádný obecný
  background sweep, historie dávek nebo automatické mazání po restartu.

Není možné slíbit okamžité odstranění remote temp při nedostupném serveru.
Tuto fyzickou mez je nutné přiznat, nikoli simulovat nulový počet zbytků.
Bez částečného finálního obrazu a bez přepsání originálů zůstává požadavek
absolutní. Pro potvrzené chyby při dostupném úložišti zůstává povinný úplný
úklid vlastních nepublikovaných temp.

## 5. Explicitní Overwrite — posouzení alternativ

Microsoft doporučuje zkoumat náhrady TxF a pro běžné ukládání dokumentu uvádí
ReplaceFile. Náš dodatečný požadavek chrání také celý soubor zdrojů a závod
o identitu nahrazovaného cíle. Doporučení pro dokumentový save samo tento
silnější požadavek neprokazuje. [S8]

| Mechanismus | Co řeší | Chybějící důkaz / riziko | Doporučení C4 |
| --- | --- | --- | --- |
| `SetFileInformationByHandle(FileRenameInfo)`, no-replace | Kompletní nový výsledek; existující jméno nelze nahradit | Musí fungovat parent binding, provider a chyby sítě | Preferovat pro Skip/Number a nový cíl pod Overwrite |
| Běžný rename s replace; `MoveFileExW(REPLACE_EXISTING)` / odpovídající `File.Move` | Přesun/náhrada cílového jména | Jméno cíle není očekávané file ID; samotná kontrola předem vytváří race | Bez rovnocenné izolace nepoužít [S9] |
| `ReplaceFileW`, případně s backup | Doporučený dokumentový save, přenos části metadat | Přebírá jména cest; dokumentuje i částečné stavy chyb 1176/1177; backup nedává automatický rollback původního jména | Nezavádět jako prostý fallback [S10] |
| `FileRenameInfoEx` + POSIX příznaky | Další pravidla nahrazení i při otevřených handles | Není zde parametr očekávané cílové identity; podporu a interakci s guard zámky je nutné dokázat pro konkrétní backend | Pouze izolovaný kandidát, žádné oslabení source guard [S11] |
| Oplock / SMB lease | Koordinace cache a konfliktů přístupu | Není obecný compare-and-replace cílového jména; directory změny mohou být jen advisory, lokální FSCTL nelze přímo požadovat na remote serveru | Samostatně nenahrazuje izolaci cíle [S12] |
| Přejmenovat starý cíl do backup a pak dosadit nový | Sekvence jednotlivých operací | Mezera mezi kroky, závod při rollbacku, problém zrušení a odpojení | Zamítnout |
| Dnešní lokální TxF | Již ověřená izolace existujícího cíle a rollback v C3 | Zastarávající platforma; síťové share TxF nepodporují | Varianta A: jen izolovaná stávající schopnost pro existující místní cíl [S13] |

Nepředkládám tvrzení, že bezpečná netransakční náhrada obecně neexistuje.
Předkládám závěr, že uvedené běžné API **samotným kontraktem zde neprokázalo**
celý požadovaný protokol. C4 má po schválení obsahovat omezený lab s vnějším
procesem měnícím cíl za source hardlink/symlink mezi kontrolou a commitem.
Kandidát je přijatelný pouze pokud zachová původní jména i bajty při všech
podporovaných závodech, chybách a cancel. Jinak zůstane odmítnut jen existing
overwrite na backendu bez ověřeného mechanismu.

### 5.1 Důležitý rozsah úpravy TxF ve variantě A

Nelze jen přesunout dnešní konstruktor `PublicationTransaction` o několik řádků:
hotový netransakční temp nelze bez analýzy sdílení bezpečně „převzít podle jména“
do transakce. Doporučený omezený postup:

1. Vždy nejprve připravit běžný vlastní dokončený temp. Pokud při vstupu do
   publisheru není pozorován existující cíl, zvolit pouze no-replace. Pozdní
   kolize vrátí kolizi, nikoli automatické přepnutí na přepsání.
2. Pokud byl existující cíl již pozorován v ověřené větvi lokálního overwrite, využít
   stávající transakční temp/publisher. Předat mu **hotové zakódované bajty**
   přes stále vlastněný read handle původního temp, bez druhého decode/encode
   a bez znovuotevření náhodného souboru podle cesty. Dodržet limit výstupu.
3. Pod transakční rezervací znovu ověřit target ID proti všem zdrojům, typ cíle,
   parent a token, následovat dnešní flush/close/commit a rollback.
4. Původní běžný temp uklidit přes jeho vlastní handle až po skončení této práce.
   Cena kopie navíc se týká jen této explicitní, méně obvyklé operace.

Při variantě B celý krok 2–3 odpadne a nahradí se srozumitelným odmítnutím
nahrazení existujícího cíle; nikdy nedojde k tichému přepnutí na Skip/Number.

## 6. Zamýšlená matice schopností

Tabulka popisuje cílové chování po schválení a ověření, **nikoli dnešní podporu**.

| Zdroj / cíl | Čtení a identita | Skip / Number | Overwrite: nový cíl | Overwrite: existující cíl |
| --- | --- | --- | --- | --- |
| Místní NTFS → místní NTFS | Stávající garance | Stávající no-replace | Bez TxF | A: dnešní TxF; B: odmítnout |
| Ověřený SMB UNC → místní NTFS | Nově podle handle/identity | Lokální publisher | Bez TxF | A: lokální TxF po ověření všech source domén |
| Mapovaný tentýž SMB share → místní NTFS | Totéž, mapped/UNC dedup | Totéž | Bez TxF | Totéž |
| Místní NTFS → ověřený SMB share | Zdroj lokálně | Nově ověřený remote no-replace | Stejný remote no-replace | Odmítnout do prokázání bezpečné náhrady |
| Ověřený SMB → stejný/jiný ověřený SMB | Všechny zdroje připnuté, správné identity | Nově, včetně source aliasů | Bez TxF | Totéž odmítnutí existujícího remote cíle |
| Čitelný zdroj, ale cíl bez bezpečného rename/guard | Ověřitelný zdroj může jít do jiného cíle | Odmítnout tento zápis | Odmítnout tento zápis | Odmítnout tento overwrite |
| Jiný lokální FS nebo neověřený provider | Rozhodovat podle konkrétní schopnosti | Uvolnit jen po kvalifikaci | Stejné pravidlo | Bez bezpečného mechanismu odmítnout |

Vstup i výstup na jiných úložištích jsou nezávislé otázky. Nepřenášet požadavek
na cílovou transakci do zdrojového `FinalPath`. Nedělat skryté přesměrování
výsledků jinam. `UnsupportedFeature` má uvést konkrétní chybějící operaci,
například „Na tomto sdílení nelze bezpečně nahradit existující cíl; vytvoření
nového výsledku pomocí Skip/Number je podporované.“ Pokud není podporován ani
no-replace, zpráva nesmí tuto možnost slibovat.

## 7. Rozsah změn a architektonické hranice

| Místo | Předpokládaná změna po schválení |
| --- | --- |
| `WindowsFileSafety.cs` | Oddělit cestu, file identity/domain a dotazy schopností; remote metadata a bezpečná normalizace |
| `DirectoryPins` | Rozlišit zdrojové držení od požadavků cílové publikace; zachovat vlastnictví a úklid handles |
| `BatchPlan.cs` | Použít scoped identity, bezpečný mapped/UNC dedup, zachovat kompletní preflight plánu |
| `BatchPublication.cs` | No-replace podle schopností, jednoznačný stav publikace a bezpečný remote cleanup |
| `PublicationTransaction.cs` | A: pouze omezená existující lokální replace schopnost; B: odstranit po schválení změny funkcionality |
| `ImageBatchEngine.cs` | Vybrat operaci podle schopností, propojit hotový temp s případným lokálním overwrite, uchovat neurčitý výsledek |
| Výsledkové modely / kódy chyb | Nejmenší potřebné rozlišení `PublicationUncertain` a diagnostiky; lze využít nynější položku Failed |
| Dávkové testy a dokumentace | SMB integrační runner, skutečné profily úložišť, důkazy a regrese |

Připouštím malé interní typy pro schopnosti a doménu identity; jejich názvy
nejsou nový veřejný plugin kontrakt. Bez nových balíčků, SMB klienta, kernel
driveru, worker procesu, služby, UI nebo obecného refaktoringu.

`RadimHub.ImageProcessing` zůstává bez Contracts/Core/WinForms. TaskService
adaptér a jeho veřejný kontrakt se nemají měnit; položka Failed se propíše
existující cestou. Pokud lab vyžádá další rozlišení, navrhnout malé doplnění
výsledku knihovny, nikoli změnu Shellu. Default dva pracovníci, bounded fronta
a immutable snapshot zůstávají. Síťový I/O i zkoumání schopností jsou skutečná
práce a musí být awaitované uvnitř sledované operace. Timeout pouze ukončuje
čekání; nezavírá předčasně používané handles. Při neznámém výsledku serveru
nepředstírat jeho rollback nebo úspěšné ukončení vzdálené operace.

Žádná změna `main`, verzí, Shellu, Rozcestníku, artworku, formátů, ICC/EXIF,
resize algoritmů nebo LGPL podmínek. Native rebuild zůstává neověřený.

## 8. Skutečné testy a akceptace C4 po schválení

### Prostředí a pravdivé označení důkazů

Dnes proběhla pouze read-only inventura `net use`, `net share` a stavu
LanmanServer. V této relaci nejsou mapované síťové disky; běží lokální server
a existují administrativní share. Nebyl použit žádný vzdálený testovací export,
nebylo vytvořeno sdílení/mapování a **neproběhl test SMB čtení ani publikace**.
Lokální testy C3 proto nejsou důkazem podpory SMB.

Po schválení potřebujeme izolovaný testovací export na skutečném SMB serveru
a klienta; nejlépe dva klienty pro závody. VM s reálnou SMB komunikací lze
popsat jako skutečné SMB ve VM. `subst`, lokální junction, přepsané DriveType
ani mock SMB nejsou takový důkaz. Loopback se může uvést jen jako loopback,
nikoli jako ověření chování NAS nebo výpadku mezi dvěma stroji.

Povinný první profil: Windows SMB 3.x na NTFS, UNC i skutečně mapované písmeno
v relaci testovacího procesu. Druhý Samba/NAS profil, je-li dostupný, se vykáže
samostatně s verzí a konfigurací. Bez jeho skutečného běhu neuvádět obecnou
podporu všech NAS. Zapsat provider/protokol z otevřeného handle, verzi serveru,
backend FS, pravidla jmen, share/ACL nastavení a relevantní caching/CA/DFS
vlastnosti; nepublikovat credentials. Remote metadata query viz [S4].

### Povinné scénáře

1. Celá matice v oddílu 6: lokální/UNC/mapped zdroj a lokální/SMB cíl; vstup
   z read-only share do lokálního cíle; mixed batch a strom více kořenů.
2. Deduplikace téhož souboru přes UNC + mapování + case alias; skutečné hardlinky,
   podporované symlinky/reparse, cykly. Odlišná ID nesmějí zmizet kvůli casefold
   nebo stejné číselné identitě jiného serveru. Neověřené DFS/aliasy musí mít
   poctivé odmítnutí příslušné operace.
3. Všechny zdroje včetně pozdější položky a aliasů: SHA-256, existence původních
   jmen a linků před/po celé dávce. Druhý klient zkouší zápis, rename a výměnu
   parentu během držených zámků. Nelze-li zámky vynutit, nepovolit daný postup.
4. Nejméně 12 současných operací na jedno jméno z více procesů, u SMB i z druhého
   klienta: Skip jeden vítěz, Number různé výsledky, žádný přepis. Nezávislý
   reader opakovaně otevírá finální jméno: existující starý cíl nebo celý nový
   výsledek, nikdy rozepsaná data. Výsledky znovu dekódovat.
5. Overwrite bez existujícího cíle při nedostupném TxF musí fungovat na backendu
   s bezpečným no-replace; pozdní externí vznik source hardlinku/symlinku musí
   odmítnout, nikoli nahradit. Instrumentací doložit nulové transakční volání
   pro read/Skip/Number/nový cíl, ne jen úspěch na stroji s dostupným TxF.
6. Existující overwrite: dnešní lokální source/race/rollback/cancel regrese;
   alternativní kandidáti se stejným útokem po identity check. SMB nebo lokální
   backend bez bezpečné replace schopnosti odmítne pouze tuto operaci. Žádné
   automatické přepnutí politiky.
7. Reálné zamítnutí ACL, share jen pro čtení, quota/full-volume na izolovaném
   úložišti, nesdílený handle, ztracená identita, nepodporovaná metadata. Disk-full
   injekci uvést odděleně od reálné serverové quota; nezaplňovat systémový disk.
8. Řízený výpadek skutečné SMB komunikace při čtení, zápisu temp, flush a kolem
   rename. Oddělit potvrzenou chybu od neznámého výsledku. Pro ztrátu odpovědi
   po serverovém úspěchu použít kontrolovaný lab mechanismus/trasu; nelze-li
   situaci skutečně vyvolat, označit ji jako neověřenou, ne jako prošlý test.
   Mock této větve je jen jednotková regrese. Ověřit zákaz slepého cleanup,
   opakování Number i předčasného dokončení nativních a I/O operací.
9. TaskService Cancel/Stop, lifetime, navigace a Dispose během blokovaného I/O;
   zpřístupnění souborů až po skutečném návratu. Neurčitá publikace nesmí být
   přebita obecným hlášením Canceled nebo výjimkou z cleanup.
10. Stávající C37, B119, service61 a UI47 znovu podle jejich runnerů, Release /
    locked restore a self-contained publish. Zátěž alespoň 2 000 malých souborů
    také na kvalifikovaném SMB, peak fronty/pracovníků, hashe zdrojů, dekódování
    výsledků, návrat admission a uvolnění zámků. Neslibovat výkon velkých fotek.

Akceptace vyžaduje konkrétní JSON/logy pro skutečně běžené kombinace a poctivý
seznam neověřených profilů. Pokud chybí skutečné SMB prostředí, lze připravit
runner a lokální regrese, ale C4 se nesmí označit za dokončenou SMB kvalifikaci.

## 9. Rizika, pořadí a schvalovací hranice

| Riziko | Opatření / rozsah odmítnutí |
| --- | --- |
| Podpora serveru se odvozuje jen z názvu FS/dialektu | Kvalifikovat operace a ověřovat aktuální handles; chybějící replace neblokuje read/new file |
| Kolize file ID napříč servery nebo nevyřešený alias | Scoped identity i vztahy domén; rozdílná doména není automaticky jiný soubor; nerozhodnutelnou identity-dependent operaci odmítnout |
| Slabší share locks nebo přesměrování/DFS | Ověření druhým klientem, připnutí a kontrola parentu; neověřenou publikaci nepovolit |
| Chybějící case-info query | Neinterpretovat jako false; bezpečné porovnání až po ID, cílová pravidla prokázat |
| Výpadek po provedeném rename | Neurčitý výsledek, žádný nebezpečný cleanup/retry, poctivá diagnostika zbytků |
| Přepsání cíle přes ReplaceFile/rename po jeho záměně | Bez důkazu ekvivalentní izolace ponechat pouze stávající ověřenou schopnost nebo odmítnout |
| Omezování TxF vyžádá kopii hotových bajtů | Omezený stream copy pouze pro existující lokální overwrite, zachovat limity a skutečný lifetime |
| Síťový timeout neukončí blokované I/O | TaskService dál sleduje živou práci; žádný předčasný Dispose ani falešný Completed |

Navržené pořadí po schválení: **C4a** oddělení schopností a read identity;
**C4b** remote no-replace a neurčité výsledky; **C4c** omezení TxF a lab
alternativ; **C4d** skutečné SMB kvalifikace, regrese, vlastní review a report.
Každý krok musí zůstat sestavitelný. Rozsah neprokazatelné operace se zmenší,
bezpečnostní garance se nezmenšují. O případné změně významu garancí nebo
odebrání dnešní lokální overwrite funkce rozhodne uživatel.

**K aktuálnímu schválení je předložena varianta A a tento testovací rozsah.**
Tento návrh neopravňuje implementovat D. Případné dokončení C4 bude mít vlastní
report, samostatný commit/push pracovní větve a další gate před D.

## Primární podklady

Ověřeno 17. listopadu 2026. Dokumentace API určuje kandidátní kontrakty;
nenahrazuje runtime test konkrétního SMB serveru. Interpretace závodů a návrh
chybového protokolu výše jsou technickým závěrem pro naše silnější požadavky.

- [S1 — WNetGetUniversalNameW](https://learn.microsoft.com/en-us/windows/win32/api/winnetwk/nf-winnetwk-wnetgetuniversalnamew)
- [S2 — GetFinalPathNameByHandleW, SMB normalizace](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-getfinalpathnamebyhandlew)
- [S3 — FILE_ID_INFO](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_id_info), [FILE_ID_INFORMATION](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntifs/ns-ntifs-file_id_information)
- [S4 — FILE_REMOTE_PROTOCOL_INFO](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_remote_protocol_info)
- [S5 — FILE_RENAME_INFO](https://learn.microsoft.com/en-us/windows/win32/api/winbase/ns-winbase-file_rename_info), [SetFileInformationByHandle a SMB](https://learn.microsoft.com/en-us/windows/win32/api/fileapi/nf-fileapi-setfileinformationbyhandle)
- [S6 — SMB2 server: zpracování SET_INFO](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-smb2/43cf22fe-84cb-49cf-b3e7-e3d7d766a7b7)
- [S7 — SMB2 klient: SET_INFO response / replay](https://learn.microsoft.com/en-us/openspecs/windows_protocols/ms-smb2/49e7615e-8525-4c69-8346-1195cdbad49b)
- [S8 — doporučované alternativy TxF](https://learn.microsoft.com/en-us/windows/win32/fileio/deprecation-of-txf)
- [S9 — MoveFileExW](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-movefileexw)
- [S10 — ReplaceFileW včetně částečných chybových stavů](https://learn.microsoft.com/en-us/windows/win32/api/winbase/nf-winbase-replacefilew)
- [S11 — FILE_RENAME_INFORMATION a POSIX příznaky](https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/ntifs/ns-ntifs-_file_rename_information)
- [S12 — FSCTL_REQUEST_OPLOCK, remote omezení a directory breaks](https://learn.microsoft.com/en-us/windows/win32/api/winioctl/ni-winioctl-fsctl_request_oplock)
- [S13 — TxF: nepodporované síťové scénáře](https://learn.microsoft.com/en-us/windows/win32/fileio/when-to-use-transactional-ntfs)
