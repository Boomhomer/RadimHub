# IC-B – Prism Stabilization & Configurable Pipeline

**Stav: uzavřeno 8. 12. 2026** po nezávislém review (opravy B5 – P2-01 a P3-01 – přijaty). Bez merge do `main`
a bez vydání verzí; viz kapitola 7.

Etapa modernizace Prismu (Image Converter) navazující na dokončený audit IC-A ([PRISM_AUDIT.md](PRISM_AUDIT.md)).
Pracovní větev `feature/prism-modernization`. Výchozí stav: `main` po RH-066 (Shell 0.6.0, Prism 0.6.0,
ImageProcessing 0.1.1, Profiles 1.0.0, Backup 1.1.0).

## 1. Schválené zadání (7. 12. 2026)

Etapa IC-B zahrnuje:

- **B1 – Stabilizace současného Prismu:** F-01 kolize výstupů uvnitř dávky, F-02 globální publikační brána,
  F-03 bezpečný programový přepis, F-04 nepřetržité překreslování, F-05 výkon importu, F-06 interní úlohy a historie.
  B1 nesmí vyžadovat migraci formátu konverzních profilů.
- **B2 – Orchestrace nezávislá na UI:** jedno společné konverzní rozhraní pro ruční konverzi, budoucí automatizaci
  a integraci mezi moduly; interaktivní dotazy oddělené od enginu; ověření dávky spuštěné bez obrazovky Prismu.
  Nezavádět sledované složky, tray ani trvalou historii.
- **B3 – Konfigurovatelná pipeline a profily v2:** pevná přípravná část (validace, dekódování, orientace, sRGB),
  řaditelná editační část (pořadí, Drag & Drop, zapnutí/vypnutí, přidání/odebrání, opakování, parametry instance,
  validace posloupnosti, uložení do profilu), pevná závěrečná část (metadata, kódování, validace výstupu, publikace).
  Jen operace, které Prism už má. Jednosměrná migrace profilů v1 → v2 s ochrannou kopií, atomickým zápisem,
  ověřením, importem v1, obnovou starších záloh a dokumentací návratu ke staršímu sestavení.

Současně aktualizovat roadmapu a rozhodnutí v auditu. Neimplementovat IC-C až IC-F, RH-041, ADX, InfoCenter,
System Tray, Scribe, další moduly ani neschválené kandidáty K-01, K-02, K-08 až K-10.

### 1.1 Schválená rozhodnutí Q1–Q10

| # | Rozhodnutí |
| --- | --- |
| Q1 | Interaktivní konverze: výchozí Dotázat se; přeskočení, přečíslování a přepsání; detekce kolizí uvnitř dávky před zpracováním; hromadné rozhodnutí; ochrana originálů vždy. Budoucí automatická konverze: výchozí Přečíslovat, volitelně Přeskočit, přepis jen při explicitním povolení, žádné dialogy. Rozlišit interaktivní dotaz od explicitně autorizovaného neinteraktivního přepisu; převod profilu nesmí autorizovat neinteraktivní přepis. |
| Q2 | Dokončit Prism (IC-B až IC-F) před ADX a System Tray; potom Scribe. ADX, Tray a další kapitoly zůstávají v roadmapě. IC-C ani IC-E nejsou blokovány ADX-01. Zachovat designový standard a společné komponenty. |
| Q3 | Pevná technická kostra s volně řaditelnými editačními operacemi (viz B3). |
| Q4 | Jednosměrná migrace profilů na v2 (viz B3 a kapitola 5). Starší verze Prismu nemusí nové profily přečíst. |
| Q5 | IC-C: filtry převzorkování ve společném ImageProcessing, volba v Prismu pro každou operaci změny rozměrů, výchozí Lanczos zachován, Synapse funkčně beze změny. |
| Q6 | IC-D: interní knihovna grafických podkladů Prismu (spravované kopie, stabilní ID, náhledy, kategorie, sdílení profily, kontrola referencí, zálohy, export profilu s podklady, bez závislosti na původní cestě a bez duplicit; bezpečnostní kontroly enginu). |
| Q7 | F-05 v IC-B podle měření; F-09/K-09 v backlogu; bezpečnostní kontroly neoslabovat. |
| Q8 | IC-D, nižší priorita: cílová velikost souboru (RH-024) s minimální kvalitou, volitelným zmenšením (výchozí vypnuto), volbou nejlepší výsledek s varováním / nepublikovat, omezeným počtem pokusů a uložením do profilu. |
| Q9 | Odstranit regenerovatelné snímky `artifacts/ica-audit/` po ověření; jiné artefakty ani `artifacts/current` nedotýkat. |
| Q10 | Do IC-E: K-03 import z URL (ImageDownloading), K-04 vestavěné předvolby (ImageConversionPresets), K-05 zachování seznamu a výsledků (RH-039), K-06 vyhledávání a filtrování, K-07 otevření originálu a umístění. V backlogu bez implementace: K-01, K-02, K-08, K-09, K-10. |

### 1.1a Zadání IC-B5 – nálezy nezávislého review (8. 12. 2026)

Review výchozího commitu `3447a7a`:

- **P2-01 – rezervace výstupů souběžných operací:** prověřit výjimky pro autorizovaný `Overwrite` v `OutputPlanning`,
  `ImageBatchEngine` a `BatchPublication`; autorizovaný přepis nesmí obejít aktivní rezervaci jiné probíhající operace.
  Ověřit deterministickým regresním testem souběžných dávek a při potvrzení opravit. Zachovat deterministické plánování,
  ochranu originálů, atomickou publikaci, explicitní autorizaci přepisu, neinteraktivní zpracování, kompatibilitu
  konzumentů ImageProcessing a rozhodování mimo globální publikační bránu.
- **P3-01 – kontrola po migraci:** prověřit selhání před ochrannou kopií, před atomickým zápisem, po úspěšném atomickém
  zápisu, při zpětném ověření a při souběžné změně; ověřit bezpečnost kopie a zotavení. Neobnovovat automaticky původní
  data způsobem, který by mohl přepsat mezitím provedené cizí změny.
- **Roadmapa:** pořadí dalších kapitol 1. Prism (IC-B až IC-F), 2. ADX, 3. System Tray Integration, 4. Scribe; ostatní
  schválené požadavky zachovat.
- **Úklid:** odstranit `tests/RadimHub.Tests/artifacts/` a `tests/RadimHub.ImageDownloading.Tests/--checks-only/`;
  `artifacts/icb/` zachovat do uzavření IC-B.
- Rozsah testů podle AGENTS.md, aktualizovat tento dokument; při změně zdrojů aktualizovat `artifacts/current`.
  Commit a push na `feature/prism-modernization` schváleny. Bez merge do `main`, bez změny verzí, bez zahájení IC-C.

### 1.2 Organizace

