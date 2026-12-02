# XML Feed Explorer F6.1 · Jednotky a normalizace hodnot

V sémantickém schématu má číselné pole fyzikální veličinu a cílovou jednotku. Mapovací vazba určuje, odkud vzít zdrojovou jednotku a jak ověřit převod. Náhled i indexace vykonávají stejný mapovací plán v izolovaném XML workeru. Vyhledávání používá interpretovanou číselnou hodnotu a v detailu ji propojuje se zdrojovým výskytem.

## Registr a přesnost

| Veličina | Základ | Jednotka a přesný násobek základu |
| --- | --- | --- |
| Délka | m | mm `0.001`, cm `0.01`, dm `0.1`, m `1`, in `0.0254`, ft `0.3048` |
| Hmotnost | kg | mg `0.000001`, g `0.001`, kg `1`, t `1000`, oz `0.028349523125`, lb `0.45359237` |
| Objem | l | ml `0.001`, cl `0.01`, dl `0.1`, l `1`, m³ `1000` |
| Výkon | W | W `1`, kW `1000`, MW `1000000` |
| Elektrický náboj / kapacita akumulátoru | Ah | mAh `0.001`, Ah `1` |

Identifikátor kubického metru je `m3`, zobrazovaný symbol `m³`. Registr rozpozná definované aliasy včetně `millimeter`, `millimetre`, `kilogram`, `gram`, `litre`, `liter` a `kubický metr`. Porovnává celé symboly a aliasy s rozlišením velikosti písmen. Hmotnostní jednotka `oz` používá běžnou avoirdupois unci. [BIPM SI Brochure](https://www.bipm.org/en/si-brochure-9) · [NIST Handbook 44, Appendix C](https://nvlpubs.nist.gov/nistpubs/hb/2026/NIST.HB.44-2026.pdf)

Převod pracuje s přesným poměrem celých čísel a ukládá výsledek jako invariantní desetinné číslo v rozsahu `decimal`. Vazba určuje kulturu vstupu, včetně desetinného oddělovače a správného seskupení číslic. Výchozí pravidlo vyžaduje přesný výsledek. Explicitní volba 0 až 28 míst zaokrouhluje půlky k sudé číslici a výsledek nese příznak skutečně provedeného zaokrouhlení. Například `1 m → ft` vyžaduje volbu přesnosti, se čtyřmi místy vznikne `3.2808 ft`. Přetečení nebo nedosažitelná požadovaná přesnost jsou diagnostiky.

Příklady převodu zahrnují `850 mm = 85 cm = 0.85 m`, `1500 g = 1.5 kg`, `250 ml = 0.25 l`, `1000 W = 1 kW` a `5000 mAh = 5 Ah`.

## Kde hledat zdrojovou jednotku

| Režim nebo kontext | Použití |
| --- | --- |
| Přípona ve stejné hodnotě | `1500 g` nebo `850mm` |
| Od elementu hodnoty | `@unit` z `<weight unit="g">1500</weight>` nebo `unit` z elementu obsahujícího deklaraci. U mapovaného atributu začíná hledání v elementu, který jej vlastní. |
| Od nadřazeného elementu | O jeden krok výš a selektor `Unit` u `<Weight><Value>1500</Value><Unit>g</Unit></Weight>`. Stejná relativní cesta může číst i atribut kontejneru. |
| Od kořene záznamu | `Measures/WeightUnit` nebo `@weightUnit` z právě zpracovávaného záznamu. |
| Potvrzená přípona názvu | Výslovná vazba přípony `_KG` na `kg` pro element `WEIGHT_KG`. |
| Pevná jednotka | Pole `850` se zadanou jednotkou `mm` dá `0.85 m`. Uživatel potvrdí, zda ji zná, nebo pouze předpokládá. |
| Výchozí jednotka | Pokud všechny nastavené zdroje deklaraci postrádají, použije se zadaná jednotka. Prázdná, chybná či víceznačná deklarace vyvolá diagnostiku. |
| Ruční přepsání | Hodnota `<Weight unit="kg">1500 g</Weight>` může po explicitním výběru `g` dát `1.5 kg`. Detail zachová obě deklarace, konflikt a příznak přepsání. |

Vazba může mít až osm seřazených zdrojů. Při shodě jejich jednotek určuje pořadí původ převodu, při rozporu vznikne chyba. Stejný výběr ze dvou uzlů jedním selektorem je víceznačný. Selektory používají stejnou omezenou relativní gramatiku XPath a jmenné prostory jako mapování. Více vazeb může číst stejný atribut kontejneru nebo stejnou cestu od kořene záznamu. Procházení předků je omezené na nejvýše 16 kroků a hranici aktuálního záznamu. Hodnoty z různých opakování, sousedních záznamů nebo globálního kontextu se k sobě nepřiřazují. Velikost čísla nemá vliv na výběr jednotky.

## Kombinované rozměry

Vazba délky může rozdělit dva nebo tři rozměry pomocí `x`, `×` nebo středníku. Vybere se pořadí jedinečných os, cílová komponenta a způsob zápisu jednotek. Například při pořadí šířka, výška, hloubka znamená `850 × 600 × 550 mm` společnou jednotku a třetí komponenta dává `0.55 m`. V režimu po komponentách lze zadat `85 cm; 600 mm; 0,55 m` s českou vstupní kulturou. Kontroluje se očekávaný počet komponent, čísla a kompatibilita přítomných jednotek. Špatný oddělovač, prázdná nebo nadbytečná komponenta vyvolá diagnostiku.

Mapování uchová původní text, vybere komponentu, provede povolené textové transformace, určí jednotku a vyhodnotí převod. Původní transformace polí zůstávají použitelné pro stávající vazby. Pole s normalizací dovoluje textové úpravy a odmítá kombinaci se starou číselnou nebo jednotkovou transformací, která by mohla převést výsledek dvakrát.

## Náhled, index a revize

- Náhled zachová originál i při chybě, zobrazí druh chyby a případnou komponentu. Detail interpretované hodnoty uvádí původní deklaraci, zdroj při shodě více deklarací, skutečně použitou jednotku, cíl, způsob určení jednotky a případné zaokrouhlení. U přepsání je dostupná i původní diagnostika.
- Sémantický detail otevřený z výsledku načte data konkrétní generace. U interpretované hodnoty je uložena reference na původní výskyt. Součástí detailu je mapovací revize. Kopírování normalizované hodnoty používá číselný typ ve stávajícím bezpečném formátu schránky.
- Změna jednotek zneplatní starý důkaz náhledu. Změna významu používaného pole vytvoří následnické pole a zachová starší význam pro potvrzené revize. Číselné historické pole s kanonickým symbolem lze použít jako cíl nové vazby. Převod se zapíná výslovně na vazbě.
- Migrace katalogu `7 → 8` přidává volitelnou provenanci do řádků existujících indexových tabulek. Starší profily a již vytvořené generace jsou čitelné se stejným obsahem. Spuštění starší verze Shellu nad migrovaným profilem není podporováno.
- Identita potvrzené revize omezuje opětovné použití indexových těl. V rámci stejné revize je provenance součástí hashe indexového těla, takže změna kontextu odliší i jinak shodná data. Neúspěšný nebo zrušený pokus zachová poslední aktivní generaci. Nová generace se aktivuje stávajícím bezpečným postupem.
- Konfigurace mapování a schéma s novými údaji používají JSON v2. Starší JSON v1 je podporován. Import ověřuje podporované identifikátory, veličiny, kontexty, pořadí komponent a kompatibilitu se sémantickým polem.

## Rozsah a omezení

K dispozici je kurátorovaný registr a konečná množina oddělovačů rozměrů. Vědecký zápis, odvozování jednotek z čísel, volné zkratky a nedefinované aliasy se při normalizaci nepodporují. Diagnostický vzorek má nejvýše osm deklarací po 96 znacích a vybranou komponentu o nejvýše 128 znacích. Úplný původní text zůstává pod původním rozpočtem mapovací vazby. Kontextové selektory používají omezený buffer jednoho záznamu, jednoduché vazby mohou běžet proudově. Rozpočty workeru platí také pro nová data o původu.

[Výsledky cílených testů a skutečné screenshoty](evidence/xml-feed-explorer-phase-f6-1/README.md)

Lokální Release Windows x64 je `artifacts/current/RadimHub.Shell.exe`. Izolovaný worker je v podadresáři `XmlWorker` s vlastním runtime. F6.1 nepředstavuje samostatné vydání komponent, jejich produktové verze zůstávají beze změny.
