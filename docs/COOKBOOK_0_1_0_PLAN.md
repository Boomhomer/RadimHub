# Cookbook 0.1.0 — kuchařka podle aplikace MyCookbook

**Projekt:** Boomhomer/RadimHub · nový modul Cookbook (navržené technické ID `Cookbook`)  
**Stav:** audit původní aplikace hotov 26. 12. 2026; rozsah, testy a akceptaci **schválil Radim 26. 12. 2026**, včetně pozdějšího zjednodušení bez importu (R6). **Vydáno 27. 12. 2026 jako Cookbook 0.1.0 se Shellem 1.2.0** a sloučeno do `main`, viz Stav předání. **Vydáno 27. 12. 2026 také jako Cookbook 0.2.0**, viz Vydání 0.2.0.  
**Pořadí (rozhodl Radim 25. 12. 2026):** nejdřív [společný katalog ikon](ICON_CATALOG_PLAN.md), potom Cookbook. Katalog je od 26. 12. 2026 hotový (Controls 0.7.0), Cookbook na nic dalšího nečeká. Priorita vůči ostatním modulům neurčena.  
**Zdroje:** původní aplikace MyCookbook 0.11.1 (soukromý repozitář, commit `65a6440`), [AGENTS.md](../AGENTS.md), [standard UI](MODULE_DESIGN_GUIDELINES.md), [úložiště](DATA_STORAGE.md), [Backup V2](BACKUP_FORMAT_V2.md).

Nahrazuje dřívější návrh `MYCOOKBOOK_ROADMAP.md` se 16 bloky CB-00 až CB-15. Modul se jmenuje jen **Cookbook** (rozhodnutí Radima 25. 12. 2026); MyCookbook je název původní aplikace.

**Proč úprava:** Radim 26. 12. 2026 sdělil, že původní aplikaci teprve stavěl a žádné recepty v ní nejsou. Není co převádět; původní aplikace slouží jen jako předloha funkcí.

**Značení:** **[O]** ověřeno v kódu. **[P]** předpoklad, který je nutné potvrdit. Původní aplikace nebyla při auditu spuštěna.

## 1. Záměr a scénář

Osobní kuchařka přímo v RadimNexusu místo samostatné aplikace ve Flutteru:

1. Radim založí recept včetně fotografie, surovin a kroků.
2. Najde ho podle názvu, štítku nebo kolekce, nastaví porce a vidí přepočtené suroviny a nutriční hodnoty.
3. Vaří podle kroků v režimu vaření.

Začíná se s prázdnou kuchařkou. Jeden uživatel, Windows, časem jednotky až nižší stovky receptů **[P]**.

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

### Data a výchozí obsah

- SQLite, schéma 11, fotografie jako soubory vedle databáze; záloha do JSON.
- **Suroviny:** připravený soubor obsahuje jedinou položku (kuřecí prsa). Není co přebírat.
- **Ukázkové recepty:** čtyři, sloužily k vyzkoušení aplikace. Nepřebírají se.
- **Výchozí kolekce:** Rýžovar, Airfryer, Slowcooker, Zdravé vaření, Hubnutí a Protein overload. Ty mají smysl i v Cookbooku, viz § 3.

### Chyby, které se nemají převzít

| Zjištění v původním kódu | Návrh pro Cookbook |
| --- | --- |
| Hodnoty „na kus“ se násobí množstvím bez ohledu na jednotku, takže 200 g znamená 200 kusů | započítat jen bez jednotky nebo s jednotkou ks; jinak ukázat jako nezapočítané |
| Režim vaření ukazuje původní množství, ne přepočtené porce | převzít zvolený počet porcí z detailu |
| Režim vaření nepočítá s receptem bez kroků | bez kroků ho nenabízet |

## 3. Rozsah 0.1.0

### Nutné

| Položka | Zdůvodnění |
| --- | --- |
| Seznam receptů, hledání, kolekce, oblíbené, stav a štítky | každodenní použití |
| Detail s fotografiemi, přepočtem porcí a nutričními hodnotami | jádro původní aplikace |
| Editor receptu, kolekcí a surovin | jinak je modul jen prohlížeč |
| Režim vaření | jádro původní aplikace |
| Záloha a obnova přes Backup V2 | ochrana dat, pravidlo pro všechny moduly |
| Artwork a ikona modulu | [standard UI](MODULE_DESIGN_GUIDELINES.md) |