Schváleno: aktualizace roadmapy a rozhodnutí, implementace B1 až B3, průběžné commity a push na
`feature/prism-modernization`, úklid `artifacts/ica-audit` podle Q9. Každý blok cíleně ověřit před commitem a stav
předání aktualizovat ve stejném commitu. Při zásadním architektonickém konfliktu, riziku pro data nebo potřebě rozšířit
rozsah se zastavit. Žádný merge do `main`, žádný force push. Po dokončení IC-B aktualizovat Release Windows x64 v
`artifacts/current` a ověřit shodu se zdrojovým stavem. IC-B je dílčí etapa, ne automatické vydání.

## 2. Architektonická rozhodnutí

### 2.1 Kolizní model enginu (F-01, F-02, F-03)

- `BatchCollisionPolicy` dostává na konec novou hodnotu **`Ask`** – interaktivní dotaz. `Overwrite` nově znamená
  výhradně **explicitně autorizovaný neinteraktivní přepis**. `Ask` bez řešitele konfliktů engine odmítne
  (`InvalidOptions`), takže chybějící callback nikdy nevede k přepisu.
- Prism v1 ukládá „Dotázat se na přepis“ jako `Overwrite`. Ruční dávka Prismu ho při spuštění mapuje na `Ask`;
  uložený formát v1 se v B1 nemění. Profil tak nikdy neautorizuje neinteraktivní přepis.
- Volby podle druhu kolize: existující soubor – přepsat / přeskočit / přečíslovat; shoda názvu v dávce, cíl rovný
  vstupu nebo chráněnému originálu, adresář či odkaz, rezervace jiné operace – jen přečíslovat / přeskočit.
  Originál se nikdy nepřepisuje; přeskočený originál nese kód `SourceDestinationConflict`.
- Schválený přepis je vázán na fyzickou identitu souboru zobrazeného v dotazu. Změní-li se soubor před koncem plánování
  nebo před publikací, položka se přeskočí („Cílový soubor se po zobrazení dotazu změnil“).
- Neinteraktivní pravidla politik: `Number` čísluje vše; `Skip` přeskakuje (cíl = originál → chyba
  `SourceDestinationConflict`); `Overwrite` přepisuje existující soubory, shody uvnitř dávky a jména rezervovaná jinou
  běžící operací čísluje, adresáře a odkazy přeskakuje a originály odmítá.
- **Plánování výstupů** proběhne po sestavení zdrojů a před zpracováním, deterministicky podle pořadí dávky:
  kolize mezi vstupy dávky, kolize s existujícím souborem, kolize s originálem (cesta nebo fyzická identita zdroje či
  chráněného originálu) a kolize s rezervací jiné běžící operace. Každá položka dostane plánovaný cíl a rozhodnutí.
- **Rezervace:** plánované cíle si dávka rezervuje v procesní evidenci; jiná souběžná dávka je vidí jako obsazené.
  Rezervace se uvolní po skončení dávky. Rezervace nenahrazuje kontrolu na disku: publikace dál používá rename bez
  nahrazení a TxF s kontrolou identity. Rezervaci jiné běžící operace nepřevezme ani autorizovaný přepis (IC-B5 P2-01):
  při plánování má rezervace přednost před existujícím souborem (s výjimkou originálu, který se vždy odmítne), nabízí se
  jen přečíslování nebo přeskočení a publikace rezervované jméno nikdy nenahradí. Po skončení cizí operace je jméno
  běžným existujícím souborem a autorizovaný přepis ho nahradit smí.
- **Kolize uvnitř dávky** nikdy nevedou k přepsání výsledku jiného vstupu. Přečíslování přiřadí čísla podle pořadí dávky;
  „jediný společný výstup“ (ponechat první) označí další vstupy jako přeskočené s odkazem na vítěznou položku.
- **Rozhodnutí uživatele mimo bránu:** dotazy se pokládají hromadně před zpracováním (s volbou pro všechny shody);
  kolize vzniklá až během zpracování se řeší po uvolnění publikační brány a cíl se po rozhodnutí znovu ověří
  (identita souboru). Brána chrání jen ověření a atomickou publikaci.
- Kompatibilní přetížení s `confirmOverwrite` zůstává (adaptér na řešitele); vnitřní API pro ImageDownloading se
  chová stejně jako dosud. Synapse a CSV export používají beze změny dřívější `PublishAsync`.
- Prism: jeden dialog `ResolveOutputConflicts` se seznamem všech kolizí (rozhodnutí, cíl, důvod, položka), detailem
  vybrané kolize a tlačítky Přepsat / Číslovat / Přeskočit pro vybrané položky (na začátku je vybráno vše, Ctrl+A).
  Bezpečné předvolby: existující soubor přeskočit, ostatní přečíslovat. Zavření dialogu zruší dávku dříve, než se
  cokoli převede. Pozdní kolize (soubor vznikl během konverze) se ptá zvlášť a nabízí „stejně rozhodnout o dalších“.

### 2.2 Interní úlohy a překreslování (F-04, F-06)

- Časovač pracovní plochy běží jen při aktivní práci (import, náhled, dávka, export, otevírání) nebo čekající změně
  výběru; v nečinnosti, ve skryté záložce a v minimalizovaném okně stojí a po návratu se stav obnoví. Běžící dávka se
  skrytím nepozastavuje.
- Za práci se počítá i dávka spuštěná mimo obrazovku (přímo přes `ImageBatchTaskService`, později automatizací).
  Služba při spuštění a dokončení dávky vyvolá interní událost `ActivityChanged`; pracovní plocha na ni přes
  `BeginInvoke` aktualizuje zámky ovládacích prvků a případně spustí časovač. Bez toho by plocha cizí dávku nezaznamenala
  (zachyceno regresním testem D1 při ověřování B1).
- Automatické náhledy neběží přes centrální TaskService, ale přes interní sledovanou práci pracovní plochy
  (`WorkspaceJobs.StartInternal`) se stejným rušením, čekáním při ukončení a vlastnictvím výsledků. Import, export CSV,
  otevření složky a konverzní dávky zůstávají v TaskService. Žádný paralelní obecný TaskService nevzniká.

### 2.2a Výkon importu (F-05)

Prism při každém importu znovu skenuje celý seznam (existující položky + nové vstupy), aby deduplikace zůstala fyzická.
Měření ukázalo, že většinu času nezabírá inspekce, ale plánování zdrojů: každé připnutí adresáře znovu otevíralo cestu
a dvakrát volalo `Describe` (i nad již připnutým handlem) a u jednotlivého souboru se tatáž rodičovská složka připínala
dvakrát po sobě. Úpravy bez oslabení kontrol:

- `DirectoryPins` si pamatuje identitu připnutého handle (identita otevřeného handle se nemění); opakované připnutí
  dál otevírá a plně popisuje cestu a porovnává ji s touto identitou.
- U samostatného souboru se rodičovská složka připnutá v téže iteraci jako kořen znovu nepřipíná.
- `ImageSourceCatalog.ScanAsync(..., known)` převezme inspekci položky, jejíž otevřený stream má stejnou fyzickou
  identitu, délku a čas posledního zápisu (razítko vzniká jen v knihovně; cizí nebo chybné položky se inspektují znovu).
  Zdroje se dál otevírají, identifikují, deduplikují a kvalifikují; dávka před konverzí vše ověřuje znovu.

