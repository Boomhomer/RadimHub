# Cookbook 0.1.0 — převod aplikace MyCookbook

**Projekt:** Boomhomer/RadimHub · nový modul Cookbook (navržené technické ID `Cookbook`)  
**Stav:** audit původní aplikace hotov 26. 12. 2026; rozsah, testy a akceptaci **schválil Radim 26. 12. 2026**; kód nezahájen, jeho zahájení vyžaduje samostatný pokyn.  
**Pořadí (rozhodl Radim 25. 12. 2026):** nejdřív [společný katalog ikon](ICON_CATALOG_PLAN.md), potom Cookbook. Katalog je od 26. 12. 2026 hotový (Controls 0.7.0), Cookbook na nic dalšího nečeká. Priorita vůči ostatním modulům neurčena.  
**Zdroje:** původní aplikace MyCookbook 0.11.1 (soukromý repozitář, commit `65a6440`), [AGENTS.md](../AGENTS.md), [standard UI](MODULE_DESIGN_GUIDELINES.md), [úložiště](DATA_STORAGE.md), [Backup V2](BACKUP_FORMAT_V2.md).

Nahrazuje dřívější návrh `MYCOOKBOOK_ROADMAP.md` se 16 bloky CB-00 až CB-15. Modul se jmenuje jen **Cookbook** (rozhodnutí Radima 25. 12. 2026); MyCookbook je název původní aplikace.

**Značení:** **[O]** ověřeno v kódu. **[P]** předpoklad, který je nutné potvrdit. Původní aplikace nebyla při auditu spuštěna a skutečná data uživatele nebyla čtena.

## 1. Záměr a scénář

Osobní kuchařka přímo v RadimNexusu místo samostatné aplikace ve Flutteru:

1. Radim v původní aplikaci uloží zálohu do JSON a v Cookbooku ji jednou načte.
2. Najde recept podle názvu, štítku nebo kolekce, nastaví porce a vidí přepočtené suroviny a nutriční hodnoty.
3. Vaří podle kroků v režimu vaření.
4. Přidá nebo upraví recept včetně fotografie.

Jeden uživatel, Windows, jednotky až nižší stovky receptů **[P]**. Skutečný počet receptů a objem fotografií zjistí zkušební načtení v bloku CB-A.

## 2. Co původní aplikace umí [O]

| Oblast | Zjištění |
| --- | --- |
| Recept | název, popis, porce, čas přípravy a vaření, výsledná hmotnost, stav (Chci zkusit, Ověřeno, Oblíbené), štítky, poznámky |
| Suroviny v receptu | volný text, nebo množství + jednotka + název + poznámka; pojmenované sekce; vazba na surovinu z databáze, nebo ruční nutriční hodnoty |
| Postup | kroky s textem, tipem a sekcí |
| Kolekce | název, popis, pořadí, ikona (12 voleb) a barva (9 voleb); recept může být ve více kolekcích |
| Databáze surovin | 8 nutričních hodnot na 100 g, 100 ml nebo kus, aliasy, zdroj údajů, archiv, přes 100 kategorií, které sdílejí necelých 30 ikon |
| Fotografie | více na recept, jedna hlavní; JPG, PNG a WebP uložené v původní velikosti jako soubory |
| Přepočet porcí | jen zobrazení, 1 až 99 porcí, uložený recept se nemění |
| Nutriční hodnoty | celkem, na porci a na 100 g; neúplné suroviny se nezapočítají a ukáže se pokrytí |
| Režim vaření | jeden krok na obrazovku, označení hotových kroků, zobrazení surovin |
| Ostatní | hledání v názvu, popisu, stavu a štítcích; import surovin z CSV; dvě šablony detailu; vlastní motivy; JSON záloha; volitelná vlastní složka dat |

Plánování vaření, nákupní seznam ani minutky aplikace nemá. Dnešní popis karty „plánování vaření“ proto neodpovídá.

### Data

- SQLite, schéma 11, tabulky `recipes`, `ingredients`, `cooking_steps`, `collections`, `recipe_collections`, `recipe_images`, `food_items`. Fotografie leží vedle databáze.
- **Záloha JSON je úplná:** formát `mycookbook_backup`, verze 1 až 3. Verze 3 obsahuje recepty, kolekce, vazby, suroviny i fotografie (Base64). Neobsahuje jen nastavení vzhledu.
- Starší zálohy nemají fotografie (verze 1) a mohou postrádat suroviny. Názvy polí nejsou jednotné: kolekce používají `sort_order`, recepty `createdAt`.
- Pokud na disku chybí jediná fotografie, export celé zálohy skončí chybou.

