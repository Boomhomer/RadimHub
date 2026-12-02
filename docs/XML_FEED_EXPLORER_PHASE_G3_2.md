# G3.2 · Historické změny sortimentu

V Analýze otevřete **Historii sortimentu**. V dialogu vyberte feed, výchozí a cílovou generaci a až čtyři textová sémantická pole. Výchozí nabídka používá aktivní index a předchozí dostupný aktivovaný index s odlišným hashem zdroje. Starší generace lze přidávat po stránkách. Kandidáty a Review je třeba výslovně povolit. Generace, poslední akvizice a dokončené pokusy o aktualizaci mají v dialogu samostatné záložky.

Výchozí shoda zachovává velká a malá písmena, mezery i počáteční nuly. Volby pro ignorování velikosti písmen a oříznutí mezer se použijí až po výslovném zapnutí. Každá část složeného klíče má vlastní GUID a původní hodnoty. Porovnání s podmíněnou shodou vyžaduje souhlas a může ukázat potvrzené členství v obou indexech při shodě klíče. Z jednostranného výskytu pak nelze doložit změnu dodavatelského sortimentu.

Výsledky obsahují počty fyzických záznamů, identit, duplicit a nepoužitelných klíčů. Jednostranný výskyt potvrzuje přidání nebo odebrání pouze při úplném načtení použitelných identit obou generací a kompatibilním mapování. Opětovná indexace stejného obsahu změnu sortimentu nepotvrzuje. Čistá změna a přehledový graf vyžadují výsledky bez nejednoznačných nebo neověřitelných identit. Procento vyžaduje nenulový doložený základ. U omezené analýzy souhrn označuje dostupné počty jako dolní hranice.

Dvojklik na identitu ukáže všechny její doložené členy. Každý záznam se otevírá stávajícím detailem podle konkrétní generace a ordinalu. Záložka **Pokrytí** zobrazuje dostupnost identifikačních polí a počty problémových klíčů. Tabulky podporují kopírování výběru. Nastavení ukládá feed, identifikační pole a pravidla shody.

## Integrace

- **FeedCatalog.ReadHistoryInventory** a **DefaultHistoryPair** načítají skutečné generace, akvizice a pokusy. Výběr používá data akvizice odděleně od indexace a aktivace.
- **FeedCatalog.CompareHistory** vytváří relaci nad dvěma konkrétními generacemi stejného feedu. **GenerationPins**, **AnalyticalPins** a **IndexSearch** zajišťují neměnnost, obnovu pinů a navigaci bez nového parsování XML.
- **HistorySession** používá stromovou cestu z indexu, sémantické pokrytí a pravidla klíčů G1. Má společný dočasný analytický prostor. Čte po dávkách a stránkuje řádky a členy přes stabilní kurzory. Relaci lze zrušit nebo ukončit, uvolní se piny i pracovní data.
- Relace omezuje vstup na 250 000 záznamů, 96 MiB přijatého obsahu a dvě minuty. Sestavení skupin má vlastní třicetisekundový limit. Částečný výsledek a zdroj omezení jsou viditelné. Kandidátní data vyžadují výslovný výběr.
- Párování pracuje se sémantickou záznamovou cestou a dostupnými původními hodnotami identifikátorů. Generaci bez této projekce lze vybrat pro zobrazení pokrytí. Podrobné pokusy a akvizice v dialogu jsou omezené na nejnovější stránku.

## Ověření

Cílený scénář **g32** používá skutečné generace z izolovaného syntetického katalogu. Ověřuje směr změn, přesný a složený klíč, opakování identifikátoru, změny násobnosti, stránkování, jiné mapování, nepokryté pole, kandidáta, stejný obsah, neměnný detail po nové aktivaci, omezený vstup, zrušení a uvolnění prostředků. Kombinovaný uživatelský průchod a měření jsou v evidenci G3.
