# G4.1 – cílené dohledávání a strategie výběru

G4-01 odstraňuje mezikrok, při kterém obohacování nejprve vytvářelo
porovnání všech produktů. Po ověření konfigurace se deduplikují neprázdné
hledané klíče, připnou dostupné generace a ověří sémantické pokrytí jejich
identifikačních polí. Výstup stále zachovává pořadí i duplicity vstupních
řádků. Ruční zásahy se ukládají podle čísla vstupního řádku.

Přesné hledání bere až 64 klíčů na dotaz. První komponentu vyhledá přes
`ValueField` v původní reprezentaci. Další komponenty ověří přes
`ValueRecord` na stejném těle záznamu. `GenerationOrigins` a `MembersByBody`
převádějí tělo na členství, pořadí a výskyt v připnuté generaci. Shodné
opakování stejného identifikátoru se započítá jednou. Rozdílná původní hodnota
téže komponenty záznam označí jako nejednoznačný. Tato cesta funguje i pro
nekompatibilní uložený `recordKey`. Jeho otisk vyžaduje právě jeden původní
výskyt na komponentu, zatímco G4 připouští opakování stejné hodnoty.

Pravidla `Trim` a `IgnoreCase` používají omezené čtení původních hodnot.
`ValueFolded` kromě změny velikosti písmen provádí také NFC, a má tedy jinou
sémantiku. Náhradní čtení ověřuje hodnoty v .NET a přečte nejvýše 5 000
záznamů na zdroj po 128. U neúplných původních hodnot nebo při dosažení
rozpočtu nevydává potvrzení nepřítomnosti ani jednoznačnosti.

Důkaz se ukládá pro každý klíč a zdroj. Dokončené čtení pokrytého zdroje
potvrzuje nepřítomnost při nulovém počtu shod a jednoznačnost při jedné
jednoznačné shodě. Neúplná dávka zachovává dostupné kandidáty a označuje
jedinou shodu jako doloženou existenci bez dokladu jednoznačnosti.
Nepokryté pole, nedostupná generace a nejednoznačná identita mají vlastní
stavy. Potvrzené duplicity zůstávají viditelné i při neúplném čtení.

Na relaci připadá nejvýše 100 000 kandidátních vazeb, 2 048 na dávku,
48 MiB kandidátních podkladů a dvě minuty dohledávání. Podklady se ukládají
do stávajícího dočasného analytického SQLite úložiště a pouze pro
odpovídající kandidáty. Výběr dál používá `ComparisonRules` pro konflikty,
jednotky a ceny. Běžné porovnávání G1 zachovává původní chování.

G4-02 určuje následující hierarchii pro volbu Sjednotit.

| Strategie | Význam zapnutého sjednocení |
| --- | --- |
| Pouze ruční výběr | Hodnotu vybírá uživatel. Kandidáti zůstávají v detailu. |
| Pouze první vybraný zdroj | Výsledkem je hodnota tohoto zdroje. |
| Priorita | Sloučit lze pouze doložené použitelné hodnoty zdrojů z explicitního pořadí. |
| Bez výběru při konfliktu | Sjednocení vyžaduje úplnou evidenci bez konfliktu. |
| Pouze při shodě zdrojů | Sjednocení vyžaduje úplnou evidenci a shodu nejméně dvou hodnot. |

Každý skutečný přispěvatel si zachovává provenanci. Zrušení ručního zásahu
obnoví výsledek strategie. Nastavení existujících předvoleb se při načtení
nemění. Tabulka nastavení vysvětluje, jak se sjednocení kombinuje se strategií.

Cílené ověření používá malou syntetickou XML fixture se skutečně sdílenými
těly, doplněnou o technické řádky přímo v dočasné databázi. Měření zahrnuje
250 008 členství, šest unikátních dotazů, pět kandidátních vazeb a nula
náhradně čtených záznamů. Známý produkt je na pořadí 250 002.
Podrobnosti a uživatelský průchod jsou ve [společné evidenci](evidence/xml-feed-explorer-phase-g4-1-g5-1/README.md).
