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
- Prism v1 ukládá „Dotázat se na přepis“ jako `Overwrite`. Převod profilu na nastavení enginu ho mapuje na `Ask`;
  uložený formát v1 se v B1 nemění.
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
  chová stejně jako dosud.

### 2.2 Interní úlohy a překreslování (F-04, F-06)

- Časovač pracovní plochy běží jen při aktivní práci (import, náhled, dávka, export, otevírání) nebo čekající změně
  výběru; v nečinnosti, ve skryté záložce a v minimalizovaném okně stojí a po návratu se stav obnoví. Běžící dávka se
  skrytím nepozastavuje.
- Automatické náhledy neběží přes centrální TaskService, ale přes interní sledovanou práci pracovní plochy se stejným
  rušením, čekáním při ukončení a sdílenou admission enginu. Import a konverzní dávky zůstávají v TaskService.

### 2.3 Orchestrace (B2)

UI-nezávislá vrstva v sestavení Prismu: převod profilu na `ImageBatchSettings`, sestavení požadavku, kolizní režim
(interaktivní s řešitelem / neinteraktivní s výchozím přečíslováním a přepisem jen po explicitní autorizaci), spuštění
přes `ImageBatchTaskService`, rušení, opakování chyb a evidence výsledků. Služba patří k `ImageConverterServices`
(úroveň Shellu), takže ji lze použít bez otevřené záložky. Žádná závislost enginu na Prism UI.

### 2.4 Pipeline (B3)

Viz kapitola 4 (doplňuje se s blokem B3).

## 3. Implementační plán a bloky

| Blok | Obsah | Stav |
| --- | --- | --- |
| B0 | Dokument etapy, roadmapa, rozhodnutí v auditu, úklid Q9 | Dokončeno |
| B1 | F-01 až F-06 včetně měření F-05 | Plán |
| B2 | Orchestrace nezávislá na UI, programové spuštění | Plán |
| B3 | Model operací ve sdíleném enginu, editor, profily v2, migrace, zálohy | Plán |
| B4 | Závěrečné ověření, dokumentace, sestavení `artifacts/current` | Plán |

## 4. Konfigurovatelná pipeline

Doplní se v bloku B3.

## 5. Migrace profilů a kompatibilita

Doplní se v bloku B3.

## 6. Stav předání

**Aktualizováno: B0 (7. 12. 2026).**

- Dokončeno: dokument etapy, aktualizace roadmapy (pořadí Prism → Scribe, IC-A dokončen, etapy IC-B až IC-F,
  nová RH-ID pro K-03 až K-07), rozhodnutí Q1–Q10 v auditu, odstranění `artifacts/ica-audit/` podle Q9.
- Rozpracováno: nic.
- Zbývá: B1, B2, B3, B4.
- Testy: B0 mění jen dokumentaci, testy nebyly potřeba.
- Sestavení: beze změny kódu; `artifacts/current` zatím odpovídá stavu před IC-B.
- Doporučený další krok: B1.
