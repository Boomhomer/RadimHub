# Mapování XML a pozorované změny struktury

## Od snapshotu k potvrzené revizi

`FeedMapping` pracuje nad poslední úspěšnou akvizicí konkrétního feedu. Otevře ověřený snapshot podle SHA-256 a půjčí jeho stabilní handle izolovanému workeru. `ProfileAsync(feed, samples: false)` vrátí úplný strukturální profil. `MappingRules.Propose(profile.Paths)` seřadí opakované elementy a nabídne také kořen. Vyšší skóre získají opakované cesty s pravidelnou přítomností, menším rozptylem kardinality a několika druhy potomků. Výsledek obsahuje počty a heuristickou míru jistoty. U dokumentu bez opakování je kandidátem kořen. Uživatel může vybrat kteroukoli pozorovanou elementovou cestu.

```csharp
var mapping = new FeedMapping(catalog, worker);
var structure = await mapping.ProfileAsync(feedId, cancellation: token);
var choices = MappingRules.Propose(structure.Paths);
// selectedPath pochází z uživatelovy volby v tomto profilu.
var plan = new MappingPlan(selectedPath, new() { ["s"] = "urn:station" }, [
    new(Guid.NewGuid(), "Stanice", "@code", Required: true),
    new(Guid.NewGuid(), "Teplota", "s:measurement[@unit='C']", Type: Interpretation.Number)
]);
var preview = await mapping.PreviewAsync(feedId, plan, 3, token, occurrences: [1, 3, 7]);
var draft = catalog.CreateDraft(feedId, plan);
var revision = catalog.Confirm(draft.RevisionId, structure.Id, selectedPath);
var report = await mapping.CompatibilityAsync(revision.RevisionId, token);
```

Náhled lze omezit na prvních 1–100 záznamů nebo na vzestupně seřazená, jedinečná pořadí od jedné. Celý dokument projde ověřením i při požadavku na jediný řádek. Neexistující požadované pořadí se ve výsledku neobjeví. Prázdná sada polí v náhledu zobrazí textovou hodnotu záznamu. Identitu výsledku tvoří SHA-256 přesných vstupních bajtů, kanonická cesta elementu a pořadí výskytu na této cestě. U nízkoúrovňového `WorkerClient.Map` jsou první dvě složky součástí požadavku a pořadí je v každém `MappedRecord`.

## Příklady selektorů

| Záznam | Relativní selektor | Význam |
|---|---|---|
| Stanice s atributem `code="0007"` | `@code` | Původní text `0007`. |
| Publikace s jedním nebo více autory | `authors/author` | Samostatná hodnota pro každého autora v pořadí dokumentu. |
| Měření s elementy v namespace `urn:station` | `s:measurement[@unit='C']` | Element podle URI v profilu a přesné hodnoty atributu bez namespace. |
| Nastavení s pojmenovanými parametry | `parameters/parameter[@name='Color']/value` | Streamovatelná cesta s podmínkou na předkovi. |
| Parametr označený vnořeným elementem | `PARAM[PARAM_NAME='Barva']/VAL` | Izolovaný XPath nad jedním rozpočtovaným záznamem. |
| Dokument jako jediný záznam | `images/image[last()]` | Poslední kandidát v každém rodičovském `images`. Pro fallback platí limit na celý kořenový záznam. |

### Gramatika

```text
selector  = "." | step ("/" step)* ["/" attribute] | attribute
step      = qname [ "[" predicate "]" ]
attribute = "@" qname
predicate = "@" qname "=" literal | qname "=" literal | "last()"
qname     = local | prefix ":" local
literal   = jedna hodnota v jednoduchých nebo dvojitých uvozovkách
```

Prázdný prefix v selektoru znamená prázdné namespace URI, včetně elementů. Pro výchozí namespace XML musí profil pojmenovat prefix. Srovnává se URI a lokální jméno. Jména v této podmnožině začínají písmenem nebo podtržítkem a pokračují písmeny, číslicemi, tečkou, spojovníkem či podtržítkem, s kontrolou NCName. Literál nepřipouští lomítko, hranaté závorky ani vlastní uzavírací uvozovku. Gramatika vyžaduje přesné oddělovače bez dodatečných mezer.

`.`, relativní kroky potomků, koncový atribut a rovnost atributu používají proud událostí. XPath 1.0 vyhodnotí výraz s rovností hodnoty přímého potomka nebo s `last()` na izolovaném XElement jednoho záznamu. Worker nejprve shromáždí omezenou posloupnost událostí. Před každým přidáním účtuje znaky, jména a režii uzlů. Teprve uzavřený záznam v rozpočtu smí vytvořit strom. Kvóta je konzervativní účetní rozpočet a skutečnou alokaci hlídá Windows job. Absolutní cesty, `//`, rodičovská osa, libovolné funkce, proměnné, rozšíření, wildcards a sjednocení výrazů jsou odmítnuty při kompilaci.