**Užitečné, levné:** nová kuchařka se založí se šesti výchozími kolekcemi z původní aplikace. Jdou přejmenovat i smazat a samy se nevrátí.

### Odloženo, nápady se uchovávají

- **Bez zařazení (původně 0.2.0):** druhá šablona detailu. Import surovin z CSV Radim 27. 12. 2026 zrušil, nahrazují ho základní suroviny, viz níže.
- **Nápady bez zařazení:** načtení zálohy JSON z původní aplikace (formát `mycookbook_backup`, verze 1 až 3; rozbor je v historii tohoto souboru), nákupní seznam z receptů, plánování vaření v Calendar, minutky v režimu vaření, sdílená složka dat pro dva počítače, tisk receptu, import receptu z webu.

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

Schéma je nové (verze 1) a převezme jen to, co Cookbook používá. Nemusí držet názvy, ID ani zdvojená pole původní databáze:

- surovina v receptu je buď volný text, nebo množství, jednotka, název a poznámka,
- databáze surovin nemá pole pro importní dávky; zůstává název, aliasy, kategorie, nutriční hodnoty, poznámka a archiv,
- místo více než 100 kategorií stačí **28**, jedna pro každou potravinovou ikonu v § 5.

### Záloha v Backup V2 (pro CB-D)

- Databáze vstoupí jako **binární soubor**, ne jako JSON. Payload komponenty ponese jen malý popis. Archiv smí mít nejvýš 10 GiB, výchozí celkový limit plánu Kompletní je 30 GiB **[O]**.
- Adaptér se registruje přes `BackupAdapter.WithFiles` a obnova přes `ICollectionTransactionTarget`, jako u Heritage a Mastermindu **[O]**. Obnova v tomto vzoru vymění celou složku, proto by databáze měla ležet ve vlastní podsložce a nastavení mimo ni **[P]**.
- Soubor musí být konzistentní snímek pořízený zálohovací funkcí SQLite, ne kopie otevřené databáze ([pravidlo pro SQLite](BACKUP_FORMAT_V2.md)). Cookbook bude první modul, který v Backup V2 zálohuje celou databázi, proto má CB-D ověřit schéma, integritu, souběh a návrat zpět.
- Automatické zálohy: plán **Konfigurační** binární komponenty nedovoluje **[O]**, takže recepty ani fotografie v něm nebudou. Budou v plánu **Kompletní** a ve **Vlastním**, pokud v něm uživatel Cookbook vybere. Ruční záloha je obsáhne vždy, když je Cookbook vybraný.

### Fotografie

Při vložení se do databáze uloží kopie zmenšená na nejvýš 2048 px delší strany přes stávající `RadimHub.ImageProcessing`, protože každá záloha, která obsahuje Cookbook, ponese všechny fotografie. Původní soubor na disku se nemění ani nemaže.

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

Prvních pět skupin tvoří zároveň 28 kategorií surovin. Ikony kolekcí: rýže → `food-rice`, slowcooker a polévka → `food-pot`, zdravé → `food-herb`, hubnutí → `food-scale`, protein → `food-meat`, dezert → `food-sweet`, snídaně → `food-coffee`, večeře → `food-servings`; složka a hvězda jsou obecné. Nákupní košík počká na nákupní seznam.

## 6. Vizuální identita

Radim 26. 12. 2026 vybral motiv **A Hrnec** v barvě Bazalka. Závazná geometrie, paleta a SVG podklady jsou v [COOKBOOK_ARTWORK](COOKBOOK_ARTWORK.md). Realizace patří do CB-B.

## 7. Bloky

