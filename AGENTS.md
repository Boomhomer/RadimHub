# Pracovní prostředí RadimHubu

## 0. Závazná priorita projektu a schválení před zahájením

RadimNexus (repozitář RadimHub) je osobní hobby projekt pro jednoho uživatele, nikoli enterprise produkt. Cílem je prakticky použitelná aplikace, radost z vývoje a úspora práce uživatele. Čas, vývojové limity a náklady na údržbu jsou omezené zdroje. Výchozí volbou je nejjednodušší bezpečné řešení odpovídající skutečnému využití. Tato pravidla jsou závazná i pro návrhy, zadání a review všech agentů.

Před zahájením každého nového modulu nebo větší modernizace předlož uživateli jeden stručný návrh ke schválení:

1. Záměr a konkrétní uživatelský scénář; skutečné prostředí, očekávaný objem dat a způsob použití.
2. Minimální funkční řešení, jeho ovládání a přiměřenou technickou implementaci; jasně vymez, co není součástí.
3. Odděleně označ nutné požadavky (s konkrétním zdůvodněním), užitečná rozšíření a volitelné nápady. Nepovinné položky nejsou součástí zadání bez výslovného souhlasu.
4. Rozsah testování a review, konkrétní velikosti testovacích dat, očekávaná časová náročnost a podmínky vydání. Preferuj malé reprezentativní scénáře a praktické ověření. Rozsáhlé benchmarky, zátěžové testy, plošné regrese a další kvalifikační etapy vyžadují výslovně schválený rozsah; pokud je podle dalších pravidel nutná regrese, zahrň ji už do návrhu a nespouštěj ji bez schválení.
5. Jednoznačná akceptační kritéria: dokončením je použitelná funkcionalita v aplikaci, nikoli interní prototyp nebo neaktivní implementace, pokud uživatel výslovně neschválil jiný cíl.

Bez výslovného souhlasu uživatele s funkcemi, technickým rozsahem, testováním a akceptací nezačínej implementaci. Schválený rozsah stručně zaznamenej do existující dokumentace; nevytvářej samostatný administrativní proces ani další etapy jen kvůli schválení. U drobných oprav stačí přímo schválené zadání a přiměřené cílené ověření. Pokud je nutná změna rozsahu nebo testovacího rozpočtu, zastav dotčenou část a vyžádej si souhlas; nepřidávej požadavky nepřímo přes review, akceptaci či zadání dalšímu agentovi. Na již schválené práci nevynucuj zpětně nové etapy. Nezaměňuj chybějící ověření za úspěšný test a nesnižuj ochranu skutečných uživatelských dat; případné výjimky z dříve schválených bran rozhoduje uživatel po vysvětlení konkrétního rizika.

## Řízení rozsahu a dokončování etap

- Schválené zadání, rozsah, akceptační kritéria a podmínky vydání jsou závazné. Před implementací je vyjasni v přiměřeném rozsahu; během práce je svévolně nerozšiřuj.
- Implementuj nejmenší přiměřené řešení, které splní schválené zadání a zachová stávající bezpečnostní, datové a kompatibilitní kontrakty. Neprováděj oportunistické refaktory, nové funkce ani architektonická rozšíření mimo zadání.
- Změnu rozsahu navrhni pouze tehdy, když konkrétní doložený problém brání splnění zadání nebo ohrožuje bezpečnost, integritu dat či základní funkčnost. Popiš důvod, minimální nutnou změnu, dopad na dokončení a alternativy. Před rozšířením si vyžádej výslovný souhlas uživatele. Běžné opravy uvnitř schváleného rozsahu nový souhlas nevyžadují.
- Nové nápady, nepovinná vylepšení, kosmetiku a neblokující technický dluh stručně eviduj v existujícím backlogu nebo předání. Neimplementuj je ani z nich nevytvářej nové podmínky dokončení bez schválení.
- Review ověřuje schválené požadavky a skutečná rizika změn; není příležitostí k rozšiřování produktu. Povinně řeš kritické a závažné vady a další vady, které prokazatelně brání akceptaci nebo ohrožují data či bezpečnost. Závažnost odůvodni konkrétním dopadem, nikoli pouze hypotetickou možností.
- Agent nese odpovědnost za praktickou kvalitu a použitelnost výsledku, nikoli jen za formální průchod testů. Skutečné vady (funkční, vizuální i ergonomické) zjištěné během práce nebo ověření samostatně oprav a cíleně ověř v rámci schváleného rozsahu bez čekání na dílčí pokyn; nové funkce a rozšíření mimo schválený rozsah nadále vyžadují souhlas uživatele.
- Po opravě proveď cílené ověření opravy a skutečně dotčených závislostí podle sekce Rozsah testování. Neopakuj plošná review a kvalifikace bez doloženého důvodu; již ověřené výsledky přebírej podle pravidel testování. Zachovej schválené nezávislé kontroly a bezpečnostní brány.
- Po splnění akceptačních kritérií etapu uzavři a předej k nejbližší schválené bráně. Nepřidávej další mezietapy, reporty, audity ani podmínky jen proto, že existuje prostor pro další zdokonalení. Neúspěšné povinné testy a skutečné blokátory nesmíš skrýt ani obejít.
- Při plánování zohledni čas, výpočetní náklady, limity agentů a dopad na ostatní priority projektu. Dokumentaci, testování a checkpointy udržuj úměrné riziku a rozsahu. Cílem je bezpečně dokončit schválený produkt, ne maximalizovat množství vývojových činností.
- Tato pravidla platí pro implementační i kontrolní agenty a pro přípravu jejich zadání. Nemění již schválené bezpečnostní podmínky ani oprávnění k merge, vydání nebo publikaci.