### Chyby, které se nemají převzít

| Zjištění v původním kódu | Návrh pro Cookbook |
| --- | --- |
| Hodnoty „na kus“ se násobí množstvím bez ohledu na jednotku, takže 200 g znamená 200 kusů | započítat jen bez jednotky nebo s jednotkou ks; jinak ukázat jako nezapočítané |
| Režim vaření ukazuje původní množství, ne přepočtené porce | převzít zvolený počet porcí z detailu |
| Režim vaření nepočítá s receptem bez kroků | bez kroků ho nenabízet |
| Obnova ze zálohy smaže fotografie dřív, než ověří nové | import nejprve vše ověří a teprve potom zapíše |

Oprava hodnot „na kus“ může u některých receptů změnit součet proti původní aplikaci. Import takové recepty vypíše.

## 3. Rozsah 0.1.0

### Nutné

| Položka | Zdůvodnění |
| --- | --- |
| Načtení zálohy JSON verze 1 až 3 se souhrnem před zápisem | bez dat nemá modul smysl |
| Seznam receptů, hledání, kolekce, oblíbené, stav a štítky | každodenní použití |
| Detail s fotografiemi, přepočtem porcí a nutričními hodnotami | jádro původní aplikace |
| Editor receptu, kolekcí a surovin | jinak je modul jen prohlížeč |
| Režim vaření | jádro původní aplikace |
| Záloha a obnova přes Backup V2 | ochrana dat, pravidlo pro všechny moduly |
| Artwork a ikona modulu | [standard UI](MODULE_DESIGN_GUIDELINES.md) |

### Odloženo, nápady se uchovávají

- **0.2.0:** import surovin z CSV se šablonou, export zpět do JSON původní aplikace, druhá šablona detailu.
- **Nápady bez zařazení:** nákupní seznam z receptů, plánování vaření v Calendar, minutky v režimu vaření, sdílená složka dat pro dva počítače, tisk receptu, import receptu z webu.

### Nepřevádí se

- Vlastní barevné motivy a přepínač emoji: vzhled řídí RadimNexus a [katalog ikon](ICON_CATALOG_PLAN.md).
- Volitelná složka dat a zámek pro střídání počítačů, viz rozhodnutí R3.

## 4. Technické řešení

### Úložiště: jeden soubor SQLite včetně fotografií (schváleno)

`Modules/Cookbook/cookbook.db`, fotografie jako data v databázi.

- Obnova Backup V2 přijme nejvýš **64 souborů v jedné složce** **[O]** (`CollectionSnapshot`). Fotografie po jednom souboru by limit brzy překročily. Heritage to obchází samostatnou zálohou médií, což je pro kuchařku zbytečně rozsáhlé.
- Jeden soubor znamená jeden bezpečný zápis, jednu položku zálohy a žádné ztracené fotografie.
- `Microsoft.Data.Sqlite` už aplikace používá v Synapse **[O]**, nová knihovna nepřibude.
- Režim žurnálu `DELETE`, aby po uzavření databáze nezůstaly vedlejší soubory. Zápisy procházejí `RecoveryLifecycle.EnterWriter`.

Alternativa JSON (jako Memoir) je jednodušší na čtení, ale fotografie neřeší: JSON payload komponenty smí mít v Backup V2 nejvýš 1 MiB **[O]** (`V2/Manifest.cs`). Dřívější údaj 64 a 32 MiB patřil formátu V1.

Schéma vychází ze schématu 11 původní aplikace a zachová ID receptů, kolekcí, surovin a fotografií. Odvozené `normalized_name` se počítá znovu.

### Záloha v Backup V2 (pro CB-D)

- Databáze vstoupí jako **binární soubor**, ne jako JSON. Payload komponenty ponese jen malý popis. Archiv smí mít nejvýš 10 GiB, výchozí celkový limit plánu Kompletní je 30 GiB **[O]**.
- Adaptér se registruje přes `BackupAdapter.WithFiles` a obnova přes `ICollectionTransactionTarget`, jako u Heritage a Mastermindu **[O]**. Obnova v tomto vzoru vymění celou složku, proto by databáze měla ležet ve vlastní podsložce a nastavení mimo ni **[P]**.
- Soubor musí být konzistentní snímek pořízený zálohovací funkcí SQLite, ne kopie otevřené databáze ([pravidlo pro SQLite](BACKUP_FORMAT_V2.md)). Cookbook bude první modul, který v Backup V2 zálohuje celou databázi, proto má CB-D ověřit schéma, integritu, souběh a návrat zpět.
- Automatické zálohy: plán **Konfigurační** binární komponenty nedovoluje **[O]**, takže recepty ani fotografie v něm nebudou. Budou v plánu **Kompletní** a ve **Vlastním**, pokud v něm uživatel Cookbook vybere. Ruční záloha je obsáhne vždy, když je Cookbook vybraný.