| Blok | Výsledek | Závisí na |
| --- | --- | --- |
| CB-A – data a výpočty | datový model, databáze, výpočty porcí a nutričních hodnot; zatím bez UI | pokyn k zahájení |
| CB-B – recepty | modul v Shellu, artwork, seznam, hledání, detail, přepočet porcí, editor receptu a sekcí | CB-A |
| CB-C – obsah | fotografie, kolekce, databáze surovin, nutriční hodnoty v detailu | CB-B |
| CB-D – dokončení | režim vaření, Backup V2, vizuální kontrola, vydání | CB-C |

Editor je nově už v CB-B, protože bez importu by seznam neměl co zobrazit. Ikony žádný blok neblokují. Vydání má vlastní souhlas.

## 8. Ověření a akceptace

**Testovací data:** vytvoří je test: 20 receptů, 5 kolekcí, 40 surovin a 10 malých fotografií. Skutečné recepty a fotografie nepatří do Gitu ani do testů.

**Testy:** po bloku cílené testy do 10 minut, před vydáním dotčené testy Cookbooku, Domů a Backup V2 do 15 minut bez sestavení. Zátěžové testy se nenavrhují. Kompletní regresi před finálním vydáním [AGENTS.md](../AGENTS.md) vyžaduje; tento plán ji do rozpočtu nezahrnuje, proto před vydáním Radim výslovně rozhodne, zda proběhne, nebo schválí výjimku. Vizuální kontrola: světlý a tmavý motiv, 100 % a 150 % DPI, malé a maximalizované okno, dlouhé názvy.

**Hotovo, když:**

- [x] Nová kuchařka se otevře prázdná, se šesti výchozími kolekcemi; smazaná kolekce se po restartu nevrátí.
- [x] Přepočet porcí a nutriční hodnoty odpovídají kontrolním příkladům převzatým z testů původní aplikace, kromě opravy hodnot „na kus“ (§ 2).
- [x] Recept s fotografií a sekcemi jde vytvořit, upravit, smazat a po restartu zůstane správně.
- [x] Režim vaření provede celým receptem s přepočtenými porcemi.
- [x] Záloha Backup V2 a obnova do druhého profilu vrátí recepty i fotografie.
- [ ] Vizuální kontrola je hotová. (Na Windows hotová při 100 %; skutečné měřítko 150 % na Windows neověřeno.)

Původní aplikace zůstává beze změny.

## 9. Rozhodnutí Radima (26. 12. 2026)

| Č. | Otázka | Rozhodnutí |
| --- | --- | --- |
| R1 | Platí rozsah 0.1.0 z § 3, testy a akceptace z § 8? | ano |
| R2 | Databáze v jednom souboru včetně zmenšených fotografií? | ano |
| R3 | Používat kuchařku na dvou počítačích, jak to uměla původní aplikace? | zatím ne; přenos přes zálohu a obnovu, sdílená složka jako nápad do budoucna |
| R4 | Stačí v první verzi jedna podoba detailu? | ano, druhá v 0.2.0 |
| R5 | Který motiv a barva? | A Hrnec, Bazalka |
| R6 | Platí zjednodušený rozsah, bloky, testy a akceptace bez importu, s 28 kategoriemi a šesti výchozími kolekcemi? | ano |

## Stav předání

Vývoj povolil Radim 26. 12. 2026 v cloudovém vlákně na větvi `claude/project-thread-eocsj2` (výjimka v AGENTS.md skončila sloučením 27. 12. 2026).

