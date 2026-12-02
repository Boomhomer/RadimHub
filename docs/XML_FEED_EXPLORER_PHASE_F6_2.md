# XML Feed Explorer F6.2 · Zpřesnění normalizace jednotek

## F6.1-01 · Původní deklarace jednotky

Engine rozdělí kombinovanou hodnotu podle nastaveného oddělovače a přečte příponu z původního textu každé komponenty před textovými transformacemi. Úprava velikosti písmen chrání příponu. `1 MW` si zachová megawatt a `1 mW` zůstane mimo podporovaný registr. Úpravy textu v existující vazbě bez normalizace probíhají dosavadním způsobem.

Po nahrazení textu engine porovná výslednou příponu s původním zápisem. Přijme dvě jednoznačná označení stejné registrované jednotky, například `megawatt` a `MW`. Přidání, odstranění nebo významová změna přípony vyvolá diagnostiku. Výchozí jednotka se v takovém případě nepoužije. Uživatel může opravit transformaci nebo nastavit výslovné přepsání. Provenance uchová původní i upravený zápis, jednoznačně rozpoznanou jednotku, skutečně použitou jednotku a původ rozhodnutí. Vzorky přípony mají původní limit 96 znaků a započítají se do rozpočtu mapování a IPC.

## F6.1-02 · Validace všech komponent rozměrů

V režimu samostatných jednotek engine vyhodnotí každou komponentu ve zdrojovém pořadí. Může použít vlastní příponu, výslovně nastavenou XML deklaraci společnou pro všechny komponenty nebo ruční pravidlo. Pokud se vlastní a společná deklarace liší, vznikne konflikt. Ruční výchozí pravidlo platí jen pro komponentu bez deklarace. Pevná nebo přepsaná jednotka se použije podle konfigurace vazby. Údaj ze sousední komponenty v tomto režimu nepředstavuje deklaraci.

V režimu společné jednotky platí jedna přípona z konce řetězce nebo společné pravidlo vazby. Kontrola každé komponenty ověří i číselný formát, přípustnost hodnoty a rozsah převodu. Výstup obsahuje jen zvolenou komponentu, a to po úspěšném vyhodnocení celé hodnoty. U `850 mm x 600 x 550 mm` bez další deklarace dostane uživatel diagnostiku osy `Š`, i když vazba vybírá výšku nebo hloubku. Náhled zachová celý původní řetězec a ukáže první chybnou osu. Nevyřešená chyba zablokuje potvrzení i indexaci.

## F6.1-03 · Doložená a historická hodnota

Veřejná vlastnost `SearchValue.Normalization` rozlišuje původ doložený deklarací XML, ručně ověřený, ručně předpokládaný, výchozí, ručně přepsaný, nedoložený a neznámý. Odvozuje se z `UnitProvenance` a `UnitOrigin`. Přesný druh výchozího pravidla nebo přepsání je dostupný z `Unit.Conversion.Origin`, pokud je načtená podrobná provenance. Projekce pro tabulku načítá hodnotu bez plné provenance a u příslušných řádků vrací `Unknown`. Vynechaný obsah má rovněž stav `Unknown`.

`Unproven` znamená, že indexovaná hodnota nemá doklad nové normalizace. Historická transformace mohla úspěšně převést číslo. Detail proto u takových hodnot zobrazí například `Cíl pole · kg` a stav `Bez doložené normalizace`. U doložené hodnoty zobrazí použitý převod a jeho původ. Detail čte data z generace připnuté výsledkem hledání.

## Kompatibilita a ověření

Revize, uložené JSON konfigurace, databázové schéma i globální algoritmus indexace zůstávají kompatibilní. Normalizované plány nyní zahrnují verzi interpretace do důkazu náhledu. Worker posílá tuto verzi ve výsledné provenanci a Shell ji ověřuje u nových výsledků. Verze je součástí hashe těla s normalizovanými hodnotami. Při příští indexaci se těla se starší provenancí vytvoří znovu, shodná kompatibilní těla se mohou znovu použít. Existující generace včetně provenance F6.1 zůstávají čitelné. Pro čtení nové provenance je zapotřebí F6.2 nebo novější sestavení. Po spuštění se nevyžaduje plošná reindexace. Chyba nové interpretace ponechá dosavadní aktivní generaci.

U kombinovaných rozměrů se hlásí první blokující chyba v pořadí komponent. Je-li přepsáním vyřešeno více rozporů, zobrazí se upozornění z vybrané komponenty, případně první upozornění jiné osy. Úplný původní řetězec zůstává dostupný v rámci rozpočtu mapování.

F6.2 opravuje stávající komponenty bez samostatného produktového vydání. Lokální Release Windows x64 je `artifacts/current/RadimHub.Shell.exe`, včetně izolovaného workeru s vlastním runtime. [Cílené testy a vizuální evidence](evidence/xml-feed-explorer-phase-f6-2/README.md)
