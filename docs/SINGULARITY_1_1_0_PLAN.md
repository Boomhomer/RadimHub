# Singularity 1.1.0: nové rozložení

**Rozsah, testy a akceptaci schválil Radim 26. 12. 2026**, včetně potvrzení před smazáním profilu a vynechání plné regrese. Vybral variantu A (nastavení vpravo). **Vydáno 27. 12. 2026 jako Singularity 1.1.0** a sloučeno do `main`, viz [Stav předání](#stav-předání).

Ověřeno čtením kódu na `main` 2e8f7b1 (Singularity 1.0.1). Nic se nespouštělo.

## Záměr

Na stránkách Komprimovat a Rozbalit jsou dnes nad seznamem tři řady stejně výrazných prvků: profil, akce a nastavení. Hlavní tlačítko mezi nimi zaniká, texty v nabídkách se ořezávají a výsledek je jen text v poli. Nové rozložení odděluje, co se balí (seznam), jak se to balí (panel vpravo) a co vznikne (karta pod seznamem).

Použití se nemění: jednotky až desítky vstupů v dávce na místním disku. Prohlížení musí dál zvládnout archiv s 10 000 položkami.

## Makety

| Stav | Tmavý | Světlý |
|---|---|---|
| Komprimovat, připraveno | [png](design/singularity-110/komprimovat-tma.png) | [png](design/singularity-110/komprimovat-svetlo.png) |
| Komprimovat, prázdný seznam | [png](design/singularity-110/prazdny-tma.png) | [png](design/singularity-110/prazdny-svetlo.png) |
| Komprimovat, probíhá | [png](design/singularity-110/prubeh-tma.png) | [png](design/singularity-110/prubeh-svetlo.png) |
| Komprimovat, hotovo a nabídka profilu | [png](design/singularity-110/hotovo-tma.png) | [png](design/singularity-110/hotovo-svetlo.png) |
| Rozbalit, i s hlášením o zotavení | [png](design/singularity-110/rozbalit-tma.png) | [png](design/singularity-110/rozbalit-svetlo.png) |
| Prohlížet | [png](design/singularity-110/prohlizet-tma.png) | [png](design/singularity-110/prohlizet-svetlo.png) |
| Ověřit | [png](design/singularity-110/overit-tma.png) | [png](design/singularity-110/overit-svetlo.png) |

Makety určují rozložení a texty. Písmo, výšky prvků a barvy se berou ze sdílených Controls a `ControlTokens`; horní lišta a stavový řádek patří Shellu a nemění se. Názvy a čísla v maketách jsou vymyšlené.

## Rozsah

1. **Komprimovat a Rozbalit:** seznam uprostřed, panel nastavení vpravo (296 logických px) a hlavní tlačítko pevně dole v panelu. Během úlohy je na jeho místě Zrušit úlohu.
2. **Prohlížet a Ověřit:** bez panelu, akce jsou v kartě pod seznamem.
3. **Karta pod seznamem** nahrazuje textové pole i spodní lištu úlohy: co vznikne, průběh, výsledek. U více výstupů, varování, chyb a odmítnutých položek ukáže seznam s posuvem. Žádná informace z dnešního textu se neztratí.
4. **Profil:** výběr a tlačítko „…“ s nabídkou. Text „Upraveno“ se ukáže, když profil není uložený.
5. **Seznamy** ve vzhledu modulu, včetně záhlaví, které je dnes v tmavém režimu bílé. Prohlížet zůstane virtuální.
6. **Prázdný seznam** vybízí k přetažení a nabízí tlačítka pro přidání.
7. **Ikony** stránek, akcí a stavů ze [schváleného návrhu artworku](SINGULARITY_ARTWORK.md) a motiv modulu v pozadí přes `WorkspaceBackdrop`.
8. **Úzké okno:** když by na seznam zbylo méně než 520 logických px, panel se skryje a v záhlaví je tlačítko Nastavení, které ho zobrazí místo seznamu. Hlavní tlačítko se přesune do karty a zůstává dostupné.
9. **Smazání profilu** se nejdřív zeptá a uvede název profilu. Výchozí volba je nemazat.

### Kam se přesunou dnešní prvky

| Dnes | Nově |
|---|---|
| Přidat soubory, Přidat složku | Přidat s nabídkou; v prázdném seznamu dvě samostatná tlačítka |
| Přidat archivy (Rozbalit, Ověřit) | Přidat |
| Odebrat, Vyčistit | Odebrat, Vyprázdnit (stejný název jako ve Scribe) |
| Uložit, Nový, Duplikovat, Přejmenovat, Smazat | Nabídka „…“ u profilu |
| Úroveň, Režim, Zachovat kořen složky | Panel, část Komprese |
| Výstup, vlastní složka, Vybrat, Název, Kolize | Panel, část Výstup; Kolize se jmenuje „Když už soubor existuje“ |
| Cíl, vlastní složka a Kolize u Rozbalit | Panel, část Cíl |
| Plán a výsledek | Karta pod seznamem |
| Otevřít složku | Karta s výsledkem |
| Průběh a Zrušit úlohu | Karta; na Komprimovat a Rozbalit je zrušení místo hlavního tlačítka |
| Prohlížet: Nahoru, hledání, strom, řazení, Otevřít umístění | Zůstávají nad seznamem a vedle něj |
| Prohlížet: Rozbalit vše, Rozbalit vybrané, Ověřit archiv | Karta pod seznamem |
| Prohlížet: sloupec Stav | Vypuštěn, u každého řádku je dnes „Neověřeno“; informace je v kartě |
| Hlášení o nedokončeném zotavení | Nad obsahem jako dnes, na všech stránkách |

## Technické řešení

- Mění se jen `src/Modules/ArchiveTool/UI` a testy Singularity. Logika plánování a spouštění, engine, profily, zálohy, žurnál zotavení a Shell zůstávají.
- Použijí se sdílené `FluentButton`, `FluentRadioButton`, `FluentToggle`, `PanelScroll` a `WorkspaceBackdrop`. Sdílené Controls se nemění. Kdyby to bylo nutné, práce se zastaví a vyžádá si souhlas.
- Tabulku ve Scribe nejde použít přímo, je uvnitř jeho modulu. Singularity dostane vlastní vykreslení řádků a záhlaví nad stávajícím `ListView`.
- Verze: Singularity 1.0.1 na 1.1.0. Ostatní verze beze změny.

## Mimo rozsah

Nové formáty, hesla, změna enginu a profilů, úprava archivu, velikost složek v seznamu, součet velikosti výběru, spojení s jinými moduly.

## Testy

- Celá sada `--singularity`. Testy, které čtou text plánu nebo hledají prvky podle názvu, se upraví na nové rozložení, ne oslabí.
- Nové testy: každá položka z tabulky přesunů je dostupná a dělá totéž co dřív; nabídka profilu; smazání profilu po potvrzení i po odmítnutí; stavy karty (plán, blokovaný plán, průběh, hotovo, částečné, chyba, zrušeno); úzké okno; přepnutí motivu během úlohy; 10 000 položek v Prohlížet ve stávajících časových limitech.
- Snímky všech čtyř stránek ve světlém i tmavém režimu v 1280 × 860 a 840 × 600, k tomu 150 % DPI a vysoký kontrast. Srovnají se s maketami.
- Ručně na Windows: přetažení souborů a složek, celý průchod klávesnicí, skutečné zabalení, rozbalení a zrušení úlohy.
- Plná regrese se se souhlasem Radima vynechává, protože se mění jen UI jednoho modulu.
- Velké archivy (ZIP64) se znovu netestují, engine se nemění.

## Akceptace

- [x] Všechny dnešní funkce jsou dostupné na místě podle tabulky přesunů.
- [x] Hlavní akce je na každé stránce jen jedna zvýrazněná a je vidět bez posouvání, i v okně 840 × 600.
- [x] Před spuštěním je vidět, co a kde vznikne, po dokončení výsledek a cesta k němu.
- [x] Žádný text v panelu ani v tlačítkách není oříznutý při 100 a 150 % DPI (150 % ověřeno jen v cloudu).
- [x] V tmavém režimu není žádná bílá plocha.
- [x] Profil se smaže až po potvrzení.
- [x] Dosavadní profily a zálohy fungují beze změny.
- [x] Radim potvrdí vzhled na skutečných snímcích nebo v kandidátovi.

## Pořadí

Radim 26. 12. 2026 určil, že Singularity 1.1.0 naprogramuje cloudové vlákno, zatímco agent na PC dokončuje Memoir 0.2.1. Kontrola na Windows přijde na řadu až po něm.

## Stav předání

Stav k 27. 12. 2026. Radim schválil vzhled, sloučení i vydání 1.1.0.

**Hotovo:** celý rozsah, body 1 až 9. Mění se jen `src/Modules/ArchiveTool/UI` a testy Singularity.

**Drobné odchylky od maket:**

- Přidat je jedno tlačítko s nabídkou, ne dělené tlačítko; odpovídá maketě.
- Stavy v kartě a v seznamu mají odznaky ze schváleného artworku místo samotné fajfky a vykřičníku.
- V úzkém okně se Odebrat a Vyprázdnit zmenší na ikony s popiskem po najetí. V Prohlížet se skryjí méně důležité sloupce, všechny údaje jsou v popisku řádku.
- Během úlohy je průběh a Zrušit úlohu na všech stránkách, protože dřívější spodní lišta byla také společná.
- Dialogy modulu (název a smazání profilu, kódování názvů, zotavení) převzaly tmavý vzhled, jinak by zůstaly bílé plochy.
- U profilu, který má slovo „výchozí“ už v názvu, se nepřidává „(výchozí)“, jinak by se text ořízl.

**Testy v cloudu (Wine, upravená kopie bez kontrol, které Wine neumí: oprávnění složek a rozlišování velikosti písmen):**

- `--singularity`: 14 ze 14 prošlo při 100 % i 150 % DPI. Původních 9 testů je beze změny, kromě testu snímků, který byl rozšířen a přesunut. Nových je 5: přesunuté prvky, nabídka profilu, stavy karty, úzké okno, motiv během úlohy.
- Prohlížet s 10 000 položkami: otevření asi 0,9 s (limit 4 s), hledání asi 0,05 s (limit 1 s).
- Snímky čtyř stránek v tmavém i světlém režimu v 1280 × 860 a 840 × 600 při 100 i 150 % DPI zkontrolovány proti maketám. Vysoký kontrast jen s barvami systému vynucenými v modulu.

**Kontrola na Windows (agent na PC, 26. 12. 2026, Windows 11, 100 % DPI): hotová.**

- `--singularity`: 17 ze 17 (14 původních a 3 nové). Sada běžela po částech přes `--only`. Prohlížet s 10 000 položkami: otevření 0,43 s, hledání 0,05 s. Plná regrese se podle zadání nespouštěla.
- První běh skončil 13 ze 14. `TEMP` byl ve složce repozitáře, kterou sleduje VS Code, a to drželo zkušební ZIP otevřený. S běžným `TEMP` test prochází.
- Snímky čtyř stránek v obou motivech a velikostech jsou bez oříznutých textů a v tmavém režimu bez bílých ploch.

Zkoušky v kandidátovi se skutečnou myší a klávesnicí:

| Zkouška | Výsledek |
|---|---|
| Přetažení složky a souborů z Průzkumníka nad prázdný i zaplněný seznam, vytvoření ZIP | Prošlo; složka přetažená podruhé se nepřidala znovu |
| Přetažení ZIP do Rozbalit, rozbalení | Prošlo; 11 položek (7 souborů, 4 složky), SHA-256 beze změny, zachována i prázdná složka |
| Zrušení balení souboru 1 GB | Prošlo; nezůstal ZIP ani dočasný soubor |
| Uložení a smazání profilu | Prošlo; Nemazat a Enter profil nechají, Smazat profil ho smaže |
| Celý průchod klávesnicí na všech stránkách včetně dialogů pro výběr souborů | Prošlo |
| Skutečný vysoký kontrast, čtyři stránky, i zapnutí a vypnutí za běhu | Prošlo; nastavení Windows vráceno a porovnáno s původním |

Opravené chyby, všechny v `src/Modules/ArchiveTool/UI`:

- Výběr profilu měl uříznutý spodní okraj.
- Seznam, do kterého se přidávalo postupně, měl posuvník, i když se všechny řádky vešly.
- Po dokončení a zrušení úlohy a po otevření archivu skočil fokus klávesnice do levého menu.
- Po změně profilu nebo hodnoty se výběrové pole vykreslilo bez rámu a s fajfkou.
- Dialogy modulu měly v tmavém režimu světlé záhlaví.
- Po vypnutí vysokého kontrastu za běhu zůstal modul bílý.
- Zrušená úloha ukazovala anglický text a Ověřit psalo „2 položek“.

**Neověřeno:** 150 % DPI na skutečných Windows (změna měřítka nebyla povolená, v cloudu prošlo), přetažení do Prohlížet a Ověřit, úzké okno se skutečným vstupem (pokrývá ho jen test a snímky) a dialog zotavení po skutečném pádu.

**Známé omezení mimo rozsah:** ve vysokém kontrastu je text ve sdíleném textovém poli u horního okraje. Horní lišta a levý panel Shellu si nechávají vlastní barvy.

**Kandidát:** `artifacts/candidates/singularity/app/RadimHub.Shell.exe`, data vedle v `data`, vzorky ve `vzorky`. Titulek uvádí Mastermind, protože sestavení používá stejný přepínač jako kandidát Memoiru; ukazuje ještě verzi 1.0.1, vznikl před vydáním. Snímky zkoušek jsou v `artifacts/singularity-110/ui/snimky`. Git nic z toho nepřenáší.

**Sestavení k vydání:** `artifacts/current` sestaveno 27. 12. 2026 z `main` (0919bfb). Před vydáním prošla sada `--singularity` 17 ze 17. Sestavení spuštěno nad izolovanými prázdnými daty: Singularity se otevře a stavový řádek ukazuje verzi 1.1.0. Plná regrese nespuštěna podle zadání.

**Další krok:** žádný povinný. Na jiném počítači je potřeba nové sestavení.

### Zadání kontroly na Windows

Krátká kontrola bez plné regrese (Radim, 26. 12. 2026). Začíná až po dokončení Memoiru 0.2.1.

> Zkontroluj Singularity 1.1.0 z větve `claude/project-thread-xg9j2b` (PR 10). Řiď se AGENTS.md a docs/SINGULARITY_1_1_0_PLAN.md na té větvi. Nic neslučuj, nevydávej a neměň verze. Plnou regresi nespouštěj.
>
> 1. Ověř, že Memoir 0.2.1 je dokončený a `git status` čistý. Pokud ne, zastav se a napiš mi to. Potom stáhni větev a přepni se na ni.
> 2. Sestav testy v Release a spusť `RadimHub.Tests.exe --singularity --screenshots <složka v artifacts/>`. Očekává se 14 ze 14. Projdi snímky: žádný oříznutý text, v tmavém režimu žádné bílé plochy ani světlé posuvníky.
> 3. Sestav kandidáta do `artifacts/candidates/singularity/app` s daty ve vedlejší složce `data`. Nepoužívej ostrý profil ani `artifacts/current/`.
> 4. Připrav vzorové soubory do `artifacts/candidates/singularity/vzorky`: několik souborů, složku s podsložkou a jeden soubor kolem 1 GB pro zkoušku zrušení. Nepoužívej moje vlastní soubory.
> 5. Spusť kandidáta a sám v něm na vzorcích vyzkoušej následující. Okno ovládej dočasným skriptem se skutečným vstupem myši a klávesnice (například UI Automation a SendInput), uloženým v `artifacts/`. Radim u počítače nebude a ovládání povolil (26. 12. 2026), na potvrzení nečekej. Ovládej jen kandidáta, Průzkumníka se vzorky a přepnutí vysokého kontrastu; před každým vstupem ověř, že je v popředí správné okno. Je-li obrazovka zamčená, zkoušky se vstupem vynech a nahlas je jako neověřené. Ke každému bodu ulož snímek:
>    - přetáhni soubory a složku z Průzkumníka přímo nad seznam a vytvoř ZIP,
>    - přetáhni vzniklý ZIP nad seznam v Rozbalit, rozbal ho a porovnej obsah s původními soubory podle SHA-256,
>    - spusť balení velkého souboru, zruš ho a ověř, že po něm nezůstal neúplný ZIP,
>    - ulož zkušební profil a smaž ho: jednou odmítni, jednou potvrď,
>    - projdi okno jen klávesnicí,
>    - zapni vysoký kontrast Windows, udělej snímky čtyř stránek a vrať původní nastavení, i když něco selže.
>    Volání obsluhy přetažení přímo z kódu se nepočítá jako ověření. Co se skutečným vstupem nepodaří, napiš jako neověřené.
> 6. Chyby uvnitř rozsahu oprav na této větvi, znovu spusť jen neúspěšné testy, commitni a pushni. Je-li nutná změna mimo `src/Modules/ArchiveTool/UI` a testy Singularity, zastav se a zeptej se.
> 7. Doplň výsledky do části Stav předání, pushni je a nahlas je i s cestou ke kandidátovi a vzorkům. STOP: sloučení a vydání až po mém souhlasu.

Radim kandidáta zkoušet nemusí. Ručně zkusí jen to, co agent nahlásí jako neověřené.
