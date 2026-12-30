# Scribe 0.2.0 – režimy převodu (a výhled na 0.3.0 a 0.4.0)

**Stav:** rozsah a testy 0.2.0 **schválil Radim 30. 12. 2026**. **Vydáno 30. 12. 2026 jako Scribe 0.2.0** s `RadimHub.PdfProcessing` 0.2.0 a sloučeno do `main`, viz § 10. Verze 0.3.0 a 0.4.0 jsou výhled a schválí se samostatně.
**Zadání (Radim, 30. 12. 2026):** naplánovat rozšíření Scribe o různé režimy konverze, s inspirací v [PDF24 Tools](https://tools.pdf24.org/en/), podle toho, co se bude hodit nejvíce.
**Navazuje na:** [Scribe 0.1.0](SCRIBE_0_1_0_PLAN.md), požadavky RH-035 až RH-038 v [ROADMAP](ROADMAP.md#scribe-pdf-converter).

## 1. Záměr

Scribe dnes umí jediný směr, PDF na obrázky. Nově si vlevo vybereš režim a okno se mu přizpůsobí. Vše běží na tvém počítači, soubory nikam neodcházejí a původní soubory se nikdy nepřepíšou.

Předpokládané použití (odhad, ne tvoje zadání): jednotky až desítky souborů najednou, fotky a štítky výrobků, PDF od dodavatelů, návody, naskenované listiny.

| Verze | Co přinese | Náročnost |
| --- | --- | --- |
| **0.2.0 Režimy převodu** | PDF na obrázky (rozšířené), Složit do PDF, Vytáhnout obrázky | 5/10 |
| **0.3.0 Stránky** | Upravit stránky: náhledy, pořadí, otočení, odebrání, rozdělení | 5/10 |
| **0.4.0 Zmenšit a číst** | Zmenšit PDF, PDF na text, otevření PDF se známým heslem | 4/10 |

Schválená je **jen 0.2.0**. Verze 0.3.0 a 0.4.0 jsou směr, každá se schválí zvlášť.

## 2. Rozsah 0.2.0

Maketa: [Složit do PDF](design/scribe-020/slozit-do-pdf.png). Seznam souborů, průběh, zrušení, výstupní složka i záznam dávky zůstávají, jak je znáš.

### Nutné

| Část | Co umí | Proč |
| --- | --- | --- |
| **Výběr režimu** | Tři režimy v levém panelu. Scribe si pamatuje poslední. Každý režim má vlastní seznam souborů. | Základ pro všechny další funkce |
| **PDF na obrázky** | Beze změny, navíc výběr formátu JPEG nebo PNG a výběr stránek: všechny, jen první, nebo rozsah `1-3, 7`. | Odložené z 0.1.0 (R5). PNG je ostré pro text a schémata, u katalogů často stačí první strana. |
| **Složit do PDF** (RH-036, část RH-037) | Obrázky i celá PDF v libovolném pořadí do jednoho PDF, nebo z každého souboru vlastní PDF. Stránka obrázku podle obrázku, nebo A4 s okrajem. Pořadí se mění přetažením i tlačítky Výš a Níž. | Jeden režim pokryje v PDF24 dva nástroje, Images to PDF a Merge PDF |
| **Vytáhnout obrázky** (RH-035) | Uloží fotky vložené v PDF v původní velikosti. Obrázky pod zvolenou velikostí (výchozí 100 px) přeskočí, stejný obrázek v jednom PDF uloží jednou. | Fotky výrobků z dodavatelských PDF bez ztráty kvality |
| **Profily** | Každý režim má své profily. Dosavadní profily patří k PDF na obrázky a zůstanou funkční. | Zachování tvých dat |

**Vstupní obrázky:** JPEG, PNG, WebP, AVIF, TIFF, BMP a GIF. JPEG v RGB nebo šedé se vloží beze změny, tedy bez ztráty kvality. Ostatní se převedou, průhlednost dostane bílý podklad. U GIF a TIFF se použije první snímek.

### Užitečné, nejsou součástí schváleného rozsahu

- Letter, A5 a vlastní velikost stránky.
- Více obrázků na jednu stránku.
- Seřadit seznam podle názvu jedním tlačítkem.

### Není součástí 0.2.0

Úpravy jednotlivých stránek (0.3.0), zmenšování a text (0.4.0), hesla, OCR a převod dokumentů Office. PDF s heslem skončí srozumitelnou chybou jako dnes.

## 3. Výhled

**0.3.0 Stránky.** Maketa: [Upravit stránky](design/scribe-020/upravit-stranky.png). Otevře se jedno PDF s náhledy stránek. Stránky jde přesunout, otočit, odebrat a vytáhnout do nového PDF. Rozdělení na jednotlivé stránky, po N stránkách nebo podle rozsahů. Ukládá se vždy do nového souboru.

**0.4.0 Zmenšit a číst.** Zmenšit PDF s volbami na e-mail, na čtení a na tisk; u každého souboru je vidět velikost před a po, a když úspora není, zůstane kopie originálu. PDF na text pro PDF, která text obsahují. Heslo, které znáš, zadáš při otevření; nikam se neukládá.

## 4. Co z PDF24 použijeme

PDF24 nabízí 24 nástrojů. Scribe z nich po těchto třech verzích pokryje 11 celých a 2 zčásti.

| Nástroj PDF24 | Kam |
| --- | --- |
| PDF to Images | 0.1.0 hotovo, 0.2.0 rozšíření |
| Images to PDF, Merge PDF | 0.2.0, Složit do PDF |
| Extract PDF images | 0.2.0, Vytáhnout obrázky |
| Split, Remove, Extract, Rearrange, Rotate PDF pages | 0.3.0, Upravit stránky |
| Compress PDF | 0.4.0 |
| Unlock PDF | 0.4.0, jen se známým heslem |
| PDF Converter, Create PDF | Zčásti: obrázky a text, bez Office |
| PDF OCR | Backlog. Potřebuje další technologii, viz § 5. |
| Watermark, Page numbers, Overlay | Backlog. Technicky dostupné, zatím bez konkrétního využití. |
| Protect PDF | Backlog. PDFium heslo nastavit neumí, znamenalo by to novou knihovnu. |
| Edit, Sign, Redact, Compare, Web optimize, Webpage to PDF | Backlog s nízkou prioritou. Velké samostatné funkce; u začernění navíc hrozí, že text pod ním zůstane čitelný. |

## 5. Technické řešení

**Žádná nová knihovna.** Připnuté PDFium 162.0.8230 obsahuje všechny funkce potřebné pro 0.2.0 až 0.4.0; jejich přítomnost v `pdfium.dll` pro x64 je ověřená. PDFsharp (novější verze jsou pod AGPL) ani SkiaSharp nejsou potřeba.

Zkouška 30. 12. 2026 proběhla na umělých souborech v Linuxu se starším PDFium (159), ne v aplikaci ani na Windows:

| Zkouška | Výsledek | Důsledek pro plán |
| --- | --- | --- |
| JPEG do PDF a zpět | Vytažený soubor je bajtově shodný s původním | Žádná ztráta kvality v obou směrech |
| Spojení 4 PDF, 26 stránek | Funguje, ale **záložky se ztratí** | Uvést v podrobnostech souboru. Přenos záložek jde do backlogu. |
| Spojení PDF s vyplněným formulářem | **Hodnoty polí zmizí** | Pole se před spojením převedou na běžný obsah stránky. Ověřeno, hodnoty zůstanou vidět, pole už nejdou upravit. |
| Otočení a přesun stránek | Funguje | 0.3.0 |
| Zmenšení obrázků uvnitř PDF | 4,1 MB na 0,16 MB, ale **průhledný obrázek ztratí průhlednost** | 0.4.0 obrázky s průhledností vynechá |
| Text s českou diakritikou | Správně | 0.4.0 |
| Heslo při otevření a uložení bez něj | Funguje | 0.4.0 |

**OCR:** vestavěné rozpoznávání Windows je podle [dokumentace Microsoftu](https://learn.microsoft.com/uwp/api/windows.media.ocr) podporované jen pro aplikace nainstalované z balíčku MSIX, což RadimNexus není. Zbývá Tesseract s českými daty jako nová knihovna. Proto zůstává v backlogu (RH-038).

**Kde se co změní**

- `RadimHub.PdfProcessing`: skládání PDF, vytažení obrázků, PNG a rozsah stránek. Dosavadní převod JPEG musí dávat bajtově stejné obrázky.
- `src/Modules/PdfConverter`: režimy, profily a okno.
- Obrázky mimo RGB a šedý JPEG čte ImageProcessing beze změny. Otočení fotky podle EXIF se musí při vkládání zohlednit.
- Vytažení: JPEG se uloží v původních bajtech, ostatní jako PNG. CMYK JPEG se uloží, jak je; některé programy ho zobrazí s jinými barvami. Průhlednost vytažených obrázků se zkusí zachovat a výsledek se zapíše do reportu.
- Profily a nastavení dostanou novou verzi formátu s převodem ze staré. Záloha pořízená ve verzi 0.1.0 musí jít obnovit.
- Shell, Backup, Restore, ImageProcessing a sdílené Controls se nemění. Kdyby to bylo nutné, práce se zastaví a zeptá se.
- Skládané PDF smí mít nejvýše 5 000 stránek a 1 GB, stejně jako dnes vstup. Pod dočasným názvem se zapíše celé a teprve pak se přejmenuje.

## 6. Postup a ověření

1. **Knihovna:** skládání, vytažení, PNG a rozsah stránek s testy na malých umělých PDF.
2. **Modul:** režimy, profily, okno. Zastavení, Radim posoudí snímky obrazovky.
3. **Windows:** kontrola na PC, vyzkoušení s vlastními soubory, potom samostatný souhlas se sloučením a vydáním.

| Test | Rozsah |
| --- | --- |
| Knihovna | Stávajících 20 kontrol a asi 12 nových: pořadí, EXIF, průhlednost, formulář, poškozený soubor uprostřed skládání, zrušení, PNG, rozsah stránek |
| Modul | Stávajících 12 testů Scribe a asi 10 nových: režimy, převod starých profilů, záloha a obnova |
| Zátěž | Jedno složení 100 fotek do PDF, změřit čas a paměť |
| Vzhled | Světlý a tmavý motiv, 100 a 150 % |
| Regrese | Jednou před vydáním podle AGENTS.md |

**Hotovo, když**

- fotky a PDF složíš do jednoho PDF ve zvoleném pořadí a dokument otevřeš v běžném prohlížeči,
- z dodavatelského PDF dostaneš vložené fotky v původní velikosti,
- energetické štítky vycházejí stejně jako dnes a tvoje profily zůstaly,
- vadný soubor je označený. Při skládání do jednoho PDF se výsledek nevytvoří, dokud ho neodebereš, aby v dokumentu nic nechybělo bez upozornění.

## 7. Rozhodnutí

| # | Otázka | Stav |
| --- | --- | --- |
| R1 | Schvaluješ rozsah a testy 0.2.0 podle § 2 a § 6? | **ROZHODNUTO 30. 12. 2026:** ano, části Nutné. |
| R2 | Kde se bude programovat? | **ROZHODNUTO 30. 12. 2026:** v cloudovém vláknu projektu, souběžně s dokončením Mastermindu 0.8.0. |

## 8. Backlog (nic se nezahazuje)

OCR (RH-038), vodoznak, číslování stránek, hlavičkový papír jako podklad, nastavení hesla, přenos záložek při spojování, více obrázků na stránku, další velikosti stránek, porovnání dvou PDF, začernění, podpis, optimalizace pro web, webová stránka do PDF, převod dokumentů Office, převod do WebP, AVIF a TIFF, sledované složky (RH-041), předání vytažených fotek do Prismu (RH-014).

## 9. Stav předání (30. 12. 2026)

**Hotovo:** knihovna (krok 1) a modul se třemi režimy (krok 2) v rozsahu Nutné podle § 2. Shell, Backup, Restore, ImageProcessing a sdílené Controls se nezměnily, nová knihovna nepřibyla.

**Čeká:** nic, viz § 10.

| Ověření (Linux, Wine 9, ne Windows) | Výsledek |
| --- | --- |
| Knihovna, příkaz `verify` | 33 z 33 kontrol; 100 PDF se 300 stránkami za 10,1 s |
| Porovnání JPEG s verzí v `main` | 62 obrázků ze syntetických PDF (200 DPI/90 a 96 DPI/70) je bajtově shodných |
| Modul, `--scribe` | 23 z 23: 12 dosavadních a 11 nových. Zálohy a obnova běžely v pracovní kopii bez kontrol oprávnění, které Wine neumí. |
| Zátěž, 100 fotek po 5 MiB | 2,0 s, PDF 496 MiB, nejvyšší paměť 703 MiB |
| Vzhled | světlý i tmavý, 1280 a 840 px, 100 a 150 %, vysoký kontrast (emulovaný) |

**Rozvržení okna:** první dvě podoby Radim 30. 12. 2026 odmítl jako neuspořádané a na kartě vybral [variantu A](design/scribe-020/okno-varianta-a.png): vlevo režimy, uprostřed soubory s ovládáním v záhlaví seznamu, vpravo nastavení, uložení a hlavní tlačítko. Platí místo makety z § 2. Podobu v aplikaci Radim téhož dne schválil.

**Chování, které plán nepopisoval**

- Společné PDF se ukládá do složky `Scribe_<datum a čas>` se záznamem dávky jako ostatní výstupy, ne přímo vedle souborů jako v maketě.
- Přidané soubory se ve skládání řadí jako v Průzkumníku (foto2 před foto10).
- Když společné PDF nevznikne, prázdná složka se smaže a ostatní soubory mají stav Nepoužito.
- Z každého souboru vlastní PDF: PDF se jen zkopíruje beze změny.
- Animovaný GIF a vícestránkový TIFF dají jen první snímek, je to vidět v podrobnostech.
- Profily všech režimů jsou v Nastavení v jednom seznamu; výchozí profil platí jen ve svém režimu.
- Obnova zálohy nemění naposledy použitý režim.

**Kontrola na Windows (30. 12. 2026), Windows 11, 2560 × 1440**

| Ověření | Výsledek |
| --- | --- |
| Sestavení a testy | Release bez varování, `verify` 33 z 33, `--scribe` 23 z 23 (po opravě znovu) |
| Data z 0.1.0 | Vlastní profil i výstupní složka zůstaly. Tři štítky ve dvou profilech mají stejný SHA-256 jako z verze 0.1.0. Ostrý profil žádná data Scribe neobsahuje, starý profil proto vznikl v izolované kopii verze 0.1.0. |
| PDF na obrázky | PNG, jen první stránka, rozsah 1-3 |
| Složit do PDF, skutečná myš | Přetažení PDF, fotek a složky z Průzkumníka i nad řádky, přesun jednoho a dvou řádků s čárou, posouvání dlouhého seznamu, šipky v záhlaví, Alt+šipky, Delete |
| Výsledné PDF v Edge a Chromu | Správné pořadí, otočení fotky podle EXIF i hodnoty formulářů |
| PDF s heslem | Společné PDF nevznikne, prázdná složka nezůstane, po odebrání souboru se vytvoří |
| Vytáhnout obrázky | JPEG z umělého katalogu bajtově shodné s originály |
| Zrušení a zavření během převodu | Zůstanou jen celé obrázky, žádný dočasný soubor |
| Režimy a restart | Každý režim drží svůj seznam, po restartu se vrátí režim i profil |
| Záloha a obnova | Záloha z 0.1.0 (nahrazení) a z 0.2.0 (sloučení) |
| Okno | 1280 × 860 a nejmenší velikost, světlý i tmavý vzhled, skutečné měřítko 150 %. Čísla v polích mají při skutečných 150 % správnou velikost, malá jsou jen v emulaci. |

**Opraveno:** při měřítku 150 % šlo okno zmenšit na 840 × 600 skutečných bodů a pravý panel překryl seznam. Modul teď Shellu hlásí nejmenší plochu, kterou potřebuje, stejně jako Heritage a Singularity. Při 100 % zůstává nejmenší okno 840 × 600. Test měřítka 150 % to hlídá.

**Známé chování Shellu, stejné ve verzi 0.1.0:** když se při zavření zvolí přerušení úloh a rozpracovaná stránka trvá déle než asi 2 sekundy, RadimNexus požádá o nové zavření.

**Neověřeno:** vytažení fotek ze skutečného dodavatelského PDF a skutečný vysoký kontrast Windows (jen emulovaný).

## 10. Vydání 0.2.0 (30. 12. 2026)

- Sloučení (PR 16, 10b4398) i vydání schválil Radim 30. 12. 2026. Vydání mění jen verze, changelogy a dokumenty.
- S verzí 0.2.0 se Release sestavil bez varování a prošly `--scribe` (23 z 23), `verify` knihovny a `--settings-modernization` s kontrolou changelogů a stránky O aplikaci (9 z 9).
- Do `main` mezitím přibyla neaktivní karta Harvesteru (PR 17). Radim schválil vydání i s ní, plná regrese se neopakovala. Po sloučení znovu prošly `--scribe` 23 z 23, `--settings-modernization` 9 z 9, `--radimnexus` 51 z 51 a výchozí sada 81 z 81.
- **Sestavení k vydání:** `artifacts/current` nahrazeno 30. 12. 2026 sestavením z `main` (9c497ec), všech 566 souborů je podle SHA-256 shodných s publikovaným výstupem. Izolované sestavení stejného kódu se spustilo nad prázdnými daty a Scribe hlásí verzi 0.2.0. Samotné `artifacts/current` agent nespouštěl, protože používá ostrý profil.
- Kandidát v `artifacts/candidates/scribe` je smazaný.

**Plná regrese** proběhla jednou na 10b4398, Windows při 100 %, ve stejném rozsahu jako u [Memoiru 0.3.0](MEMOIR_0_3_0_PLAN.md#blok-d-závěrečný-report) a navíc `--mastermind-dx` a `--archivist-backup`. **Nové selhání se nepotvrdilo.**

| Oblast | Výsledek |
| --- | --- |
| Scribe, PdfProcessing, výchozí sada, Backup, Backup.Compatibility, Profiles, Mastermind, Cookbook, Singularity, zpracování a stahování obrázků, 41 ze 43 sad XmlFeeds a ostatní zde neuvedené | PASS napoprvé |
| Restore, data Heritage (235 z 235), `--settings-composition`, `--settings-integration`, `--settings-xml-file-rollback`, `--file-list`, ArchiveProcessing, XmlFeeds `check` a `b1`, „D2c real application close…“ | napoprvé selhaly nebo překročily čas, když běželo až 12 sad najednou na klasickém disku; při opakování prošly (`--settings-composition` až na třetí pokus, samostatně) |
| `--memoir` 62 z 62, `--pathfinder-pfc` 5 z 5 | PASS na viditelné ploše; na skryté ploše selhaly (kreslení GDI+ a odezva okna) |

Zbylá selhání se shodují s regresí z 27. 12. 2026 a leží v kódu, který Scribe nemění (PASS/FAIL): `--ui` 92/5, `--shell-ui` 10/3, `--review-ui` 5/1, `--settings-imageconverter` 32/2, `--image-redesign` 17/1, `--image-batch-retry` 0/5, `--image-workspace` 23/5, `--image-batch-ui` 19/6, `--archivist` 79/13 (z toho 3 bez výsledku do 200 s), `--prism-ice` 33/10, `--prism-icd` 26/2, `--xml-feed-explorer-f1` 4/1, `--module-layout-f11` 3/1, `--settings-xml-lifecycle` 11/1, `--plat-sd1` 6/1, `--fluent-tabs` 0/1, ImageBatch `--c4` 18/3, Kalendář UI 72/3.

**Nespuštěno:** výkonnostní testy a online test map v `--archivist`, `--mastermind-clipboard`, sady nad velkými daty, měření výkonu a sady nad vydaným sestavením.

**Neověřené:** vytažení fotek ze skutečného dodavatelského PDF a skutečný vysoký kontrast Windows (jen emulovaný).

**Drobnost mimo rozsah:** v Shellu zůstávají popisy „Scribe – převod PDF“ (profily v Nastavení) a „Převod stránek PDF na obrázky pro Scribe“ (O aplikaci, PdfProcessing). Upraví se při některém příštím vydání Shellu.
