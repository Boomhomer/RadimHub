# Mastermind RH-065 — nezávislé review Claude

Pracovní dokument · 9. 12. 2026 · posuzovaná verze: [MASTERMIND_RH065.md](MASTERMIND_RH065.md) (stav 8. 12. 2026)

Tento dokument plní bod „Nezávislé review Claude“ z § 10 specifikace. Obsahuje doporučení, nikoli schválená rozhodnutí. Nemění schválené principy ani rozsah a není souhlasem se zahájením MM-A nebo implementace. Doporučení se do specifikace přenášejí až po společném vyhodnocení s uživatelem, a to jednotlivě.

## 1. Shrnutí

Jako produktová specifikace je dokument kvalitní. Hranice jsou jasně vymezené (nejde o CAD, CRM ani plánovač) a bezpečnost je promyšlená: validace ZIP, žádné automatické spouštění příloh, atomický zápis, ochrana originálu. Důsledně se odlišují schválené principy od technických detailů pro MM-A. Architektonické principy v § 7 jsou správné: model oddělený od UI, jedna geometrie pro editor i export a jednotný příkazový systém.

Hlavní riziko je **rozsah**, ne technologie. Souhrn schváleného rozsahu odpovídá plnohodnotnému konkurentovi Xmindu: 6 struktur s kombinováním po větvích, více listů, více dokumentů, knihovna se skupinami, archivem a košem, 10 rodin motivů, galerie šablon, knihovna ikon, callouty, odkazy mezi dokumenty a 7 exportních formátů. Odhad 8/10 je podhodnocený. Bez explicitního rozdělení na vlny hrozí, že agenti budou implementovat vše označené jako „schváleno“ a první použitelný výsledek přijde pozdě.

## 2. Doporučení před uzavřením specifikace 1.0

Body R2–R4 rozhodují o datovém kontraktu. Dodatečná změna by vyžadovala nekompatibilní migraci, proto je doporučeno rozhodnout je před MM-A.

| ID | Doporučení | Priorita |
|---|---|---|
| R1 | Rozdělit rozsah na vlny V1 / V1.x / později | Vysoká |
| R2 | Vyřešit kolizi s limity RH-050 | Vysoká |
| R3 | Hierarchie jako plochý seznam uzlů | Vysoká |
| R4 | Neměnný dokumentový model | Vysoká |
| R5 | SkiaSharp jako hlavní kandidát rendereru | Vysoká |
| R6 | Formátování textu na úrovni uzlu ve V1 | Střední |
| R7 | Jeden tidy-tree algoritmus pro stromové struktury | Střední |
| R8 | Ruční pozice jako posun vůči layoutu | Střední |
| R9 | Autosave přes žurnál, ne přepis celého kontejneru | Vysoká |
| R10 | Knihovna map jako pohled na složky | Střední |

### R1 — Vlny V1 / V1.x / později

Ke každé funkci ve specifikaci doplnit sloupec s vlnou. Navržený rozsah V1 jako první použitelný vertikální řez:

- jeden list, struktury Mind Map a Logic Tree,
- přidání, editace, mazání, drag/drop a sbalení uzlů, Undo/Redo,
- styl uzlu a mapy, 2–3 tovární motivy,
- uložení a otevření `.mmind`, autosave a zotavení,
- export PNG.

Do V1.x zařadit listy, vztahy, ohraničení, souhrny, callouty, zbývající struktury a exporty SVG/PDF. Později knihovnu se skupinami, galerii šablon, rozšířenou knihovnu motivů a ikon, více otevřených dokumentů a odkazy mezi dokumenty.

Bloky MM-A až MM-G jsou nyní členěny po vrstvách (model, editor, layout, styly…), takže první použitelný stav vznikne až po několika blocích. Doporučeno přeuspořádat je do funkčních řezů, z nichž každý končí spustitelným a vizuálně kvalifikovaným stavem. Zvážit rozdělení RH-065 na více RH-ID: jádro, rozšířené objekty, knihovna a šablony. Odhad 8/10 pak dává smysl pro jádro.

