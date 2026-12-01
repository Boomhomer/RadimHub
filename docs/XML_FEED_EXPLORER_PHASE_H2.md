# H2 · XML strom, mapování a produktové parametry

## Prohlížeč a mapovací editor

- **UX-014** `FluentTextBox` rezervuje nativní klientské ploše vlastní výřez. Rámeček se dříve počítal z tohoto zmenšeného obdélníku. Vykreslení nyní používá rozměry celého okna ovládacího prvku a vynechá nativní klientskou plochu. Změna fontu nebo DPI přepočítá její geometrii. Nativní editace, výběr, schránka a maskování používají stávající WinForms `TextBox`.
- **UX-015 a UX-018** Prohlížeč i editor sdílejí vykreslení, vyhledávání a načítání větví. Struktura stránkuje děti po 128 uzlech a nabízí až 64 přímých výsledků hledání. Ukázková data čtou jeden konkrétní výskyt z cache izolovaného viewer workeru. Výchozí větev odpovídá záznamové cestě. Kontextová nabídka umožňuje prozkoumat i jinou větev. Režim se ukládá pro každou pracovní plochu.
- Ukázka zachovává pořadí, násobnost, atributy a jmenné prostory. Vnořené elementy se po načtení ukazují sbalené. Výřez má stávající limit 64 KiB událostí a 512 uzlů. Označuje hranici výřezu, zkrácený text, prázdnou hodnotu a nedostupná data. Chybějící uzly zůstávají mimo strom. Hledání neprohlašuje neúplný výřez za důkaz nepřítomnosti.
- **UX-016** Při prvním načtení Mapování nebo otevření editoru katalog transakčně připraví 39 výchozích polí, pokud se o schématu dosud nerozhodlo a katalog žádné skupiny neobsahuje. Opakované načtení používá uložené identity a zachová uživatelské skupiny, úpravy, archivaci i dřívější záměrně prázdné schéma. Návrhy vznikají po výběru platné záznamové cesty.
- **UX-017 a UX-019** Přiřazení používá vybrané cílové pole nebo otevře hledání podle názvu pole či skupiny. Nové sdílené pole vyžaduje potvrzení v jeho editoru. Přetažení ze vzorku používá stejnou strukturální identitu jako přetažení ze struktury. Editor má společnou hlavičku, výchozí poměr 50:50 a uložené dělicí příčky. V nízkém okně se náhled výchozím způsobem sbalí a lze jej znovu otevřít.

## Produktové parametry

`MappingField.Parameters` rozšiřuje stávající vazbu pole se strojovým názvem `parameters`. Kolekce ukládá seřazené definice s GUID platným v rámci profilu. Definice používá společný selektor, extrakci, násobnost, typ, kulturu, transformace a normalizaci jednotek. Doplňuje název, vlastní jednotku, pravidlo prázdné hodnoty a volitelnou identitu porovnání. Duplicitní zobrazované názvy jsou platné a hodnoty zůstávají v pořadí definic.

Přidání z XML stromu otevře nastavení parametru s předvyplněným názvem a relativním selektorem. Editor kolekce umožňuje přidání, úpravu, změnu pořadí i odebrání. Ukázka obsahuje původní a interpretované hodnoty. U neověřené jednotky zůstávají původní text a diagnostika. Podporované fyzikální převody používají stávající registr a důkaz převodu. Výchozí registry jednotek se v H2 nerozšiřují.

Izolovaný worker čte parametry stejným `MappingSink` jako ostatní pole. Volitelný parametr bez hodnoty nebo s chybou převodu zachová stav a původní text v kolekci. Závazné limity, integrita protokolu a potvrzení generace se uplatňují stejně jako u běžného mapování.

## Index, analytika a export

