# Memoir 0.2.1: opravy po nezávislém review

**Rozsah, testy, akceptaci a číslování schválil Radim 26. 12. 2026.** **Vydáno 26. 12. 2026 jako Memoir 0.2.1** a sloučeno do `main`, viz [Stav předání](#stav-předání).

Ověřeno 26. 12. 2026 na `main` 945c8c0 (kód Memoiru je shodný s vydanou verzí 0.2.0).

## Co z review platí

| Nález | Výsledek | Jak ověřeno |
|---|---|---|
| A1 Vložení formátovaného obsahu nebo obrázku | **Popsané cesty neplatí.** Textové pole má přetahování ve výchozím stavu vypnuté a přetažený obsah odmítá. Vlastní nabídku pravého tlačítka nemá, takže na Domů se žádná položka Vložit neukáže. Zbývá pojistka: jiné cesty vložení než Ctrl+V a Shift+Insert (například Ctrl+Shift+V) aplikace sama nehlídá. | Čtení zdroje WinForms 10.0.16, výchozí hodnoty ověřeny spuštěním. Ctrl+Shift+V na Windows neověřeno. |
| A2 Enter uprostřed položky checklistu jsou dva kroky Zpět | **Platí.** „Drevo“ se rozdělí na „Dr“ a „evo“, jedno Zpět nechá jen „Dr“. Když se pak píše dál, text „evo“ je pryč. U právě napsané položky ho nevrátí ani další Zpět. Spojení položek klávesou Backspace je v pořádku, je to jeden krok. | Spuštěno |
| A3 Zpět na Domů u textové poznámky | **Platí.** Domů používá vlastní historii textového pole, a ne historii stránky. Po Zpět na Domů a přechodu do Memoiru už Znovu nefunguje. Ctrl+Shift+Z na Domů nedělá nic ani u checklistu. | Spuštěno, zkratka čtením kódu |
| A4a Pořadí stránek v datech se liší od stromu | Platí, ovlivní jen pořadí výsledků hledání a připnutých poznámek. | Čtení kódu |
| A4b Nová poznámka za hranicí nástěnky | **Platí, ale jen výjimečně** (velmi široká poznámka až na okraji 50 000). Pak se ale přestane ukládat celý Memoir. | Spuštěno |
| A4c Sbalená větev s otevřenou stránkou se po startu rozbalí | Platí, kosmetické. | Čtení kódu |
| A4d Znovu vrátí prázdnou položku checklistu | Platí, kosmetické. | Spuštěno |
| A4e Změna samotného nadpisu přepíše text poznámky | **Platí zčásti.** Text se přepíše, běžné formátování v pokusu zůstalo. Skutečná ztráta hrozí u poznámky s nečitelným formátováním a u barev mimo paletu ze starších verzí. | Spuštěno, barvy čtením kódu |
| A4f Paměť historie | Jen poznámka, bez opravy. | Převzato z review |

**Navíc nalezeno:** v checklistu s 500 položkami (maximum) Enter uprostřed textu smaže zbytek položky a novou nevytvoří. Spuštěno. Patří ke stejnému místu jako A2.

Spuštění proběhlo v cloudu pod Wine v dočasné kopii, ne na Windows. U A3 a A4e bylo v kopii vypnuto přebarvování textu, které Wine neumí.

## Rozsah 0.2.1

1. **A2:** Enter uprostřed položky je jeden krok Zpět. Při 500 položkách Enter nic nezmění.
2. **A3:** Ctrl+Z, Ctrl+Y a Ctrl+Shift+Z na Domů jdou přes historii stránky, stejně pro text, nadpis i checklist. Zpět na Domů nikdy nezmění poznámku, kterou uživatel právě neupravuje.
3. **A4e:** změna samotného nadpisu nepřepíše uložený text ani formátování.
4. **A4b:** nová poznámka se vždy vejde do povolené plochy.
5. **A1, pojistka:** každé vložení do textu poznámky vloží jen prostý text, ať přijde jakoukoli cestou. Zákaz přetahování se potvrdí testem.

V nápadech v ROADMAP zůstávají A4a, A4c, A4d a A4f.

Mimo rozsah: změna formátu dat nebo záloh, obrázky, nové funkce, zásahy mimo modul Memoir.

## Testy

- Nové testy: rozdělení položky a jedno Zpět i Znovu; Zpět a další psaní bez ztráty textu; 500 položek; Zpět na Domů a Znovu v Memoiru pro text, nadpis i checklist; všechny tři zkratky; dvě připnuté poznámky z jedné stránky; opakované Zpět na Domů neodstraní ani neposune nově vytvořenou připnutou poznámku; změna nadpisu nechá text beze změny; nová poznámka na okraji a úspěšné uložení; formátovaný text a obrázek ve schránce přes všechny cesty vložení.
- Celá sada `--memoir`. Plná regrese se se souhlasem Radima vynechává, mění se jen modul Memoir.
- Ručně na Windows: Ctrl+V, Ctrl+Shift+V, Shift+Insert, pravé tlačítko a přetažení z Wordu a prohlížeče, v Memoiru i na Domů. Pohled na Domů a checklist ve světlém i tmavém režimu.
- Skutečný monitor se 125 nebo 150 % zůstává neověřený.

## Akceptace

- [x] Jedno Zpět po rozdělení položky vrátí původní text a žádné další psaní ho neztratí.
- [x] Zpět a Znovu fungují stejně na Domů i v Memoiru a navazují na sebe.
- [x] Do poznámky se nedostane formátovaný obsah ani obrázek a prostý text se vkládá dál.
- [x] Změna nadpisu nemění text poznámky.
- [x] Nová poznámka nikdy nezablokuje ukládání.
- [x] Data a zálohy z 0.2.0 fungují beze změny.

## Číslování

| Verze | Obsah |
|---|---|
| **0.2.1** | Jen tyto opravy |
| **0.3.0** | Chytřejší checklist, výběr více poznámek a zarovnání, zoom nástěnky (dosud pracovně 0.2.1) |
| **0.4.0** | Obrázky, přílohy a tabulky (dosud 0.3.0) |
| **0.5.0** | Štítky, odkazy a šablony (dosud 0.4.0) |
| **0.6.0** | Propojení s Calendarem (dosud 0.5.0) |

Důvod: podle pravidel projektu mají opravy zvýšit poslední číslo a nové funkce prostřední. Přepínač u checklistu navíc nejspíš přidá údaj do uložených dat.

## Zadání pro agenta ve VS Code

**Před začátkem**

- Přečíst AGENTS.md a tento plán. Ověřit, že na PC neběží jiná práce.
- Pracovat na větvi `fix/memoir-0.2.1` z aktuálního `main`. Commit a push jen v rozsahu, který Radim povolí.
- Měnit jen `src/Modules/Memoir`, jeho testy a tento dokument. Je-li nutná jiná část, zastavit se a zeptat.
- Verzi, CHANGELOG, INDEX, ROADMAP a MODULE_VERSIONING neměnit před schváleným vydáním.
- Nejdřív napsat testy, které chyby ukážou na současném kódu, potom opravovat.

**Kde chyby jsou** (řádky k `main` 945c8c0, popis řešení je návrh)

1. **A2**, `ChecklistView.BoxKeyDown`, řádky 262–267: přiřazení `_box.Text` vyvolá `Typed()` (první krok) a `Add` udělá druhý. `MemoirHistory.ItemsChanged` navíc první krok sloučí s předchozím psaním téže položky. Zkrácení položky a vložení nové patří do jednoho `Change` bez parametru `typed`, stejně jako u spojení na řádku 275. Při `MaxItems` klávesu pohltit a nic nezměnit, ani označený text. Předchozí psaní zůstane vlastním krokem.
2. **A3**, `MemoirHomeBoard.ProcessCmdKey`, řádky 127–142: text má dnes nativní Zpět a historie stránky ho vidí jako nové psaní. Textovou kartu vést přes `history.Undo` a `Redo` a předat jí otevřený `NoteBlock`, aby fungovaly nativní kroky. Doplnit Ctrl+Shift+Z a pole nadpisu. Zachovat `Concerns`: když poslední krok patří jiné poznámce, na Domů se nic nestane. `Concerns` musí pro Znovu počítat i s částečně vráceným psaním (`Typing.Partial`), jinak Znovu u textu nenavazuje. Na Domů vracet jen kroky obsahu (`Typing`, `Title`, `Items`), nikdy `Change`: jinak by další Zpět vzalo zpět i vytvoření, posun nebo přesun poznámky a připnutá karta by zmizela. Po kroku obnovit kartu a barvy motivu.
3. **A4e**, `NoteBlock.Commit`, řádky 336–347: `ContentDirty` nerozlišuje nadpis a obsah. Vést zvlášť změnu obsahu a `Rtf` s `Text` zapisovat jen při ní. Pozor na změnu formátu bez změny textu, `RunNative` a `Reload`.
4. **A4b**, `MemoirWorkspace.AddNote`, řádek 239: omezit X a Y na 0 až `MaxPosition`, stejně jako `BlockPlaced`.
5. **A1, pojistka**, `NoteEditor.WndProc`: zachytit `WM_PASTE` (0x302) a `EM_PASTESPECIAL` (0x440) a vložit jen prostý text. Kombinace Ctrl+Shift+V a další zkratky ověřit na Windows, protože je může RichEdit zpracovat bez těchto zpráv. `AllowDrop` a `EnableAutoDragDrop` nechat vypnuté a pokrýt testem.

**Postup:** opravy v pořadí 1 až 5, po každé cílený test. Na konci celá sada `--memoir` a ruční ověření na Windows nad izolovanými daty podle části Testy, výsledky PASS, FAIL nebo NOT RUN. Potom doplnit závěrečný report níže a zastavit se. O sloučení a vydání rozhodne Radim.

## Stav předání

**26. 12. 2026: opravy 1 až 5 jsou hotové a ověřené na větvi `fix/memoir-0.2.1`** (z `main` 4257583). Radim týž den schválil sloučení a vydání jako 0.2.1.

### Co se změnilo

1. **Checklist:** Enter uprostřed položky je jeden krok Zpět. Při 500 položkách neudělá nic, ani s označeným textem. Enter na úplném začátku položky už nic nemění (dřív položku potichu nahradil novou a ztratil odškrtnutí).
2. **Domů:** Ctrl+Z, Ctrl+Y a Ctrl+Shift+Z jdou přes historii stránky pro text, nadpis i checklist. Vracejí jen obsah upravované poznámky. U kroku jiné poznámky nebo u vytvoření, posunu a přesunu se zastaví.
3. **Nadpis:** změna samotného nadpisu nechá uložený text i formátování beze změny.
4. **Nástěnka:** nová poznámka se vždy vejde do povolené plochy.
5. **Vkládání:** každá cesta vloží jen prostý text. Přetahování zůstává vypnuté.

### Zjištěno při práci

- **Ctrl+Shift+V a Ctrl+Shift+Insert ve verzi 0.2.0 na Windows opravdu vkládají formátovaný text.** Nález A1 tedy zčásti platil. Opraveno v bodu 5.
- **Poznámka s useknutým RTF shodila otevření Memoiru i Domů.** Editor pro ni hlásí jiný typ chyby, než kód čekal. Teď se otevře s prostým textem. Oprava je jeden řádek v `NoteBlock.Load`, v zadání výslovně nebyla.

### Testy

| Co | Výsledek |
|---|---|
| Celá sada `--memoir` před změnou | 36 z 36 |
| Celá sada `--memoir` po opravách, včetně 9 nových testů `MEM-021` | **45 z 45** |
| Nové testy na původním kódu | 8 z 9 selže. Devátý (opakované Zpět na Domů neodstraní poznámku) hlídá riziko nového řešení, na starém kódu prochází. |
| Data a zálohy z 0.2.0 | PASS, součást sady (schéma 1 a 2, záloha a obnova). Formát dat se neměnil. |

Plná regrese se podle zadání nespouštěla, změnil se jen modul Memoir a jeho testy.

### Ruční ověření na Windows 11, 100 %

Samostatné sestavení nad izolovanými daty. Skutečnou myš a klávesnici ovládal skript, výsledek se četl z uloženého souboru a ze snímků.

| Co | Memoir | Domů |
|---|---|---|
| Ctrl+V, Ctrl+Shift+V, Shift+Insert a Ctrl+Shift+Insert z Wordu a Edge (text s formátováním a obrázkem) | PASS | PASS |
| Pravé tlačítko: žádná položka Vložit, nic se nevloží | PASS | PASS |
| Přetažení z Wordu a Edge se odmítne (stejné tažení do jiného okna text vložilo) | PASS | PASS |
| Enter uprostřed položky, jedno Ctrl+Z, jedno Ctrl+Y | PASS | PASS |
| Zpět na Domů a Ctrl+Y v Memoiru | PASS | PASS |
| Vzhled Domů a checklistu, světlý i tmavý režim | PASS | PASS |
| Skutečný monitor se 125 nebo 150 % | NOT RUN | NOT RUN |

### Známá omezení

- Po Zpět na rozdělené položce skončí psaní a označí se následující řádek. Kosmetické, zapsáno v drobných nálezech v [ROADMAP](ROADMAP.md).
- Když schránku v okamžiku vložení drží jiný program, nevloží se nic a vložení je potřeba zopakovat. Platilo i dřív. Test vkládání kvůli tomu pokus opakuje.

**Sestavení k vydání:** `artifacts/current` sestaveno 26. 12. 2026 z `main` (1837b30). Spuštěno nad izolovanými prázdnými daty: Memoir se otevře a stavový řádek ukazuje `Memoir · v0.2.1`. Plná regrese nespuštěna podle zadání.

**Další krok:** žádný povinný. Memoir 0.3.0 začne na pokyn Radima. Na jiném počítači je potřeba nové sestavení.
