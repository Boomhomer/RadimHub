# XML Feed Explorer H3

Etapa vychází z H2.1 a řeší selhání sémantické indexace, praktickou práci
v mapovacím editoru a detailu feedu, obrázky, záruku a tři nálezy z review H2.
Rozhraní používá sdílené ovládací prvky RadimHubu, jantarový akcent a oba
motivy. Testovací ukázky v repozitáři jsou syntetické.

## Avacom a reprodukce selhání

Původní pokus skončil ve fázi mapování s kódem `MappedValueLimit`.
Uložená politika měla Semantic s potvrzenou r1 a vypnutý trigram.
Vazba dlouhého popisu měla limit 16 384 znaků. Přesah nastal u 13 hodnot
v ověřeném snapshotu se 1 332 produkty. Nejdelší hodnota měla 45 475 znaků.
Při selhání zůstala původní strukturální generace aktivní.

Editor nabízí **Limit hodnoty (UTF-16)** na záložce **Selektor a hodnoty**
v detailu vazby. U výchozího limitu a existujících revizí se zachovává
dosavadní chování. Limit lze pro novou revizi změnit až na stávající
maximum workeru 65 536 jednotek UTF-16. Například 😀 má dvě jednotky.
Naměřené maximum v editoru popisuje zdrojovou hodnotu před transformacemi.
Limit platí také po transformacích a pro spojenou hodnotu. Dál platí
limity celého záznamu, IPC, paměti a indexace.

Volba **Při překročení limitu** určuje, zda se indexace zastaví nebo zda se hodnota vynechá celá
a uvede v diagnostice aktualizace. Klíčová a povinná pole vždy zastaví indexaci. Nové běžné vazby
nabízejí vynechání jako výchozí. Dříve uložené vazby bez volby dál používají zastavení.

Na izolované kopii skutečného katalogu a ověřeného snapshotu byl původní
kód reprodukován reindexací r1. Po změně limitu pouze u dlouhého popisu
a potvrzení nové revize se ze stejné akvizice aktivovalo všech 1 332
sémantických záznamů. Vyhledání podle EAN vrátilo úplný mapovaný popis
z postiženého záznamu. Produkční katalog byl použit jen ke čtení.

## Schválené změny

| Požadavek | Výsledek |
| --- | --- |
| UX-022 | Předpona a přípona jsou vlastní textové transformace. Používají se v pořadí vazby na každou neprázdnou hodnotu. Zachovávají originál a mapovací původ. Přenosné profily dovolují běžný veřejný HTTP(S) prefix bez přihlašovacích údajů, dotazu nebo fragmentu. |
| UX-023 | Správce obrázků slučuje přesně shodné výsledné URL uvnitř produktu. Upřednostní schválenou hlavní fotografii a zachová role a odkazy na původ. Galerie se čísluje z použitých jedinečných URL. Obsahová deduplikace stahovacího enginu může přeskočit již přidělený suffix u rozdílných URL se stejným obsahem. |
| UX-024 | Volitelná číselná **Záruka** (`warranty`) v **Obchodních údajích** má stabilní identitu a cílovou jednotku měsíců. Roky lze explicitně převést po ověření jednotky. Prázdný nebo nestandardní údaj se nepřevádí na nulu. |
| UX-025 | Svisle posuvný editor drží spodní hlavní akce dostupné. Strom a cíle mají rovnocennou výšku. Otevřený panel náhledu má při 96 DPI alespoň 240 px, lze ho upravit příčkou a má vlastní scroll. |
| UX-026 | Hlavní akce přechází z **Ověřit mapování** na **Potvrdit revizi** až po získání platného důkazu. Ověření zobrazí náhled a diagnostiku. Změny vazeb důkaz zneplatní a ukončení probíhající práce je dostupné během operace. |
| UX-027 | Při otevření známé záznamové cesty se rozbalí její předci a záznam. Ostatní větve se načítají postupně podle potřeby. |
| UX-028 | Editor po potvrzení nabízí použití revize s indexací nebo bez ní. Zobrazuje potvrzenou, nastavenou a aktivní revizi. Opětovné sestavení využívá poslední ověřený snapshot a běží přes plánovač. |
| UX-029 | Detail a registrace sdílejí editační formulář. Detail ukládá změny přímo a zvlášť zobrazuje budoucí politiku i aktivní generaci. Přístup ke zdrojům, DPAPI, retence a kontrola revize konfigurace využívají dosavadní backend. |
| UX-030 | Detail pokusu uvádí český popis, bezpečný původní kód, fázi, identifikátory pokusu a souvisejících objektů a případný typ výjimky. Kopie neobsahuje zdrojovou adresu, obsah XML, zprávu výjimky ani přístupové údaje. |