- Katalog v11 přidává sloupec kolekce k fyzickému tělu záznamu a rozlišovací sloupec pro položky vyhledávacího indexu. Migrace se provádí ve stávající transakci při otevření katalogu. Zachová revize, snapshoty, aktivní generace, historické hodnoty i konfiguraci. Starší verze aplikace neumí otevřít katalog v11.
- Kolekce sdílí generaci a životní cyklus těla záznamu. Obsahový otisk zahrnuje hodnoty, prázdnost i konfiguraci parametrů. Nezměněná těla lze znovu použít při inkrementálním běhu se stejnou konfigurací. Otevřený detail čte z připnuté generace. Starší anonymní vazby zůstávají obyčejnými vícehodnotovými poli. Pojmenované parametry se objeví po potvrzení nové revize a dokončení její sémantické indexace.
- Stávající index zpřístupňuje přesné i textové hledání názvu a hodnoty. Detail produktu zobrazuje pojmenované položky včetně typu, jednotky, diagnostiky a zdrojové XML cesty.
- Porovnání používá explicitně zadanou identitu, pokud ji definice obsahuje. Jinak páruje parametry téhož feedu a profilu podle jejich GUID. Porovnatelné musí být také typ a jednotka. Fyzikální převod používá stávající pravidla pro ověřené, historické a předpokládané jednotky. Bez vazby na stejný profil či explicitní identitu nelze shodu vyvodit ze zobrazovaného názvu.
- Obohacování používá stejná pravidla pro dostupnost a původ. Při výběru nebo sjednocení zdrojů zachová strukturu jednotlivých parametrů. CSV a XLSX používají stejnou projekci jako náhled. Spojený sloupec je pole JSON s číselnými a logickými výsledky v jejich typech a s původním textem zvlášť. Režim jednotlivých výskytů zapisuje po jednom objektu. XLSX pro nadlimitní JSON použije propojený list, pokud je povolený.
- Export mapovacího profilu s kolekcí používá JSON v3. Starší v1 a v2 jsou čitelné. Přenos a kopírování zachovávají místní identity a pořadí parametrů. Import profilu používá dosavadní kontrolu identity společných polí. Pro přenos mezi katalogy se proto přenáší i odpovídající sdílené schéma.

## Rozpočty

Profil má nejvýše 64 pojmenovaných parametrů a celkem 128 extrakčních vazeb. Jeden parametr má nejvýše 8 původních a 8 interpretovaných hodnot, název do 128 znaků, jednotku do 32 znaků a hodnotu do 4 096 znaků. Platí také sdílený rozpočet 131 072 pracovních jednotek mapování na záznam a existující limity podstromu, rámců, času a paměti workeru. Uložená kolekce má limit 1 MiB na tělo záznamu. Pro analytickou projekci platí 64 KiB na kolekci a 128 skupin parametrů na porovnávaný produkt. Analytika označí výsledek za neúplný při dosažení těchto hranic.

[Vizuální ověření v obou motivech](evidence/xml-feed-explorer-phase-h2/README.md)

## Ověření a vydání

- Integrační průchod `h2` použil syntetický XML feed se strukturou produktů.
  Ověřil registraci, akvizici, náhled z workeru, potvrzení revize, kopii a JSON
  profilu, migraci v10, historickou anonymní vazbu, přesné i textové hledání,
  detail, inkrementální indexaci, připnutou generaci, porovnání, obohacení a
  shodu náhledu s reálnými soubory CSV a XLSX.
- Testování pokrylo změněné kontrakty a jejich konzumenty v mapování,
  normalizaci, indexaci, vyhledávání, historii, analytice a exportu. Publikovaný
  Shell prošel scénáři Mapování a H1. Samostatný proces ověřil obnovu nastavení.
- Širší regrese Shellu vykázala 60 úspěšných a 1 neúspěšný základní test a
  47 úspěšných a 1 neúspěšný test UI. Obě selhání se shodují s předchozí
  sestavou. Jde o obrazovou referenci ImageConverteru a kontrast karty
  Rozcestníku při najetí ve světlém motivu. Historické distribuční a dlouhé
  výkonnostní běhy se neopakovaly.
- XML Feed Explorer má verzi 0.3.0. RadimHub.XmlProcessing, RadimHub.XmlFeeds
  a RadimHub.XmlWorker mají verzi 0.2.0 kvůli rozšířeným mapovacím, indexovým
  a IPC kontraktům. Oprava RadimHub.Controls je součástí tohoto sestavení.
  Vlastní vydání ovládacích prvků není potřeba, protože jejich veřejný kontrakt
  se nemění. Shell používá svou stávající verzi 0.3.0.
- Pracovní sestavení Release Windows x64 je v `artifacts/current`. Shell
  spouští izolovaný worker v podsložce `XmlWorker`.