### Fotografie

Při vložení i importu zmenšit na nejvýš 2048 px delší strany přes stávající `RadimHub.ImageProcessing`, protože každá záloha, která obsahuje Cookbook, ponese všechny fotografie. Originály zůstávají v původní složce a v záloze JSON. Skutečný objem ukáže CB-A; pokud bude malý, lze ponechat originály.

### Import

- Soubor JSON se jen čte. Původní databáze ani složka se neotevírají.
- Nejdřív kontrola: formát, verze, jedinečná ID, platné vazby, dekódovatelné fotografie. Souhrn ukáže počty, vynechané položky a recepty se změnou nutričních hodnot.
- Zápis proběhne v jedné transakci do nové databáze a teprve po ověření počtů se použije. Do neprázdného Cookbooku se v 0.1.0 neimportuje; nabídne se pouze úplné nahrazení po potvrzení a ochranné kopii.
- Fotografie v Base64 se zpracují postupně, ne celé v paměti.

### Rozdělení kódu

`src/Modules/Cookbook/` s částmi `Data` a `UI` jako Memoir. Datová část a výpočty bez závislosti na UI, aby šly testovat. Společné části se mění jen registrací: `ShellComposition`, `HubComponents`, `PlannedModules`, `HubHome`, popisky a obnova v `BackupV2` (`V2Page`, `RestorePage`, `V2Live`), `RadimHub.Shell.csproj` (odkaz a changelog), `ModuleIdentity`, `ArtworkPalette`, `HubDrawing`, zpřístupnění interních typů v `RadimHub.Backup.csproj` a `RadimHub.Restore.csproj`, `RadimHub.slnx` a registrace testů v `tests/RadimHub.Tests/Program.cs`. Seznam odpovídá zapojení Mastermindu a Singularity, přesný rozsah potvrdí implementace.

### Přejmenování karty

Dnešní karta MyCookbook je v `PlannedModules.cs`, na dvou místech `HubHome.cs` a ve dvou kontrolách `RadimNexusTests.cs` **[O]**. Změna:

- název i ID `MyCookbook` → `Cookbook`; pod starým ID žádná data neexistují,
- popis „Správa receptů a plánování vaření.“ → „Recepty, suroviny a režim vaření.“

Je to drobná samostatná úprava, může jít s kterýmkoli schváleným vydáním Shellu. Kartu po registraci skutečného modulu nahradí modul se stejným ID.

## 5. Ikony obsahu pro katalog (IK-D)

Cookbook si kreslí jen vlastní identitu. Obsahové ikony bere z [katalogu](ICON_CATALOG_PLAN.md); obecné (hledat, přidat, upravit, smazat, složka, obrázek, čas, hvězda, štítek, archiv, import, export) jsou v první dávce. Druhá dávka obsahuje **35 ikon**, všechny jsou od 26. 12. 2026 v `IconCatalog`:

| Skupina | Navržená ID |
| --- | --- |
| Živočišné (7) | `food-meat`, `food-poultry`, `food-fish`, `food-seafood`, `food-egg`, `food-dairy`, `food-cheese` |
| Rostlinné (6) | `food-vegetable`, `food-potato`, `food-mushroom`, `food-fruit`, `food-legume`, `food-nut` |
| Obilné (4) | `food-bread`, `food-grain`, `food-rice`, `food-pasta` |
| Dochucení a pečení (6) | `food-oil`, `food-spice`, `food-herb`, `food-sauce`, `food-baking`, `food-sweet` |
| Trvanlivé a nápoje (5) | `food-jar`, `food-frozen`, `food-drink`, `food-coffee`, `food-alcohol` |
| Vaření (7) | `food-recipe`, `food-pot`, `food-oven`, `food-airfryer`, `food-temperature`, `food-scale`, `food-servings` |