Mapování obrázků může použít relativní názvy ze zdroje a transformaci s
doloženým veřejným prefixem. Základní URL obrázků Avacomu nebyla doložena.

## Parametry a kompatibilita

- **H2-R01.** Strategie Bez konfliktu vyžaduje důkaz i u jediného
  kandidáta. Kolekce s neověřenou jednotkou zůstane dostupná pro výslovný
  ruční výběr s jeho diagnostikou.
- **H2-R02.** Rozdílný typ, deklarovaná jednotka a normalizační cíl mají
  vlastní diagnostiku. Rozdílné cíle se neposuzují jako shodné.
- **H2-R03.** Worker a náhled hlásí samostatný souhrn diagnostiky
  vnořených parametrů. Detail každého parametru zůstává dostupný a
  upozornění volitelných parametrů neblokují celou indexaci.

Migrace katalogu z v11 na v12 doplní záruku do existujícího sémantického
schématu. Existující klíč, identita nebo archivovaná definice má přednost.
Historické profily a uložené generace se nepřepisují. Starší aplikace,
která umí katalog nejvýše v11, katalog v12 neotevře. Nové diagnostické
údaje jsou volitelné položky stávajícího záznamu pokusu.

## Měření a testy

Klientské plochy stromu a tabulky mají v běžném okně 1366 × 768
výšku 300 a 304 px, otevřený panel náhledu 240 px. Při zmenšení
na 1180 × 720 a posunutí příček test naměřil 229 a 233 px,
náhled 269 px. V maximalizovaném tmavém okně s tímto nastavením
je to 330 a 334 px, náhled 306 px. Při ověření se editor posune
k plnohodnotnému náhledu bez změny poměru příček.

Automatizované běhy používají živý publikovaný Shell a izolovaný worker.
Rozhraní bylo vizuálně zkontrolováno ze snímků při 96 DPI. Posouvání
a příčky ověřují testované ovládací prvky WinForms. Vyšší fyzické DPI
a samostatné ruční tažení myší nebyly součástí ověření.

Cílené sady H3, H2 a regrese mapování, jednotek, obohacení a exportů
prošly. Syntetický scénář v publikovaném rozhraní ověřil mapování,
aktivaci generace, vyhledání podle EAN, obrázky, bezpečnou diagnostiku
a opětovné načtení uložené konfigurace po restartu. Doplňkové scénáře
ověřily správce obrázků, schvalování zdrojů a samostatný prohlížeč.

Obecná sada Shellu skončila s 60 úspěšnými testy a jedním selháním
porovnání pixelů ilustrace Image Converteru. Obecná sada UI skončila
se 47 úspěšnými testy a jedním selháním kontroly kontrastu textu a CTA
na kartě Rozcestníku ve světlém motivu při najetí. Oba stejné výsledky
se reprodukovaly s původním sestavením H2.1 (`117ee88`).

## Stav předání

Cílové sestavení obsahuje XML Feed Explorer 0.4.0. RadimHub.XmlProcessing,
RadimHub.XmlFeeds a RadimHub.XmlWorker mají verzi 0.3.0 kvůli novému
mapování, diagnostice a migraci. Shell používá svou verzi 0.3.0.
Sestavení Release pro Windows x64 je v `artifacts/current`. Všech 223
souborů včetně izolovaného workeru má shodný SHA-256 s kandidátem
otestovaným z revize `f08793b`.
Na jiném počítači je nutné sestavení znovu publikovat.

[Snímky rozhraní](evidence/xml-feed-explorer-phase-h3/README.md)