Výsledky měření jsou v kapitole 6.

### 2.3 Orchestrace (B2)

`PrismConversionService` v sestavení Prismu je jedno společné rozhraní pro ruční konverzi, budoucí automatizaci
(RH-041 sledované složky, RH-071 tray) i integraci jiných modulů (InfoCenter, RH-039 jako konzument výsledků):

- `PrismConversionRequest` – vstupy, `ImageBatchSettings` (např. ze `SettingsFromProfile(id)`), režim
  `Interactive` / `Unattended`, `AuthorizeOverwrite`, další chráněné originály, mapa kořenů a popisek. Žádný stav UI.
- `EffectivePolicy` – interaktivně: uložené „dotázat se“ (`Overwrite` v profilu) → `Ask`; neinteraktivně: `Skip`
  zůstává, `Overwrite` jen s `AuthorizeOverwrite`, jinak vždy `Number`. Profil sám nikdy neautorizuje neinteraktivní
  přepis.
- `Start(request, resolver)` – spouští dávku jako jednu operaci TaskService přes `ImageBatchTaskService`;
  `PrismConversionSession` nese ID, přesný požadavek enginu, průběh, rušení a výsledek. Interaktivní konverze bez
  řešitele je odmítnuta.
- `RetryRequest(session, result, paths)` – opakování vybraných chyb se stejným nastavením a režimem; všechny vstupy
  původní dávky zůstávají chráněné, mapa kořenů se přebírá. Neurčitá publikace se neopakuje.
- Modul vystavuje službu jako `ImageConverterModule.Conversions`; přežije zavření záložky stejně jako dávky. Pracovní
  plocha Prismu spouští ruční dávku přes tuto službu a dodává jen řešitele kolizí (dialog). Engine nemá závislost na UI.
  Dávku spuštěnou službou bez obrazovky otevřená plocha zaznamená (zamkne úpravy) přes `ActivityChanged`.
- Neobsahuje sledované složky, tray ani trvalou historii; výsledky drží `ImageBatchResult` dané relace.

### 2.4 Pipeline (B3)

- Model operací patří do sdíleného `RadimHub.ImageProcessing` (`ImageEditPipeline`), ne do Prismu: engine zná jen
  typované operace a jejich pořadí, Prism ukládá jejich popis v profilu. Synapse (ImageDownloading) pipeline nepoužívá
  a jeho volání enginu se nemění.
- Výchozí pořadí (ořez → změna rozměrů) se do enginu nepředává jako pipeline, ale jako dosavadní pevné volby
  `ImageConversionOptions`. Tím zůstává bitově shodný výsledek pro všechny profily převedené z v1 bez úprav.
- Podrobnosti v kapitolách 4 a 5.

## 3. Implementační plán a bloky

| Blok | Obsah | Stav |
| --- | --- | --- |
| B0 | Dokument etapy, roadmapa, rozhodnutí v auditu, úklid Q9 | Dokončeno |
| B1 | F-01 až F-06 včetně měření F-05 | Dokončeno |
| B2 | Orchestrace nezávislá na UI, programové spuštění | Dokončeno |
| B3 | Model operací ve sdíleném enginu, editor, profily v2, migrace, zálohy | Dokončeno |
| B4 | Závěrečné ověření, dokumentace, sestavení `artifacts/current` | Dokončeno |
| B5 | Nálezy review P2-01 a P3-01, pořadí kapitol v roadmapě, úklid | Dokončeno, přijato v review |
| Uzavření | Dokumentace uzavření, úklid `artifacts/icb/` (kap. 7) | Dokončeno 8. 12. 2026 |

## 4. Konfigurovatelná pipeline

### 4.1 Struktura

| Část | Obsah | Uživatel mění |
| --- | --- | --- |
| Pevná příprava | Validace a dekódování vstupu, kontrola limitů, otočení podle EXIF, převod do sRGB | Ne |
| Řaditelné úpravy | Ořez bílých okrajů, změna rozměrů – v libovolném pořadí, opakovaně, každá instance s vlastními parametry a zapnutím | Ano |
| Pevný závěr | Metadata, kódování do výstupního formátu, validace výstupu, bezpečná publikace | Ne |

Podle zadání obsahuje řaditelná část jen operace, které Prism už měl. Další operace (filtry převzorkování,
podklady, cílová velikost) patří do IC-C a IC-D.

### 4.2 Engine (`RadimHub.ImageProcessing`)

- `ImageEditPipeline` – neměnný seznam `ImageEditOperation` (`WhiteBorderTrimOperation`, `ResizeOperation`), každá se
  stabilním `Id` a příznakem `Enabled`. Nejvýše `MaxOperations` = 16 kroků.
- `Problems(limits)` vrací srozumitelné chyby posloupnosti (prázdné ID, duplicitní ID, neplatné parametry kroku,
  překročení limitů rozměrů, příliš mnoho kroků) s číslem kroku; `Validation.Pipeline` je volá před konverzí.
  Pokud je zadána pipeline, pevné volby změny rozměrů a ořezu musí být vypnuté (jinak `InvalidOptions`), aby se
  úprava nemohla provést dvakrát.
- Rozměry se kontrolují po každém kroku proti `ImageProcessingLimits`; vypnutý krok se přeskočí. `PredictSize`
  počítá předpověď rozměrů přes celou posloupnost (náhled a souhrn v Prismu).
- `ImageBatchSettings.Pipeline` (nové volitelné init-only pole, výchozí `null`) přenáší pipeline dávkou; `BatchPlan`
  ji validuje, `ImageBatchEngine` ji předá konverzi každé stránky. Bez pipeline se cesta enginu nemění.
- CSV export dávky má na konci nový 35. sloupec **„Úpravy“** s popisem kroků (např. `1. Resize Pad 400×400, barva
  #FFFFFFFF; 2. Bílý ořez (práh 240, padding 0)`); u pipeline zůstávají sloupce pevného ořezu a změny rozměrů prázdné.
  Starší dokumenty (D2D, E1A) uvádějí 34 sloupců – platí pro stav před IC-B.

### 4.3 Profil Prismu v2

- `ConverterProfile` = `Conversion` (bez pevných voleb ořezu a rozměrů) + `Operations` (seznam `ConverterOperation`:
  `Id`, `Type` = `whiteBorderTrim` | `resize`, `Enabled`, parametry) + `Output`.
- `ToSettings()`: je-li posloupnost přesně výchozí (jeden ořez s ID `DefaultTrimId`, pak jedna změna rozměrů s ID
  `DefaultResizeId`), předá se jako dosavadní pevné volby a `Pipeline = null`. Jiná posloupnost se předá jako
  `ImageBatchSettings.Pipeline`.
- Validace odmítne neznámý typ, chybějící nebo nadbytečné parametry, duplicitní ID, více než 16 kroků a neplatné
  hodnoty; chyba nese text „Profil Prismu …“ a profil se nepoužije.