## Verzování

- Shell a všechny stávající i budoucí moduly mají vlastní nezávislou verzi ve tvaru `MAJOR.MINOR.PATCH`. Jediným zdrojem čísla verze každé komponenty je vlastnost `<Version>` v jejím souboru `.csproj`.
- Při dokončení každé vývojové etapy agent vyhodnotí změny u každé dotčené komponenty. Pokud etapa nové vydání nevyžaduje, stručně zdůvodní proč.
- Pro zásadní nebo nekompatibilní změny zvyš `MAJOR`, pro nové funkce a významná rozšíření nebo modernizace `MINOR`, pro opravy chyb a drobná vylepšení `PATCH`.
- Při schváleném vydání změň verzi pouze vydávané komponenty a do jejího `CHANGELOG.md` přidej záznam se stejným číslem. Commit ani sestavení samy o sobě verzi nezvyšují.
- Každý nový modul předává svou verzi v `ModuleInfo.Version` pomocí `ComponentVersion.Of(typeof(TypModulu))`, kde typ pochází z vlastního sestavení modulu. Shell zobrazuje tuto hodnotu pro všechny moduly stejně a vlastní verzi čte přes `ComponentVersion`. Čísla verzí do UI nezapisuj ručně.

## Práce v repozitáři

- Schválená projektová dokumentace v `main:docs/` je autoritativní; dokumentace rozpracované implementace a její předání patří na pracovní větev. Začínej v [rozcestníku](docs/INDEX.md) a načítej jen dokumenty relevantní pro aktuální úkol.
- Při tvorbě každého modulu dodržuj [designový standard modulů](docs/MODULE_DESIGN_GUIDELINES.md) včetně povinné vizuální kontroly před dokončením.

- Jediným pracovním kořenem je aktuální kořen existujícího Git repozitáře RadimHub, ověřený pomocí `git rev-parse --show-toplevel`. Repozitář může být na různých počítačích umístěn v různých adresářích. Bez výslovného souhlasu nevytvářej další klony, worktree ani paralelní pracovní kopie. Na PC je jediný pracovní kořen; kopie cloudových vláken povolených v sekci Střídání agentů se sem nepočítají. Všechny buildy a pracovní artefakty ukládej do existujících ignorovaných adresářů uvnitř aktuálního repozitáře.
- Build výstupy, lokální kandidáty a neregenerovatelné pracovní artefakty ukládej do vhodných podsložek `artifacts/`. Git musí tento adresář ignorovat.
- Při každém požadavku na sestavení aplikace pro místní testování aktualizuj celé sestavení Release pro Windows x64 v `artifacts/current/`. Uživatel vždy spouští `artifacts/current/RadimHub.Shell.exe`. Sestavení z větví Memoiru 0.2.0 a Mastermindu 0.7.0 patří místo toho do `artifacts/candidates/<modul>/app` s daty ve vedlejší složce `data` a nikdy nepoužívá ostrý profil; `artifacts/current/` se do jejich sloučení sestavuje pouze z `main`.
- Duplicitní kopie projektu a velké archivy vytvářej pouze při konkrétní potřebě.
- Po každé vývojové fázi ukliď nepotřebné regenerovatelné výstupy.
- Před mazáním ověř vlastníka a účel dat, skutečnou cestu včetně případných přesměrování a zda jsou data nahraditelná.

## Střídání agentů

