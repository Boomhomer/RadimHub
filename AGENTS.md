# Pracovní prostředí RadimHubu

## Verzování

- Shell a všechny stávající i budoucí moduly mají vlastní nezávislou verzi ve tvaru `MAJOR.MINOR.PATCH`. Jediným zdrojem čísla verze každé komponenty je vlastnost `<Version>` v jejím souboru `.csproj`.
- Při dokončení každé vývojové etapy Codex vyhodnotí změny u každé dotčené komponenty. Pokud etapa nové vydání nevyžaduje, stručně zdůvodní proč.
- Pro zásadní nebo nekompatibilní změny zvyš `MAJOR`, pro nové funkce a významná rozšíření nebo modernizace `MINOR`, pro opravy chyb a drobná vylepšení `PATCH`.
- Při schváleném vydání změň verzi pouze vydávané komponenty a do jejího `CHANGELOG.md` přidej záznam se stejným číslem. Commit ani sestavení samy o sobě verzi nezvyšují.
- Každý nový modul předává svou verzi v `ModuleInfo.Version` pomocí `ComponentVersion.Of(typeof(TypModulu))`, kde typ pochází z vlastního sestavení modulu. Shell zobrazuje tuto hodnotu pro všechny moduly stejně a vlastní verzi čte přes `ComponentVersion`. Čísla verzí do UI nezapisuj ručně.

## Práce v repozitáři

- Při tvorbě každého modulu dodržuj [designový standard modulů](docs/MODULE_DESIGN_GUIDELINES.md) včetně povinné vizuální kontroly před dokončením.

- Jediným pracovním kořenem je aktuální kořen existujícího Git repozitáře RadimHub, ověřený pomocí `git rev-parse --show-toplevel`. Repozitář může být na různých počítačích umístěn v různých adresářích. Bez výslovného souhlasu nevytvářej další klony, worktree ani paralelní pracovní kopie. Všechny buildy a pracovní artefakty ukládej do existujících ignorovaných adresářů uvnitř aktuálního repozitáře.
- Build výstupy, lokální kandidáty a neregenerovatelné pracovní artefakty ukládej do vhodných podsložek `artifacts/`. Git musí tento adresář ignorovat.
- Při každém požadavku na sestavení aplikace pro místní testování aktualizuj celé sestavení Release pro Windows x64 v `artifacts/current/`. Uživatel vždy spouští `artifacts/current/RadimHub.Shell.exe`.
- Duplicitní kopie projektu a velké archivy vytvářej pouze při konkrétní potřebě.
- Po každé vývojové fázi ukliď nepotřebné regenerovatelné výstupy.
- Před mazáním ověř vlastníka a účel dat, skutečnou cestu včetně případných přesměrování a zda jsou data nahraditelná.

## Střídání agentů

- Na projektu se střídají Codex a Claude, vždy pracuje jen jeden z nich. Pravidla této sekce platí pro oba a na všech počítačích. Druhý agent mezitím nic neupravuje ani nespouští build, protože i ten může změnit lock soubory a `artifacts/current/`.
- Před začátkem práce zkontroluj `git status`, poslední commity a skutečný stav vzdálené větve, například pomocí `git ls-remote`. Samotný `git status` porovnává jen s naposledy staženým stavem. Pull proveď pouze se souhlasem uživatele.
- Při předání dokonči rozdělanou práci a stručně popiš, co se změnilo a co bylo otestováno. Commit a push proveď pouze se souhlasem uživatele.
- Cizí neuložené změny ani stash neměň, nemaž a necommituj.
- Pokud se stav repozitáře během práce nečekaně změní, zastav se a zeptej se uživatele.

## Rozsah testování

- Rozsah testování vždy odvoď od skutečného rozsahu změn, rizik a přímých i nepřímých dopadů na závislé komponenty.
- Před testováním vyhodnoť dotčené funkce, komponenty a jejich závislosti. Spouštěj nové testy, testy změněných částí a pouze nezbytné regresní testy ovlivněných funkcí.
- U kosmetických úprav UI a drobných oprav preferuj cílené testy. Zachovej povinnou vizuální kontrolu v rozsahu změny podle designového standardu modulů.
- Nespouštěj automaticky kompletní testovací sadu RadimHubu po každé změně, commitu nebo dílčí vývojové etapě. Změna sdílené komponenty nebo kontraktu vyžaduje relevantní testy všech skutečně dotčených konzumentů.
- Neopakuj náročné benchmarky, distribuční testy ani dlouhodobé zátěžové testy, pokud změna nemůže ovlivnit jejich výsledky. Dřívější výsledky lze převzít pouze při doložené nezměněnosti relevantního kódu, závislostí a testovacích podmínek.
- Kompletní regresní sadu spusť před finálním vydáním a při rozsáhlých architektonických změnách nebo významných integračních milnících, pokud jejich dopad nelze spolehlivě omezit cílenými testy.
- V závěrečném reportu uveď provedené testy, jejich výsledky, zdůvodnění zvoleného rozsahu, případné neprovedené relevantní testy a zbývající rizika. Jasně odliš nově naměřené výsledky od převzatých; neprovedené testy nevydávej za úspěšné.
