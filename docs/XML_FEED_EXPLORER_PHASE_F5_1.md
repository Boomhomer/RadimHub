# XML Feed Explorer F5.1 · Zpřesnění vyhledávání

F5.1 řeší čtyři nálezy z review fáze F5. Výchozí revize byla `1e1edc9bf0addf9caf5232fb9571cab32c0d9475`. Obsah vyhledávání a podmínky pokrytí dál určuje F5.

## F5-01 · Úplnost indexového výřezu

Strom používá stejná označení úplnosti jako prohlížeč XML. Nově vytvořená generace zaznamená skutečný ořez do volitelného příznaku události detailu. Otevřené uzly na hranici výřezu dostanou značku `[Možná neúplné]`. U nezachycených uzlů uvádí hlavička omezeného stromu `[Přítomnost neznámá]`. Starší generace se čtou beze změny schématu a hraniční hodnota bez příznaku zůstává označena jako nejistá. U již uzavřeného elementu lze poznat i nepřítomnost textu a vnořených elementů. Přítomný prázdný atribut má vlastní označení.

Výpustka v náhledu může označovat pouze délku zobrazení. Tooltip vysvětlí stav, kopírování uzlu předá celý zachycený text a ponechá značku skutečné či možné neúplnosti. Kopie XML obsahuje štítek rekonstrukce a při omezení i značku neúplnosti. Výběr výsledku čte omezený detail generace. Čtení výskytu ze snapshotu je dostupné jako samostatná akce.

## F5-02 · Obnova pinů

Každá výsledková relace má vlastní obnovovací práci. První pokus následuje přibližně po 30 sekundách a obnovuje tříminutové piny. Obnova se dokončuje sériově na pozadí také při dotazu a otevřeném modálním detailu. `IndexSearch.TryRenew` používá krátký SQLite timeout a při zámku vybízí k novému pokusu bez prodloužení životnosti neúspěšným pokusem. Zápis v transakci obnovuje pouze platné piny stejné relace. `Renew` zůstává dostupné stávajícím volajícím a vstupní meze délky pronájmu se nemění.

Při skutečném vypršení se dotčené výsledky zneplatní, rozšířený detail se zavře a stav vyzve k novému vyhledání. Změna vstupu, odchod ze sekce a ukončení modulu zastaví obnovovací práci a vyčkají na její dokončení před uvolněním pinů. Upozornění se vztahuje k relaci, kterou uživatel právě používá. Aktivace nové generace pouze zobrazí upozornění. Výsledky a navazující prohlížeč používají identitu původní připnuté generace.

## F5-03 · Bezpečná schránka

Tabulkové akce publikují formáty Windows `XML Spreadsheet` a `UnicodeText`. Excel dostává explicitně typované buňky. Identifikátory, původní hodnoty a výsledky bez doloženého číselného typu jsou řetězce. Čísla se zapisují pouze u doložených hodnot v přesném invariantním zápisu v mezích desetinné přesnosti Excelu. Znakový obsah prochází XML serializátorem a do atributů ani vzorců se nevkládá. Vnitřní tabulátory a konce řádků používají znakové reference, které při vložení zachovají původní znaky.

Textová varianta používá tabulátory a CRLF jako hranice buněk a řádků. Vnitřní tabulátory, konce řádků a řídicí nebo skryté znaky zapisuje viditelným kódem. Rizikové a číslicí začínající texty označuje předponou `[Text]`, včetně rizik nalezených po normalizaci Unicode. Stav po kopírování uvádí změnu reprezentace. Znaky nepovolené v XML se viditelně zapíší i ve strukturované variantě. Při hodnotě delší než 32 767 znaků zůstává dostupný bezpečný text pro další zpracování. Vložení jiným programem závisí na tom, který formát schránky program přijímá.

Limity jsou 5 000 pozic v obdélníku a jeden milion znaků textové varianty. Prázdný obsah, překročení limitu a nedostupná schránka mají vlastní stavové hlášení.

## F5-04 · Geometrie výběru

Obdélník vychází z viditelných řádků po aktuálním seřazení a viditelných sloupců v pořadí jejich zobrazení. Uvnitř se zachovají i mezery mezi buňkami a prázdné řádky. Schránka obsahuje hodnoty pouze z vybraných pozic. Stejnou cestu používá Ctrl+C i kontextová akce Kopírovat výběr. Kontextová nabídka umožňuje také kopii samostatné buňky, celých řádků a aktuální stránky.

## Ověření a vydání

Postup a rozsah dokládá [evidence F5.1](evidence/xml-feed-explorer-phase-f5-1/README.md). Použité výchozí důkazy jsou v [evidenci F5](evidence/xml-feed-explorer-phase-f5/README.md).

Předávací sestavení je Release pro Windows x64 v `artifacts/current/RadimHub.Shell.exe`. Publikace využívá stávající izolovaný XML worker s přibaleným runtime. Verze komponent zůstávají stejné, protože jde o předání oprav k technickému review.
