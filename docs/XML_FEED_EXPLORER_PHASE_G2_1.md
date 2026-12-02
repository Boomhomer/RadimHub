# XML Feed Explorer – G2.1

## Historické jednotky

Kontrola kvality používá stejnou rozhodovací logiku jako porovnání G1.1. Známý a kompatibilní cílový kontext umožňuje po výslovném povolení vyhodnotit úplnou historickou číselnou hodnotu bez provenance. Výsledek je podmíněný. Starší doložený převod, ručně ověřený převod, předpoklad, výchozí jednotka a přepsaná deklarace si zachovávají původ. Nedostupná provenance uložená v indexu, neúplná hodnota a skutečně nekompatibilní jednotka zůstávají nevyhodnotitelné.

## Agregace a rozpočty

Limit uložených nálezů omezuje výsledkový výřez. Vyhodnocování uložených kontrol pokračuje v platných limitech vstupů a úložiště. Souhrn a přehledy podle feedu, pravidla, pole a závažnosti rozlišují zjištěné, uložené a vynechané nálezy. Nevyhodnotitelné kontroly navíc rozlišují jednotlivě dostupné, skryté konfigurací a vynechané limitem. Dotčený záznam se započte jednou, i když jednotlivý věcný nález není uložen. Dokončený výpočet jedinečnosti zachová počet skutečných kolizí při omezeném výřezu nálezů. Při neúplném čtení nebo vyhodnocení je počet nálezů známá dolní hranice. Počet ve stránkované tabulce se počítá nad uloženými nálezy splňujícími globální filtr.

## Typová validace

Rozsah vyžaduje číselné pole. Vztah vyžaduje dvě kompatibilní číselná pole. Jedinečnost a textové formáty používají textová pole. Galerie vyžaduje vícehodnotové textové pole. Formát čísla ověřuje původní indexovaný zápis číselného pole. U fyzikálního rozsahu a vztahu se kontrolují interpretované hodnoty. Editor nabízí vhodná pole a relevantní volby a u nekompatibilního nastavení zobrazí důvod. Starší bezpečně čitelný dokument může ponechat neaktivní neplatné pravidlo pod původním ID. Aktivní neplatná pravidla označí správce a běh je přeskočí s uvedením jejich počtu.

## Úplnost uloženého důkazu

Výsledky evidují samostatně původní a interpretované hodnoty i identifikátory členů. Zkrácený text, vynechané výskyty, neznámá úplnost, chybějící hodnota a prázdná hodnota mají odlišné označení. Dávkové čtení a výsledkový výřez mají vlastní rozpočet. Výsledkový výřez omezuje každou reprezentaci na 24 výskytů a 2 048 znaků. Výřez nemění jistotu dříve vyhodnoceného nálezu. Označení se přenáší do typované schránky. Úplnou dostupnou hodnotu v indexu lze otevřít v detailu připnutého záznamu.

## Ověření

Cílený scénář G2.1 pokrývá historický režim, kompatibilitu se společnou logikou G1.1, typy pravidel a starší konfiguraci, limit uložených kolizí, potlačená zobrazení nevyhodnotitelných kontrol, agregace, globální filtr a důkazy z omezených i úplných hodnot. Scénář G1.1 ověřuje sdílenou srovnatelnost a její bezprostřední konzumenty. Přímé dopady včetně schránky dokládá kombinovaný průchod G2.1 a G3.1.
