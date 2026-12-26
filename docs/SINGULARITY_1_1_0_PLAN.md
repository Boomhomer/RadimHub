# Singularity 1.1.0: nové rozložení

**Rozsah, testy a akceptaci schválil Radim 26. 12. 2026**, včetně potvrzení před smazáním profilu a vynechání plné regrese. Vybral variantu A (nastavení vpravo). Kód zatím nevznikl. Vydání a sloučení vyžadují další souhlas.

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
- Použijí se sdílené `FluentSplitButton`, `FluentRadioButton`, `FluentToggle`, `PanelScroll` a `WorkspaceBackdrop`. Sdílené Controls se nemění. Kdyby to bylo nutné, práce se zastaví a vyžádá si souhlas.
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

- [ ] Všechny dnešní funkce jsou dostupné na místě podle tabulky přesunů.
- [ ] Hlavní akce je na každé stránce jen jedna zvýrazněná a je vidět bez posouvání, i v okně 840 × 600.
- [ ] Před spuštěním je vidět, co a kde vznikne, po dokončení výsledek a cesta k němu.
- [ ] Žádný text v panelu ani v tlačítkách není oříznutý při 100 a 150 % DPI.
- [ ] V tmavém režimu není žádná bílá plocha.
- [ ] Profil se smaže až po potvrzení.
- [ ] Dosavadní profily a zálohy fungují beze změny.
- [ ] Radim potvrdí vzhled na skutečných snímcích nebo v kandidátovi.

## Pořadí

Pracuje se vždy jen na jednom modulu. Kde se Singularity 1.1.0 zařadí a kdo ji naprogramuje, určí Radim. Teď je na řadě Memoir 0.2.1.

## Stav předání

- Makety a plán: hotovo 26. 12. 2026.
- Kód, testy, vydání: nezahájeno.
- Schválení rozsahu, testů a akceptace: 26. 12. 2026.
- Další krok: až na Singularity přijde řada, zadání pro agenta, kterého Radim určí.