- **CB-A hotovo:** `src/Modules/Cookbook/Data` s modelem, databází (schéma 1), výpočty porcí a nutričních hodnot a hledáním. Databáze leží v podsložce `managed/library/cookbook.db`. Každá operace soubor otevře a zavře, takže mezi nimi je úplný a nezamčený.
- Doplnění proti předloze: čísla se píší s desetinnou čárkou, hledání nerozlišuje velikost písmen ani diakritiku.
- Testy CB-A: `RadimHub.Tests.exe --cookbook`, 11 z 11 prošlo 26. 12. 2026 na sestavení win-x64 pod Wine (10 z nich před opravou dvou názvů ikon složky a hvězdy, oprava se jich netýká). Na skutečných Windows zatím neběžely.
- **CB-B hotovo:** modul v aplikaci (karta na Domů, záložka, vlastní ikona a motiv hrnce), seznam s hledáním, štítky, stavy a kolekcemi, detail s přepočtem porcí a editor receptu. Zástupná karta MyCookbook je odstraněná.
- Volný text u suroviny nemá vlastní pole: je to řádek, kde je vyplněný jen název.
- Testy CB-B: `--cookbook` 20 z 20 při 100 % a 9 z 9 testů CB-B při 150 %, pod Wine s dočasnou úpravou jen v testovací kopii (uvolňování písem v `HubHome`). Snímky světlý a tmavý vzhled, běžné a nejmenší okno.
- Sdílené části (`--module-design`, `--shell-ui`, `--branding` a část `--radimnexus`): stejná selhání jako na nezměněném `main` pod Wine, žádné nové. Sada `--radimnexus` se pod Wine zastavila, takže testy záložek RN-02.1 neproběhly celé. Doplnit na Windows.
- **CB-C hotovo:** fotografie (kopie JPEG do 2048 px a náhled do 480 px, výběr souborů nebo přetažení, hlavní fotografie, prohlížeč), správa kolekcí (název, popis, ikona, barva, pořadí), databáze surovin a nutriční hodnoty v detailu i u řádku suroviny v editoru. Zdroj hodnot se u suroviny volí ručně; surovina se stejným názvem se předvybere.
- Vzhled CB-B schválil Radim 27. 12. 2026.
- Testy CB-C: `--cookbook` 24 z 24 při 100 % (včetně snímků) a rozložení se snímky při 150 %, pod Wine. Oproti CB-B opravený řádek suroviny v nejmenším okně při 150 %, kde zmizel název.
- **CB-D naprogramováno (záloha a obnova):** `CookbookTransfer`. Do Backup V2 jde celá kuchařka i s fotografiemi jako jeden soubor, konzistentní snímek pořízený funkcí SQLite v soukromé dočasné složce. Obnova umí jen Nahradit. Příchozí databáze se předem ověří (verze, integrita, vazby, přesně očekávané tabulky); starší záloha bez Cookbooku zůstává platná. Kvůli požadavku Backup V2 na soukromou nadřazenou složku databáze přešla do `managed/library`. Když kuchařka zálohu zastaví, stránka záloh řekne proč, stejně jako u Heritage.
- **CB-D naprogramováno (režim vaření):** tlačítko Vařit v detailu, jen u receptu s postupem. Jeden krok velkým písmem s tipem, suroviny přepočtené na porce zvolené v detailu, označení hotových kroků, šipky a Esc. Označení platí do zavření nebo úpravy receptu a recept nemění.
- Testy CB-D pod Wine: čtyři testy zálohy (obnova do druhého profilu, návrat po chybě a oprava poškozené kuchařky, snímky během zápisů, odmítnutí cizí a poškozené databáze), režim vaření, rozložení při 100 i 150 % nově hlídá i překrývání tlačítek. Celkem prošlo 28 z 28 testů `--cookbook` a snímky. Zkušební kopie měla dočasně vypnutou kontrolu soukromých oprávnění složek, protože ji Wine neumí; ta se musí ověřit na Windows.
- Ostatní zálohy pod Wine: Mastermind (`--mastermind-gs-storage`) prošel. Z `--settings-composition` prošlo 10 z 14 spuštěných testů, včetně registrace komponent a návratu po chybě. Čtyři neprošly: dva ověřují právě vypnutou kontrolu oprávnění, u Heritage nejde pod Wine zapsat katalog a test stránky Úložiště spadl na přesměrované složce. Patnáctý test sady (čekání nástupnické instance) neproběhl. `--archivist-backup` pod Wine nejde dokončit. Vše zopakovat na Windows.
- **Kontrola na Windows hotová 27. 12. 2026** (Windows 11, měřítko 100 %), viz níže.
- **Vydání:** Radim 27. 12. 2026 schválil sloučení, vydání a výjimku z kompletní regrese (§ 8). Kompletní regrese tedy neproběhla.
- Před vydáním znovu prošlo všech 32 testů `--cookbook` a test přibalených changelogů, jehož očekávaný seznam nově zahrnuje Cookbook.
- **Sestavení k vydání:** `artifacts/current` nahrazeno 27. 12. 2026 sestavením z `main` (3b11563), Shell 1.2.0 a Cookbook 0.1.0; soubory jsou shodné s publikovaným výstupem. Izolované sestavení stejného kódu se spustilo a Cookbook se otevřel s verzí 0.1.0. Samotné `artifacts/current` agent nespouštěl, protože používá ostrý profil.
- Neověřeno: skutečné měřítko 150 % na Windows.
- Další krok: žádný povinný. Na jiném počítači je potřeba nové sestavení.

