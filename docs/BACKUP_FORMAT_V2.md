# Backup Format V2 — společná modernizace RH-050

Schválený architektonický směr · 9. 12. 2026 · nezahájeno. Vznik na základě [review Mastermindu](MASTERMIND_RH065_REVIEW.md) R2 a [schválených závěrů](MASTERMIND_RH065.md). Dokončené RH-050 zůstává uzavřené; toto je budoucí rozšíření, nikoli změna produkčního kódu.

## Důvod

V aktuálním `src/RadimHub.Backup/BackupFormat.cs` ověřeny `PayloadBytes = 32 * 1024 * 1024`, `DocumentBytes = 64 * 1024 * 1024`, `JsonDepth = 48`. JSON formát není vhodný pro rozsáhlé binární prostředky. Potřeba se týká Mastermindu (.mmind s přílohami) a potenciálně Archivistu a Cookbooku (obrazová data a databáze). Neřešit pouhým zvýšením limitů nebo tichým vynecháním příloh.

## Schválený směr

- Standardní ZIP kontejner s verzovaným UTF-8 JSON manifestem a binárními položkami.
- Streamované vytváření a obnova, omezené využití paměti, kontrolní součty a validace manifestu, obsahu i referencí.
- Selektivní obnova modulů; zachovat existující Merge/Replace, ochranné kopie, transakční protokol a doménovou validaci.
- Čtení stávajících JSON záloh V1 bez ztráty jejich významu; samostatná výměna JSON dat zůstává možná.
- Připravenost pro NAS/přenosná úložiště po kvalifikaci skutečných záruk zápisu a zotavení.
- Mastermind: úplná záloha interních dokumentů, potřebných prostředků, knihovních metadat, vlastních šablon a stylů; pravidla externích odkazů, archivu a koše konkretizovat. Nezálohovat automaticky cache, dočasná data a libovolné externí soubory.

## Otevřené technické body

Audit stávajících Backup/Restore/Storage kontraktů, vztah k RH-064 (RHA) a volba jediného vhodného kontejnerového řešení; přípona, přesné schéma, algoritmus integrity, limity, komprese, retence, kvalifikace úložišť, bezpečné čtení ZIP (cesty, duplicity, dekomprese, velikost), kompatibilita V1/V2, ochrana citlivých dat, selhání nebo přerušení obnovy, chování při souběhu. Šifrování není tímto schválením nově rozhodnuto. Konkrétní rozsah Archivistu a Cookbooku odvodit z jejich budoucích datových kontraktů; neukládat soukromé katalogy do Gitu.

## Akceptace a stav předání

Po samostatném schválení implementace prokázat round-trip velkých binárních položek bez nepřiměřené alokace, kompatibilitu V1, selektivní obnovu, zachování dat při chybě a konfliktu, odmítnutí poškozených či škodlivých kontejnerů, relevantní regresní testy všech skutečně dotčených modulů. Limity a síťové chování doložit měřením. Kompletní produkční integrace Mastermindu závisí na kvalifikovaném zálohování jeho binárních dat.

Stav: dokumentační rozhodnutí, ověřeny uvedené konstanty ve zdrojovém kódu; žádný prototyp, změna kódu, testy, vydání nebo implementační etapa nebyly zahájeny. Priorita a případné nové RH-ID zůstávají k samostatnému rozhodnutí.
