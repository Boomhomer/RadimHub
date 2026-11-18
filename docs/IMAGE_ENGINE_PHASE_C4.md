# Image Converter — C4, varianta A

**Stav: implementace a dostupné ověření C4a–C4c připravené; C4d není uzavřena.**
Základ schválení: `cbd18a05c8460b443ed4e881e025bbc6f7694b10`,
`feature/image-converter-0.2.0`, 17. listopadu 2026.
Postup podle [schváleného návrhu](IMAGE_CONVERTER_C4_PROPOSAL.md).
Tento report **neprohlašuje dokončení C4 ani schválení obecné síťové podpory**.
Fáze D se nezahajuje. Verze všech komponent zůstávají stejné.

## C4a — cesty, identity a schopnosti

- `WindowsFileSafety` získává informace o otevřeném objektu bez plošné podmínky
  NTFS. Oddělena normalizace názvu, transport, doména identity, filesystem
  a case-info. `\\?\UNC\...` se převádí na správné UNC; mapovaný disk se při
  plánování vyřeší přes WNetGetUniversalName do pevné UNC cesty.
- Opravena validace UNC kořene: .NET může vrátit root share bez koncového
  oddělovače. Původní validátor považoval první prázdný segment za vadné jméno.
  Zákazy zařízení, ADS, reserved names a koncových teček/mezer zůstaly.
- `StorageIdentity` používá doménu + skutečný volume/file ID. Místní doména je
  volume GUID, nikoli písmeno disku; pro kandidátní SMB větev je doména share.
  Různé remote domény se bez dalšího nepovažují za prokazatelně odlišná data.
  Nerozhodnutelný mixed source plán se odmítá; žádná náhrada hashem či datem.
- Fyzické ID se ověřuje před textovým dedup rozhodnutím. Skutečné case-sensitive
  soubory ani stejně porovnávané adresářové kořeny nesmějí potichu zmizet.
  Čtení jednoznačného zdroje z case-sensitive složky může fungovat, i když
  publikace do této složky zůstává nepodporovaná.
- `DirectoryPins` rozlišuje čtení a publikaci. Cached handle se znovu porovná
  s aktuálně otevřeným objektem. Parent vytvořeného temp se porovnává celou
  scoped identitou. Nepodporovaný metadata dotaz není vykládán jako false.

### Důležitá hranice kvalifikace

Veřejný dávkový engine zatím **nemá produkčně kvalifikovaný vzdálený profil**.
Vzdálené čtení/publikaci odmítne s konkrétním UnsupportedFeature, dokud nebude
dokončeno požadované integrační ověření. Není zde veřejný přepínač „důvěřuj
libovolnému SMB“ ani povolení podle názvu serveru, NTFS štítku nebo dialektu.

Pro izolované integrační testy existuje pouze interní `RemoteLabScope`, svázaný
s vlastním dočasným kořenem. Testy jej předají až po skutečných zkouškách zámků,
case kolize a případně no-replace. Tento testovací rozsah není certifikátem
serveru a není dostupný přes veřejné options. Otevřená C4d znamená také otevřené
povolení běžné produkční práce se vzdálenými úložišti.

## C4b — publikace a neurčitý výsledek

Každá položka připravuje běžný vlastní CreateNew temp. Zápis, flush a native
práce se skutečně dokončí před publikací. Publisher má čtyři explicitní stavy:
NotAttempted, NotPublished, Published a Uncertain. Před vstupem do remote native
rename se rezervuje Uncertain, nikoli předpokládané selhání.

Při potvrzeném no-replace úspěchu zůstává hotový soubor. Potvrzená kolize se
řeší podle politiky; nový cíl pod Overwrite se při pozdní kolizi nepřepne na
TxF/replace. Při neurčitém výsledku vrací položka Failed s novým kódem
`PublicationUncertain`, temp/cílovým kontextem a Win32 důvodem.

**Uncertain se automaticky nemaže ani neopakuje.** Původní handle může po
ztracené odpovědi označovat již publikovaný soubor. Discard se proto nepoužije
ani při pozdějším cancel. Chyba z uzavření nesmí tento explicitní výsledek
přepsat obecným Canceled. TaskService dostane Failed. Neexistuje background
sweep, automatický retry nebo neověřená obnova podle hashe.

Před pokusem o publikaci a při potvrzené chybě se vlastní nepublikovaný temp
uklízí přes handle. Nelze-li jej uklidit, diagnostika uvádí vlastněnou cestu.
Při nedostupném serveru není slíben okamžitý úklid. Lokální fault testy výslovně
rozlišují aplikací ponechaný nejistý soubor od následného odstranění celé
izolované fixture jejím testovacím vlastníkem.