### Kontrola na Windows (27. 12. 2026)

Do větve je začleněn `main` 608ca1b, bez konfliktů. Sestavení řešení: 0 chyb, 0 varování.

| Sada | Výsledek |
| --- | --- |
| `--cookbook` | všech 32 testů prošlo na konečném kódu (sada spuštěná po částech) |
| `--settings-composition` | 15 z 15 |
| `--mastermind-gs-storage` | prošla; první běh s `TEMP` ve složce repozitáře skončil odmítnutým přístupem k souboru, s běžným `TEMP` prošla |
| `--archivist-backup` | 2 z 2, nová prázdná složka mimo profil |
| `--module-design`, `--branding` | 15 z 15 a 6 z 6 |
| `--shell-ui` | 10 z 13; stejné tři testy padají i na `main` (nastavení a stav modulu, zalomení karet, klávesa Tab) |
| `--radimnexus` | 50 z 51; neprošel test tažení záložky, samostatně pak prošel na větvi i na `main` |

Sady sdílených částí běžely před opravami níže. Opravy mění jen soubory Cookbooku a jeho testy, proto se neopakovaly. Kompletní regrese podle zadání neběžela.

**Ruční průchod v izolovaném profilu (prošel):** nová surovina a kolekce, recept s dlouhým českým názvem, fotografií, kolekcí a surovinou z databáze, změna porcí ze 4 na 6, celý režim vaření (tlačítka, šipky, Esc), zavření a nové otevření aplikace. Záloha samotného Cookbooku a obnova do druhého prázdného profilu: všechny tabulky včetně dat fotografie jsou shodné. Složka `managed` je v obou profilech soukromá (bez dědění, přístup jen SYSTEM a uživatel). Ovládání šlo přes zprávy oknu, ne skutečnou myší a klávesnicí. Ostrý profil zůstal beze změny. Průchod proběhl před poslední opravou posuvníku.

**Opravené vady:**

- Výběrová pole měla uříznutý spodní okraj a po změně hodnoty se kreslila jako položka seznamu.
- Po přepnutí motivu se v seznamu receptů objevil zbytečný vodorovný posuvník.
- `packages.lock.json` Cookbooku neobsahoval závislosti na Backup a Restore.
- Testy posílaly klávesy oknu v popředí systému, takže mohly psát do jiné aplikace; teď míří do testovaného okna. Snímky se berou z okna testu, ne z obrazovky.
- Test zálohy během zápisů jednou skončil chybou `database is locked`. Zapisoval bez pauzy, takže se kopie do limitu 5 s nedostala na řadu. Ve 12 opakováních se chyba nevrátila; test má nově mezi zápisy 10 ms a je asi třikrát rychlejší. Kód zálohy se neměnil.
- Nové testy: rozložení při 150 %, výška a šířka výběrových polí, posuvník po změně motivu.

**Vzhled:** světlý a tmavý motiv, 1280 × 860 a nejmenší okno na snímcích, maximalizované okno 2560 × 1440 v tmavém motivu, dlouhý název a česká diakritika v pořádku.

**Omezení:** 150 % je na Windows jen napodobené v procesu (měřítko systému se neměnilo); rozložení prošlo, velikost písma takto posoudit nejde. Drobnost bez opravy: zkrácený dlouhý název v režimu vaření sedí o několik pixelů výš než tlačítko vedle něj.

## Základní suroviny (větev `claude/project-thread-1k25ha`)

