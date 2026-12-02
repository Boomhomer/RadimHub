# G3 Hardening – cílené opravy historické analytiky

Pracovní evidence z 30. 11. 2026. Výchozí commit
`9d4fca3a73f66cdeaedf7b8665616cc5e57182f1`, větev
`feature/xml-feed-explorer-ui`. Tento dokument popisuje pouze část A zadání
G3 Hardening + G4 + G5. Navazující implementace mají vlastní dokumentaci
[G4](XML_FEED_EXPLORER_PHASE_G4.md) a [G5](XML_FEED_EXPLORER_PHASE_G5.md).

## G3-01: úplnost evidence

`HistorySummary.Evidence` odděluje dokončení výpočtu, vyčerpání načítaných
vstupů, dostupnost vybraných generací, pokrytí identit, kompatibilitu mapování
a dokončení materializace výsledků. `LowerBound` nově upozorňuje na neúplnou
evidenci i při výpočtu dokončeném bez rozpočtového omezení. Nejde o pokyn
přidávat znak ≥ ke každému dílčímu počtu: při neúplném pokrytí nemusí být
jednotlivé klasifikační počty matematickou dolní mezí úplného sortimentu.

Počty přečtených záznamů zůstávají přesné pro skutečně zpracovaný rozsah.
Počty identit a klasifikovaných skupin označuje UI výslovně jako dostupnou
vyhodnocenou evidenci, nikoliv úplný dodavatelský sortiment. Stejný příznak
se zobrazuje i po změně stránky nebo filtru. Budoucí export musí přenést
`Evidence`, nikoliv odvozovat úplnost pouze z `InputLimit` a `ResultLimit`.

`HistorySource.Complete` navíc ověřuje pokrytí všech identifikačních polí.
Samotné vyčerpání indexu bez identifikačního pole není důkaz úplnosti identity.
Konkrétní skupiny, jejich členové a doložené hodnoty zůstávají dostupné.
Pravidla potvrzení identity, nepřítomnosti a výpočtu čisté změny se neuvolňují.
Chybějící klíč může skrývat dalšího člena skupiny, proto z dvojice dostupných
záznamů v takovém případě nevzniká automaticky potvrzená jednoznačná identita.

Dostupnost se vztahuje na dvě konkrétní připnuté generace. Akvizice bez indexu
mezi nimi zůstává mezerou časové řady a sama nezneplatňuje úplný dostupný pár.

## G3-02: příčina změny hodnoty

Příznaky `Empty` a `Missing` vyjadřují doložený stav, nikoliv ztrátu evidence.
Příčina používá masku `Truncated | Omitted | Unknown`; kombinace této masky
s `Empty` nebo `Missing` zůstává neúplná. Doložené přechody prázdná/neprázdná
a přítomná/nepřítomná hodnota mohou při kompatibilním kontextu znamenat změnu
zdroje. Změna mapování ponechává klasifikaci `Both` nebo `Interpretation`;
změna selektoru bez srovnatelného kontextu ponechává `Uncertain`.
Pravidla fyzikálních jednotek a cenové srovnatelnosti se nemění.

## G3-03: přesná poloha grafu

`HistoryChartScale.Position` používá existující pevnou škálu `ComparisonRules`
(`BigInteger`, 28 desetinných míst). Nejprve přesně odečte minimum a rozsah,
teprve potom převede čitatele a jmenovatele na `double` pro poměr 0 až 1.
Nedochází k odečítání absolutních `double` ani k přetečení rozdílu `decimal`.
Nulové rozpětí se vykreslí doprostřed. Časy, oddělené série, přerušení,
podmíněné značky a skutečná data zůstávají zachované.
Levé odsazení grafu respektuje změřenou šířku číselných popisků, aby velké
přesné hodnoty nepřekrývaly vykreslené body.

## Nové cílené ověření

Samostatný režim testovacího programu `g3-hardening` rozšiřuje existující
`HistoryChecks` a `HistoryValueChecks`. Obsahuje algoritmické kontroly
grafické škály a příčin změny i integrační kontroly skutečně vytvořených
syntetických indexů přes izolovaný XML worker.

- Dokončený výpočet nad neúplnými identitami; přesné počty zpracovaných záznamů.
- Chybějící, neindexované, nejednoznačné a zkrácené identifikátory.
- Zachování členů skupiny a soulad souhrnu s globálním filtrem.
- Doložená prázdná hodnota v obou směrech, doložená nepřítomnost a příznaky neúplnosti.
- Souběžná změna mapování, změna selektoru, stejný zdroj.
- Velké blízké hodnoty, záporné hodnoty, nulové rozpětí, celý rozsah decimal
  a rozdíl 10⁻²⁸.
- Rozpočtově omezený výpočet; historická mezera mezi dostupnými indexy; uvolnění pinů.

Release sestavení backendových testů, XML workeru a modulu prošla bez chyb
a varování. Cílený režim prošel. Kompletní G1/G2/G3, ostatní moduly,
akvizice a velké benchmarky se neopakovaly: nejsou měněny jejich algoritmy
ani kontrakty. Zpřístupnění existující škálovací funkce je pouze interní;
výpočet srovnávacích rozdílů zůstává stejný.

Izolované vykreslení skutečného ovládacího prvku `HistoryChart` bylo vizuálně
zkontrolováno v obou motivech při skutečném DPI 96 a rozměru 1120 × 400.
Pracovní výstupy jsou `artifacts/g3-hardening/chart-light.png` a
`artifacts/g3-hardening/chart-dark.png`; reprodukční program je ve
`artifacts/g3-hardening/visual/`. Jsou to rendery konkrétního ovládacího
prvku, nikoliv screenshoty publikovaného Shellu.

## Společné ověření a omezení

Kombinovaný průchod publikovaným Shellem ověřil upozornění na neúplnou
evidenci po dokončeném výpočtu, zdrojovou příčinu přechodu prázdného názvu
na neprázdný a časovou řadu velkých blízkých hodnot. Skutečný přenos
historické hodnoty `decimal.MaxValue` ze schránky do prázdného Excelu
zachoval všech 29 číslic jako text. Nové testy a skutečné screenshoty
dokládá [společná evidence G4/G5](evidence/xml-feed-explorer-phase-g4-g5/README.md).
Vyšší nativní DPI se v tomto běhu nekvalifikovalo; zůstává požadavkem H.
Předchozí evidence tvoří kontext a nenahrazuje nové cílené ověření oprav.

Verze XmlFeeds ani XmlFeedExplorer se nezvyšují: uživatel výslovně zakázal
změnu produktových verzí a tato práce není finální vydání H. Na vstupu byly
lokálně změněné dva soubory `packages.lock.json`; zůstávají mimo implementační
commit. Nedochází ke změně main, artworku, AGENTS.md ani roadmapy.