Rozšíření společné validace cest nesmělo omylem zapnout starší path-based
`ConvertFileAsync` na neověřeném remote cíli. Také tento saver nyní ověří/připne
výstupní adresář a neověřený zápis odmítne před vytvořením temp. Streamová API
nadále ponechávají caller streamy otevřené; za publikaci caller streamu odpovídá
caller podle původního kontraktu B.

## C4c — TxF pouze pro existující místní cíl

Skip, Number i Overwrite s novým cílem používají no-replace a nevytvářejí
transakci. Instrumentace může přípravu transakce záměrně odmítnout a tyto
operace přesto uspějí. Na existujícím cíli se stejná injekce projeví jasným
odmítnutím; původní source i target zůstanou zachované.

Pro existující místní NTFS cíl zůstává ověřený transakční publisher. Z běžného
temp zkopíruje **hotové zakódované bajty přes ponechaný handle**, bez druhého
decode/encode a bez znovuotevření temp podle jména. Pak pod transakční rezervací
ověří target ID proti všem zdrojům, reparse/type, parent a token. Následuje
flush, close, commit nebo rollback. Globální awaitovaná publikační brána drží
sekvenci pohromadě; producent ani další pracovníci se neztrácejí z TaskService.

SMB nikdy nedostane TxF. Také existující místní overwrite se odmítne, pokud
nelze vyloučit alias s remote zdrojem. Skutečný loopback test vytvoří dva
přístupy k témuž souboru (UNC source + místní target hardlink); rozdílná doména
není využita jako záminka k přepsání.

### Izolované native alternativy — bez přijetí do produktu

Zkoušky probíhají na syntetických souborech a obsahují druhý proces měnící cíl.
Jejich úmyslně naivní publisher není cestou produkčního enginu.

| Kandidát / zkouška | Pozorování |
| --- | --- |
| Check cíle, poté běžný replace po výměně za source hardlink | Rename uspěl; originální source bajty zůstaly stejné, ale nový target alias byl nahrazen. Nesplňuje požadovanou ochranu aliasu. |
| Držený target guard + běžný rename | Výměna cíle druhým procesem se odmítla, ale vlastní replace rovněž selhal (Win32 5 v zaznamenaném běhu). |
| Tentýž guard + FileRenameInfoEx/POSIX | Vlastní replace selhal Win32 32; nejde o prokázanou náhradu protokolu. |
| ReplaceFileW proti připnutému source hardlinku | Na tomto stroji uspěl a nahradil target alias; původní source bajty přežily. Ani tento pokus neprokázal požadovaný protokol ochrany aliasů a rollbacku. |

Žádný kandidát není přijat jako fallback. Závěr je omezený na požadovaný
protokol a provedené pokusy, nikoli tvrzení o nemožnosti všech Windows řešení.
Primární kontrakty a rizika ReplaceFile/rename/oplock jsou nadále v oddílu 5
[schváleného návrhu](IMAGE_CONVERTER_C4_PROPOSAL.md).

## C4d — co je skutečně ověřeno a co chybí

Je dostupný **skutečný Windows SMB 3.1.1 loopback**, zjištěný přes
FileRemoteProtocolInfo (Protocol 131072, LOOPBACK flag). Nejde o `subst`, mock
DriveType nebo lokální junction. Stále však nejde o vzdálený server, NAS ani
test fyzického síťového výpadku.

Lab používá pouze vlastní dočasný GUID kořen přes existující administrativní
share. Dočasné mapování patří jen této fixture, není persistentní a po návratu
práce se odstraní; neodpojuje se globální název share. Pokud redirector drží
cache, lze odstranit pouze toto vlastnoručně vytvořené mapované písmeno.
Zkouška exkluzivního otevření zdroje před odpojením potvrzuje uvolnění
aplikačních source handles.

Dosud provedené loopback podscénáře zahrnují:

- metadata transportu, skutečnou case kolizi a odmítnutí write/delete otevření
  zdroje druhým procesem;
- UNC + skutečně mapovaný disk + case alias → jeden zdroj, dvě duplicity;
  mapovaný výstup je již v plánu uložen jako UNC;
- 12 native procesů proti jednomu jménu, následně kolize Skip/Number enginu;
- nové SMB výsledky pro Skip/Number/Overwrite bez TxF, odmítnutí existujícího
  SMB overwrite a neověřeného běžného remote profilu;
- explicitní odmítnutí lokálního overwrite s nerozhodnutým vztahem k remote
  zdroji, včetně skutečného téhož souboru přes loopback;
- ověření podoby rename jména: úplná UNC může uspět; samotný basename byl
  vztažen k řízenému cwd a skončil jinde v téže soukromé fixture. Produkt
  tento zkrácený tvar nepoužívá;
- zátěž 2 000 samostatných SMB loopback vstupů/výsledků, jejich hashe a decode,
  pokud vstupní no-replace zkouška v daném běhu všechny schopnosti potvrdí.