**Zadání (Radim, 27. 12. 2026):** „Zhodnoť databázi surovin a doplníme ji rovnou, CSV nebude pro suroviny.“ Práce v cloudovém vlákně, jen modul Cookbook, jeho testy a tento dokument. Sloučení a vydání mají vlastní souhlas.

**Zhodnocení:** databáze surovin ve verzi 0.1.0 je funkční, ale prázdná. V repozitáři původní aplikace je přibalená jediná položka.

**Řešení:**

- 543 surovin ve všech 28 kategoriích, s jinými názvy pro hledání: `Data/starter-foods.tsv`, přibalené v modulu. Syrové nebo suché zboží na 100 g, tekutiny na 100 ml (přepočet orientační hustotou), vejce a rohlík na kus. Kde zdroj hodnotu nemá, zůstává prázdná.
- Doplní se při prvním otevření Cookbooku. Vlastní surovina se stejným názvem má přednost a smazaná se nevrátí. Obnova zálohy pořízené před doplněním suroviny doplní znovu.
- S takovým počtem by se v editoru receptu surovina špatně hledala, proto nabídka řadí nahoru ty, které se nejvíc podobají názvu na řádku („hladké mouky“ najde Hladkou mouku).

**Zdroje hodnot:** Max Rubner-Institut (2025), Bundeslebensmittelschlüssel (BLS) 4.0, DOI 10.25826/Data20251217-134202-0, CC BY 4.0 (497 položek); Livsmedelsverket (2026), Livsmedelsdatabasen, CC BY 4.0 (13); USDA, volné dílo (zbytek). Převzato z balíčku npm `@thereforejs/foods` 0.0.3 a z USDA SR28. Energie je dopočtená koeficienty z nařízení EU 1169/2011, sůl jako sodík × 2,5, sacharidy bez vlákniny jako na českých obalech. Zdroj a kód je v poznámce každé suroviny. Uvedení zdrojů patří při vydání i do `CHANGELOG.md`.

**Americké hrnky, lžíce a kusy (Radim, 27. 12. 2026: „ano, hrníčkovou metodu americkou doplnit“):**

- Nutriční hodnoty se počítají i z hrnků (240 ml), lžic (15 ml), lžiček (5 ml), kusů, stroužků, uncí a liber. Jednotka se pozná v běžných českých tvarech i zkratkách (`pl`, `čl`, `cup`, `tbsp`, `tsp`). Řádek bez jednotky znamená kusy. Hrnek je vždy americký, ne český čtvrtlitrový.
- Surovina má dvě nové hodnoty, hmotnost hrnku a kusu. Základní suroviny je mají vyplněné tam, kde dávají smysl; vlastní si je Radim doplní v úpravě suroviny. Bez hmotnosti se nic neodhaduje a editor řekne, co chybí. U přepočtu ukáže, s čím počítal („Započítá se jako 188 g“).
- Množství lze psát zlomkem (`1/2`, `1 1/2`, `1½`) a přepočítává se s porcemi. U hrnků, lžic a kusů se běžné zlomky i zobrazují, metrické jednotky mají desetinná čísla.
- Hmotnosti vycházejí z domácích měr USDA SR28, kde chybí, jde o odhad pro střední kus. Hrnek mouky se podle nabrání liší i o pětinu.
- **Schéma databáze 2:** nové tabulky `food_weight` a `starter_food`. Kuchařka z verze 0.1.0 se při prvním otevření převede v jedné transakci, její zálohy jdou dál obnovit. Zpět na 0.1.0 převedenou databázi otevřít nejde, stará verze ji odmítne a nezmění.

**Verze databáze surovin (Radim, 27. 12. 2026: „verzovat db surovin, budeme aktualizovat, doplňovat“):**