Pro `<name>A<b>B</b>C</name>` vydá `TextMode.Direct` hodnotu `AC` a `TextMode.StringValue` hodnotu `ABC`. V obou režimech zůstává pořadí textu a CDATA zachováno podle XML normalizace parseru. Nepřítomný uzel má prázdný seznam hodnot, prázdný element má jednu hodnotu prázdného řetězce a whitespace zůstává obsahem.

### Hodnoty, kategorie a revize

Každé pole má vlastní FieldId, název, selektor, textový režim, volitelný klíč kategorie, povinnost, očekávané minimum a maximum, typ, kulturu, transformace a tvrdé kvóty. Povinnost znamená přítomnost alespoň jednoho uzlu. Zpráva o porušení očekávané kardinality se uchová u pole. Překročení tvrdé kvóty zastaví operaci.

`FieldValues.Original` obsahuje všechny vybrané normalizované řetězce. Politiky All, First, Last, Join a ExactlyOne pracují s odděleným výstupem Interpreted. ExactlyOne při jiném počtu uchová originály a zaznamená Cardinality. Transformace běží v pořadí deklarace. Trim odstraňuje krajní whitespace, Upper/Lower používají invariantní kulturu, Replace používá přesnou ordinální náhradu (prázdná náhrada maže), Number čte decimal podle uvedené kultury, Boolean přijímá true/false a Unit vyžaduje přesnou příponu, faktor a cílovou příponu. Následuje volitelná interpretace typu a u Join spojení definovaným oddělovačem. Při chybě převodu zůstane původní hodnota a report uvede TransformFailed. Deklarace s číselnou nebo logickou interpretací identifikátoru v kategorii gtin, mpn nebo sku je odmítnuta.

Katalog zakládá dvacet výchozích kategorií. `AddCategory` přidává vlastní stabilní klíč s názvem a aliasy. `SchemaDiff.Suggest` nabízí skalární elementy a atributy podle lokálního jména a aliasů. Dva různé povolené vzorky číslic odpovídající délky mohou samostatně navrhnout GTIN s nízkou jistotou. `SchemaDiff.SuggestFields(profile, selectedPath, catalog.Categories())` vrátí relativní selektory pod vybraným záznamem, namespace bindings, zdůvodnění a skóre. Uživatel volí návrhy při vytvoření konceptu. Pole může zůstat bez kategorie.

`Edit` může vyjít z kterékoli revize profilu. V zápisové transakci přidělí nové UUID a číslo max + 1 v celém profilu. Nový koncept zachová FieldId předaných polí. `Duplicate` při přenosu do jiného feedu vytvoří nový profil a nová FieldId.

`Confirm` váže výslovně zvolenou cestu na úplný strukturální profil daného feedu. `MappingRevision.Evidence` uchová UUID strukturálního profilu, SHA-256 snapshotu a verzi profilovacího algoritmu. Čas potvrzení je v `Confirmed`. Status `Documented` se vztahuje k tomuto historickému podkladu i po odstranění XML. Starší potvrzení bez důkazu vrací `LegacyUndocumented`. Importované nové revize mají status `Draft`. Kompatibilitu s aktuálním snapshotem zjišťuje samostatné volání `CompatibilityAsync`.

## Historie a kompatibilita

Verze algoritmu 1 používá úplné profily. Každá cesta nese expanded name, druh uzlu, počty výskytů, relevantních rodičů a rodičů s výskytem, minimum a maximum na rodiče, počty prázdných a whitespace hodnot a odhad typu. Podíl rodičů s výskytem je četnost přítomnosti. Vzorky jsou volitelné, nejvýše tři prefixy po 80 znacích na cestu. Fingerprint hashuje UTF-8 kanonických cest v ordinálním pořadí s oddělovačem NUL. XML deklarace a deklarace prefixů jsou ve statistikách, jejich zápis se do fingerprintu nezapočítává. Statistika výskytů ani vzorky do něj nevstupují.

`SchemaDiff.Compare` vyžaduje stejný feed a verzi algoritmu. Eviduje vznik a pozorovanou absenci cesty, změnu expanded name nebo druhu, přechod mezi třídami násobnosti, posun přítomnosti alespoň o 20 procentních bodů, změnu odhadu typu a záznamové cesty. Jednoznačný nový sourozenec nebo stejný název na jiné cestě může vytvořit hypotézu o přejmenování nebo přesunu. Každá událost má důvod, závažnost, příznak statistické nejistoty a související FieldId. Méně než osm relevantních rodičů či záznamů snižuje jistotu.

Fingerprint i diff používají stejný výběr datových cest. Přeznačení prefixu při stejném URI ovlivní pouze diagnostiku deklarací. Diff navíc hodnotí statistiky, takže shodný fingerprint může doprovázet pozorovaná změna rozsahu 2–3 na 2–5. `CardinalityDelta` uvádí obě dvojice min/max na bezprostředního rodiče. Z počtu výskytů samotné záznamové cesty se porucha nevyvozuje. Bez potvrzeného selektoru používá porovnání navrženou kolekci záznamů, přednost má opakování pod jediným rodičem dokumentu. U více možných kolekcí má rozhodnout uživatelský výběr.

