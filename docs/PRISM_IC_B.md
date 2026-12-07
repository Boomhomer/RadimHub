# IC-B – Prism Stabilization & Configurable Pipeline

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
  `SourceDestinationConflict`); `Overwrite` přepisuje existující soubory, shody uvnitř dávky čísluje, adresáře a odkazy
  přeskakuje a originály odmítá.
- **Plánování výstupů** proběhne po sestavení zdrojů a před zpracováním, deterministicky podle pořadí dávky:
  kolize mezi vstupy dávky, kolize s existujícím souborem, kolize s originálem (cesta nebo fyzická identita zdroje či
  chráněného originálu) a kolize s rezervací jiné běžící operace. Každá položka dostane plánovaný cíl a rozhodnutí.
- **Rezervace:** plánované cíle si dávka rezervuje v procesní evidenci; jiná souběžná dávka je vidí jako obsazené.
  Rezervace se uvolní po skončení dávky. Rezervace nenahrazuje kontrolu na disku: publikace dál používá rename bez
  nahrazení a TxF s kontrolou identity.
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

Viz kapitola 4 (doplňuje se s blokem B3).

## 3. Implementační plán a bloky

| Blok | Obsah | Stav |
| --- | --- | --- |
| B0 | Dokument etapy, roadmapa, rozhodnutí v auditu, úklid Q9 | Dokončeno |
| B1 | F-01 až F-06 včetně měření F-05 | Dokončeno |
| B2 | Orchestrace nezávislá na UI, programové spuštění | Dokončeno |
| B3 | Model operací ve sdíleném enginu, editor, profily v2, migrace, zálohy | Plán |
| B4 | Závěrečné ověření, dokumentace, sestavení `artifacts/current` | Plán |

## 4. Konfigurovatelná pipeline

Doplní se v bloku B3.

## 5. Migrace profilů a kompatibilita

Doplní se v bloku B3.

## 6. Stav předání

**Aktualizováno: B2 (7. 12. 2026).**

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

### 6.2 Rozpracováno a zbývá

- Rozpracováno: nic. Zbývá B3, B4.
- Formát profilů ani `workspace.json` se v B1 nemění (žádná migrace).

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

### 6.6 Sestavení a další krok

- `artifacts/current` zatím odpovídá stavu před IC-B; nové sestavení se dělá v B4. Pro navázání na jiném počítači
  stačí build ze zdrojů.
- Doporučený další krok: B3.