- Seznam má vlastní číslo verze nezávislé na verzi Cookbooku, teď 1. Je vidět v nadpisu Databáze surovin, v kuchařce je uložené jako `application_id` a hlavička `Data/starter-foods.tsv` drží historii.
- Při otevření novější verze se nové suroviny doplní a opravené aktualizují. Surovina, kterou Radim upravil, smazal nebo má vlastní pod stejným názvem, zůstane. Archivování se za úpravu nepovažuje. Surovina vyřazená ze seznamu v kuchařce zůstane.
- Každá surovina má trvalé číslo, takže ji lze v seznamu přejmenovat a recepty o ni nepřijdou. Tabulka `starter_food` drží, co se naposledy zapsalo; podle toho se pozná vlastní úprava.
- **Nová verze:** upravit řádky nebo přidat nové s dalším volným číslem, do hlavičky přidat řádek s vyšší verzí a datem, upravit verzi a počet v testu `StarterFoodData`. Změny se dostanou k Radimovi s vydáním Cookbooku.

**Omezení:** jde o průměry, u balených výrobků má přednost etiketa. Hrst, špetka, svazek nebo balení se nepočítají.

**Testy 27. 12. 2026:** `--cookbook` 40 z 40 pod Wine, z toho deset nových proti 0.1.0. Zkušební kopie měla vypnuté kontroly soukromých oprávnění složek a uvolnění písem v `HubHome`. Editor receptu a úprava suroviny zkontrolovány na snímcích. Sdílené části se nezměnily, jejich testy proto neběžely. Na Windows ověřeno 27. 12. 2026, viz Kontrola 0.2.0 na Windows.

**Další krok:** žádný povinný, vydáno jako Cookbook 0.2.0, viz Vydání 0.2.0.

## Import receptů z CSV (součást 0.2.0)

**Podnět (Radim, 27. 12. 2026):** místo vkládání receptu jako textu import z CSV; soubor podle pevného vzoru („mistr“) vyplňuje Claude. **Schváleno Radimem na kartě 27. 12. 2026** do verze 0.2.0 a naprogramováno ve větvi `claude/project-thread-1k25ha`. Sloučení a vydání mají vlastní souhlas.

**Soubor:** UTF-8, oddělovač středník, první řádek jsou názvy sloupců, jeden soubor smí mít víc receptů. Sloupce: Recept, Řádek, Sekce, Množství, Jednotka, Text, Poznámka, Surovina z databáze, Porce, Příprava min, Vaření min, Hotové jídlo g, Stav, Štítky, Kolekce.

| Řádek | Co nese |
|---|---|
| `recept` | první řádek receptu: Text je popis, Poznámka poznámky, dále porce, časy, hmotnost, stav, štítky a kolekce oddělené čárkou |
| `surovina` | množství, jednotka, název, poznámka, sekce a přesný název z databáze surovin |
| `krok` | Text je postup, Poznámka tip, případně sekce |

- Množství se v souboru píše desetinným číslem (`0,5`), protože Excel zlomek `1/2` změní na datum. Import zlomek přečte také.
- **Průběh:** Import v seznamu receptů, výběr souboru, náhled s počtem receptů, nenalezenými surovinami a chybami podle čísla řádku, potom uložení. Soubor s chybou se neuloží ani zčásti, všechny recepty jdou v jedné transakci.
- **Suroviny:** propojí se podle názvu nebo jiného názvu; bez vyplněné databázové suroviny se zkusí samotný název na řádku. Nenalezená zůstane v receptu bez nutričních hodnot a náhled ji vyjmenuje; nová surovina se importem nezakládá.
- **Stejný název receptu:** výchozí je přeskočit, v náhledu jde zvolit přidat jako nový. Existující recept import nikdy nepřepíše.
- **Kolekce** se přiřadí podle názvu, neznámá se jen ohlásí. Fotografie v CSV nejsou, přidají se v aplikaci.
- **Testy:** vzorový soubor, uvozovky a středníky v textu, zlomky, neznámá surovina a kolekce, chybný řádek, stejný název, selhání zápisu, nic se neuloží napůl; vzhled náhledu v obou motivech. Kontrola na Windows.
- Vyplněné soubory se soukromými recepty nepatří do tohoto veřejného repozitáře.

## Kontrola 0.2.0 na Windows (27. 12. 2026)

Windows 11, měřítko 100 %. Do větve je začleněn `main` 2a4f443 (Memoir 0.3.0), bez konfliktů. Sestavení řešení: 0 chyb, 0 varování. **V kódu nebylo potřeba nic opravit.**