Více než 100 kategorií surovin se na tyto ikony namapuje; název kategorie zůstává. Ikony kolekcí: rýže → `food-rice`, slowcooker a polévka → `food-pot`, zdravé → `food-herb`, hubnutí → `food-scale`, protein → `food-meat`, dezert → `food-sweet`, snídaně → `food-coffee`, večeře → `food-servings`; složka a hvězda jsou obecné. Nákupní košík počká na nákupní seznam.

## 6. Vizuální identita

Radim 26. 12. 2026 vybral motiv **A Hrnec** v barvě Bazalka. Závazná geometrie, paleta a SVG podklady jsou v [COOKBOOK_ARTWORK](COOKBOOK_ARTWORK.md). Realizace patří do CB-B.

## 7. Bloky

| Blok | Výsledek | Závisí na |
| --- | --- | --- |
| CB-A – data a import | datový model, databáze, výpočty porcí a nutričních hodnot, zkušební načtení zálohy se souhrnem; zatím bez UI | pokyn k zahájení |
| CB-B – prohlížení | modul v Shellu, artwork, seznam, hledání, kolekce, detail s fotografiemi, přepočet porcí | CB-A (ikony IK-B a IK-D jsou hotové) |
| CB-C – úpravy | editor receptu a sekcí, fotografie, kolekce, databáze surovin | CB-B |
| CB-D – dokončení | režim vaření, Backup V2, ostrý import, vizuální kontrola, vydání | CB-C |

Ikony už žádný blok neblokují. Ostrý import skutečných dat a vydání mají vlastní souhlas.

## 8. Ověření a akceptace

**Testovací data:** syntetická záloha s 20 recepty, 5 kolekcemi, 40 surovinami a 10 malými fotografiemi, k tomu malé soubory verze 1 a 2 a tři vadné zálohy. Skutečné recepty a fotografie nepatří do Gitu ani do testů; zkušební načtení skutečné zálohy proběhne jen na počítači uživatele.

**Testy:** po bloku cílené testy do 10 minut, před vydáním dotčené testy Cookbooku, Domů a Backup V2 do 15 minut bez sestavení. Zátěžové testy se nenavrhují. Kompletní regresi před finálním vydáním [AGENTS.md](../AGENTS.md) vyžaduje; tento plán ji do rozpočtu nezahrnuje, proto před vydáním Radim výslovně rozhodne, zda proběhne, nebo schválí výjimku. Vizuální kontrola: světlý a tmavý motiv, 100 % a 150 % DPI, malé a maximalizované okno, dlouhé názvy.

**Hotovo, když:**

- [ ] Záloha z původní aplikace se načte a počty receptů, kolekcí, surovin a fotografií souhlasí se souhrnem.
- [ ] Vadná záloha nezmění stávající data.
- [ ] Přepočet porcí a nutriční hodnoty odpovídají kontrolním příkladům převzatým z testů původní aplikace, kromě popsané opravy hodnot „na kus“.
- [ ] Recept s fotografií a sekcemi jde vytvořit, upravit, smazat a po restartu zůstane správně.
- [ ] Režim vaření provede celým receptem s přepočtenými porcemi.
- [ ] Záloha Backup V2 a obnova do druhého profilu vrátí recepty i fotografie.
- [ ] Vizuální kontrola je hotová.

Původní aplikace a její data zůstávají beze změny, dokud uživatel sám nerozhodne jinak.

## 9. Rozhodnutí Radima (26. 12. 2026)

| Č. | Otázka | Rozhodnutí |
| --- | --- | --- |
| R1 | Platí rozsah 0.1.0 z § 3, testy a akceptace z § 8? | ano |
| R2 | Databáze v jednom souboru včetně zmenšených fotografií? | ano |
| R3 | Používat kuchařku na dvou počítačích, jak to uměla původní aplikace? | zatím ne; přenos přes zálohu a obnovu, sdílená složka jako nápad do budoucna |
| R4 | Stačí v první verzi jedna podoba detailu? | ano, druhá v 0.2.0 |
| R5 | Který motiv a barva? | A Hrnec, Bazalka |

## Stav předání

- Hotovo 26. 12. 2026: audit kódu, formátu dat a zálohy původní aplikace, tento plán, seznam ikon pro IK-D, výběr a specifikace artworku.
- Nezahájeno: CB-A až CB-D, přejmenování karty. Nic nebylo sestaveno ani testováno.
- Katalog ikon je sloučený, včetně všech 35 ikon pro Cookbook.
- Otevřené: kompletní regrese před vydáním, nebo výjimka (§ 8).
- Další krok: CB-A na pokyn uživatele.