No-replace probe se neposuzuje podle „server je Windows“. Zaznamenává vítěze,
kolize i případné access-denied odpovědi. Pokud nesplní kvalifikační očekávání,
lab nepovolí remote publikaci a vykáže její odmítnutí; netváří se, že prošla
pozitivní kombinace nebo zátěž. Přijatá evidence uvádí konkrétní skutečný průběh.

**Chybí:** vyhrazený export na jiném stroji/VM, druhý vzdálený klient, reálné
odpojení při read/write/flush/rename a ztráta odpovědi po serverovém úspěchu,
NAS/Samba profil, serverové quota/CA/DFS/reconnect scénáře. O tyto údaje byl
uživatel požádán; zatím nebyl dodán vzdálený testovací export. Lokální injekce
Win32 chyb nenahrazují takový SMB důkaz.

Proto zůstává produkční remote profil uzavřený a **C4 není dokončená**.

## Regrese a reprodukce

`tests\RadimHub.ImageBatch.Tests\run-phase-c4.cmd` provede locked restore,
Release build, C37, B119, service61, UI47 a nové scénáře `--c4`. UI krok potřebuje
interaktivní relaci. SMB loopback krok potřebuje již dostupný loopback share
pod současným účtem; runner nevytváří sdílení, nepřekonfigurovává službu,
firewall ani oprávnění serveru. Jednotlivé lab brány nepovolují produkční profil.

První celý kontrolní bod prošel C37/B119/service61/UI47/C4 20. Po závěrečném
review byly doplněny kontrola cache identit adresářů, scoped kontrola parentu,
fixace mapovaného outputu a ochrana staršího file saveru. Finální počty, měření
a skutečné výstupní logy uvádí [přijatá evidence](evidence/image-engine-phase-c4/README.md).

| Finální kontrola | Výsledek |
| --- | --- |
| Locked restore / Release solution | 0 warnings, 0 errors |
| C1–C3 regrese | 37/37 |
| Obrazová regrese B | 119/119 |
| Původní service regrese | 61/61 |
| Původní skutečné UI regrese | 47/47 |
| Nové C4 scénáře, framework-dependent | 21/21, včetně správného odmítnutí publikace po negativním lab probe |
| Nové C4 scénáře, win-x64 self-contained / PATH pouze System32 | 21/21, včetně pozitivní loopback publikace a zátěže |

Poslední framework-dependent probe naměřil **1 vítěze, 10 kolizí a 1 Access
Denied** ze 12 procesů. Proto neudělil no-replace schopnost; engine odmítl
remote zápis, nevytvořil příslušné cílové adresáře a zátěž se v tomto běhu
nespustila. To je negativní kvalifikační výsledek, nikoli úspěšná publikace.

Publikovaný běh naměřil **1 vítěze + 11 kolizí**, provedl nové výsledky všech
tří politik a ověřil Skip **1 complete + 11 skipped**, Number **12 complete**.
Zátěž: **2 000 samostatných vstupů i znovu dekódovaných výsledků**, všechny
source hashe zachované, peak active **2**, peak queued **3**, čas **58,403 s**.
Tato kombinace je skutečně ověřený **loopback**, nikoli vzdálený SMB server.
Rozdílné výsledky probe vyžadují další vyšetření v C4d; nelze je zamaskovat
překlasifikováním všech Access Denied na běžnou kolizi.

Konkrétní publikovaný source SHA-256 před/po:
`D1EAB57E11664E3014948E78AE56145708DB1658F96C58FEF9C9EBCF6A654BAC`.
Další hashe a přesné stavy nejisté publikace jsou v JSON. Testuje se malá
syntetická fixture, ne výkon dvou tisíc velkých fotografií nebo tvrdý RAM limit.

## Vlastní review a hranice

Review zahrnulo CreateNew ownership, source aliasy celé dávky, cached handles,
domény, mapování, rename/commit/cancel a ztrátu odpovědi. Opravy z review mají
konkrétní regrese (case-sensitive kořeny, mapped plan, nejistý výsledek s cancel,
zákaz neověřeného single-file save). Knihovna nemá novou vazbu na Core,
Contracts, WinForms ani modul. Adaptér TaskService nebylo třeba měnit.

Zůstávají stejné verze a nativní kodek, dvě default pracovní místa, bounded
fronta, limity a immutable settings. Shell, Core, Contracts, Rozcestník,
ImageConverter UI, artwork a Directory.Build.props zůstaly beze změny.
LGPL distribuční podmínka a nezávislý native rebuild jsou stále otevřené podle
[distribučního dokumentu](IMAGE_PROCESSING_DISTRIBUTION.md); jiný DLL hash z B
není nezávislý rebuild.

Další krok je doplnit chybějící C4d prostředí a důkazy, nikoli zahájit D.
