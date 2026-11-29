# XML Feed Explorer F4.1 – ochrana sémantického mapování

## F4-01 · Limit mapovaných polí

`MappingRules.MaxFields` stanoví společný limit **128 vazeb** v profilu. Používá jej editor, validace plánu, import a export prostřednictvím katalogu, mapovací worker a výběr polí sémantického indexu. Indexovací worker přijímá nejvýše tři různé diagnostiky na pole skutečně odeslaného plánu. Jmenné prostory mají samostatný limit 32, selektivní index má samostatný limit 512 strukturálních cest.

Celý požadavek workeru má rozpočet 128 KiB. Odpověď používá úseky do 16 KiB a logické zprávy do 1 MiB. Extrakce nadále uplatňuje limity jednotlivých hodnot, počtu hodnot, 131 072 účtovaných jednotek na mapovaný záznam, rozpočet podstromu, čas a paměť izolovaného workeru. Rozpočet záznamu účtuje také původní a interpretované hodnoty a režii jejich uložení. Široký profil může narazit na některý z těchto limitů. SQLite schéma, formát protokolu, pravidla opětovného použití indexových záznamů a uložení potvrzených revizí zůstávají kompatibilní. Změna maxima neplánuje novou indexaci.

## F4-02 · Archivované definice

Katalog při zápisu chrání historický typ, kategorii, jednotku, povinnost, násobnost, identitu a vazbu na předchůdce archivované definice i po zániku přímých mapovacích závislostí. Editor archivovaného pole dovoluje upravit prezentační údaje. Import ověřuje shodu významu a archivace stávajících identit a kontroluje existenci a acykličnost řetězce předchůdců. Odstranění předchůdce nebo používaného pole blokuje katalog.

## F4-03 · Důkaz náhledu

`FeedMapping.PreviewEditorAsync` vytvoří důkaz v paměti až po úplném úspěšném dokončení stávajícího izolovaného workeru a kontrole výsledků. Důkaz náleží ke konkrétnímu katalogu, feedu, akvizici, hashi a strukturálnímu profilu. Obsahuje pořadí ověřených záznamů a otisk plánu včetně jmenných prostorů, transformací, složeného klíče a významově relevantních částí sémantického schématu. Úspěch vyžaduje úplnou shodu požadovaných ordinalů, mapování bez diagnostických chyb a platné a jedinečné klíče ve vzorku. Kontrola klíčů používá stejný výpočet z původních hodnot jako indexátor.

`ConfirmEditorDraft` uvnitř zapisovací transakce znovu čte uložený koncept, jeho klíč, schéma a identitu akvizice a profilu. Po shodě důkazu pokračuje stávající strukturální validace a potvrzení revize. Tím se souběžná změna konceptu nebo schématu projeví odmítnutím zastaralého důkazu. Dřívější potvrzovací vstup C/C1 odmítá potvrzení konceptů editoru a profilů navázaných na společné schéma. Potvrzení používá hotový výsledek náhledu, ponechává aktivní generaci a potvrzenou revizi zapisuje stejným způsobem jako dříve.

Důkaz je omezený na nejvýše osm záznamů a žije v běžící instanci katalogu. Ověřuje výsledek daného vzorku. Zajištění globální kompatibility a jedinečnosti dál náleží následnému zpracování.

## Ověření a publikace

Cílené ověření a jeden reprezentativní snímek jsou v [evidenci F4.1](evidence/xml-feed-explorer-phase-f4-1/README.md). Release Windows x64 je v `artifacts/current/RadimHub.Shell.exe` a zahrnuje izolovaný worker s vlastním runtime. F4.1 je technická oprava pro review a samostatné vydání komponent se touto etapou nezahajuje.