### 4.4 Editor

Záložka nastavení „Úpravy obrazu“ (dříve „Rozměry a ořez“):

- Nahoře pevná fáze „Pevná příprava“, dole „Pevný závěr“ – čárkovaný rámeček a tlumený text, nejsou fokusovatelné.
- Seznam „Pořadí úprav“ – číslované kroky, vypnutý krok tlumeně s příznakem „vypnuto“. Přetažení myší (čára
  ukazuje místo vložení), Alt/Ctrl+↑/↓ přesune vybraný krok, Delete odebere, mezerník zapne / vypne.
- Tlačítka Nahoru, Dolů, Odebrat, + Rozměry, + Ořez (opakování operací), Výchozí pořadí.
- Pod seznamem parametry vybraného kroku (stávající ovládací prvky změny rozměrů a ořezu). Chyby posloupnosti se
  zobrazí pod tlačítky a znemožní uložení; při 16 krocích jsou tlačítka přidání zakázaná.
- Zrušení dialogu vrací i pořadí kroků. Souhrn profilu u výchozího pořadí ukazuje „Rozměry: …“, jinak „Úpravy: a → b“.

## 5. Migrace profilů a kompatibilita

### 5.1 Co se převádí

| Data | v1 → v2 | Kdy |
| --- | --- | --- |
| Knihovna profilů Prismu (`profiles\component-…\kind-….json`, payload profilu 1 → 2) | Pevné volby ořezu a rozměrů → dva kroky ve výchozím pořadí s pevnými ID | První zápis knihovny nebo start Prismu |
| `workspace.json` Prismu (formatVersion 1 → 2, včetně rozpracovaného konceptu) | Stejně | Start Prismu (načtení nastavení) |
| Záloha (adaptér Prismu, payload 1 → 2) | Při obnově staré zálohy | Obnova |
| Přenos profilu (export / import, payload 1 → 2) | Při importu | Import |

Převod je striktní: v1 profil musí mít přesně očekávaná pole, jinak se odmítne a nic se nezapíše.
Výsledek převodu je s v1 funkčně a bitově shodný (ověřeno 192 kombinacemi voleb, viz 6.3b).

### 5.2 Postup a odolnost

- Převod `workspace.json` probíhá pod zámkem zapisovatele (stejný jako běžné zápisy a obnova záloh) přes existující
  `DocumentFile.WriteMigration`: nejdřív ověřená přesná kopie originálu `migration\<soubor>.<guid>.pre-migration`
  vedle převáděného souboru, pak atomický zápis podmíněný revizí, kterou převod četl, a nakonec zpětné přečtení
  a porovnání s očekávaným obsahem.
- Knihovna profilů: `ProfileStore` načte starší payload, převede ho v paměti (`UpgradePending`) a při prvním zápisu
  nebo při `CompleteUpgrade()` (volá Prism při startu) zapíše stejným postupem včetně kopie a kontroly.
- Souběh: změní-li soubor jiný zapisovatel mezi čtením a zápisem, převod se nezapíše a načte se znovu
  (`DocumentChangedException`) – nic se nepřepíše.
- Přerušení: do atomického přejmenování zůstává platný originál; po něm platí nová verze. Kopie vzniká před zápisem.
  Neúplný převod se při dalším startu zopakuje.
- Fáze selhání (zpřesněno v IC-B5 P3-01, ověřeno testy `--prism-pipeline`):