### R2 — Kolize s limity RH-050

Ověřeno v `src/RadimHub.Backup/BackupFormat.cs`: `BackupLimits.PayloadBytes` je 32 MB na komponentu, `DocumentBytes` 64 MB na celou zálohu a formát je JSON. Mapy s obrázky a přílohami se do toho nevejdou. Specifikace (§ 6, § 10) tento bod zmiňuje jako „ověřit“. Je potřeba vybrat jednu ze dvou variant:

- **a)** Záloha verze 2 s binárními položkami; `.mmind` soubory jsou v záloze uložené vcelku.
- **b)** Komponenta Mastermindu ukládá do zálohy jen index a metadata, `.mmind` soubory se zálohují jako soubory mimo JSON. Cokoli nad limit se vynechá s jasným upozorněním, nikdy tiše.

### R3 — Plochý seznam uzlů

V JSON listu ukládat uzly jako plochý seznam se `id`, `parentId` a pořadovým klíčem, nikoli jako vnořený strom. Důvody:

- `BackupLimits.JsonDepth = 48`, zatímco specifikace připouští „libovolnou rozumně omezenou hloubku“; vnořený strom by narazil na limit parseru.
- Přesun větve je změna jednoho `parentId`.
- Jednodušší validace cyklů, diffy, Undo a přemapování ID při kopírování.

### R4 — Neměnný dokumentový model

Stejný princip jako v Kalendáři: dokument jako neměnná hodnota, uzly v `ImmutableDictionary` (strukturální sdílení), každý příkaz z § 7.5 vrací novou verzi dokumentu. Přínosy:

- Undo/Redo je zásobník předchozích verzí bez inverzních operací.
- Hromadná změna je přirozeně jeden krok (§ 5.8).
- Podmínka „zastaralý výsledek výpočtu nepřepíše novější stav“ (§ 7.4) se splní porovnáním verze dokumentu.
- Autosave a export pracují nad konzistentním snímkem bez zamykání.
- Model, příkazy a layout lze testovat bez UI (§ 7.6).

### R5 — Renderer

SkiaSharp je oprávněný hlavní kandidát. Zásadní argument specifikace zatím neuvádí: Skia vykreslí **stejným kreslicím kódem** obrazovku (`SKControl` ve WinForms), PDF (`SKDocument`) i SVG (`SKSvgCanvas`). Tím přímo splňuje požadavek na shodnou geometrii editoru a exportu (§ 7.2).

| Kandidát | Hlavní slabina |
|---|---|
| GDI+ | Chybí export PDF/SVG, slabší vyhlazování a práce s transformacemi |
| Direct2D | Chybí export PDF/SVG, náročné interop z .NET |
| WPF v ElementHost | Problémy airspace a DPI, druhý UI framework v Shellu |

Prototyp MM-A zaměřit na: velikost nativní knihovny v portable win-x64 balení (vzor existuje u Magick.NET), měření a vykreslení české diakritiky, DPI 100–200 %, plynulost zoom/pan na reprezentativní mapě a vkládání fontů do PDF.

### R6 — Formátování textu

Formátování části textu uvnitř uzlu (jedno tučné slovo, více barev) vyžaduje vlastní engine pro rozvržení bohatého textu na plátně, a to je samostatný velký projekt. Pro V1 doporučeno formátování na úrovni celého uzlu. Bohatý text ponechat v poznámkách v pravém panelu, kde lze použít hotový ovládací prvek nebo Markdown. Inline editaci řešit překryvným textovým polem nad uzlem, ne vlastním editorem na plátně. Tím se zároveň uzavírá otevřený bod „přesná granularita formátování“ z § 2.1.

### R7 — Algoritmus rozložení