- Na uživatelově PC pracuje vždy jen jeden agent (Codex, nebo Claude) na jednom úkolu. Pravidla této sekce platí pro oba a na všech počítačích. Druhý agent tam mezitím nic neupravuje ani nespouští build, protože i ten může změnit lock soubory a `artifacts/current/`.
- Výjimka schválená 25. 12. 2026, jen pro blok PDF-A modulu Scribe: tuto samostatnou zkušební sondu bez zásahu do aplikace lze vyvíjet v cloudovém vlákně projektu RadimHUB souběžně s jedním agentem ve VS Code na uživatelově PC, který pracuje na jiném modulu. Vlákno má vlastní kopii repozitáře a jednu pracovní větev. **PDF-A bylo uzavřeno 26. 12. 2026.** Od 26. 12. 2026 platí stejná výjimka i pro blok PDF-B modulu Scribe podle [plánu](docs/SCRIBE_0_1_0_PLAN.md) na větvi `claude/project-thread-7fbvyk`, včetně zápisu knihovny a jejích testů do `RadimHub.slnx`; končí sloučením nebo uzavřením PDF-B. Pro další moduly a bloky je nutný nový souhlas. Memoir 0.2.0 se programuje pouze na PC ve VS Code; v cloudu k němu vznikají jen plány, makety a další dokumenty.
- Výjimka schválená 26. 12. 2026, jen pro blok IK-B [společného katalogu ikon](docs/ICON_CATALOG_PLAN.md): cloudové vlákno projektu RadimHUB smí na větvi `claude/project-thread-60rt3q` přidat katalog do sdílených Controls a jeho testy, zatímco agent na PC pracuje na Memoiru 0.2.0. Jiné části Controls ani moduly vlákno nemění. **Ukončeno 26. 12. 2026 sloučením IK-B.**
- Výjimka schválená 26. 12. 2026, jen pro Mastermind 0.7.0: cloudové vlákno projektu RadimHUB ho dokončí na větvi `claude/project-thread-p1hsv5`, zatímco agent na PC pracuje na jiném modulu. Agent na PC Mastermind mezitím nemění. Výjimka končí sloučením nebo uzavřením etapy 0.7.0.
- Pro všechny tyto výjimky platí:
  - Vlákno mění jen svůj modul, jeho testy a dokument etapy. Společné části jsou Shell, Backup, Restore, Integration, Core, Storage, Contracts, Profiles, sdílené Controls a VisualIdentity, `RadimHub.slnx`, `Directory.Build.props` a cizí lock soubory. Je-li jejich změna nutná, vlákno se zastaví a vyžádá si souhlas; změna se sloučí do `main` samostatně. Registrace nového testu v `tests/RadimHub.Tests/Program.cs` je povolená.
  - Do `main` se slučuje po jednom modulu a jen se souhlasem uživatele. Ostatní rozpracované větve potom převezmou nový `main` sloučením, znovu se sestaví a cíleně ověří.
  - Verze, `CHANGELOG.md`, INDEX, ROADMAP a MODULE_VERSIONING se mění až při schváleném vydání, ne na větvích modulů.
  - Vlákno smí průběžně commitovat a pushovat na svou pracovní větev a otevřít pull request, protože jeho kopie repozitáře je dočasná. Sloučení do `main` tím schváleno není.
- Dokumenty, tedy soubory `.md`, které nejsou součástí sestavení (jeho součástí je například `CHANGELOG.md`), lze upravovat a odesílat do `main`, i když jiný agent právě pracuje.
- Před začátkem práce zkontroluj `git status`, poslední commity a skutečný stav vzdálené větve, například pomocí `git ls-remote`. Samotný `git status` porovnává jen s naposledy staženým stavem. Pull proveď pouze se souhlasem uživatele.
- Při předání postupuj podle sekce Průběžné ukládání a předávání práce.
- Cizí neuložené změny ani stash neměň, nemaž a necommituj.
- Pokud se stav repozitáře během práce nečekaně změní, zastav se a zeptej se uživatele.

## Průběžné ukládání a předávání práce