| Sada | Výsledek |
| --- | --- |
| `--cookbook` | 40 z 40 a k tomu oba testy snímků (100 a 150 %); spuštěno po částech |
| `--radimnexus` | 50 z 51; test tažení záložky (`Click after a cancelled drag did not activate`) selhal i samostatně a stejně selhává na `main`, větev tento kód nemění |

Kompletní regrese podle zadání neběžela.

**Ruční průchod v izolovaných profilech (prošel).** V ostrém profilu Cookbook ještě nebyl otevřený, takže stávající kuchařka ke zkopírování neexistuje. Zkušební vznikla ve vydaném Cookbooku 0.1.0: tři recepty, vlastní kolekce, dvě vlastní suroviny a fotografie. Převod proběhl nad její kopií.

- **Převod na schéma 2:** všechny řádky původních tabulek včetně fotografie zůstaly beze změny. Vlastní Máslo má přednost před základním. Nadpis: „544 surovin · verze databáze 1“.
- **Zálohy:** záloha z 0.1.0 obnovena do prázdného profilu, suroviny se doplnily. Nová záloha obnovena do dalšího profilu, všechny tabulky jsou shodné.
- **Recept:** „1 1/2 hrnku“ Hladké mouky se započítá jako 188 g, surovina je v nabídce první. Při změně ze 4 na 6 porcí vyjde 2 1/4 hrnku. Režim vaření prošel celý.
- **Základní suroviny:** po restartu úprava zůstala a smazaná se nevrátila.
- **Import:** ukázkový recept má 4 porce a 424 kcal na porci. Při druhém načtení není zaškrtnutý a bez výběru se nic neuloží.

**Excel:** přiložený ukázkový soubor je UTF-8 bez značky BOM a Excel v něm ukáže rozbitou diakritiku.

| Soubor | Uložení v Excelu | Import |
| --- | --- | --- |
| bez BOM | běžné uložení CSV | v pořádku |
| bez BOM | jako CSV UTF-8 | odmítnut, chybí sloupce; rozbité znaky se uložily natrvalo |
| s BOM | běžné uložení, CSV UTF-8 i CSV | v pořádku, diakritika je správně i v Excelu |

Doporučení bez změny kódu: soubory podle vzoru ukládat jako UTF-8 s BOM, import ho umí.

**Vzhled:** náhled importu a úprava suroviny ve světlém a tmavém motivu, běžné, nejmenší a maximalizované okno (2560 × 1440), bez vad.

**Omezení:**

- 150 % je jen napodobené v procesu. Rozložení drží, ale popisky jsou na snímcích dole oříznuté, protože `Font.Height` tam vrací výšku pro 100 % (16 px místo 25 px). Skutečné měřítko 150 % zůstává neověřené.
- Aplikaci ovládal program nad skutečným Shellem, ne myš a klávesnice. Excel se ovládal přes COM.

**Pro jiný počítač:** je potřeba nové sestavení.

## Vydání 0.2.0 (27. 12. 2026)

- Sloučení a vydání schválil Radim 27. 12. 2026. Vydání proti ověřenému kódu mění jen verzi, CHANGELOG a dokumenty.
- Před vydáním znovu prošlo `--cookbook` s verzí 0.2.0, 40 z 40, a oba testy changelogů a stránky O aplikaci.
- Kompletní regrese neběžela. Změna zasahuje jen Cookbook a jeho testy, sdílené části ani ostatní moduly nemění.
- **Sestavení k vydání:** `artifacts/current` nahrazeno 27. 12. 2026 sestavením z `main` (4bda20b), soubory jsou podle SHA-256 shodné s publikovaným výstupem. Izolované sestavení stejného kódu se spustilo nad prázdnými daty, Cookbook se otevřel a stavový řádek ukazuje `Cookbook · v0.2.0`; ostrý profil zůstal beze změny. Samotné `artifacts/current` agent nespouštěl, protože používá ostrý profil.
- **Neověřeno:** skutečné měřítko 150 %.
- **Další krok:** žádný povinný. Na jiném počítači je potřeba nové sestavení.