Mind Map, Logic Tree, Org Chart i radiální variantu lze pokrýt jedním algoritmem „tidy tree“ pro uzly proměnné velikosti (Walker s lineární úpravou dle van der Ploega) s parametrem orientace. Mind Map jsou dva stromy (vlevo a vpravo od kořene). Časová osa a rybí kost dostanou vlastní jednoduchý layout, volná struktura žádný. Kombinování ve V1 omezit na změnu orientace podstromu v rámci stromové rodiny; časovou osu a rybí kost povolit pouze na kořeni. Úplnou matici kompatibility (§ 3.2) rozhodnout až po prototypu.

### R8 — Ruční pozice

V automatických strukturách ukládat ruční úpravu jako posun vůči vypočtené pozici, nikoli jako absolutní souřadnici. Úprava pak přežije nové rozložení a výrazně se omezí konflikt mezi automatickým layoutem a ruční pozicí (§ 3). Absolutní souřadnice pouze ve volné struktuře a u volných uzlů.

### R9 — Autosave a velké kontejnery

Pokud `.mmind` obsahuje přílohy o stovkách MB, atomický přepis celého ZIP kontejneru při každém autosave je nepoužitelný, zvlášť na NAS a přenosných discích (§ 6.7). Doporučeno:

- Autosave zapisuje pouze změněná JSON data do souboru pro obnovu (žurnál) vedle dokumentu nebo v datech aplikace.
- Plné uložení `.mmind` probíhá při Ctrl+S, zavření dokumentu nebo v delším intervalu.
- Binární prostředky v ZIP ukládat bez komprese (stored), aby se při uložení kopírovaly streamem.
- Stanovit limit velikosti jedné přílohy a celého dokumentu; větší soubory nabídnout jako odkaz.

### R10 — Knihovna map

Rozlišení „interně spravovaný dokument“ a „odkaz na externí dokument“ (§ 6.1, § 6.5) zavádí dva modely identity a dvě sady pravidel pro koš, archiv a zálohu. Jednodušší alternativa: všechny mapy jsou obyčejné `.mmind` soubory ve složkách (lokálních i síťových), knihovna je pohled na zvolené složky s indexovou cache miniatur a metadat. Skupiny odpovídají složkám, štítky a oblíbené jsou v indexu, koš je koš Windows. Tím odpadne velká část § 6.5 a zjednoduší se R2.

## 3. Drobnější poznámky

- **Ikony:** prověřit sady Lucide (ISC), Tabler Icons (MIT) a Material Symbols (Apache 2.0) — vektorové, konzistentní, s licencí umožňující vkládání do dokumentů. Licence ověřit v MM-A.
- **Klávesnice:** Tab a šipky ve WinForms standardně zachytává navigace mezi ovládacími prvky; plátno je musí převzít přes `IsInputKey` nebo `ProcessCmdKey`. Doplnit cílený test, včetně Enter při inline editaci (potvrzení textu vs. nový sourozenec).
- **Formát `.mmind`:** schéma zmrazit až po prvním vertikálním řezu, ne naslepo na začátku MM-A. Verzování formátu (§ 6.6) pozdější migraci umožňuje, ale před prvním uživatelským dokumentem je změna zdarma.
- **Fonty:** u exportu PDF/SVG ověřit vkládání podmnožin systémových fontů a fallback pro chybějící font (§ 4.2).

## 4. Závěr

Principy specifikace doporučuji ponechat. Rozsah V1 výrazně zúžit podle R1. Body R2–R4 a R9 rozhodnout před zahájením MM-A, protože určují datový a souborový kontrakt. Po vyhodnocení tohoto review aktualizovat § 8 (bloky a odhady) a § 10 specifikace.

## Stav předání

- Dokončeno: review specifikace ze stavu 8. 12. 2026, ověření limitů RH-050 v kódu a hranic projektů v `ARCHITECTURE.md`.
- Neověřeno: žádný prototyp ani měření; doporučení k rendereru, layoutu a autosave jsou odborný odhad k ověření v MM-A.
- Další krok: společné vyhodnocení s uživatelem, rozhodnutí R1–R4 a R9, poté zapracování do `MASTERMIND_RH065.md`.