U přímého nefiltrovaného pole může úplný průchod doložit překročení jeho očekávané kardinality přímo (`ExpectedCardinality`). U predikátů a hlubších selektorů slouží lokální rozsah jako podnět ke kontrole dotčených FieldId. Přesné počty poskytne kompatibilita nad konkrétními záznamy.

| Závažnost | Příklad |
|---|---|
| Information | Nová cesta nebo absence dříve pozorovaného nepovinného elementu. |
| Warning | Posun četnosti přítomnosti nebo odhadovaného typu. |
| Review | Pozorovaná změna namespace, druhu uzlu nebo třídy kardinality, kandidát přesunu či přejmenování. |
| Incompatible | Chybí potvrzená záznamová cesta nebo zmizela cesta povinného pole. |

`CompatibilityAsync` vrací identitu feedu, aktuálního snapshotu a revize spolu s počty porušení po polích. Kontroluje dostupnost záznamů, namespace URI, skutečnou kardinalitu jednotlivých záznamů, transformace a bezpečnostní limity. Nepozorované URI má závažnost Review, chybějící povinné hodnoty jsou blokující. Historie rozlišuje jedinečné profily (`History`), ověřená pozorování v pořadí akvizic (`Observations`) a zjištěné přechody (`Changes`). Závěry popisují pozorování dokumentů bez autoritativního XSD.

Jediný selektor s fallbackem může vyžadovat uchování událostí a materializaci celého záznamu, i když všechna ostatní pole lze číst proudově. U kořene vybraného jako záznam se rozpočet vztahuje na celý kořen. Při překročení kvóty operace končí diagnostikou `SubtreeBudget` před sestavením stromu. [Provozní hranice a návrh pro D](XML_PROCESSING_ARCHITECTURE.md)

## Limity RHM2

| Prostředek | Limit |
|---|---|
| Definice požadavku | 128 KiB UTF-8 JSON, 32 polí, 32 bindings, 512 znaků a 16 kroků na selektor, 8 transformací na pole |
| Jedno pole | nejvýše 1 024 hodnot, 65 536 UTF-16 jednotek na hodnotu, výchozí 256 a 16 384 |
| Jeden záznam | 131 072 účetních jednotek pro výsledky včetně interpretovaných hodnot a režie položek |
| Zachytávaný atribut | 65 536 UTF-16 jednotek, kontrola platí také pro pomocné atributy predikátů a fallbacku |
| Podstrom pro XPath | výchozí účetní rozpočet 512 KiB, konfigurovatelný od 1 KiB po 2 MiB |
| Fyzický fragment / logická zpráva | 16 KiB / 1 MiB, další fragmenty musejí mít stejný typ |
| Výstupní relace | výchozí 128 MiB, nejvýše 256 MiB včetně hlaviček fragmentů |
| Profil u hostitele | nejvýše 8 192 unikátních cest, 16 MiB serializovaných profilových zpráv, 65 536 znaků na přenesenou kanonickou cestu |
| Pomalý spotřebitel | fronta čtyř předběžných záznamů plus právě sestavovaná zpráva |

Původní příkaz RHB1 nadále obsluhuje akvizici. RHM2 použije stejný Windows job, watchdog a pravidla vlastnictví streamu. Host předává magické číslo, náhodnou 16bajtovou výzvu, limit bajtů XML a délkově omezený požadavek včetně očekávaného SHA-256. Následuje XML do EOF. Worker vrátí identitu relace a rámce Record, Progress, Path, Failure nebo End. Šestibajtová hlavička obsahuje typ, příznak konce logické zprávy a little-endian délku fragmentu. Host hlídá délky před alokací, pořadí, identitu polí, výběr záznamů, počty, chyby, vazby rodičů a závěrečný EOF. Nezávisle spočítá SHA vstupu a vyčká na úspěšný exit a spojení obou IPC úloh. Diagnostika používá kódy bez XML hodnot.

Indexace potvrzené revize ve fázi D používá MappingSink v samostatné relaci RHI1. Kontrola všech povinných polí, násobnosti a interpretace probíhá při průchodu cílovým snapshotem. Sémantické hledání může omezit vyhledávatelné FieldId při zachování kompatibility celé revize. UI strukturální historie má nabídnout explicitní volbu revize pro ChangesForRevision a zobrazit identitu vybraného kontextu. [Index a životnost výsledků](XML_FEED_INDEXING.md)

Spotřebitel čte `MappingRun.Records.ReadAllAsync()` průběžně. Až úspěch `Completion` opravňuje potvrdit výslednou transakci. Při předčasném ukončení čtení má spotřebitel zrušit nebo asynchronně uvolnit run, aby se čekající zápis odblokoval. Aplikační callback na IPC pumpě neběží. Příliš velký jednotlivý záznam nebo výstup celé relace skončí diagnostikou. V této etapě je jednotkou předání spotřebiteli jeden omezený záznam. [Výsledky a omezení měření](evidence/xml-feed-explorer-phase-c/README.md)