- Rozsáhlejší etapy rozděl na malé, logicky ucelené bloky. Na začátku ulož schválené zadání do dokumentu etapy v `docs/`, a to bez přístupových údajů, citlivých adres a ostrých dat. Pozdější schválené změny zadání do něj doplň.
- Souhlas s průběžným commitem, pushem a WIP commitem může uživatel dát předem v zadání. Platí jen pro danou etapu a její pracovní větev, nikdy pro `main`. Bez souhlasu tyto operace neprováděj. Výjimkou jsou dokumenty podle sekce Střídání agentů: jejich commit a push přímo do `main` uživatel povolil trvale.
- Po dokončení a úspěšném cíleném ověření bloku proveď schválený commit a push, nečekej na konec etapy. U změn UI ověření zahrnuje povinnou vizuální kontrolu. Dřívější nesouvisející selhání testů dolož a zapiš. Pokud selhání souvisí se změnou nebo jeho příčina není jasná, blok není dokončený.
- Commit musí mít srozumitelný popis a obsahovat pouze změny daného úkolu. Nepoužívej force push a nepřepisuj již odeslané commity. Pokud se vzdálená větev nečekaně změnila, zastav se a zeptej se uživatele.
- V dokumentu etapy udržuj sekci „Stav předání“ a aktualizuj ji ve stejném commitu jako související změny. Uveď dokončené, rozpracované a zbývající požadavky, provedené testy a jejich výsledky, známé chyby, omezení a neověřené oblasti a doporučený další krok. U malých oprav stačí stručný popis v commitu a závěrečném reportu.
- Git nepřenáší obsah `artifacts/`. Výsledky potřebné k navázání zapiš do dokumentace a uveď, zda je na jiném počítači potřeba nové sestavení.
- Při plánovaném přerušení předej aktuální stav. Se souhlasem uživatele lze rozpracované změny uložit do pracovní větve jako commit označený `WIP:` a odeslat je pushem. Ve „Stavu předání“, u malé opravy v popisu commitu, uveď, zda jde projekt sestavit a co nefunguje nebo není ověřené. Neověřenou funkcionalitu neoznačuj za dokončenou.
- Přebírající agent nejprve zkontroluje repozitář podle sekce Střídání agentů a prostuduje schválené zadání a dokumentaci etapy. Stav předání ověří proti kódu. Dokončenou práci zbytečně neopakuje a převzetí výsledků testů se řídí sekcí Rozsah testování.
- Po každé dokončené etapě zapiš závěrečný report do existujícího dokumentu etapy na pracovní větvi a odešli ho se schváleným commitem. Před dalším zadáním si tuto výstupní dokumentaci přečti přímo z pracovní větve a porovnej ji se schváleným rozsahem, testy a omezeními. Nevytvářej kvůli tomu nové audity ani reportovací soubory.
- Průběžný commit ani push neznamená schválení etapy, vydání nové verze ani souhlas se sloučením do `main`. Verzování a finální publikace sestavení se řídí sekcí Verzování a schváleným zadáním etapy.

## Rozsah testování

- Rozsah testování vždy odvoď od skutečného rozsahu změn, rizik a přímých i nepřímých dopadů na závislé komponenty.
- Před testováním vyhodnoť dotčené funkce, komponenty a jejich závislosti. Spouštěj nové testy, testy změněných částí a pouze nezbytné regresní testy ovlivněných funkcí.
- U kosmetických úprav UI a drobných oprav preferuj cílené testy. Zachovej povinnou vizuální kontrolu v rozsahu změny podle designového standardu modulů.
- Nespouštěj automaticky kompletní testovací sadu RadimHubu po každé změně, commitu nebo dílčí vývojové etapě. Změna sdílené komponenty nebo kontraktu vyžaduje relevantní testy všech skutečně dotčených konzumentů.
- U sdíleného kódu nejprve podle diffu urči, které existující cesty se skutečně změnily. Pokud změna jen přidává, například novou hodnotu na konec výčtu, novou větev nebo nový soubor, a stávající cesty zůstávají beze změny, stačí sestavit všechny konzumenty a spustit cílené testy nové a sdílené logiky. UI a regresní testy modulů, jejichž cesty se nezměnily, nespouštěj.
- Selhání testu v kódu, který změna prokazatelně nezasáhla, dolož rozborem diffu a zapiš jako známé nesouvisející selhání. Bez žádosti uživatele ho dál nezkoumej, například spouštěním starších verzí.
- Neopakuj náročné benchmarky, distribuční testy ani dlouhodobé zátěžové testy, pokud změna nemůže ovlivnit jejich výsledky. Dřívější výsledky lze převzít pouze při doložené nezměněnosti relevantního kódu, závislostí a testovacích podmínek.
- Kompletní regresní sadu spusť před finálním vydáním a při rozsáhlých architektonických změnách nebo významných integračních milnících, pokud jejich dopad nelze spolehlivě omezit cílenými testy.
- V závěrečném reportu uveď provedené testy, jejich výsledky, zdůvodnění zvoleného rozsahu, případné neprovedené relevantní testy a zbývající rizika. Jasně odliš nově naměřené výsledky od převzatých; neprovedené testy nevydávej za úspěšné.