| Fáze | Stav na disku | `workspace.json` (Prism) | Knihovna profilů (`ProfileStore`) |
| --- | --- | --- | --- |
| Před ochrannou kopií (nelokální umístění, složku `migration\` nelze vytvořit, kopii nelze zapsat nebo ověřit) | Originál beze změny; případná neověřená kopie se nepoužije | Zápis v relaci blokován („… původní soubor zůstal beze změny“), převod se zopakuje při dalším startu | Výjimka; knihovna se dál čte převedená v paměti, převod se zopakuje při dalším zápisu nebo startu; Prism zobrazí upozornění a nastavení neblokuje |
| Před atomickým zápisem (kopie ověřena, nahrazení selže) | Originál beze změny, ověřená kopie v `migration\` | Totéž | Totéž |
| Souběžná změna před zápisem (jiná revize, než převod četl) | Cizí dokument beze změny, kopie nevzniká | Dokument se načte znovu (bez přepsání) | `DocumentChangedException`, knihovnu je nutné znovu načíst; převod proběhne až nad novým obsahem |
| Výjimka po provedeném atomickém zápisu (zápis proběhl, volání selhalo) | Nová verze, ověřená kopie | Zápis v relaci blokován se zprávou, že nastavení bylo převedeno a nic se neobnovuje | `ProfileUpgradeVerificationException`, knihovnu je nutné znovu načíst |
| Zpětné ověření po zápisu selže (soubor nejde přečíst, obsah neodpovídá) | Nová verze, ověřená kopie | Zápis v relaci blokován („bylo převedeno, ale kontrolu … se nepodařilo dokončit; kopie … ; nic se automaticky neobnovuje“); další start nový soubor načte bez dalšího převodu, poškozený soubor zablokuje běžná kontrola poškození | `ProfileUpgradeVerificationException` s cestou ke kopii; knihovna se musí znovu načíst (`Reload`), poté platí v2 |
| Souběžná změna po zápisu (revize se liší od zapsané) | Cizí dokument, kopie originálu | Dokument se načte znovu a ponechá (žádné přepsání převodem ani originálem) | `DocumentChangedException`, knihovnu je nutné znovu načíst; je-li cizí obsah starší verze, převede se znovu s novou kopií |

  Původní data se nikdy neobnovují automaticky, protože by to mohlo přepsat změnu jiného zapisovatele mezi zápisem
  a kontrolou. Ochranná kopie vzniká pod zámkem zapisovatele, s unikátním jménem, bez přepsání existujícího souboru
  a s ověřeným otiskem; nic ji automaticky nemaže. Ruční návrat popisuje 5.4.
- Nastavení Synapse se nemigruje a jeho chování se nemění.

### 5.3 Zálohy

- Formát zálohy (`BackupFormat`) se nemění. Adaptér Prismu deklaruje payload 2 a nejnižší podporovaný 1
  (`MinimumPayloadVersion`); `BackupFormat` označí položku starší podporované verze jako obnovitelnou a adaptér ji
  při obnově převede. Zálohy pořízené před IC-B se tak dají obnovit.
- Chybný starší payload se při ověření zálohy hlásí jako poškozená položka (`InvalidDataException`), nikoli pádem.

### 5.4 Návrat ke staršímu sestavení

Bezeztrátový návrat se neslibuje. Starší sestavení Prismu soubory v2 nepřečte: `workspace.json` v2 vyhodnotí jako
„novější verzi“ a zápis zablokuje, knihovnu profilů s payloadem 2 odmítne a zálohu s payloadem Prismu 2 neobnoví.
Postup při nutném návratu:

1. Ukončit RadimHub.
2. Z `migration\` obnovit soubory `*.pre-migration` na původní místo (`workspace.json` Prismu a knihovnu
   profilů), tj. bez přípony `.<guid>.pre-migration`.
3. Spustit starší sestavení.

Změny provedené po převodu (nové profily, jiné pořadí úprav) se tím ztratí; pořadí úprav odlišné od výchozího starší
verze vyjádřit neumí.

## 6. Stav předání

**Aktualizováno: uzavření IC-B (8. 12. 2026).** Shrnutí uzavření, známá omezení a neověřené scénáře jsou v kapitole 7.

### 6.1 Dokončeno

- B0: dokument etapy, roadmapa, rozhodnutí Q1–Q10 v auditu, úklid `artifacts/ica-audit/` (Q9).
- B1 F-01: reprodukováno na původním kódu (HEAD 4220b6c, 20 kol; Overwrite hlásil dva dokončené výstupy s jedním
  souborem, Number/Skip závisely na pořadí pracovníků) – [důkaz](evidence/prism-ic-b/f01-repro.log). Nové
  deterministické plánování (`OutputPlanning.cs`) ve dvou průchodech, procesní rezervace názvů, ochrana originálů podle
  cesty i fyzické identity, vazba schváleného přepisu na identitu souboru. Po opravě 20/20 shodných výsledků.
- B1 F-02: dotaz na kolizi se nikdy nepokládá pod publikační bránou; po rozhodnutí se cíl znovu ověří. Prověřeni
  konzumenti `BatchPublication`: ImageDownloading (Synapse) a CSV export používají beze změny původní `PublishAsync`
  s adaptérem; chování se nemění.
- B1 F-03: `Ask` vs. autorizovaný `Overwrite`; `Ask` bez řešitele → `InvalidOptions` dříve, než se cokoli zapíše
  (engine i `ImageBatchTaskService`). Ruční dávka Prismu mapuje uložené „dotázat se“ na `Ask`. Neinteraktivní režim
  s výchozím přečíslováním dokončí B2.
- B1 Q1 UI: hromadný dialog kolizí `ResolveOutputConflicts` (vizuálně zkontrolován v Light i Dark, viz 6.3).
- B1 F-04: časovač pracovní plochy jen při práci; zastaví se v nečinnosti, ve skryté záložce a při minimalizaci
  (okamžitě), po návratu se obnoví; dávka mezitím doběhne. Dávky spuštěné mimo obrazovku plocha zaznamená přes
  událost služby (oprava regrese zachycené testem D1, viz 2.2 a 6.3).
- B1 F-05: měření a optimalizace (kap. 2.2a), výsledky v 6.4.
- B1 F-06: náhledy mimo historii TaskService jako interní sledovaná práce pracovní plochy.
- B2: `PrismConversionService` (kap. 2.3) – programové spuštění konverze z profilu bez obrazovky Prismu,
  neinteraktivní režim s přečíslováním / přeskočením a přepisem jen po explicitní autorizaci, interaktivní režim
  s řešitelem, opakování chyb. Ruční dávka Prismu běží přes tuto službu.
- B3: řaditelná pipeline ve sdíleném enginu (kap. 4.2), profil Prismu v2 (4.3), editor „Úpravy obrazu“ (4.4,
  vizuálně zkontrolován v Light i Dark), jednosměrná migrace `workspace.json` a knihovny profilů s ochrannou kopií,
  zálohy a přenos profilů s obnovou / importem v1 (kap. 5). Synapse beze změny.
- B4: dokumentace mimo dokument etapy (ROADMAP – IC-B a RH-004 implementováno, čeká na review; uživatelská příručka
  Prismu; architektura ImageProcessing; doplnění IC-B v SETTINGS_PROFILES_BACKUP), regrese konzumentů sdílených
  komponent (6.3c), vyhodnocení verzí (6.6), sestavení `artifacts/current` (6.7).
- B5: nálezy review – P2-01 (autorizovaný přepis nepřevezme rezervaci jiné operace) potvrzen reprodukcí a opraven,
  P3-01 (chování po atomickém zápisu migrace) zpřesněno v kódu i dokumentaci (5.2); pořadí kapitol v roadmapě
  Prism → ADX → System Tray → Scribe; úklid dvou schválených složek s výstupy testů (6.3d).

### 6.2 Rozpracováno a zbývá

- Rozpracováno: nic. IC-B je uzavřena. Merge do `main` ani vydání verzí nejsou schválené; IC-C se nezahajuje.
- Úklid `artifacts/icb/` po uzavření: viz 7.3.
- Formát profilů ani `workspace.json` se v B1 a B2 nemění; v B3 jednosměrně na v2 (kap. 5).

### 6.3 Testy B1 (nově naměřené 7. 12. 2026)

- `RadimHub.ImageBatch.Tests --icb` (nová sada F-01/F-02/F-03/F-05): **11/11 PASS**.
- `RadimHub.ImageBatch.Tests` výchozí sada: 36/39 (3 známá nesouvisející selhání, viz 6.5); `--c4` 21/21; `--d2d` 8/8;
  `--d2` 18/18; `--csv-safety` 12/12; `--e1` 1/1.
- `RadimHub.ImageProcessing.Tests`: 175/175. `RadimHub.ImageDownloading.Tests --checks-only` (Synapse, konzument
  `BatchPublication` a `DirectoryPins`): 6/6 sad PASS.
- `RadimHub.Tests --image-batch-ui` (včetně nových testů dialogu, duplicitních výstupů a F-04) se snímky: 26/26;
  `--image-batch-retry` 5/5. Snímky `conflicts-*.png`, `overwrite-*.png` (Light/Dark) – vizuální kontrola: čitelný
  text, všechny sloupce viditelné bez vodorovného posuvníku, zakázaná volba Přepsat u kolizí, kde přepis nelze
  nabídnout, primární akce zvýrazněna akcentem.
- `RadimHub.Tests --image-workspace`: první běh 27/28 – test D1 (dávka spuštěná přímo přes službu musí zamknout
  plochu) odhalil regresi F-04: plocha cizí dávku nezaznamenala, protože časovač neběžel. Opraveno událostí
  `ActivityChanged` (kap. 2.2). Po opravě nově: `--image-workspace` 28/28, `--image-batch-ui` 25/25 (bez snímků),
  `ImageBatch --icb` 11/11, ImageDownloading `--checks-only` 6/6.

### 6.3a Testy B2 (nově naměřené 7. 12. 2026)

- `RadimHub.Tests --prism-conversion` (nová sada: neinteraktivní konverze z profilu bez obrazovky a bez otevřeného
  okna, přečíslování / přeskočení, přepis jen s autorizací a nikdy originálu, interaktivní režim s řešitelem,
  opakování chyb): **4/4 PASS** (první běh 3/4 – test porovnával cestu se znakem „/“ s cestou z enginu; opraveno
  normalizací cesty v testu).
- Regrese ruční dávky, která nově běží přes službu: `--image-batch-ui` 25/25, `--image-workspace` 28/28,
  `--image-batch-retry` 5/5. První běh `--image-batch-retry` 4/5: test „D2d UI same-name roots and selected retry
  Skip“ přepisoval vybraný soubor ve chvíli, kdy ho náhled krátce četl (sdílení jen pro čtení) – souběh v testu,
  ne v produktu (v B1 test prošel). Test nyní kopii při obsazeném souboru opakuje jako uživatel; poté 5/5.

### 6.3b Testy B3 (nově naměřené 7. 12. 2026)

- `RadimHub.ImageBatch.Tests --icb-pipeline` (nová sada): **3/3 PASS** – výchozí pořadí přes pipeline je bitově
  shodné s pevnými volbami ve 192 kombinacích (zdroj PNG a JPEG s EXIF orientací, výstup PNG/JPEG/BMP/TIFF, ořez
  zapnutý i vypnutý, šest nastavení rozměrů); pořadí, opakování a vypnuté kroky se použijí podle nastavení; neplatné
  posloupnosti, limity a nejednoznačné volby (pipeline spolu s pevnými volbami) se odmítnou.
- `RadimHub.Tests --prism-pipeline` (nová sada) se snímky: **8/8 PASS** – model a sbalení výchozího pořadí, odmítnutí
  neplatných kroků, převod v1 → v2 (jednou, s přesnou kopií, stejná nastavení enginu, novější verze odmítnuta),
  selhání převodu (originál zachován, zápis blokován, dokončení při dalším startu), záloha v2 a obnova zálohy v1,
  editor (tlačítka, Alt+↓, mezerník, Delete, Drag & Drop, opakování, limit 16, validace, zrušení, výchozí pořadí),
  dávka s vlastním pořadím přes `PrismConversionService` bez obrazovky. Vizuální kontrola `pipeline-light.png`
  a `pipeline-dark.png`: pevné fáze odlišené rámečkem a tlumeným textem, vypnuté kroky tlumené, vybraný krok
  s akcentem, čitelné v obou motivech. Kontrola odhalila nalepený popisek rozměrů na rámeček „Pevný závěr“;
  doplněn rozestup a znovu ověřeno.
- `RadimHub.Profiles.Tests` 14/14 (nový test převodu starších payloadů), `RadimHub.Backup.Tests` 14/14 (nový test
  obnovy starší verze payloadu), `RadimHub.Restore.Tests` 33/33.
- `RadimHub.Tests`: `--settings-imageconverter` 34/34 (test „novější verze“ upraven na formatVersion 3, protože 2 je
  nově aktuální), `--settings-integration` 13/13, `--image-workspace` 28/28, `--image-batch-ui` 25/25,
  `--image-batch-retry` 5/5, `--prism-conversion` 4/4, `--image-redesign` 18/18 (viz níže).
- `RadimHub.ImageBatch.Tests`: `--icb` 11/11, výchozí 36/39 (stejná 3 známá selhání, 6.5), `--c4` 21/21, `--d2d` 8/8,
  `--d2` 18/18 (35 sloupců CSV), `--csv-safety` 12/12, `--e1` 1/1. `RadimHub.ImageProcessing.Tests` 175/175.
- `RadimHub.ImageDownloading.Tests --checks-only` (Synapse): 8/8 sad PASS na prázdném pracovním adresáři.
  První běh selhal v G6.2 („IdenticalExistingContent“), protože pracovní adresář obsahoval výstupy běhu z B1; opakování
  nad stejným neprázdným adresářem selhání reprodukuje, nad prázdným prochází – předpoklad testu, ne změna Synapse.
- `--image-redesign` D3b selhával deterministicky (17/18): test očekával náhled jako úlohu „Náhled …“ v TaskService
  a stav Shellu „Pracuji“, což schválená oprava F-06 z B1 záměrně odstranila. Sada `--image-redesign` se v B1
  nespouštěla – opomenutí ověření B1. Test upraven na schválené chování (náhled je interní práce plochy, mimo
  historii TaskService; stav se po dokončení ustálí); poté 18/18.

### 6.3d B5 – nálezy review (nově naměřené 8. 12. 2026)

**P2-01 potvrzeno a opraveno.** Autorizovaný přepis rezervaci jiné běžící operace obcházel třemi cestami: plánování
zjišťovalo rezervaci jen u jména, které na disku neexistovalo (existující rezervovaný soubor prošel jako
`ExistingTarget` a schválený i neinteraktivní přepis ho převzal; neúspěšné `TryReserve` se u `Overwrite` ignorovalo);
neinteraktivní `Overwrite` řešil kolizi s rezervací přepisem; publikace v enginu u `Overwrite` kontrolu rezervací
vypínala. Reprodukce na kódu `3447a7a`: nové testy `--icb` 13/17 – oba scénáře souběžných dávek (cílový soubor
existuje / neexistuje) a rezervovaný existující soubor u `Overwrite` i `Ask` se schváleným přepisem
(log `artifacts/icb/p201-before.log`, jen lokálně, Git ho nepřenáší). Oprava v `OutputPlanning.cs`
(`Occupied`: originál → rezervace jiné operace → disk; `Default(Overwrite, ReservedByOtherOperation)` = přečíslovat;
při neúspěšné rezervaci se přečísluje i autorizovaný přepis a zruší se schválená identita) a v `ImageBatchEngine.cs`
(publikace bez výjimky pro `Overwrite`). `BatchPublication.cs` se nemění; jeho cesta pro Synapse (`PublishAsync` se
seznamem rezervací) výjimku neměla. Interaktivní dialog nově dostane rezervovanou kolizi s volbami Přečíslovat /
Přeskočit (Prism ji už uměl zobrazit, předvolba přečíslovat).

- `RadimHub.ImageBatch.Tests --icb` 17/17 (6 nových testů P2-01: dvě souběžné dávky s rezervací držanou zastavenou
  publikací, cíl existuje i neexistuje; rezervace cizího vlastníka pro `Overwrite`, `Ask`, `Skip`, `Number`).
- Výchozí sada ImageBatch 36/39 třikrát po sobě (stejná 3 známá selhání, 6.5). Test „C2 12 concurrent batches
  targeting one name Overwrite“ po opravě nejprve selhal: očekával jediný soubor, tj. právě chování z nálezu. Upraven:
  počet souborů závisí na časování (1–12), každý ohlášený výstup existuje a soubory na disku jsou přesně ohlášené názvy.
- `--c4` 21/21, `--d2` 18/18, `--d2d` 8/8, `--icb-pipeline` 3/3, `RadimHub.ImageProcessing.Tests` 175/175,
  `RadimHub.ImageDownloading.Tests --checks-only` (Synapse) 8/8 na prázdném adresáři, `RadimHub.Tests`
  `--prism-conversion` 4/4, `--image-batch-ui` 25/25 (kolizní dialog), `--image-batch-retry` 5/5,
  `--image-workspace` 28/28.

**P3-01 – zpřesnění chování po atomickém zápisu.** Kopie a atomický zápis (`WriteMigration`) byly bezpečné. Nedostatky
byly až po zápisu: Prism při selhání zpětného ověření `workspace.json` hlásil „původní soubor zůstal beze změny“,
přestože na disku už byla v2, a cizí změnu po zápisu vyhodnotil jako selhání místo opětovného načtení;
`ProfileStore` při výjimce čtení nebo validace po zápisu ponechal starý stav v paměti s `UpgradePending`, takže další
zápis by vytvořil „pre-migration“ kopii už převedeného souboru, a Prism hlásil „beze změny“. Úpravy: fáze se rozlišují
(tabulka v 5.2), zprávy odpovídají stavu na disku a uvádějí kopii, cizí změna se znovu načte, nic se automaticky
neobnovuje. `RadimHub.Profiles` má novou veřejnou výjimku `ProfileUpgradeVerificationException` (odvozenou od
`IOException`, stávající volající ji zachytí beze změny) a interní testovací háček `UpgradeStepForTest`
(`InternalsVisibleTo RadimHub.Tests`); Prism má stejný háček.

- `RadimHub.Tests --prism-pipeline` 9/9 (2 nové testy P3-01: `workspace.json` – selhání před atomickým zápisem se
  zotavením dalším startem, selhání zpětného ověření bez obnovy a s dalším startem bez nového převodu, cizí změna před
  zápisem a po něm se načte a ponechá; knihovna – selhání ověření po zápisu s kopií a `Reload`, cizí změna před
  zápisem a po něm se zotavením). Selhání před ochrannou kopií pokrývá stávající test „failed upgrade“.
- `RadimHub.Profiles.Tests` 14/14, `--settings-imageconverter` 34/34, `--settings-integration` 13/13, sestavení
  Shellu se všemi konzumenty `RadimHub.Profiles` bez chyb a varování. Rozsah: neupgradovací cesta `ProfileStore.Commit`
  se nezměnila a ostatní rodiny profilů převod nemají, proto se UI a regresní sady jiných modulů neopakovaly.
- Neověřeno testem: větev „výjimka po provedeném atomickém zápisu“ (zápis proběhl, volání přesto selhalo) – nelze ji
  deterministicky vyvolat bez zásahu do `RadimHub.Storage`; jde o obrannou větev se stejným chováním jako selhání
  zpětného ověření.

### 6.3c Testy B4 – konzumenti sdílených komponent (nově naměřené 7. 12. 2026)

Rozsah: `BackupFormat` nově rozhoduje přes `adapter.Supports(verze)` a `ProfileStore` má novou větev převodu – obě jsou
stávající cesty všech adaptérů a rodin. U ostatních komponent je nejnižší verze rovna aktuální, takže se chování
nemá změnit; ověřeno testy záloh, obnovy a profilů skutečných konzumentů:

- `RadimHub.Tests`: `--settings-shell` 7/7, `--settings-rozcestnik` 14/14, `--settings-rozcestnik-b31` 5/5,
  `--settings-xml-export` 12/12, `--settings-xml-restore` 62/62, `--settings-xml-workspace-apply` 7/7,
  `--settings-composition` 22/22, `--settings-ui` 5/5, `--settings-backup-ui` 1/1.
- `RadimHub.Kalendar.Tests`: první běh 43/44 – „Storage: a foreign change while publication waits is detected“; dvě
  opakování 44/44. Test ověřuje `RadimHub.Storage` a úložiště Kalendáře, které IC-B nemění (nejsou v diffu
  `4220b6c..HEAD`); jde o jednorázové časové selhání, zapsáno v 6.5.
- Neprovedeno: `--settings-xml-qualification` – benchmark velkého XML katalogu; byl omylem zařazen do běhu a ukončen
  limitem 25 minut bez výsledku. Podle pravidel se neopakuje: cesty katalogu XML se nezměnily a adaptér XML má
  nejnižší verzi payloadu rovnou aktuální. Kompletní regresní sada RadimHubu se nespouštěla (dílčí etapa, ne vydání);
  dotčené oblasti pokrývají 6.3–6.3c.

### 6.4 Měření importu F-05

Stejný program ([zdroj](evidence/prism-ic-b/f05-import-bench-Program.cs)) střídavě nad enginem HEAD 4220b6c a nad B1
(pořadí před, po, před, po), bez jiné zátěže; 5000 JPEG 320×240 na místním NTFS, 8 logických procesorů, medián 3 kol
v každém běhu:

| Scénář | Před IC-B (běh 1 / 2) | Po B1 (běh 1 / 2) |
| --- | --- | --- |
| První import složky s 5000 soubory | 12,3 s / 10,6 s | 9,7 s / 13,8 s |
| Import 1 dalšího souboru do seznamu 5000 položek | 14,7 s / 13,3 s | 5,9 s / 7,5 s |

Vyhodnocení: opakovaný import (typické přidání dalších souborů) je zhruba 2× rychlejší, protože se nezměněné soubory
znovu nedekódují a připnuté adresáře se znovu nepopisují. U prvního importu je rozdíl v rozptylu měření (jednotlivá
kola 9,6–21,7 s, pravděpodobně vliv souborové cache a antiviru) a zlepšení nelze tvrdit. Dřívější orientační měření
téže sady testem `--icb-import-bench` běželo souběžně s UI testy, proto ho jako výchozí stav nepoužívám.

Zbývající čas tvoří otevření, identifikace a kvalifikace každého zdroje (bezpečnostní kontroly, které se podle Q7
neoslabují) a inspekce nových souborů. Další zrychlení (F-09/K-09) zůstává v backlogu.

### 6.5 Známá selhání nesouvisející se změnou

- `RadimHub.ImageBatch.Tests` výchozí sada: `C1 real symlink and junction aliases…` a `C1 source symlink node…`
  selhávají při `CreateSymbolicLinkW` s Win32 1314 (chybí oprávnění k vytváření symlinků) – stejné jako v
  [evidenci D3b](evidence/image-converter-d3b/README.md); test končí dřív, než se volá engine.
- Tamtéž `C3 module navigation preserves batch…` selhává při vytváření obrazovky Prismu („Registrace DragDrop se
  nezdařila“ – OLE vyžaduje STA, test běží v MTA). Selhání nastává v konstruktoru pracovní plochy (`AllowDrop`),
  kterého se B1 netýká; dávková logika testu se nespustí.
- `RadimHub.Kalendar.Tests` „Storage: a foreign change while publication waits is detected“ – jednorázové selhání
  v B4, dvě opakování prošla; kód Storage ani Kalendáře se v IC-B nemění.
- `RadimHub.ImageDownloading.Tests --checks-only` vyžaduje prázdný pracovní adresář; nad výstupy předchozího běhu
  selže G6.2 („IdenticalExistingContent“).

### 6.6 Vyhodnocení verzí

IC-B je podle zadání dílčí etapa, ne schválené vydání, proto se žádná `<Version>` ani `CHANGELOG.md` nemění
(AGENTS.md: verze se zvyšuje jen při schváleném vydání). Dotčené komponenty a doporučení pro budoucí vydání:

| Komponenta | Nyní | Změna v IC-B | Doporučení při vydání |
| --- | --- | --- | --- |
| Prism (ImageConverter.Module) | 0.6.0 | Kolizní dialog, orchestrace, editor pipeline, data v2 (starší sestavení je nepřečte) | MINOR → 0.7.0 |
| RadimHub.ImageProcessing | 0.1.1 | Plánování výstupů, `Ask`, rezervace, `ImageEditPipeline`, CSV sloupec „Úpravy“ | MINOR → 0.2.0 |
| RadimHub.Profiles | 1.0.0 | Převod starších payloadů rodiny (přidaný kontrakt, stávající volání beze změny) | MINOR → 1.1.0 |
| RadimHub.Backup | 1.1.0 | Obnova starších podporovaných verzí payloadu, formát zálohy beze změny | MINOR → 1.2.0 |
| Shell, Synapse (ImageDownloading), ostatní moduly | – | Bez změny zdrojů | Beze změny |

B5 verze nemění (zadání). Doplňuje do ImageProcessing pravidlo rezervací u přepisu a do Profiles veřejnou výjimku
`ProfileUpgradeVerificationException`; doporučení MINOR pro obě komponenty platí beze změny.

### 6.7 Sestavení a další krok

- `artifacts/current`: Release win-x64, framework-dependent, ze zdrojů commitu `2862e7d` (B5; po něm se měnila jen
  dokumentace). Příkaz: `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false
  --artifacts-path artifacts/icb/build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None
  -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/icb/publish`, poté zkopírováno do `artifacts/current`.
  Build bez chyb a varování, lock soubory beze změny; 235 souborů, stejná sada jako předchozí sestavení; SHA-256 všech
  souborů v `artifacts/current` shodné s výstupem publikace; `ProductVersion` nese `+2862e7d2…` (Shell 0.6.0,
  Prism 0.6.0, ImageProcessing 0.1.1, Profiles 1.0.0, Backup 1.1.0 – verze beze změny podle zadání).
- Sestavení se po publikaci nespouštělo: první start převede data Prismu uživatele na v2 (kap. 5, kopie v
  `migration\`). Ruční ověření v aplikaci zůstává na uživateli / review.
- Na jiném počítači je potřeba nové sestavení (Git `artifacts/` nepřenáší).
- Pomocné adresáře `artifacts/icb/build` a `artifacts/icb/publish` z uvedeného příkazu byly při uzavření odstraněny
  (regenerovatelné); `artifacts/current` zůstává.
- Doporučený další krok: rozhodnutí uživatele o merge do `main` a o vydání verzí (6.6); zahájení IC-C jen po
  samostatném schválení.

## 7. Uzavření etapy (8. 12. 2026)

### 7.1 Výsledek

Nezávislé review přijalo IC-B včetně oprav B5 (P2-01 rezervace výstupů, P3-01 kontrola po migraci). Etapa splnila
zadání B1–B3 (kap. 1) a nálezy review (1.1a). Zdrojový stav etapy: commit `2862e7d` (poslední změna kódu),
dokumentace do uzavření. Sestavení `artifacts/current` odpovídá `2862e7d` (6.7). Verze komponent se nemění (6.6),
do `main` se neslučuje.

### 7.2 Známá omezení a neověřené scénáře

Omezení (záměrná nebo vědomě ponechaná):

- Převod dat Prismu na v2 je jednosměrný; bezeztrátový návrat ke staršímu sestavení se neslibuje (5.4). Ochranné kopie
  v `migration\` se automaticky nemažou a neobnovují.
- Po selhání kontroly po atomickém zápisu se nic automaticky neobnovuje; zápis je v relaci blokován a zotavení probíhá
  dalším startem nebo ručně z kopie (5.2).
- Rezervace výstupů (`OutputReservations`) platí v rámci jednoho procesu. Proti jinému procesu chrání jen kontroly na
  disku (rename bez nahrazení, identita souboru); autorizovaný přepis tak může nahradit soubor, který publikovala jiná
  instance aplikace.
- Při souběžných autorizovaných přepisech téhož jména závisí počet výsledných souborů na časování (1.–n.; 6.3d).
- Interaktivní dotaz nově nabízí i kolizi s rezervací jiné operace (jen Přečíslovat / Přeskočit).
- CSV export dávky má 35 sloupců; starší dokumenty D2D a E1A uvádějí 34 (4.2).
- Drag & Drop v editoru úprav vyžaduje STA vlákno (v aplikaci vždy splněno); bez něj zůstávají tlačítka a klávesy.
- F-05: zrychlení prvního importu se měřením neprokázalo (rozptyl), prokázané je zrychlení opakovaného importu (6.4).
  Další zrychlení (F-09/K-09) je v backlogu.

Neověřené scénáře:

- Větev „výjimka po provedeném atomickém zápisu migrace“ (zápis proběhl, volání selhalo) – bez deterministického
  vyvolání, obranná větev (6.3d).
- Sestavení `artifacts/current` agent po publikaci nespouštěl; převod skutečných dat uživatele a ruční průchod
  aplikací nejsou agentem ověřeny (6.7).
- Kompletní regresní sada RadimHubu se nespouštěla (dílčí etapa, ne vydání); neprovedena kvalifikace
  `--settings-xml-qualification` (6.3c). Před vydáním je potřeba kompletní regrese.
- Ověření probíhalo na jednom počítači s místním NTFS; jiné svazky a DPI mimo vizuální kontrolu nejsou ověřeny.

Známá nesouvisející selhání testů: 6.5 (C1 symlinky bez oprávnění 1314, C3 DragDrop v MTA, jednorázové časové selhání
testu úložiště Kalendáře, předpoklad prázdného adresáře u testů Synapse).

### 7.3 Úklid `artifacts/icb/` (lokální, Git ho nepřenáší)

Odstraněno jako regenerovatelné: build a publikace (`build/`, `publish/` – kopie ověřeného `artifacts/current`),
sestavení měřicích programů (`bench-baseline/`, `bench-current/`, `repro-build-baseline/`, `repro-build-current/`),
snímek zdrojů `baseline/` (shodný s commitem `4220b6c`, obnovitelný z Gitu) a prázdný pracovní `work/`. Před smazáním
ověřeno, že v adresáři nejsou reparse body ani soubory sledované Gitem.

Zachováno (577 kB): logy regresí a reprodukcí (`regress-*.log`, `dl-b3*.log`, `p201-before.log`), snímky vizuální
kontroly (`screens/`), měřicí a reprodukční programy včetně projektových souborů, které nejsou v Gitu (`bench/`,
`repro/`; zdrojové `Program.cs` jsou i v [evidence](evidence/prism-ic-b/)), a záložní kopie rozpracované práce
(`b2-stash/`, `b3-wip/`; obsahují i mezilehlé verze, které v Gitu nejsou).
