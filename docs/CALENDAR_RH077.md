# Calendar RH-077 – Split Week/Day Workspace

Etapa RH-077 rozšířila modul Calendar (technické ID `Kalendar`, vydaná verze 0.5.0) o rozdělenou pracovní plochu týden/den a časované události. Tento dokument je dokumentem etapy podle [AGENTS.md](../AGENTS.md). Obsahuje schválené zadání, historickou kvalifikaci, rozhodnutí o vydání a stav předání.

## Stav předání

**Stav předání CAL-RELEASE (11. 12. 2026): GO k vydání se schválenou výjimkou.** RH-077 je dokončený a integrovaný do `main`; schválené verze jsou Calendar 0.5.0, Controls 0.4.0 a Shell 0.6.1. Finální Release sestavení v `artifacts/current` prošlo cílenými zkouškami. Fyzické DPI 125/150/200 % a hlasový výstup skutečné čtečky zůstávají neověřeným kvalifikačním dluhem. Známé nesouvisející regrese z 15.11 byly přijaty pro toto vydání, ne opraveny. CAL-R07/R09 zůstávají pro Backup V2. Nejbližší doporučený blok je SPB-V2-02; na jiném počítači je nutné nové sestavení.

**Stav CAL-S3** (review uzavřené schválením přechodu do CAL-S4):

- **Výchozí stav:** `17a2b5b` (CAL-S2 s identitou sestavení). Calendar 0.4.0, Shell 0.6.0, Controls 0.3.0. Stashe zůstaly beze změny.
- **Dokončeno:**
  - blok A (`0e5367d`): zadání, rozhodnutí D1 a D2, CAL-R10 (14.1);
  - blok B:
    - jediný `NoteEditor` s úplným `NoteDraft` ve dvou hostitelích (14.2);
    - umístění O9 včetně úzkého okna (14.3);
    - pole a přepočty (14.4), hranice dne (14.5) a podrobnosti (14.6);
    - vytváření z osy (14.7), cesty úprav a pravidlo změny data (14.8);
    - ochrana konceptu (14.9);
    - hledání, přehled, kopie týdne a domovská obrazovka O10 (14.10);
    - klávesnice a tabulátor (14.11);
    - testy, výkon a vizuální kontrola (14.12–14.14);
  - dokumentace: KALENDAR, ROADMAP, ARCHITECTURE.
- **Rozpracováno:** nic.
- **Zbývá:** review CAL-S3, poté CAL-S4 (kvalifikace, fyzické DPI, čtečka, kompatibilita se starším sestavením, kompletní regrese, návrh vydání Calendaru a Shellu).
- **Testy (nově naměřené 9. 12. 2026):**
  - data 77/77, obnova 29/29;
  - UI 79/80, jedno selhání ztráty popředí při opakování prošlo;
  - `--radimnexus` 50/50, `--settings-composition` (Calendar) 6/6;
  - výkon v limitech 8.1 a ve vlastních limitech editoru (14.13).
- **Známé chyby:** žádné. Mezery a rizika jsou v 14.15.
- **Verze:** beze změny. Vydání se navrhne v CAL-S4.
- **Sestavení:** Release win-x64 v `artifacts/current` (14.16). Na jiném počítači je potřeba nové sestavení.
- **Doporučený další krok:** review kapitoly 14 a rozhodnutí o GO pro CAL-S4.

**Stav CAL-S2** (uzavřeno review s výsledkem GO):

- **Výchozí stav:** `763be05` (CAL-S1), Calendar 0.4.0, Controls beze změny čísla. Stashe zůstaly beze změny.
- **Dokončeno:**
  - blok A (`512ad86`): CAL-R08, CAL-R09 a `TimelineLayout`;
  - blok B (`b3ce104`): `RatioSplitContainer`;
  - blok C: rozdělená plocha, vybraný den, kompaktní týden, `DayPanel`, kreslená osa, „+N“, čára času, úzký režim, preference, F6 a přístupnost;
  - CAL-R07 evidován v ROADMAP.

  Podrobnosti v kapitole 13.
- **Rozpracováno:** nic.
- **Zbývá:** review CAL-S2, poté CAL-S3 (editor časů, vytvoření z osy, čas na domovské kartě) a CAL-S4 (kvalifikace a vydání).
- **Testy (nově naměřené 9. 12. 2026):** data 77/77, obnova 29/29, UI 57/59 a dva opakované 2/2 (ztráta popředí okna), `--ratio-split` 10/10, `--radimnexus` (Calendar) 3/3, `--settings-composition` (obnova přes Shell) 6/6. Výkon je v limitech 8.1 (13.9).
- **Známé chyby:** žádné. Mezery a rozhodnutí k review jsou v 13.11: fyzické DPI 125–200 %, skutečná čtečka, víkendový limit 3, změna Restore enginu.
- **Verze:** beze změny. Vydání se navrhne v CAL-S4.
- **Sestavení:** Release win-x64 v `artifacts/current` (13.12). Na jiném počítači je potřeba nové sestavení.
- **Doporučený další krok:** review kapitoly 13 a rozhodnutí o GO pro CAL-S3.

**Stav CAL-S1** (uzavřeno review s výsledkem GO) následuje pro dohledatelnost.

**CAL-S1 (datový model, bezpečné ukládání a zálohovací kompatibilita) je implementovaný a ověřený.**

- **Výchozí stav:** `feature/calendar-split-workspace` na `2d1ef5d` (CAL-S0), Calendar 0.4.0. Stashe `stash@{0}` a `stash@{1}` (větev `feature/xml-feed-explorer-ui`) zůstaly beze změny.
- **Dokončeno:** výchozí měření (12.1), model `TimeSlot` a `Detail` (12.2), striktní schémata 1 a 2 s trvalým schématem 2 (12.3), převod přes `WriteMigration` s ochrannou kopií (12.4), přechodová ochrana stávajícího editoru (12.5), `CalendarQueries.Agenda` a řazení (12.6), `TimeText` (12.7), payload 2 a obnova (12.8), preference `workspace.json` a cíl `kalendar.workspace` (12.9), dokumentace DATA_STORAGE, RECOVERY_OPERATIONS, SETTINGS_PROFILES_BACKUP a ROADMAP.
- **Rozpracováno:** nic.
- **Zbývá:** review CAL-S1, poté CAL-S2 (rozdělená plocha, dělič, napojení preferencí), CAL-S3 (editor časů, čas na domovské kartě), CAL-S4 (kvalifikace a vydání).
- **Testy (nově naměřené 9. 12. 2026):** data 67/67 (44 původních + 23 nových), obnova 24/24 (11 + 13), UI 48/48 (40 + 2 nové + 6 kroků snímků), `RadimHub.Tests` `--settings-rozcestnik` 14/14, `--settings-integration` 13/13, `--settings-shell` 7/7, `--radimnexus --only "overview|Calendar|Home"` 12/12, `RadimHub.Backup.Tests` 14/14. Podrobnosti a zdůvodnění rozsahu v 12.10.
- **Známé chyby:** žádné. Omezení a neověřené oblasti v 12.10 a 12.11.
- **Verze:** beze změny (Calendar 0.4.0, Shell beze změny čísla). Změna je nevydaná; vydání se navrhne v CAL-S4.
- **Sestavení:** Release win-x64 (framework-dependent) v `artifacts/current` z pracovní kopie CAL-S1, identita v 12.12. Na jiném počítači je pro ruční zkoušku potřeba nové sestavení (`artifacts/` se nepřenáší).
- **Souhlas:** commity a push po ověřených blocích CAL-S1 až CAL-S4 do `feature/calendar-split-workspace` (O12). Bez merge do `main` a bez vydání.
- **Doporučený další krok:** review kapitoly 12 a rozhodnutí o GO pro CAL-S2.

## 1. Schválené produktové zadání

Závazným výchozím bodem je sekce [RH-077 v ROADMAP](ROADMAP.md#rh-077--calendar-split-weekday-workspace) (návrh 8. 12. 2026). Zahájení RH-077 schválil uživatel 9. 12. 2026, zatím jen blok CAL-S0.

**Shrnutí produktového zadání.** Rozšíření existujícího Calendaru, ne nový modul. Vlevo týden pondělí–neděle, vpravo detail vybraného dne se svislou časovou osou 00:00–24:00. Časované události se začátkem a koncem nebo začátkem a délkou, s minutovou přesností. Původní poznámky bez času a vícedenní poznámky zůstávají beze změny. Jeden autoritativní datový model. Zachovat rychlý zápis, rozpoznání druhu, data slovy, navigaci, hledání, přehled, kopírování týdne, ochranu rozepsaného textu, vrácení smazání, zálohy RH-050 a konzumenty bez UI (Domů, budoucí živé karty a InfoCenter).

**Zadání bloku CAL-S0 (9. 12. 2026).**

1. Příprava: ověřit lokální a vzdálený stav, založit `feature/calendar-split-workspace` z aktuálního `main`, zachovat stash a cizí změny, prostudovat AGENTS.md, ROADMAP (RH-077), KALENDAR.md, KALENDAR_KA.md, MODULE_DESIGN_GUIDELINES.md, SETTINGS_PROFILES_BACKUP.md a MODULE_VERSIONING.md.
2. Audit datové architektury ze skutečného kódu: CalendarNote, CalendarDocument, CalendarStore, CalendarBook, CalendarQueries, CalendarTransfer, KindDetector, KalendarModule. Model a invarianty, formát `calendar.json`, identita a pořadí, vícedenní poznámky, validace a bezpečné ukládání, externí změny, vrácení smazání, export/import, záloha a obnova, konzumenti mimo modul.
3. Návrh časovaných událostí: jediný autoritativní model, minutová přesnost, začátek+konec nebo začátek+délka bez dvou nezávislých rozporných hodnot, změna začátku zachová délku, kladný interval, jednoznačná hranice 24:00, pravidla pro lokální čas, letní/zimní čas a změnu časového pásma. Vícedenní časované události lze v prvním vydání odmítnout s vysvětlením. Posoudit alternativy a doporučit řešení.
4. Migrace a kompatibilita: verze schématu, zachování ID, pořadí, textů, druhů a rozsahů, ochranná kopie, validace před publikací, chování při selhání, ochrana nového formátu před starší aplikací, návrat ke staršímu sestavení bez tiché ztráty. Kompatibilita záloh RH-050, Merge/Replace, selektivní obnova, konflikty, starší zálohy. Bez závislosti na Backup V2.
5. Audit UI (KalendarWorkspace, DayRow, NoteEditor, SidebarControls, WeekText, DateText, KalendarPalette) a návrh modernizace: levý panel týden, pravý panel den s časovou osou, poměr 35:65, nastavitelný oddělovač, zapamatování preference, adaptivní chování, umístění sidebaru, geometrie bloků a překryvů oddělená od vykreslování a samostatně testovatelná. Designový standard RadimNexusu.
6. Editor a postupy: časované události v editoru a rychlém zápisu, vytvoření z volného místa osy, úprava a smazání z obou panelů nad týmž záznamem. RH-059, RH-060 a RH-062 posoudit, neimplementovat.
7. Výkon a testovací strategie: akceptační kritéria (5 000 poznámek, mnoho událostí v jednom dni, překryvy, krátké a hraniční intervaly, přepínání dní a týdnů, přelom roku, ukládání a obnova, minimální a široké okno, oba motivy, DPI 100–200 %).
8. Mimo rozsah: opakování, připomínky, externí synchronizace, pozvánky, drag and drop bloků, vícedenní časované události, projektový plánovač, Backup V2, ADX.
9. Výstup tento dokument, stav RH-077 v ROADMAP, commit a push do pracovní větve. Neměnit produktový kód, verze ani datové formáty, nesloučit do `main`. Výsledky předložit k nezávislému review.

**Zadání bloku CAL-S1 (9. 12. 2026, schválené).** Audit CAL-S0 přijat s připomínkami CAL-R01 až CAL-R06. Schválená rozhodnutí O1–O12 jsou v kapitole 11. Rozsah CAL-S1: jen datová vrstva, kompatibilita, preference a nezbytná ochrana stávajícího editoru; žádný nový editor ani časová osa.

1. Příprava: ověřit stav repozitáře, zachovat stash a cizí změny, prostudovat dokumentaci, zapsat schválená rozhodnutí a připomínky do tohoto dokumentu a překonaná doporučení výslovně označit.
2. Výchozí měření dat, obnovy, UI a výkonu před změnou produktu (s ohledem na kvalifikaci IC-F 44/44, 11/11, 40/40), bez změkčení akceptačních kritérií.
3. Model: `CalendarNote` s volitelným `TimeSlot` (začátek, délka, odvozený konec) a `Detail`, bez samostatné kolekce. Začátek 0–1439, délka ≥ 1, konec ≤ 1440, časovaná událost jen jednodenní, vícedenní poznámky bez času dál podporované, detail ≤ 2 000 znaků. Validace bez přetečení, žádné vymyšlené časy, nominální místní čas.
4. `TimeText`: čistý parser a formátovač podle 4.3 včetně hranic 00:00, 24:00, nejednoznačného 00:00–00:00 a přepočtů bez tichého zaokrouhlení či zkrácení.
5. CAL-R01 až CAL-R03 a CAL-R05 (níže), `CalendarQueries.Agenda`, preference `workspace.json` s vlastním cílem obnovy.
6. Testy podle AGENTS.md na smyšlených izolovaných datech, vizuální kontrola při změně viditelného UI nebo chybových zpráv.
7. Dokumentace, sestavení Release do `artifacts/current`, commit a push do pracovní větve. Beze změny verzí, bez merge do `main`, CAL-S2 až po review.

**Připomínky review CAL-S0.**

| ID | Závažnost | Připomínka | Řešení v CAL-S1 |
| --- | --- | --- | --- |
| CAL-R01 | – | Striktní čtečka schémat 1 a 2; schéma je součástí autoritativního stavu ve všech operacích (přidání, úprava, smazání, undo, Merge, Replace) a po přechodu zůstává trvale 2. Obnova staré zálohy ho nesníží, otevření souboru nic nepřevádí ani nezapisuje. | 12.3 |
| CAL-R02 | – | Převod existujícího souboru přes `DocumentFile.WriteMigration` s ověřenou kopií právě převáděného obsahu (ne „nějaké starší“ kopie), bez fiktivní kopie pro nový dokument; při obnově postačí ochranné kopie transakční obnovy. Nejistý výsledek blokuje další zápis. | 12.4 |
| CAL-R03 | – | Payload verze 2 s `MinimumPayloadVersion` 1 a upgradem; payload 1 podle původního kontraktu; `CalendarRestoreTarget.Plan` podle `input.PayloadVersion` stejnou cestou jako adaptér; čas a detail v `SameContent`, `UseIncoming`, kopii, `Describe` a konfliktech; starší adaptér označí payload 2 jako nepodporovaný bez blokování ostatních komponent. | 12.8 |
| CAL-R04 | střední | **Bezpečnost časových intervalů.** Validace délky musí bezpečně odmítat také extrémní celočíselné hodnoty bez rizika přetečení při výpočtu konce. Zadání 00:00–00:00 odmítnout jako nejednoznačné; celý den lze explicitně zadat jako 00:00–24:00. | 12.2, 12.7 |
| CAL-R05 | – | Stávající editor nesmí zahodit skrytý čas ani detail; nebezpečnou operaci odmítne se srozumitelným vysvětlením. Doložit testy včetně záznamu z obnovené zálohy. | 12.5 |
| CAL-R06 | nízká | **Výchozí testovací stav.** Audit zmiňuje starší selhání testů Calendaru. Novější kvalifikace IC-F doložila data 44/44, obnovu 11/11 a UI 40/40. Přesto provést nové výchozí měření před změnou datové vrstvy. | 12.1 |

CAL-R04 a CAL-R06 byly obsahově zahrnuté v zadání CAL-S1; uživatel 9. 12. 2026 požádal o jejich výslovné označení. Rozsah implementace se jimi nemění.

**Zadání bloku CAL-S2 (9. 12. 2026, schválené).** Nezávislé review CAL-S1 uzavřené s výsledkem GO, uživatel schválil zahájení CAL-S2 a doporučení k nálezům CAL-R07 až CAL-R09. Výchozí commit `763be05`.

1. Příprava podle AGENTS.md, zachovat O1–O12 a bezpečnostní vlastnosti CAL-S1.
2. **CAL-R07** (upozornění při neúplném exportu preferencí): evidovat jako technický dluh Backup V2, současné označení v payloadu a vysvětlení v náhledu zachovat, společnou architekturu zálohování neměnit. **CAL-R08** (parser a formátovač délky): `FormatDuration` vrací např. „1 h 30 min“, který parser nepřijímal; opravit, ověřit round-trip 1–1 440 min, zachovat dosavadní vstupní formáty a striktní odmítání. **CAL-R09** (fyzicky nepřístupné preference při obnově): poškozený JSON, zámek jiného procesu, chybějící oprávnění, nepodporované nebo přesměrované umístění; rozlišit poškozený obsah od nemožnosti přečíst soubor a ověřit revizi; kde lze, ponechat preference beze změny a obnovit poznámky existujícími transakčními mechanismy, jinak obnovu odmítnout jednoznačnou zprávou; neobcházet revize ani recovery; zásadní změnu Restore enginu předložit k rozhodnutí.
3. Aditivní `RatioSplitContainer` v `RadimHub.Controls` (O7): poměr, minima panelů, přepočet při velikosti a DPI, myš i klávesnice, přístupnost a viditelný fokus, světlý i tmavý motiv, rozlišení uživatelského přetažení od automatického přepočtu; bez závislosti na modulu, bez migrace Prismu a Synapse; sestavit konzumenty Controls a cíleně otestovat.
4. Rozdělená pracovní plocha v existujícím `KalendarWorkspace` (ID `Kalendar`, vizuální identita zachovaná). Společné zůstávají sidebar, záhlaví týdne s navigací, Dnes, hledáním a kopírováním a pruh zpráv s vrácením. Levý panel týden s rychlým zápisem, jmeninami, svátky, mosty, časy položek, rozlišením dneška a vybraného dne; v rozděleném režimu nejvýše pět položek ve všední den a „+N dalších“, které vybere den; žádný záznam nesmí být nedostupný. Pravý `DayPanel`: název a datum, jmeniny, svátky, mosty, změna času, oblast záznamů bez času (nesmí vytlačit osu), svislá časová osa, časované události, navigace k aktuálnímu času u dneška. Oba panely nad týmž `CalendarBook`.
5. Adaptivita: výchozí 35:65, minima asi 300 a 420 logických px, dělič asi 7 px (ověřit vizuálně); uživatelský poměr do `workspace.json` přes `CalendarLayoutStore`; automatické omezení nepřepíše preferenci; obnovený poměr se přizpůsobí ploše. Úzké okno: jeden panel s přepínačem Týden | Den, sidebar zůstává, zachovat vybraný den, rozepsaný text a pozici posuvníku, hystereze; ověřit 840 × 600 i širokou plochu.
6. Autoritativní stav vybraného dne oddělený od fokusu, konzistentní při otevření modulu, kliknutí, klávesnici, změně týdne, Dnes, malém měsíci, výsledku hledání, přehledu, změně režimu a půlnoci; aktualizace pravého panelu nic nezapisuje; pravidla rozepsaného editoru beze změny.
7. Čistý `TimelineLayout` bez WinForms a `System.Drawing`: skutečný a vizuální interval, sloupec, rozpětí, skupina překryvů, skryté položky a podklady pro souběžnost; dotyk hran není souběžnost, ale zvětšené bloky se vizuálně nepřekrývají; deterministický výsledek nezávislý na pořadí vstupu, rozhodování podle `Sequence`; nepřekročit šířku, žádné záporné rozměry, žádná ztracená událost.
8. Hodinová osa 00:00–24:00: 48 logických px na hodinu, hodinové a půlhodinové linky, převod souřadnice ↔ minuta, přichycení na 15 min (připravené), výchozí pozice kolem 07:00, u dneška posun k aktuálnímu času. Bloky: název, čas od–do, značka druhu, výběr a fokus; podrobnosti v tooltipu; krátké události čitelné bez klamného trvání, skutečný interval graficky odlišený. Překryvy ve sloupcích, nad limit „+N“ se seznamem, nezakrývá jiné události.
9. Čára aktuálního času jen u dneška, existující `TimeProvider` a časovač, invalidace jen potřebné oblasti, nominální osa i ve dnech změny času, uvolnění nebo pozastavení prostředků při skrytí a zavření.
10. Klávesnice a přístupnost: zachovat zkratky, F6 mezi oblastmi, výběr dne, chronologický pohyb mezi bloky, přístupné názvy s časem, druhem a skutečnou souběžností, viditelný fokus, skryté události přes „+N“, kolize se Shellem; dnešek, výběr a fokus ne jen barvou.
11. Hranice: rozložení, výběr dne, osa a zobrazení. Nový editor, vytváření z osy a nové postupy až v CAL-S3; žádné nefunkční akce. Stávající úpravy a mazání zachovat, čas a podrobnosti neztratit. Mimo rozsah: opakování, připomínky, drag and drop, změna délky myší, vícedenní časované události, synchronizace, čas na domovské kartě, ADX, Backup V2.
12. Výkon a kvalifikace podle 8.1: 5 000 záznamů (1 500 časovaných), den s 200 událostmi, 50 souběžných, vnořené a řetězové překryvy, shodné začátky a konce, intervaly 1, 5 a 14 min, půlnoc, rychlé přepínání dnů, opakované otevírání a zavírání, přechody režimů, uchování poměru, obnova preferencí, rozepsaný text, skryté údaje; porovnat s CAL-S1, limity neoslabovat.
13. Vizuální kontrola: široká plocha v obou motivech, minimální okno Týden i Den, více událostí, překryvy, krátké události, mnoho poznámek, čára času, vybraný den odlišný od dneška, logické DPI 100, 125, 150 a 200 %; rozlišit fyzické a syntetické DPI.
14. Dokumentace (CALENDAR_RH077, ROADMAP, dokumentace Controls a další dotčené), Release win-x64 do `artifacts/current` s ověřenou identitou, commit a push do pracovní větve. Beze změny verzí, bez merge do `main`, CAL-S3 až po review a schválení.

**Zadání bloku CAL-S3 (9. 12. 2026, schválené).** Nezávislé review CAL-S2 uzavřené s výsledkem GO. Uživatel schválil zahájení CAL-S3, rozhodnutí D1 a D2 a opravu CAL-R10. Výchozí commit `17a2b5b`, průběžný commit a push do `feature/calendar-split-workspace` schválené.

1. Příprava podle AGENTS.md; zachovat O1–O12 a bezpečnostní vlastnosti CAL-S1 a CAL-S2.
2. Zapsat rozhodnutí D1 a D2 (níže). Změnu Restore enginu pro CAL-R09 neimplementovat; CAL-R07 zůstává požadavkem Backup V2 na strukturovaná upozornění.
3. **CAL-R10:** plný pruh krátké události posunuté před půlnocí nahoru vychází ze skutečného intervalu, prodloužení před začátkem i za koncem je odlišené, 23:59–24:00 nepředstírá delší trvání; pod jeden pixel jednoznačná minimální značka. Testy geometrie pruhu, 100–200 % a oba motivy.
4. **Jeden autoritativní editor:** rozšířit `NoteEditor` (žádný druhý editor ani evidence) pro rychlou poznámku, vícedenní poznámku bez času, jednodenní časovanou událost a volitelné podrobnosti; úplný `NoteDraft` a `CalendarBook`; zachovat ID, `Sequence`, druh, ochranu konceptu a bezpečné ukládání; přesun mezi hostiteli bez duplicity, ztráty a samovolného uložení.
5. **Umístění (O9):** rychlý zápis bez času inline vlevo; časované události vpravo; akce „Přidat čas“ přesune koncept vpravo; podrobnosti i u poznámky bez času; časovaná událost otevřená odkudkoli (týden, hledání, přehled) se upravuje vpravo; úzký režim zobrazí panel podle editoru; změna rozložení koncept neztratí ani nepotvrdí.
6. **Editor času:** název, datum, druh, začátek, konec, délka, podrobnosti; `TimeText` a `TimeSlot`; minutová přesnost, výchozí 60 min, rychlé volby 15/30/60/90; začátek zachová délku, konec přepočte délku, délka přepočte konec; bez cyklických aktualizací a přepisu rozepsaného vstupu; neplatný interval zvýraznit, vysvětlit, hodnoty zachovat, nic nezapsat; uložený model jen začátek a délka.
7. **Hranice dne:** 00:00–24:00 platí, 23:59–24:00 platí, 00:00–00:00 neplatí, bez událostí přes půlnoc, vícedenní poznámky bez času zůstávají, bez převodu do UTC; výchozí délka přes půlnoc se tiše nezkrátí; zrušení času zachová text, datum, druh a podrobnosti; přidání času k vícedenní poznámce vyžaduje výslovné vyřešení rozsahu.
8. **Podrobnosti (O4):** nejvýše 2 000 znaků, Unicode, řádky podle kontraktu CAL-S1, prázdné = bez podrobností, bez tichého zkracování; kompaktní rozbalitelná část; v editaci, tooltipu a hledání, ne v kopii týdne ani v kompaktním přehledu; Enter ve víceřádkovém poli neukládá, uložení tlačítkem a zkratkou.
9. **Vytvoření z osy:** funkční „+ Událost“ a klik do volného místa osy; vybraný den, minuta přes `TimelineScale` s přichycením na 15 min, výchozí délka, ruční libovolná minuta; konec osy nevytvoří začátek 24:00; rozlišit blok, „+N“ a prázdné místo; otevření ani zrušení nic nezapíše ani nezmění schéma; překryvy povolené.
10. **Úpravy, mazání a výběr:** stejný záznam z týdne, panelu, osy, „+N“, hledání a přehledu; okamžitá aktualizace obou panelů; změna data přesune záznam podle jednoznačných pravidel; mazání a vrácení včetně času a podrobností; bez RH-059 a RH-060.
11. **Ochrana konceptu:** přepnutí dne, změna týdne, malý měsíc, výsledek hledání, Týden/Den, velikost okna, přesun editoru, Domů, zavření záložky, ukončení Shellu, zmrazení při obnově, chyba zápisu a externí změna; nouzová kopie se všemi údaji; odložené události editoru (Leave) nesmí potvrdit nový nebo přesunutý koncept.
12. **Hledání, přehledy a kopírování:** hledání v názvu a podrobnostech, chronologické řazení, čas ve výsledcích a v přehledu 14 dní, výběr dne a fokus záznamu, kopírování týdne s intervaly, dosavadní formát poznámek bez času, zadávání data slovy a rozpoznávání druhu; společná datová logika, bez duplicit vícedenních poznámek.
13. **Domovská obrazovka (O10):** čas u časovaných událostí („09:00“, „Zítra 10:00“) přes `CalendarTransfer` a `CalendarQueries` bez UI modulu; asynchronní čtení, životní cyklus, limit položek, čtyři layouty, oba motivy; bez nové služby a časovače; verze Shellu až v CAL-S4.
14. Design a přístupnost podle MODULE_DESIGN_GUIDELINES: široké i minimální okno, čitelné časy a popisky, fokus, pořadí Tab, ovládání bez myši, uložení a zrušení, kontrast, F6, víceřádkové podrobnosti, 100–200 %; formulář s posuvem, ne přes celou plochu.
15. Testy podle AGENTS.md (zejména přechod na schéma 2, rychlá poznámka bez přechodu, podrobnosti, přepočty, neplatné vstupy, osa, hranice, překryvy, „+N“, přesun editoru, zrušení, chyba uložení, restart, záloha a obnova, undo, hledání, domovská obrazovka, CAL-R10); výkon proti CAL-S2 bez oslabení limitů; jen syntetická data.
16. Vizuální kvalifikace v obou motivech (rychlá poznámka, nová událost, editor z osy, podrobnosti, neplatný interval, události před půlnocí, minimální okno, široká plocha, nabídka „+N“, domovská obrazovka); odlišit fyzické a syntetické DPI.
17. Mimo rozsah: opakování, připomínky, synchronizace, pozvánky, přetahování a změna délky myší, vícedenní časované události, RH-059 a RH-060 jako samostatné funkce, ADX, Backup V2, změna Restore enginu pro CAL-R09.
18. Dokumentace (CALENDAR_RH077, KALENDAR, ROADMAP, ARCHITECTURE, BACKUP_FORMAT_V2 a další dotčené), Release win-x64 do `artifacts/current` s ověřenou identitou, commit a push. Beze změny verzí, bez merge do `main`, CAL-S4 až po review a schválení.

**Rozhodnutí z review CAL-S2 (schválená 9. 12. 2026).**

| ID | Rozhodnutí |
| --- | --- |
| D1 | Kompaktní týden: nejvýše 5 položek ve všední den a 3 o víkendu, ostatní přes „+N dalších“ a panel dne; úzký režim Týden ukazuje úplný seznam. Schvaluje implementaci CAL-S2 (13.4) beze změny. |
| D2 | CAL-R09: bezpečné odmítnutí obnovy při fyzicky nepřístupném `workspace.json` je přijaté. Volitelné cíle obnovy se odkládají do Backup V2 jako požadavek na posouzení ([BACKUP_FORMAT_V2](BACKUP_FORMAT_V2.md#požadavky-z-calendaru-rh-077-cal-r07-a-cal-r09)); Restore engine se v CAL-S3 nemění. CAL-R07 zůstává požadavkem Backup V2 na strukturovaná upozornění při zálohování. |

**Připomínka review CAL-S2.**

| ID | Závažnost | Připomínka | Řešení v CAL-S3 |
| --- | --- | --- | --- |
| CAL-R10 | střední | `TimelineCanvas` počítal výšku plného pruhu krátké události posunuté před půlnocí nahoru od `VisualStart` místo od skutečného `StartMinute`; 23:59–24:00 tak vypadala jako delší událost. | 14.1 |

**Zadání bloku CAL-S4 (9. 12. 2026, schválené).** Uživatel schválil přechod do CAL-S4 po výsledcích CAL-S3:

1. Vlastní výkonnostní limity editoru z 14.13 jsou schválené.
2. Posouvání formuláře události v minimálním okně je akceptované.
3. Prověřit nestabilitu UI testů závislých na fokusu (R12).
4. Ověřit škálování DPI 125–200 %.
5. Opravit titulek domovské karty tak, aby rozlišoval poznámky a události.
6. Provést kompletní regresní testy RadimHubu a závěrečný audit implementace RH-077.
7. Nerozšiřovat schválený funkční rozsah. Dále platí plán CAL-S4 v kapitolách 8 a 9 (výkon 8.1, kompatibilita se starším sestavením, vizuální kvalifikace, dokumentace, návrh verzí) a pravidla AGENTS.md.
8. Změny pushovat do `feature/calendar-split-workspace`. Merge do `main` až po závěrečném review uživatele.

## 2. Audit současného stavu

Audit vychází z kódu na `a9342ab`, nikoli jen z historické dokumentace. Kde se dokumentace a kód liší, platí kód.

### 2.1 Datový model a invarianty

[CalendarNote](../src/Modules/Kalendar/Data/CalendarNote.cs) je neměnný `record (Id, Sequence, Text, From, To, Kind)`:

| Údaj | Invariant (kód) |
| --- | --- |
| `Id` | `Guid`, nenulový, unikátní v dokumentu (`CalendarDocument.Create`). |
| `Sequence` | `long ≥ 1`, unikátní; pořadí zápisu. Úprava ani vrácení smazání ho nemění. |
| `Text` | Neprázdný, nejvýše 500 UTF-16 znaků, jednořádkový, bez okrajových mezer a řídicích znaků (`NoteRules.Problem`). Vstup čistí `NoteRules.Clean`. |
| `From`, `To` | `DateOnly`, `To ≥ From`, rozsah nejvýše 366 dní. Bez času a časového pásma. |
| `Kind` | `Volno`, `HomeOffice`, `Lekar`, `Jine`. |

[CalendarDocument](../src/Modules/Kalendar/Data/CalendarDocument.cs) je neměnný: `Notes` seřazené podle `Sequence` a `NextSequence > max(Sequence)`. Monotónní čítač se po smazání nesnižuje. `Create` validuje každou poznámku a celý dokument; každá operace (`With`, `Replace`, `Without`) vytváří nový dokument, takže neúspěšné uložení ponechá v paměti předchozí stav.

**Vícedenní poznámka** je uložená jednou s rozsahem `From–To`. `Covers(day)` a `Overlaps(first, last)` ji promítají do každého dne. UI ji vykresluje v každém dni s rozsahem, editor ji otevírá v hostitelském dni (`HostDay`).

**Pořadí zobrazení** v dni je pořadí `Sequence` (pořadí zápisu). `CalendarQueries.Upcoming` řadí podle prvního dne v okně a `Sequence`, `Search` podle `From` a `Sequence`.

### 2.2 Formát `calendar.json`

Schéma 1: kořen `schemaVersion`, `nextSequence`, `notes`; poznámka `id` (GUID „D“), `sequence`, `text`, `from`, `to` (`yyyy-MM-dd`), `kind` (`volno`, `homeOffice`, `lekar`, `jine`). UTF-8 s čitelnou češtinou, odsazený zápis. Čtení toleruje BOM.

Čtení je **striktní** ([CalendarDocument.cs:126](../src/Modules/Kalendar/Data/CalendarDocument.cs#L126), [:135](../src/Modules/Kalendar/Data/CalendarDocument.cs#L135)): jiné číslo schématu vyvolá `UnknownSchemaException`; neznámá, duplicitní (i lišící se velikostí písmen) nebo chybějící vlastnost, neplatný typ, datum nebo porušené pravidlo vyvolá `InvalidDataException`. Pro návrh je to zásadní: **starší sestavení každou novou vlastnost považuje za poškození a jiné schéma za novější verzi. V obou případech zápis zablokuje a soubor nepřepíše.**

### 2.3 Bezpečné ukládání a externí změny

[CalendarStore](../src/Modules/Kalendar/Data/CalendarStore.cs) zapisuje přes `RadimHub.Storage.DocumentFile`: dočasný soubor ve stejné složce, flush, kontrola revize SHA-256 načteného obsahu pod zámkem `calendar.json.write.lock` a atomické nahrazení. Při načtení:

- chybějící soubor → prázdný kalendář, zápis povolen;
- neznámé schéma → prázdný pohled, zápis trvale zablokovaný se zprávou o novější verzi;
- poškozený soubor nebo chyba čtení → prázdný pohled, zápis zablokovaný;
- externí změna nebo smazání zjištěné při zápisu (`DocumentChangedException`) → zápis zablokovaný do nového otevření;
- přechodná chyba I/O → jen aktuální změna selže.

Volitelná brána `enterWriter` (společná brána obnovy `RecoveryLifecycle.EnterWriter`) se získává před zámkem a nečeká. [CalendarBook](../src/Modules/Kalendar/Data/CalendarBook.cs) převezme nový dokument do paměti až po úspěšném uložení (`Commit`), při zmrazení kvůli obnově odmítne každou změnu. Chybové zprávy neobsahují text poznámek.

`DocumentFile.WriteMigration` už existuje (využívá ho Prism IC-B): před publikací zapíše a ověří přesnou kopii originálu do zvolené složky a teprve potom publikuje kandidáta pod kontrolou revize.

### 2.4 Vrácení smazání

`CalendarBook.Delete` uloží dokument bez poznámky a v paměti si 10 s pamatuje celou smazanou poznámku (`_deleted`). `Undo` ji vrátí se stejným ID i `Sequence` do **aktuálního** dokumentu (pozdější změny jiných poznámek zůstávají). Pokud poznámka s tímto ID mezitím existuje, vrácení odmítne. Stav není perzistentní a `Open()` ho zapomene. Protože se pamatuje celý záznam, nové údaje se vrátí automaticky, pokud budou součástí `CalendarNote`.

### 2.5 Export, záloha a obnova (RH-050)

[CalendarTransfer](../src/Modules/Kalendar/Data/CalendarTransfer.cs):

- **Čtení bez UI:** `CalendarTransfer.Read(directory)` odmítne přesměrovaná a nepodporovaná umístění (`LocalStoragePath`), nezakládá složku ani soubor a parsuje přes `CalendarDocument.FromJson`.
- **Záloha:** adaptér `BackupAdapter.Create(Kalendar, PayloadVersion = 1, …)` ([:34](../src/Modules/Kalendar/Data/CalendarTransfer.cs#L34)) s DTO `CalendarPortable(NextSequence, Notes[])`, kde poznámka je `(Id, Sequence, Text, From, To, Kind)`. Serializace se zakázanými neznámými členy (`UnmappedMemberHandling.Disallow`). Adaptér používá jednoduchou variantu bez `MinimumPayloadVersion` a upgradu.
- **Obnova:** `CalendarRestoreTarget : DocumentRestoreTarget`, cíl `kalendar.calendar`. `Plan` nejdřív přečte místní dokument; neznámé schéma nebo poškození místního souboru obnovu odmítne pro Replace i Merge. Kandidát se před publikací validuje `FromJson`.
- **Replace** převezme dokument zálohy se shodnými ID, `Sequence` a `NextSequence`.
- **Merge** nic nemaže. Shodné ID se shodným obsahem se ponechá; rozdílný obsah je konflikt (`KeepLocal`, `UseIncoming` se zachováním místního pořadí, `CopyIncoming` s novým ID). Nové záznamy se připojí v původním relativním pořadí, obsazená pořadí se přečíslují a náhled to uvádí. Přetečení čítače plán odmítne.
- **Selektivní obnova:** komponenta `Kalendar` je samostatně volitelná v průvodci obnovou Shellu.

Chování Backup knihovny důležité pro návrh ([BackupFormat.cs:95–106](../src/RadimHub.Backup/BackupFormat.cs#L95-L106)):

- Payload s verzí, kterou adaptér nepodporuje, dostane stav `UnsupportedPayloadVersion`. Průvodce ho zobrazí jako „nepodporované schéma“ a nedovolí ho vybrat, ostatní komponenty zůstávají obnovitelné.
- Payload **podporované** verze, který neprojde validací (například neznámá vlastnost), vyvolá `InvalidDataException` pro **celý soubor zálohy**.
- `BackupEngine` při chybě čtení kterékoli komponenty ukončí celý export (`BackupExportException`, [BackupEngine.cs:67](../src/RadimHub.Backup/BackupEngine.cs#L67)), a to i u automatické zálohy.

### 2.6 Konzumenti dat Calendaru mimo modul

| Konzument | Použití | Dopad RH-077 |
| --- | --- | --- |
| `ShellComposition` + `HomeSources` | `CalendarTransfer.Read` na pozadí, bez otevření modulu | Čte nový formát automaticky (stejné sestavení). |
| `HomeDashboard.RefreshCalendarAsync` | `CalendarQueries.Upcoming(document, today)`, prvních 5 položek jako `CalendarEntry(From, To, Text, Kind)`; `UnknownSchemaException` zobrazí „Poznámky zapsala novější verze RadimNexusu“ | Pořadí přebírá z `Upcoming`. Čas se nezobrazí bez změny Shellu (rozhodnutí O10). |
| `HubComponents.KalendarComponentProvider` | Registrace zálohy a obnovy | Beze změny kódu Shellu; mění se jen adaptér a cíl v modulu. |
| `ShellComposition` (`ShellRestoreEditors`) | `KalendarModule.TryFreezeForRestore` před obnovou | Musí pokrýt editor v obou panelech. |
| `HubClock` | Jen `CzechCalendar` a `CzechNameDays` (statické tabulky) | Bez dopadu. |
| `ModuleIdentity`, `CalendarArtwork` | Vizuální identita | Bez dopadu. |
| Testy `RadimHub.Tests` | Domovská karta, záložky, scénáře záloh 18–22 | Regrese podle dotčených cest. |

Jiné moduly na data Calendaru nesahají. Modulové API (`IModule`, `ModuleContext`) se nemusí měnit.

### 2.7 Uživatelské rozhraní

- **KalendarWorkspace** (1 061 řádků) skládá vlevo sidebar 232 px (`ModuleLayoutTokens.SidebarWidth`) a vpravo pracovní sloupec: záhlaví týdne (název, rozsah, předchozí/Dnes/další, kopírování, hledání), pruh zpráv s tlačítkem Vrátit a obsah (`DaysPanel` se sedmi `DayRow`, nebo výsledky hledání místo dnů). Stará se o jediný sdílený `NoteEditor`, všechny zápisy (`TryCommit`), navigaci, hledání, kopírování, undo, zmrazení a ukončení. Časovač `_clock` (20 s) hlídá jen půlnoc.
- **Výběr dne neexistuje jako stav.** Zvýrazněný je dnešek (akcentní pruh). „Vybraný“ je jen prvek s fokusem; `ShowWeek(week, selected)` vybírá den jen pro malý měsíc.
- **DayRow** má záhlaví dne (název, datum, svátek, „most“, jmeniny) a pod sebou `NoteLine` pro každou poznámku. Výška roste bez omezení s počtem poznámek. Prvky se znovu používají kvůli výkonu (5 000 poznámek). Volné místo pod poznámkami otevře nový zápis.
- **NoteEditor** je vložený přímo do řádku dne: text, druh, „od“ (jen úprava), „do“. Pod šířkou 520/640 px se pole zalomí pod text. Ruční volba druhu blokuje rozpoznání. Enter uloží a připraví další zápis, Esc zruší, kliknutí jinam, změna týdne, návrat Domů a zavření záložky rozepsaný text uloží.
- **SidebarControls:** `MiniMonth` (tečky, ISO týdny, mosty, klávesnice), `NoteItem` (přehled 14 dní a výsledky hledání), `KindLegend`, `WrapLabel`.
- **WeekText** skládá prostý text týdne do schránky; **DateText** formáty a čtení dat včetně slov; **KalendarPalette** barvy a tvary značek druhů z `ModuleIdentity` a kontrast.
- **Motiv pracovní plochy** (`WorkspaceBackdrop`) kreslí do volného místa seznamu dnů s obsazenými oblastmi řádků.
- **Minimální okno Shellu** je 840 × 600 ([MainForm.cs:103](../src/RadimHub.Shell/MainForm.cs#L103)). Pracovní sloupec Calendaru má pak po odečtení sidebaru zhruba 590 px.
- **Preference rozložení** Calendar zatím nemá žádné, ani soubor nastavení. Synapse má poměrový dělič s pamětí (`ExplorerSplit`), Prism vlastní `PreviewSplitContainer`. Obojí je interní v daném modulu.

### 2.8 Testy a výkon (převzato)

`tests/RadimHub.Kalendar.Tests` je konzolový projekt bez balíčků se sadami: data (výchozí; `DataTests*`, `StorageTests`, `TransferTests`), `--ui` (skutečné okno, citlivé na ztrátu fokusu), `--restore` (záloha, obnova, zmrazení editoru), filtr `--only` a `--screenshots`. Měření s 5 000 poznámkami (2. 12. 2026): otevření 279–321 ms, změna týdne medián 62–80 ms (max 111), měsíc 140 ms, hledání 228–357 ms, uložení 401–457 ms. Limity testu: týden medián < 150 ms a max < 400 ms, měsíc < 300 ms, hledání a uložení < 1 s. Při integraci SPB-07C hledání jednou naměřilo 1 123 ms a dva UI testy rozložení selhávaly i na výchozím commitu. Aktuální stav na `a9342ab` není ověřený.

## 3. Architektonické a datové závislosti

| Závislost | Druh | Důsledek pro RH-077 |
| --- | --- | --- |
| Striktní `FromJson` a `UnknownSchemaException` | Ochrana dat | Nové vlastnosti vyžadují nové číslo schématu. Starší sestavení pak bezpečně zablokuje zápis místo tiché ztráty. |
| `CalendarStore` + `DocumentFile` (+ `WriteMigration`) | Sdílená knihovna Storage 1.0.0 | Stačí existující API, Storage se nemění. |
| `BackupAdapter` (payload verze, `MinimumPayloadVersion`, upgrade) | Backup 1.2.0 | Stačí existující přetížení s upgradem (používá ho Prism). Payload verze 2 je **povinná**, viz R2. |
| `DocumentRestoreTarget` | Restore 1.0.1 | Beze změny. Plán Calendaru musí respektovat `input.PayloadVersion`. |
| Shell (`HomeDashboard`, `HubComponents`, `ShellRestoreEditors`) | Konzument | Bez povinné změny. Volitelně čas v kartě Domů (O10). |
| `RadimHub.Controls` | Sdílené UI | Volitelně nový sdílený poměrový dělič (O7). |
| Contracts / `ModuleApi.Version` | Kontrakt | Beze změny. |
| Backup V2 (SPB-V2) | Budoucí formát | Žádná závislost. Payload Calendaru zůstane JSON objekt menší než stávající limity. |
| ADX (RH-072) | Budoucí kapitola | Žádná závislost. Adaptivní prahy jako lokální konstanty, aby je ADX mohl později sjednotit. |
| RH-059/060/062 | Budoucí požadavky Calendaru | API knihy a geometrie navrhnout tak, aby je bylo možné doplnit bez další změny schématu. |

## 4. Doporučený časový model

### 4.1 Posouzené alternativy

| Varianta | Popis | Hodnocení |
| --- | --- | --- |
| A. Samostatná kolekce událostí | Nový typ `CalendarEvent` vedle poznámek | **Zamítnuto.** Dvě evidence, dvojí pořadí, hledání, undo, záloha a konflikty. Odporuje požadavku jednoho autoritativního modelu. |
| B. Volitelný čas v `CalendarNote`: začátek + délka | `Start` (minuta dne) a `DurationMinutes`, konec se odvozuje | **Doporučeno.** |
| C. Volitelný čas: začátek + konec | `Start`, `End` jako „HH:mm“, délka se odvozuje | Přijatelné. Vyžaduje zvláštní hodnotu „24:00“ v úložišti a změna začátku musí konec stejně přepočítat. |
| D. Okamžiky `DateTimeOffset`/UTC | Absolutní začátek a konec | **Zamítnuto.** Osobní kalendář pracuje s časem na hodinách. Změna pásma by události posunula, letní čas komplikuje délku. Druhý zdroj data vedle `From`/`To`. |
| E. Lokální `DateTime` začátek a konec | Úplné časové údaje | **Zamítnuto.** Datum by bylo v záznamu dvakrát (`From` a začátek) a mohlo by se rozcházet. |

**Doporučení: varianta B.** Délka je jediný nezávislý údaj vedle začátku, takže konec a délka nemohou být v rozporu. Změna začátku přirozeně zachová délku. V úložišti není zvláštní token pro 24:00 (konec = 1 440 je jen odvozená hodnota). Model lze později rozšířit na vícedenní časované události (délka přes půlnoc a odvozené `To`), aniž by se měnil význam existujících polí.

### 4.2 Model

```
CalendarNote(Id, Sequence, Text, From, To, Kind, TimeSlot? Time = null [, string? Detail = null])
TimeSlot(int StartMinute, int DurationMinutes)   // EndMinute = StartMinute + DurationMinutes (odvozené)
```

- `Time == null` je původní poznámka bez času (celodenní nebo časově neurčená). Chování i serializace se nemění.
- Invarianty časované události: `0 ≤ StartMinute ≤ 1439`, `DurationMinutes ≥ 1`, `StartMinute + DurationMinutes ≤ 1440`, **`From == To`** (jednodenní).
- Vícedenní časovaná událost a událost přes půlnoc se v prvním vydání odmítnou zprávou: „Časovaná událost může zatím trvat jen v rámci jednoho dne (nejpozději do 24:00). Rozdělte ji na dva záznamy, nebo zrušte čas.“ Nic se tiše nezkracuje.
- Vícedenní poznámky bez času zůstávají beze změny včetně limitu 366 dní.
- Převod poznámky na časovanou je povolený jen u jednodenní poznámky; zrušení času je vždy povolené.
- Volitelné pole `Detail` posuzuje rozhodnutí O4.
- Kladný parametr s výchozí hodnotou zachová zdrojovou kompatibilitu volání `new CalendarNote(…)` v modulu, testech a Shellu.

### 4.3 Hranice 24:00 a zadávání

- Začátek je 00:00–23:59. Konec je 00:01–24:00; 24:00 je konec dne, nikoli 00:00 dne následujícího.
- V poli konce znamená „0:00“, „00:00“ i „24:00“ konec dne, pokud je začátek větší než 0. Událost 23:30–24:00 je platná, 23:30 + 60 min odmítnuta.
- Zobrazení konce 1 440 je „24:00“.
- Změna konce přepočte délku, změna délky přepočte konec, změna začátku zachová délku a posune konec. Pokud by posunutý konec přesáhl 24:00, editor zobrazí chybu, nic nezkracuje.
- Jen začátek bez konce a délky: použije se výchozí délka (O5).
- Formáty času jen s číslicemi 0–9 (stejné pravidlo jako K-A): `9`, `09`, `9:30`, `09:30`, `9.30`, `930`, `0930`. Délka: `90`, `90 min`, `1:30`, `1 h`, `1,5 h` a rychlé volby 15/30/60/90 min. Parser `TimeText` je čistě funkční a testovatelný bez UI.

### 4.4 Lokální čas, letní/zimní čas a časové pásmo

Časy jsou **„plovoucí“ časy na hodinách** (wall clock) bez časového pásma, stejně jako dnešní `DateOnly` data.

- **Ukládání:** minuta dne v místním čase, jak ji uživatel zadal. Žádný převod na UTC.
- **Délka** je rozdíl údajů na hodinách (nominální minuty), ne skutečně uplynulý čas. Ve dnech změny času se u události přes hranici změny může skutečná doba lišit o ±60 min. Je to zdokumentované a odpovídá papírovému kalendáři.
- **Časová osa** má vždy 24 nominálních hodin a stejnou výšku hodiny, i ve dnech změny času. Záhlaví takového dne ukazuje informaci, například „Změna času 2:00 → 3:00“ (jaro) nebo „3:00 → 2:00“ (podzim). Přechody se zjišťují z `TimeProvider.LocalTimeZone` (v produkci `TimeZoneInfo.Local`).
- **Neexistující a dvojznačné časy** (jarní 2:00–2:59, podzimní opakovaná hodina) se přijímají a ukládají tak, jak byly zadány. Editor může v takovém dni zobrazit nevýraznou informaci, uložení neblokuje.
- **Čára aktuálního času** odpovídá `TimeProvider.GetLocalNow()` (minuta dne). Na podzim se ve 3:00 vrátí o hodinu zpět; je to správné zobrazení času na hodinách.
- **Změna časového pásma** události neposouvá. Dnešek a čára aktuálního času se řídí novým místním časem. `TimeZoneInfo.Local` je v .NET v mezipaměti, takže změna pásma za běhu se projeví po restartu aplikace (nebo po `TimeZoneInfo.ClearCachedData`, což je globální zásah do procesu). První vydání to jen zdokumentuje.

### 4.5 Identita, pořadí a dotazy

- Časovaná událost je `CalendarNote`: stejné ID, stejný čítač `Sequence`, stejné druhy, undo, hledání, záloha a konflikty.
- `Sequence` dál znamená pořadí zápisu a nemění se. Pořadí zobrazení v dni se odvozuje: nejdřív záznamy bez času podle `Sequence` (dnešní chování), pak časované podle začátku, konce a `Sequence`. Pro data bez časů je tedy zobrazení beze změny.
- Nová čistá funkce `CalendarQueries.Agenda(document, day)` vrací uspořádané záznamy dne. Používají ji levý i pravý panel, `WeekText`, přehled a v budoucnu InfoCenter nebo živé karty, aby pořadí mělo jediný zdroj.
- `Upcoming` a `Search` se rozšíří o čas jako druhý klíč řazení. Bez časovaných záznamů dávají stejné výsledky jako dnes. Domovská obrazovka dostane chronologické pořadí bez změny kódu Shellu.
- `KindDetector` se nemění. Automatické rozpoznání času z textu poznámky (například „9:00 porada“) se **nezavádí**: vytvářelo by vymyšlené časy, což zadání zakazuje. Případně jako samostatný budoucí požadavek.

## 5. Migrace a zálohovací kompatibilita

### 5.1 Verze schématu odvozená z obsahu (doporučeno, O2)

> **Překonáno rozhodnutím O2 a CAL-R01.** Schválené je **trvalé schéma 2** po prvním úspěšném přechodu, ne schéma odvozené z obsahu. Odstavce níže o návratu na schéma 1 po smazání poslední události neplatí. Platí bajtová shoda schématu 1 pro dokument, který nikdy nepřešel, a to, že načtení nic nepřevádí. Realizace v 12.3.

- `CalendarDocument.CurrentSchema` se zvýší na 2. Čtečka přijme schéma 1 i 2.
- **Zapisovač zapíše schéma 1, pokud žádný záznam nepoužívá nové údaje**, a to bajtově shodně s dnešním výstupem. Schéma 2 zapíše jen tehdy, když existuje aspoň jedna časovaná událost (případně detail, O4).
- Důsledek: kdo nové sestavení nainstaluje, ale časované události nepoužije, má soubor plně čitelný starším sestavením. To je důležité při postupné aktualizaci více počítačů. Po smazání poslední časované události se soubor vrátí na schéma 1.
- Načtení souboru schématu 1 ho nikdy nepřepíše. Neexistuje automatická migrace existujících dat; přechod na schéma 2 nastane jen uživatelovým uložením časované události (nebo jejím vrácením undo či obnovou).

Formát schématu 2 (navíc oproti schématu 1):

```json
{ "id": "…", "sequence": 12, "text": "Porada", "from": "2026-12-14", "to": "2026-12-14", "kind": "jine",
  "start": "09:00", "durationMinutes": 90 }
```

- `start` a `durationMinutes` jsou buď obě, nebo žádná. `start` je `HH:mm` 00:00–23:59, `durationMinutes` celé číslo podle invariantů 4.2.
- Kořen se nemění. Striktnost zůstává: v schématu 1 jsou nové vlastnosti chybou, ve schématu 2 jsou povolené jen uvedené volitelné skupiny.
- Odmítne se: samotný `start` nebo `durationMinutes`, neplatný čas, `durationMinutes ≤ 0`, přesah přes 24:00, časovaná událost s `from ≠ to`, neznámá vlastnost.

### 5.2 Ochranná kopie a publikace (O3)

> **Částečně překonáno rozhodnutím O3 a CAL-R02.** Kopie vzniká při každém převodu existujícího souboru schématu 1 a obsahuje právě převáděný obsah; existence jiné, starší kopie převod nezkracuje. Díky trvalému schématu 2 nastane převod jednoho souboru nejvýše jednou, takže se kopie nehromadí. Realizace v 12.4.

- Při **prvním** přechodu souboru ze schématu 1 na 2 se místo `DocumentFile.Write` použije existující `DocumentFile.WriteMigration` do `Modules\Kalendar\migration\` (stejná konvence jako Prism). Ten zapíše a ověří přesnou kopii originálu a teprve potom publikuje kandidáta pod kontrolou revize. Kopie obsahuje soukromá data a patří mezi provozní artefakty podle [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md).
- Další přechody 1 → 2 (po smazání poslední události a vytvoření nové) kopii nevytvářejí, pokud ve složce už je; kopie se tak nehromadí. Retence kopií zůstává evidovaným dluhem RH-050.
- **Validace před publikací:** kandidát se serializuje, znovu načte přes `FromJson` a porovná s dokumentem v paměti. Teprve pak se publikuje. Po publikaci se přečte zpět a porovná s kandidátem (vzor Prismu IC-B).
- **Selhání:** chyba před publikací nechá původní soubor beze změny, `CalendarBook` ponechá předchozí dokument v paměti a editor text (dnešní chování). Externí změna během přechodu se nepřepíše a zablokuje zápis jako dnes. Chyba kontroly po zápisu zablokuje zápis s odkazem na kopii a nic automaticky neobnovuje.

### 5.3 Ochrana před starší aplikací a návrat

> **Postup návratu (1) překonán trvalým schématem 2.** Smazání časovaných událostí soubor na schéma 1 nevrátí. Platný postup bezpečného návratu je v 12.11.

| Situace se starším sestavením (Calendar ≤ 0.4.0) | Chování (ověřeno v kódu) |
| --- | --- |
| Otevře `calendar.json` se schématem 2 | `UnknownSchemaException` → prázdný pohled a zpráva o neznámém schématu; zápis zablokovaný, soubor nedotčený. |
| Domovská obrazovka | „Poznámky zapsala novější verze RadimNexusu.“ |
| Ruční obnova staré zálohy přes soubor schématu 2 | `Plan` nepřečte místní dokument a obnovu Calendaru odmítne (Replace i Merge). |
| Záloha (ruční i automatická) | Čtení Calendaru selže a **celý běh zálohy skončí chybou** (R1). Data se nemění. |
| Obnova zálohy vytvořené novým sestavením | Komponenta Calendar „nepodporované schéma“, ostatní komponenty lze obnovit. |
| Soubor schématu 1 zapsaný novým sestavením | Plně čitelný a zapisovatelný. |

**Návrat ke staršímu sestavení bez tiché ztráty:** (1) V novém sestavení zrušit čas nebo smazat časované události; soubor se vrátí na schéma 1 a starší sestavení ho otevře. (2) Nebo použít ochrannou kopii z `migration\` (bez změn provedených po přechodu). Starší sestavení samo nikdy časované údaje neodstraní, protože soubor schématu 2 vůbec neupraví. Doporučení pro více počítačů: aktualizovat všechny počítače dřív, než se začnou používat časované události.

### 5.4 Zálohy RH-050

- **Payload verze 2 je povinná.** Pokud by payload zůstal ve verzi 1 s novými vlastnostmi, starší sestavení by ho považovalo za podporovaný a neplatný a odmítlo by **celý soubor zálohy** včetně ostatních komponent (2.5). S verzí 2 ho jen označí jako nepodporovaný.
- Adaptér přejde na existující přetížení `BackupAdapter.Create(…, minimumPayloadVersion: 1, upgrade)`. DTO `CalendarPortableNote` dostane volitelné `Start` (`string?`) a `DurationMinutes` (`int?`), případně `Detail`. Upgrade 1 → 2 je identita (chybějící volitelné členy jsou `null`). Statická verze payloadu znamená, že každá nová záloha je verze 2 i bez časovaných událostí. Proměnná verze podle obsahu by vyžadovala změnu knihovny Backup, a to nedoporučuji.
- **Cíl obnovy** musí číst `input.PayloadVersion` a použít stejný upgrade jako adaptér. Dnes `CalendarRestoreTarget.Plan` deserializuje payload bez ohledu na verzi ([CalendarTransfer.cs:171](../src/Modules/Kalendar/Data/CalendarTransfer.cs#L171)).
- **Merge:** `SameContent` ([:149](../src/Modules/Kalendar/Data/CalendarTransfer.cs#L149)) a větev `UseIncoming` ([:107](../src/Modules/Kalendar/Data/CalendarTransfer.cs#L107)) porovnávají a přebírají jen text, data a druh. Musí zahrnout `Time` (a `Detail`), jinak by se rozdílný čas tiše vyhodnotil jako shoda nebo by se při převzetí ztratil. Popis změny v náhledu (`Describe`) doplní čas.
- **Starší záloha (payload 1)** do dokumentu s událostmi: Replace nahradí dokument (události zmizí, náhled je uvádí jako odebrané nebo změněné). Merge vyhodnotí místní časovanou poznámku a zálohovanou bez času se stejným ID jako konflikt; nic se neztratí bez volby uživatele.
- **Selektivní obnova** a výběr komponent se nemění. Kandidát obnovy se zapíše přes `ToJson`. *(Překonáno: schéma kandidáta je vyšší z místního a zálohovaného, viz 12.8.)*
- **Automatické zálohy** nového sestavení obsahují payload 2. Ochranné kopie obnovy (`VerifiedRecoveryCopy`) jsou bajtové a schéma nijak neovlivňuje.
- **Preference rozložení** (O6; *realizace se liší v názvech: objekt `layout` se stavem a `weekPercent`, viz 12.9*): samostatný `Modules\Kalendar\workspace.json` (vlastní schéma 1, `firstPercent`, případně režim úzkého okna), oddělený od `calendar.json`, aby změna poměru panelů nikdy nezvedla schéma dat. Do payloadu 2 se přidá volitelný objekt `workspace` a druhý cíl obnovy `kalendar.workspace` (stejný vzor jako dva cíle Shellu). Replace převezme hodnotu zálohy, Merge ponechá místní hodnotu, chybějící údaj nic nemění. Poškozený `workspace.json` se ignoruje (výchozí hodnoty), v té relaci se nepřepíše a data neblokuje.
- Backup V2 není potřeba. Velikost payloadu roste řádově o desítky bajtů na událost.

## 6. UI architektura a pracovní postupy

### 6.1 Uspořádání

```
┌ sidebar 232 px ┬ záhlaví týdne: Týden 51 · 14.–20. 12. 2026  ‹ Dnes ›  ⧉  [hledat]  [Týden|Den]* ┐
│ Dnes má svátek │ pruh zpráv (chyba, Vrátit)                                                         │
│ malý měsíc     ├──────── levý panel 35 % ───────┬┬──────────── pravý panel 65 % ──────────────────┤
│ Příštích 14 dní│ Po 14. 12.  ▸ Volno – text     ││ Úterý 15. prosince 2026 · jmeniny · Dnes  [+ Událost] │
│ …              │ Út 15. 12.  ▸ 09:00 Porada  ◀ vybraný │ Celý den: ▸ Home office – …   [+ Poznámka] │
│ legenda        │   … +3 další                   ││ 07 ─────────────────────────────────────────── │
│                │ St 16. 12. …                   ││ 08 ─────────────────────────────────────────── │
│                │ …                              ││ 09 ┌Porada 09:00–10:30┐┌Lékař 09:30–09:45┐      │
│                │ Ne 20. 12.        (motiv)      ││ 14 ━━━━━━ nyní 14:32 ━━━━━━━━━━━━━━━━━━━━━━━━ │
└────────────────┴────────────────────────────────┴┴────────────────────────────────────────────────┘
* přepínač jen v úzkém režimu
```

- **Sidebar** zůstává beze změny (malý měsíc, přehled 14 dní, legenda, 232 px podle standardu). Je to hlavní navigace a sbalení by odporovalo standardu modulů se sidebarem. Šířku pro rozdělení získáme z pracovního sloupce.
- **Záhlaví týdne** se roztáhne přes oba panely; navigace, kopírování a hledání zůstávají na místě.
- **Levý panel** je stávající `DaysPanel` s `DayRow`. Nové prvky: stav vybraného dne (podklad `KalendarPalette.Selected`, tenký akcentní rám, `AccessibleStates.Selected`), odlišný od dneška (akcentní pruh a textový štítek „dnes“, tedy ne jen barvou). Časované položky mají krátký čas `09:00` před textem. V rozděleném režimu kompaktní souhrn (O8, doporučeno nejvýše 5 položek ve všední den a „+N dalších“, které vybere den); v úzkém režimu plný seznam jako dnes.
- **Pravý panel (nový `DayPanel`):** záhlaví dne (název, datum, svátek, most, jmeniny, informace o změně času, štítek Dnes, akce „+ Událost“ a „+ Poznámka“, u dneška „Nyní“), oblast celodenních a časově neurčených záznamů (stejné `NoteLine`) a posuvná časová osa.
- **Časová osa:** výška hodiny 48 logických px (15 min = 12 px při 96 DPI), hodinové popisky a linky, jemné linky po 30 min. Výchozí pozice 07:00, u dneška hodina před aktuálním časem; přepnutí dne pozici zachová. Čára aktuálního času jen u dneška, aktualizovaná existujícím časovačem `_clock` a jen při viditelném dnešním dni (invaliduje se jen pás čáry).
- **Bloky událostí** podle skutečného začátku a délky: levý pruh v barvě druhu se značkou tvaru, neutrální zvýšený podklad, text v barvě `Text`, čas „09:00–10:30“, název; delší text v tooltipu a přístupném názvu. Krátká událost má minimální vizuální výšku (jeden řádek textu, asi 22 px), ale skutečný interval je vyznačen přesně plnou částí pruhu a prodloužení je odlišené (jen obrys). Interval se tak neprodlužuje klamně.
- **Překryvy** se zobrazují vedle sebe ve sloupcích. Nad limit sloupců se zbytek shrne do štítku „+N“, který otevře seznam. Přístupný název uvádí „souběžně s N“. Překryv je informativní, ne chyba.
- **Motiv pracovní plochy** zůstává na levém panelu ve volném místě pod víkendem. Časová osa má posuvník, a proto ho podle pravidel `WorkspaceBackdrop` nekreslí.

### 6.2 Dělič, preference a adaptivita

- Dělič s poměrem (výchozí 35 %, rozsah například 25–60 %), minima levého panelu 300 logických px a pravého 420 px, šířka 7 px, přepočet při DPI a změně velikosti. Poměr se zapamatuje jen po skutečném přetažení uživatelem (vzor `ExplorerSplit`) a uloží do `workspace.json` (O6).
- Implementace (O7): doporučuji přidat aditivní sdílený `RatioSplitContainer` do `RadimHub.Controls` (MINOR Controls). Synapse ani Prism se nemění, později na něj mohou přejít. Alternativa je lokální kopie v Calendaru, ale ROADMAP vyžaduje nerozšiřovat paralelní implementace.
- **Rozdělený režim**, pokud pracovní sloupec má aspoň 300 + 7 + 420 + okraje ≈ 760 logických px (okno přibližně od 1 030 px). Typická šířka 1 280 px dá zhruba 360/670 px, Full HD 585/1 085 px.
- **Úzký režim** pod prahem, včetně minimálního okna 840 × 600: jediný panel s přepínačem „Týden | Den“ v záhlaví (O11). Týden se chová přesně jako dnes, Den ukáže pravý panel pro vybraný den. Výběr dne zůstává při přepínání zachovaný. Hysterezí (například 24 px) se zabrání kmitání na hranici.
- Prahy jsou lokální konstanty, aby je ADX mohl později sjednotit, bez závislosti na ADX.

### 6.3 Geometrie bloků oddělená od vykreslování

Nová čistá třída `TimelineLayout` (bez WinForms a `System.Drawing`, celočíselné minuty), testovaná v datové sadě:

- **Vstup:** položky `(Id, Sequence, StartMinute, EndMinute)`, minimální vizuální délka v minutách (z výšky řádku a měřítka), maximální počet sloupců.
- **Algoritmus:** seřadit podle začátku, delší dřív, pak `Sequence`. Vizuální konec = `max(konec, začátek + minimum)`, při přesahu přes 1 440 se vizuální začátek posune nahoru. Shluky tranzitivně se překrývajících vizuálních intervalů. Hrany se dotýkají bez překryvu (konec = začátek dalšího není překryv). Ve shluku hladové přiřazení prvního volného sloupce, šířka = 1/počet sloupců shluku, rozšíření doprava do volných sousedních sloupců. Nad limit sloupců položky skryté a počet pro „+N“. Deterministické (stabilní rozhodování podle `Sequence`), O(n log n + n·k).
- **Výstup:** sloupec, rozpětí, počet sloupců shluku, skutečný a vizuální začátek a konec, příznak skrytí; plus převod minuty ↔ y a přichycení na 15 min pro vytvoření z volného místa (a v budoucnu RH-062).
- **Vykreslení:** mřížka a čára času jako jeden kreslený prvek s ořezem na neplatnou oblast; bloky jako znovupoužívané lehké prvky `EventBlock` (vzor `NoteLine`), které přinášejí fokus, tooltip, místní nabídku a přístupnost bez vlastního stromu `AccessibleObject`. Pro 200 událostí v dni je pool dostatečný (měřit v CAL-S2). *Překonáno měřením v CAL-S2: bloky jsou kreslené položky jednoho prvku s vlastními přístupnými objekty, viz 13.5.*

### 6.4 Editor a pracovní postupy

- **Jeden sdílený `NoteEditor`** zůstává. Rozšíří se o pole „Začátek“, „Konec“ a „Délka“ (viditelná u časovaného záznamu, přepínač „Čas“), případně „Podrobnosti“ (O4). Editor může být hostovaný v `DayRow` nebo v `DayPanel`; protože je to jedna instance, přesun mezi hostiteli zachová rozepsaný text a stávající `TryCommit`, `PrepareClose`, `TryFreezeForRestore`, uložení při kliknutí jinam a nabídka kopie fungují beze změny logiky.
- **Umístění (O9, doporučeno):** rychlý zápis poznámky bez času zůstává inline v levém dni (klik do volného místa, text, Enter, pokračování dalším zápisem). Časované události se zapisují a upravují v pravém panelu. Inline editor vlevo má akci „Přidat čas“, která přesune rozepsaný zápis do pravého panelu s časovými poli. V úzkém režimu se editor chová jako dnes a časová pole zobrazí v režimu Den.
- **Vytvoření z osy:** dvojklik (nebo Enter na zaměřeném volném slotu) do volného místa vytvoří editor s předvyplněným dnem a začátkem přichyceným na 15 min, délka podle O5. Také tlačítko „+ Událost“ a klávesová zkratka (ověřit kolize se Shellem v CAL-S3).
- **Úprava a smazání z obou panelů** pracují s `CalendarBook` nad stejným ID. Po každé změně se oba panely překreslí ze stejného `Document`. Fokus se obnoví v panelu, ze kterého akce vyšla, a druhý panel zvýrazní stejný záznam.
- **Výběr dne** myší i klávesnicí: fokus dne nebo poznámky vlevo nastaví vybraný den a okamžitě aktualizuje pravý panel. F6 přepíná oblasti (sidebar, týden, den). V časové ose šipky nahoru a dolů procházejí události chronologicky, Enter upraví, Delete smaže, Shift+F10 otevře nabídku.
- **Zachované funkce:** rozpoznání druhu (jen u nového záznamu bez ruční volby), ruční druh, data slovy v polích „od/do“, navigace týdnem a malým měsícem (vybere den), hledání (výsledky nahradí levý panel; otevření výsledku vybere den a zaměří záznam v obou panelech), přehled 14 dní s časem („dnes 09:00“), kopírování týdne (časované položky „09:00–10:30 Jiné – text“ v pořadí `Agenda`), ochrana rozepsaného textu, vrácení smazání včetně času.
- **Validace v editoru:** stávající pravidla textu a dat plus 4.2 a 4.3. Chyba zvýrazní konkrétní pole (`InvalidInput`) a zobrazí text v pruhu zpráv; text poznámky se do zpráv nedostane.

### 6.5 Budoucí kompatibilita RH-059, RH-060, RH-062

- **RH-059 (přesun a duplikace přes nabídku):** přesun je `Update` se změněným datem při zachování času, duplikace je `Add` s novým ID a `Sequence` a stejným časem. Doporučuji v CAL-S1 sjednotit API knihy na jeden návrh záznamu (`NoteDraft`: text, data, druh, čas, detail), aby obě akce šly doplnit bez změny modelu. Položky nabídky se nepřidávají.
- **RH-060 (vrácení úpravy):** model s rovností záznamů (`record` včetně `TimeSlot`) umožní obecný záznam „před/po“ se stejnou ochranou jako vrácení smazání (vrátit jen tehdy, když aktuální stav odpovídá stavu „po“). V CAL-S1 jen zachovat oddělení undo od UI; neimplementovat.
- **RH-062 (přetažení a našeptávání):** převod y ↔ minuta a přichycení v `TimelineLayout` jsou připravené pro budoucí drag and drop. Našeptávání se modelu netýká. Drag and drop zůstává mimo rozsah.

## 7. Rizika a jejich řešení

| # | Riziko | Dopad | Řešení |
| --- | --- | --- | --- |
| R1 | Starší sestavení se souborem schématu 2: prázdný pohled, zablokovaný zápis, selhání celé zálohy | Střední (bez ztráty dat, ale matoucí) | Schéma podle obsahu (5.1), dokumentace, test se starším sestavením v CAL-S4, doporučení aktualizovat všechny PC. |
| R2 | Payload v1 s novými poli by ve starším sestavení odmítl celý soubor zálohy | Vysoký | Povinný payload 2 s upgradem z 1 (5.4). |
| R3 | Plán obnovy ignoruje verzi payloadu | Střední | Číst `PayloadVersion` a aplikovat upgrade; test v1 i v2. |
| R4 | Merge porovnává jen text, data a druh → tichá ztráta času | Vysoký | Rozšířit `SameContent`, `UseIncoming` a `Describe`; testy konfliktu času. |
| R5 | Chybná geometrie překryvů a krátkých událostí | Střední | Čistý `TimelineLayout` s tabulkovými testy a deterministickým pořadím. |
| R6 | Nedostatek místa v minimálním okně | Střední | Úzký režim s přepínačem Týden/Den, prahy s hysterezí, snímky. |
| R7 | Výkon: prvky na každou poznámku a blok | Střední | Pooling (jako dnes), kompaktní souhrn vlevo, limit sloupců, měření. |
| R8 | Sdílený editor ve dvou hostitelích: ztráta textu nebo fokusu | Vysoký | Jedna instance, jedna cesta uložení; UI testy zavření, zmrazení, kliknutí jinam a změny týdne v obou hostitelích. |
| R9 | Nejasná sémantika času (DST, pásmo) | Střední | Plovoucí čas (4.4), testy s pásmem Europe/Prague a dny 29. 3. a 25. 10. 2026. |
| R10 | Skryté předpoklady konzumentů o pořadí (Domů) | Nízký | `Agenda`/`Upcoming` beze změny pro data bez času; cílený test Shellu. |
| R11 | Složitější striktní parser s volitelnými skupinami | Střední | Vyčerpávající testy poškozených variant schématu 2 a bajtová shoda schématu 1. |
| R12 | Nestabilní UI testy závislé na fokusu | Nízký | Spouštět bez práce na počítači, selhání v nezměněném kódu opakovat (evidováno v K-A). |
| R13 | Hledání blízko limitu 1 s (jednou 1 123 ms) | Nízký–střední | Změřit výchozí stav v CAL-S1; případný `Detail` v hledání měřit; mezipaměť složeného textu jen při doložené potřebě. |
| R14 | Hromadění ochranných kopií se soukromými daty | Nízký | Kopie jen při prvním přechodu (O3), dokumentace v RECOVERY_OPERATIONS. |
| R15 | Pozdější ADX změní tokeny rozložení | Nízký | Lokální konstanty, žádná závislost. |
| R16 | Rozepsaný text v inline editoru při přesunu do pravého panelu | Střední | Přesun hostitele bez `End()`; test, že se koncept neztratí ani nevytvoří dvakrát. |

## 8. Testovací strategie

Rozsah podle [AGENTS.md](../AGENTS.md): cílené testy podle změněných cest; kompletní regresní sada až před vydáním. Na začátku CAL-S1 jednorázově změřit výchozí stav Calendaru na `a9342ab` (data, `--restore`, `--ui`), aby se dala odlišit dřívější selhání.

### 8.1 Akceptační kritéria

| Oblast | Kritérium |
| --- | --- |
| 5 000 záznamů (z toho 1 500 časovaných) | Otevření < 1 s; změna týdne medián < 150 ms a max < 400 ms včetně pravého panelu; přepnutí vybraného dne medián < 50 ms a max < 150 ms; hledání < 1 s; uložení < 1 s; měsíc < 300 ms. |
| Mnoho událostí v dni | 200 událostí: `TimelineLayout` < 5 ms; vykreslení dne < 150 ms; plynulé posouvání bez nového vytváření prvků. |
| Překryvy | Deterministické umístění: vnořené, řetězové, shodný začátek, dotyk hran (bez překryvu), 50 současných událostí s „+N“. Bloky se vizuálně nepřekrývají a žádný není skrytý bez indikace. |
| Krátké a hraniční intervaly | 1, 5 a 14 min; 00:00–00:01; 23:59–24:00; 00:00–24:00; odmítnutí 23:30 + 60 min, 0 min, začátku 24:00; „0:00“ v konci jako 24:00. Skutečný interval vyznačený přesně na pixely při 100–200 %. |
| Přepínání dní a týdnů | Výběr myší, šipkami, malým měsícem, výsledkem hledání a přehledem; „Dnes“ vybere dnešek; změna týdne zachová den v týdnu podle stávajících pravidel `ShowWeek`. |
| Přelom roku | Týden 53/2026 → týden 1/2027, události 31. 12. a 1. 1., kopírování týdne přes přelom, půlnoc 31. 12. s čárou času. |
| Letní a zimní čas | 29. 3. a 25. 10. 2026 v pásmu Europe/Prague: informace v záhlaví, nominální geometrie, ukládání beze změny. |
| Bezpečné ukládání | Dokument před prvním převodem má bajtově shodné schéma 1. Ověřit round-trip a poškozené varianty schématu 2, ověřenou kopii při převodu 1 → 2, selhání před a po zápisu, externí změnu během převodu a zachování schématu 2 po smazání poslední časované události nebo obnově payloadu 1 (O2 a CAL-R01). |
| Záloha a obnova | Payload 2; obnova payloadu 1 i 2; Replace a Merge; konflikt rozdílného času; `UseIncoming` a `CopyIncoming` s časem; přečíslování; selektivní obnova; starší adaptér (simulovaný adaptérem payloadu 1) označí Calendar jako nepodporovaný a ostatní komponenty zůstanou obnovitelné; `workspace` cíl. |
| Kompatibilita se starším sestavením | CAL-S4: sestavení 0.4.0 z `a9342ab` nad izolovanou datovou složkou otevře soubor schématu 2 se zprávou a bez přepsání; obnova staré zálohy přes něj je odmítnuta. |
| Okno | Minimální okno 840 × 600 (úzký režim), 1 280 × 800, 1 920 × 1 080 a široké 2 560 px; hystereze prahu; zapamatování poměru po restartu. |
| Motivy | Světlý i tmavý: text bloků ≥ 4,5 : 1 proti skutečnému podkladu (i vybraný a pod myší), čára času a pruhy druhů ≥ 3 : 1; dnešek a vybraný den rozlišitelné i bez barvy. |
| DPI | 100, 125, 150 a 200 % vykreslením (výška hodiny, minimální blok, popisky bez ořezu), plus ruční ověření uživatelem v reálném okně. |
| Klávesnice a čtečka | F6 mezi oblastmi, výběr dne, procházení bloků, Enter, Delete, Shift+F10, přístupné názvy bloků s časem, druhem a souběžností. |
| Ochrana textu | Zavření záložky, zavření aplikace, zmrazení kvůli obnově, kliknutí jinam, změna týdne a dne s rozepsaným textem v obou hostitelích editoru. |

### 8.2 Rozsah testů podle bloků

- **CAL-S1:** nové datové testy (model, parser, schéma 1/2, přechod, `Agenda`, `TimeText`); datová sada Calendaru celá (mění se `CalendarNote`, `CalendarDocument`, `CalendarTransfer`); `--restore` celá; `RadimHub.Tests` cíleně scénáře záloh s Kalendářem (18–22) a domovská karta; `RadimHub.Restore.Tests` jen sestavit (Restore se nemění). Sestavit všechny konzumenty (Shell). *(Upřesněno při realizaci: změnila se cesta ukládání stávajícího editoru a jedna chybová zpráva, proto běžela celá `--ui` a vizuální kontrola, viz 12.10.)*
- **CAL-S2:** testy `TimelineLayout` v datové sadě, nové UI testy rozložení a výběru, celá `--ui` (mění se rozložení pracovní plochy), vizuální kontrola obou motivů, malého i širokého okna a DPI. Pokud se přidá dělič do Controls: sestavení všech konzumentů a cílený test nové třídy, UI ostatních modulů ne (aditivní změna).
- **CAL-S3:** UI testy editoru, vytvoření z osy, úprav z obou panelů, hledání, přehledu a kopírování; celá `--ui` a `--restore`; při změně Shellu (O10) cílené testy domovské obrazovky a test verzí.
- **CAL-S4:** výkonové scénáře 8.1, test kompatibility se starším sestavením, kompletní regresní sada RadimHubu před vydáním, snímky do `artifacts/`.

## 9. Zpřesněný plán CAL-S1 až CAL-S4

Každý blok končí ověřením, commitem a pushem do `feature/calendar-split-workspace` (po udělení souhlasu pro daný blok) a aktualizací Stavu předání. Po každém bloku zůstává aplikace funkční: CAL-S1 nemá UI pro časy, takže soubory zůstávají ve schématu 1, dokud schéma 2 nepřinese obnova zálohy z novějšího sestavení.

| Blok | Rozsah | Výstup |
| --- | --- | --- |
| **CAL-S1** – Data a kompatibilita | Výchozí měření testů; `TimeSlot`, invarianty a zprávy v `NoteRules`; `CalendarNote` s volitelným časem (a `Detail` podle O4); `CalendarDocument` schéma 2 se zápisem podle obsahu a striktním čtením; přechod 1 → 2 přes `WriteMigration` s validací před i po publikaci; `CalendarBook` s návrhem záznamu (`NoteDraft`) a undo s časem; `CalendarQueries.Agenda`, řazení `Upcoming`/`Search`; payload 2, upgrade, plán obnovy s verzí, `SameContent`/`UseIncoming`/`Describe`; `TimeText` parser; `workspace.json` a cíl obnovy (O6); dokumentace formátu (DATA_STORAGE, RECOVERY_OPERATIONS). | Datová vrstva hotová a otestovaná, UI beze změny. |
| **CAL-S2** – Rozdělená plocha a časová osa | `TimelineLayout`; stav vybraného dne; dělič (O7) s pamětí poměru; úzký režim; `DayPanel` se záhlavím, oblastí celodenních záznamů, osou, bloky, překryvy, „+N“, čarou času a informací o změně času; kompaktní levý panel (O8); klávesnice F6 a čtečka; motivy, DPI a backdrop. Bloky jen k zobrazení, akce z nich otevírají stávající cesty. | Rozdělená pracovní plocha zobrazuje existující i testovací časované záznamy. |
| **CAL-S3** – Editor a postupy | Časová pole v `NoteEditor`, přepočty délky a konce, přesun editoru mezi hostiteli (O9); vytvoření z volného místa osy a tlačítky; úprava, smazání, undo a místní nabídka z obou panelů; hledání, přehled, kopírování týdne a malý měsíc s výběrem dne; případně čas na domovské kartě (O10). | Uživatel může časované události vytvářet a upravovat; od tohoto bloku vzniká schéma 2. |
| **CAL-S4** – Kvalifikace a vydání | Výkon (8.1), kompatibilita se starším sestavením, kompletní regrese, vizuální kontrola obou motivů, oken a DPI, aktualizace KALENDAR.md (návod), MODULE_VERSIONING, ROADMAP; návrh verze (Calendar 0.5.0 jako MINOR, stejně jako dřívější rozšíření schémat Prismu a XML; ostatní podle skutečných změn); sestavení do `artifacts/current` po schválení. | Kandidát k vydání a review. |

## 10. Náročnost bloků (1–10)

| Blok | Náročnost | Zdůvodnění |
| --- | ---: | --- |
| CAL-S1 | 6 | Datová vrstva je čistá a striktní, existují `WriteMigration` i upgrade payloadu. Práci přidává schéma podle obsahu, zpětná kompatibilita záloh, tři opravy Merge a preference v záloze. |
| CAL-S2 | 7 | Nejrizikovější část: geometrie, překryvy, adaptivní režimy, nový panel, přístupnost a výkon. |
| CAL-S3 | 6 | Jeden editor ve dvou hostitelích s ochranou textu, přepočty času a integrace všech stávajících postupů. |
| CAL-S4 | 5 | Rozsáhlá, ale známá kvalifikace; navíc test se starším sestavením. |
| **Celkem** | **6** | Předběžný odhad 6/10 se potvrzuje (horní hranice). Bez detailu (O4) a bez zálohy preferencí (O6) by S1 klesl na 5; se zobrazením času na domovské kartě (O10) se celek nemění. |

Upřesnění oblastí ROADMAP: časový datový model 5 (nižší díky čisté architektuře), migrace 5 (bez transformace existujících dat), integrace záloh 5, interaktivní osa 7, překryvy 6 (oddělený testovatelný engine), rozdělení plochy 4 (adaptivní režim), editor 5, navigace a hledání 4, testování 6.

## 11. Rozhodnutí (schválená 9. 12. 2026)

Všechna rozhodnutí schválil uživatel se zadáním CAL-S1. Sloupec „Doporučení CAL-S0“ zůstává pro dohledatelnost.

| ID | Otázka | Doporučení CAL-S0 | Schváleno |
| --- | --- | --- | --- |
| O1 | Reprezentace času | Začátek + délka v minutách, konec odvozený (4.1, varianta B). | Ano, beze změny. |
| O2 | Verze `calendar.json` | Schéma podle obsahu: 1 bez časovaných záznamů (bajtově shodné), 2 s nimi. Alternativa: trvalé schéma 2 po prvním přechodu. | **Změněno:** schéma 1, dokud se nepoužijí nové vlastnosti; po prvním úspěšném přechodu trvale schéma 2 (CAL-R01). |
| O3 | Ochranná kopie | Jen při prvním přechodu 1 → 2 (`migration\`); bez automatického mazání. | **Upřesněno:** ověřená kopie právě převáděného obsahu při každém převodu; starší kopie nestačí (CAL-R02). |
| O4 | Volitelný detail | Zahrnout do schématu 2 pro všechny záznamy (víceřádkový, ≤ 2 000 znaků, v hledání a tooltipu, ne v kopii týdne). | Ano: časované i bez času, v hledání a detailu, ne v kopii týdne. |
| O5 | Výchozí délka | 60 min; rychlé volby 15/30/60/90 min. | Ano. |
| O6 | Preference rozložení | `workspace.json` mimo `calendar.json`, součást payloadu 2 a druhý cíl obnovy. | Ano, včetně zálohy. |
| O7 | Komponenta děliče | Aditivní `RatioSplitContainer` v `RadimHub.Controls`. | Ano, v CAL-S2, bez migrace Prismu a Synapse. |
| O8 | Levý panel v rozděleném režimu | Nejvýše 5 položek ve všední den, „+N dalších“. | Ano. |
| O9 | Umístění editoru | Rychlý zápis bez času vlevo, časované vpravo, koncept lze přesunout. | Ano. |
| O10 | Čas na domovské kartě | Zobrazit čas v CAL-S3. | Ano, v CAL-S3. |
| O11 | Úzké okno | Přepínač Týden/Den, sidebar i vybraný den zůstávají. | Ano. |
| O12 | Commity a push | Po blocích do pracovní větve, ne do `main`. | Ano pro CAL-S1 až CAL-S4 po ověřených blocích; merge do `main` ani vydání schválené nejsou. |

## 12. Realizace CAL-S1

### 12.1 Výchozí měření (CAL-R06)

Změřeno 9. 12. 2026 na `2d1ef5d` před změnou produktového kódu, sestavení Debug v `artifacts/cal-s1/build`:

| Sada | Výsledek | Poznámka |
| --- | --- | --- |
| Data (výchozí) | 44/44 | shoda s IC-F |
| Obnova (`--restore`) | 11/11 | shoda s IC-F |
| UI (`--ui`) | 40/40 | shoda s IC-F, bez nestability |
| Výkon 5 000 poznámek | otevření 530 ms, týden medián 125 ms / max 173 ms, měsíc 155 ms, hledání 436 ms, uložení 549 ms | v limitech; starší hodnota hledání 1 123 ms z SPB-07C se nepotvrdila |

Selhání evidovaná v auditu (SPB-07C) se nereprodukovala. Výchozí stav je čistý, regrese níže tedy nelze zaměnit se starší nestabilitou.

### 12.2 Model (O1, O4, CAL-R04)

- `TimeSlot(StartMinute, DurationMinutes)`, `EndMinute` odvozený. Jediná autoritativní hodnota je začátek a délka.
- Invarianty: začátek 0–1439, délka ≥ 1, `duration > 1440 − start` je chyba. **Kontrola bez sčítání**: nejdřív se ověří obě hodnoty, konec se počítá až z platných, takže `int.MaxValue` ani záporné hodnoty nepřetečou. Při čtení se `durationMinutes` čte jako `long` a rozsah se ověří před převodem.
- `CalendarNote` má volitelné `Time` a `Detail`; žádná samostatná kolekce. `NoteDraft` je úplný obsah záznamu bez identity a pořadí.
- Časovaný záznam musí mít `From == To` (vysvětlující zpráva, vícedenní časované události jsou mimo rozsah). Vícedenní poznámky bez času beze změny (nejvýše 366 dní).
- `Detail`: víceřádkový, nejvýše 2 000 znaků. Čištění sjednotí CR, CRLF, U+2028 a U+2029 na LF, ostatní řídicí znaky nahradí mezerou a ořízne okraje; prázdný detail je „žádný“. Ve schématu 2 se odmítne prázdný, neoříznutý, delší detail nebo řídicí znak kromě LF.
- Čas je nominální místní čas bez převodu do UTC; změna časového pásma ani letní čas záznam neposouvají (4.4).

### 12.3 Schémata 1 a 2 (O2, CAL-R01)

- Čtečka přijme schéma 1 a 2, jiné hlásí jako neznámé (`UnknownSchemaException`, zápis zablokovaný, soubor nedotčený).
- **Schéma 1** je striktně původních šest vlastností poznámky. Dokument, který nikdy nepřešel, se zapisuje **bajtově shodně** s Calendarem 0.4.0 (test proti doslovné kopii zapisovače z `a9342ab`).
- **Schéma 2** navíc připouští `start` (`HH:mm`, ASCII číslice) a `durationMinutes` (obě, nebo žádná) a `detail`. Duplicitní, neznámé a nesprávně typované vlastnosti jsou chybou.
- **Trvalost.** `CalendarDocument.Schema` je součástí autoritativního stavu. `Create` volí vyšší ze zadaného schématu a schématu potřebného pro obsah; `With`, `Replace` a `Without` schéma přenášejí. Proto zůstává 2 po smazání, undo, úpravě bez času i po odstranění poslední nové vlastnosti. Obnova volí vyšší z místního a zálohovaného schématu (12.8).
- Otevření souboru ani čtení konzumenty (`CalendarTransfer.Read`) nic nepřevádí ani nezapisuje.
- Kořen dokumentu: `schemaVersion`, `nextSequence`, `notes`. Příklad poznámky schématu 2: `{"id":"…","sequence":12,"text":"Porada","from":"2026-12-14","to":"2026-12-14","kind":"jine","start":"09:00","durationMinutes":90,"detail":"Agenda\nZápis"}`.

### 12.4 Převod 1 → 2 a ochranná kopie (O3, CAL-R02)

- Převod nastane jen tehdy, když existující soubor na disku má schéma 1 a ukládaný dokument schéma 2. Nový dokument bez souboru dostane rovnou schéma 2 bez kopie (není co chránit). Existující prázdný soubor schématu 1 je existující dokument a kopii má.
- Postup: kandidát se serializuje, znovu načte a porovná s dokumentem v paměti; `LocalStoragePath.Require` ověří soubor i složku `migration\`; `DocumentFile.WriteMigration(revize, kandidát, Modules\Kalendar\migration)` zapíše a ověří přesnou kopii původních bajtů (`calendar.json.<guid>.pre-migration`) a teprve potom publikuje kandidáta pod zámkem s kontrolou revize; po publikaci se soubor přečte zpět a porovná. Cesta ke kopii je v `CalendarStore.LastMigrationCopy`.
- Kopie se vytváří pro každý převáděný soubor; jiná kopie ve složce převod nezkracuje. Díky trvalému schématu nastane převod souboru nejvýše jednou.
- **Selhání:**
  - chyba před publikací (kopie, zámek, zápis) a odepřený zápis: původní soubor beze změny, dokument v paměti beze změny, zápis lze opakovat;
  - externí změna před publikací: `DocumentChangedException`, zápis zablokovaný, cizí bajty nepřepsané;
  - chyba nebo nejasný stav po publikaci: zápis zablokovaný se zprávou, která uvádí cestu ke kopii, a dokument v paměti se nevydává za uložený;
  - IO chyba během převodu, po které soubor už neodpovídá původní revizi, se považuje za nejistou a blokuje zápis. U běžného uložení zůstává chování 0.4.0 (přechodná chyba).
- Při obnově zálohy, která přinese schéma 2 do souboru schématu 1, chrání originál ověřená kopie transakční obnovy (`Recovery\completed-*`, ponechaná po potvrzení). Druhá kopie v `migration\` nevzniká.
- Retence kopií v `migration\` je stejná jako u Prismu: automaticky se nemažou (provozní dluh RH-050, [RECOVERY_OPERATIONS.md](RECOVERY_OPERATIONS.md)).

### 12.5 Přechodná kompatibilita stávajícího editoru (CAL-R05)

- Stávající editor nemá pole pro čas ani detail. Jeho úprava (`CalendarBook.Update(id, text, od, do, druh)`) zachová `Time` i `Detail` záznamu.
- Přesun časovaného záznamu na jiný den zachová čas. Rozsah „do“ u časovaného záznamu se odmítne se zprávou: „Tato poznámka má čas, a proto může trvat jen jeden den. Pole „do“ nechte prázdné; čas a datum událostí půjde upravit v novém editoru událostí.“ Rozepsaný text zůstane v editoru a soubor se nezmění.
- Poznámka bez času s detailem může měnit rozsah; detail zůstává.
- Ověřeno datovými testy i UI testy nad záznamem obnoveným ze zálohy. Vizuální kontrola chybové zprávy v obou motivech (12.10) odhalila nafouknutý pruh hlášení u dvouřádkové zprávy; šířka zalamování se teď počítá z pracovní plochy, ne ze skrytého pruhu (`KalendarWorkspace.FitMessage`).

### 12.6 Dotazy a konzumenti

- `CalendarQueries.Agenda(dokument, den)` a `Order(…)` jsou společné řazení dne: nejdřív záznamy bez času podle pořadí zápisu, pak časované podle začátku, konce a pořadí. Používá je týden v UI i kopie týdne.
- `Upcoming` řadí podle prvního dne v okně a pak časem, `Search` podle data a pak časem; `Search` prohledává i detail. Bez časovaných záznamů jsou výsledky shodné s 0.4.0 (test na 300 náhodných poznámkách).
- Domovská obrazovka Shellu (`HomeDashboard`) používá `CalendarQueries.Upcoming` a čte schéma 2 bez UI Calendaru; čas na kartě se zobrazí až v CAL-S3 (O10).

### 12.7 `TimeText` (CAL-R04)

- Čas: `H`, `HH`, `H:mm`, `HH:mm`, `H.mm`, `Hmm`, `HHmm`; začátek 00:00–23:59, konec navíc 24:00. Hodnota 24 jen jako konec.
- Délka: `90`, `90 min`, `1:30`, `1 h`, `1,5 h` nebo `1.5 h`; jen celé minuty 1–1 440, nejvýše 4 číslice (bez přetečení). `1,01 h` se odmítne, nezaokrouhlí.
- Interval: 00:00–24:00 a 23:59–24:00 jsou platné. **00:00–00:00 se odmítne jako nejednoznačné**; 00:00 jako konec s nenulovým začátkem znamená konec dne a zobrazí se jako 24:00. Konec před začátkem nebo stejný jako začátek, přechod přes půlnoc a mimo rozsah jsou chyby.
- Přepočty: změna začátku zachová délku (při přesahu 24:00 chyba, ne zkrácení), změna konce přepočte délku, změna délky přepočte konec. Výchozí délka 60 min, rychlé volby 15/30/60/90 (O5).
- `ClockChangeOn(pásmo, den)` najde den změny času (pro Prahu 29. 3. 2026 02:00 → 03:00, 25. 10. 2026 03:00 → 02:00) pro informaci v CAL-S2. Záznam v neexistující hodině se ukládá beze změny.

### 12.8 Zálohy: payload 2 (CAL-R03)

- Adaptér `Kalendar` zapisuje payload verze 2 (`MinimumPayloadVersion` 1, upgrade 1 → 2). Payload 2: `schemaVersion` dokumentu, `nextSequence`, `notes` (navíc volitelné `start`, `durationMinutes`, `detail`) a volitelný `layout` (12.9).
- Payload 1 se nejdřív striktně čte původním kontraktem `CalendarPortable`; nové vlastnosti v něm (`start`, `detail`, `schemaVersion`, `layout`) celý soubor zálohy odmítnou stejně jako dřív jakákoli neznámá vlastnost.
- `CalendarTransfer.Decode(verze, payload)` je jediná cesta pro validaci adaptéru i plán obnovy; `CalendarRestoreTarget.Plan` předává `input.PayloadVersion`.
- Plán obnovy: schéma kandidáta je vyšší z místního a zálohovaného (žádný downgrade, ani při Replace staré zálohy). `SameContent` porovnává celý obsah včetně času a detailu; rozdíl je konflikt identity. Payload 1 proti místní časované poznámce se stejným ID je konflikt. `UseIncoming` i kopie přenesou čas a detail; přečíslování je zachová. `Describe` v náhledu uvádí čas (`09:00–10:30`) a začátek detailu.
- **Starší sestavení** (adaptér Calendaru s payloadem 1) označí payload 2 jako `UnsupportedPayloadVersion` a ostatní komponenty téže zálohy obnoví (test se simulovaným adaptérem 0.4.0). Globální formát zálohy se nemění, Backup V2 není potřeba.
- Každá nová záloha je payload 2 i bez časů. Zálohu z nového sestavení tedy Calendar ve starším sestavení neobnoví; ostatní komponenty ano.

### 12.9 Preference rozložení `workspace.json` (O6)

- `Modules\Kalendar\workspace.json`, vlastní schéma 1: `{"schemaVersion":1,"weekPercent":35}`. Povolený rozsah 20–80 %, výchozí 35 (35:65). Striktní čtení.
- `CalendarLayoutStore`: chybějící soubor je výchozí stav a nezakládá se. Poškozený nebo neznámý soubor dá výchozí hodnotu, zablokuje jen zápis preferencí a **nikdy se automaticky nepřepíše**; poznámky to neblokuje. Zápis přes sdílenou bránu obnovy s kontrolou revize; externí změna zápis zablokuje.
- V payloadu 2 je `layout` se stavem `saved` (s `weekPercent`), `default` (soubor neexistoval) nebo `unreadable` (soubor byl nečitelný, hodnota chybí). Nečitelné preference zálohu poznámek nezastaví, ale nevydávají se za zálohované: stav `unreadable` je v payloadu a náhled obnovy ho vysvětlí.
- Samostatný cíl obnovy `kalendar.workspace` (registrace přes `CalendarTransfer.RestoreTargets` v `HubComponents`): Replace převezme platnou hodnotu ze zálohy, Merge ponechá místní, chybějící hodnota (payload 1, `default`, `unreadable`) nic nemění. Nečitelný místní soubor se nepřepíše (bajty i čas změny zůstanou) a obnova poznámek proběhne. Beze změny se soubor nezapisuje ani nevytváří. Transakční obnova, kopie a návrat platí pro oba cíle; selhání zápisu preferencí vrátí i `calendar.json`.
- Napojení na dělič a UI přijde v CAL-S2.

### 12.10 Testy CAL-S1

Nově naměřené 9. 12. 2026 po změnách (Debug, `artifacts/cal-s1/build`, logy v `artifacts/cal-s1/after`):

| Sada | Výsledek | Nové testy |
| --- | --- | --- |
| Data Calendaru | 67/67 | 23: bajtová shoda schématu 1, otevření bez převodu, round-trip a trvalost schématu 2, kopie převodu včetně cizí starší kopie, bez kopie pro nový soubor, selhání před zápisem, při publikaci a po zápisu, externí změna, 27 variant poškozeného schématu 2, intervaly a extrémní hodnoty, jednodenní časované a vícedenní poznámky, detail a hledání, stávající editor, undo, řazení, `TimeText`, změny času, konzumenti, preference (výchozí, poškozené, externí změna) |
| Obnova (`--restore`) | 24/24 | 13: payload 2 round-trip, striktní payload 1 a 2, starší adaptér a selektivní obnova, bez downgrade, kopie obnovy při převodu, konflikty a volby s časem a detailem, přečíslování, preference (Replace, Merge, chybějící, nečitelné místní i v záloze), návrat při selhání zápisu preferencí, přerušení ve třech bodech a zrušení |
| UI (`--ui --screenshots`) | 48/48 | 2 testy stávajícího editoru nad obnovenou zálohou a snímky; výkon 5 000 poznámek: otevření 455 ms, týden medián 107 / max 141 ms, měsíc 156 ms, hledání 388 ms, uložení 510 ms (bez zhoršení proti 12.1) |
| `RadimHub.Tests --settings-rozcestnik` | 14/14 | integrovaná obnova všech komponent; počet cílů obnovy upraven z 9 na 10 (nový `kalendar.workspace`) |
| `RadimHub.Tests --settings-integration` | 13/13 | – |
| `RadimHub.Tests --settings-shell` | 7/7 | – |
| `RadimHub.Tests --radimnexus --only "overview\|Calendar\|Home"` | 12/12 | domovská karta a přehled nad daty Calendaru |
| `RadimHub.Backup.Tests` | 14/14 | knihovna beze změny, kontrola |

- Úprava starších testů: `UnknownSchema` používá schéma 3 (schéma 2 je teď známé), `ReadOnlyAccess` čte payload 2, `StoreCount` v `RozcestnikTransferTests` je 10.
- Sestavené konzumenty: Shell, `RadimHub.Tests`, `RadimHub.Restore.Tests` (knihovna Restore beze změny, testy se nespouštěly), `RadimHub.Backup.Tests`.
- Vizuální kontrola: chybová zpráva stávajícího editoru v tmavém i světlém motivu (`cal-s1-timed-range-refused-*.png`) a stávající snímky týdne, úzkého okna a vrácení. Nalezená vada pruhu hlášení opravena a znovu ověřena.
- Neprovedeno: kompletní regresní sada RadimHubu (změna je omezená na Calendar, jeho dva konzumenty v Shellu a registraci cílů; spustí se v CAL-S4), DPI 125–200 % (UI rozložení se nemění kromě šířky zalamování hlášky), test se skutečně nainstalovaným starším sestavením (simulováno adaptérem; plánováno v CAL-S4).

### 12.11 Omezení, rizika a bezpečný návrat

- **Starší sestavení a soubor schématu 2:** Calendar ≤ 0.4.0 ho neotevře pro zápis (neznámé schéma, soubor nedotčený), domovská obrazovka hlásí novější verzi a **záloha ve starším sestavení skončí chybou celého běhu** (R1). V CAL-S1 schéma 2 vznikne jen obnovou zálohy z nového sestavení, která časy nebo detaily obsahuje; UI pro jejich zadání přijde v CAL-S3.
- **Bezpečný návrat ke staršímu sestavení:** (1) Nejdřív v novém sestavení vytvořit ruční zálohu. (2) Pokud soubor ještě nepřešel na schéma 2, starší sestavení ho používá beze změny. (3) Pokud přešel, obnovit ve starším sestavení ochrannou kopii z `Modules\Kalendar\migration\calendar.json.<guid>.pre-migration` (přejmenovat na `calendar.json` při zavřené aplikaci, předtím aktuální soubor odložit); změny provedené po převodu v ní nejsou a časy ani detaily nepřenese. Při převodu obnovou je originál v `Recovery\completed-*`. (4) Bez kopie lze data převést jen ručně (odebrat `start`, `durationMinutes`, `detail` a nastavit `schemaVersion` 1); automatický nástroj pro downgrade se nedodává. Doporučení pro více počítačů zůstává: aktualizovat všechny počítače dřív, než se začnou používat časy.
- **Nečitelné preference:** zálohovací engine nemá kanál varování. Vynechání je proto označené v payloadu a vysvětlené v náhledu obnovy, ne v dialogu exportu. Úprava enginu by byla mimo rozsah.
- **Přechodný editor:** časovaný záznam nelze ve stávajícím editoru převést na vícedenní ani zbavit času; to řeší nový editor v CAL-S3.
- **Retence kopií** `migration\` a `Recovery\completed-*`: bez automatického mazání (stejně jako Prism).
- **Shell:** změnila se registrace cílů obnovy v `HubComponents`. Verze Shellu se posoudí při vydání v CAL-S4.

### 12.12 Sestavení

- Release win-x64, framework-dependent, bez symbolů, do `artifacts/current` 9. 12. 2026 ze zdrojového commitu `0985716` (`dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false -p:RestoreLockedMode=true …`), bez chyb a varování.
- Identita ověřená z `ProductVersion` souborů: `RadimHub.Shell.exe` a `.dll` 0.6.0, `RadimHub.Kalendar.dll` 0.4.0, `RadimHub.Backup.dll` 1.2.0, `RadimHub.Restore.dll` 1.0.1, `RadimHub.Storage.dll` 1.0.0, všechny `+0985716337d0312b3e1659143cb6648ab0546939`. Čísla verzí se nezměnila.
- Sestavení se nespouštělo nad skutečnou datovou složkou uživatele; chování ověřily izolované testy. CAL-S1 nemá UI pro zadání času, takže ruční zkouška v aplikaci ukáže jen beze změny fungující Calendar.
- Uklizeno: mezivýstupy `artifacts/cal-s1/build`, `release-build` a pracovní složka testů záloh. Ponechány logy výchozího a nového měření (`artifacts/cal-s1/baseline`, `after`) a snímky (`artifacts/cal-s1/screens`).

## 13. Realizace CAL-S2

### 13.1 Nálezy review CAL-R07 až CAL-R09

- **CAL-R07 (export s nečitelnými preferencemi):** evidováno jako technický dluh Backup V2 v [ROADMAP](ROADMAP.md#budoucí-modernizace-rh-050-backup-format-v2). Stav `unreadable` v payloadu a vysvětlení v náhledu obnovy zůstávají. Architektura zálohování se nemění.
- **CAL-R08 (délka „1 h 30 min“):** `TimeText.TryParseDuration` přijímá formát, který vrací `FormatDuration` (hodiny 1–24, minuty 1–59). Dosavadní formáty a striktní odmítání zůstávají. Round-trip 1–1 440 min ověřuje datový test.
- **CAL-R09 (nepřístupné preference při obnově):** `CalendarLayoutRestoreTarget` rozlišuje dva případy:
  - **Poškozený, ale čitelný obsah:** soubor se ponechá beze změny a poznámky se obnoví (chování z 12.9).
  - **Soubor nelze přečíst ani ověřit:** zámek jiného procesu, odepřené oprávnění, atribut Offline nebo přesměrovaný zámek `.write.lock`. Obnova Calendaru se odmítne jednou srozumitelnou zprávou (`Unavailable`): v náhledu jako `InvalidDataException`, při kontrole originálů koordinátorem jako `IOException`. Typ výjimky zůstává, sémantika enginu se nemění a nic se nezapíše.

  Testy: `TransferTests.Access` (poškozený, uzamčený, bez oprávnění, přesměrovaný, uzamčený až při Apply).
- **Nález k samostatnému rozhodnutí (Restore engine):** obnova jen poznámek, když preference nelze přečíst, by vyžadovala volitelné nebo přeskočitelné cíle obnovy v enginu Restore. Je to zásadní změna společného enginu. Nebyla provedena a je předložena k rozhodnutí. Dnešní chování je bezpečné odmítnutí bez změny dat.

### 13.2 `RatioSplitContainer` (RadimHub.Controls, aditivně)

Nová sdílená třída bez závislosti na modulech, popsaná v [MODULE_DESIGN_GUIDELINES](MODULE_DESIGN_GUIDELINES.md) v podkapitole Rozdělení panelů.

- **Parametry:** poměr, minima panelů v logických px a šířka děliče. Při změně velikosti nebo DPI se rozložení přepočítá. Když se minima nevejdou, šířky se rozdělí v poměru minim.
- **Uložený poměr se nemění** při automatickém přizpůsobení. `RatioCommitted` přichází jen po skutečném přetažení, šipkách, Home/End nebo dvojkliku (výchozí poměr).
- **Ovládání:** Esc přetažení zruší.
- **Vzhled a přístupnost:** viditelný fokus, oba motivy i vysoký kontrast; přístupná role Grip s hodnotou „NN %“.
- Synapse a Prism se nemigrovaly.
- Testy `RadimHub.Tests --ratio-split`: 10/10.

### 13.3 Rozdělená plocha a vybraný den

- Pracovní sloupec `KalendarWorkspace` obsahuje záhlaví týdne, pruh zpráv, přepínač úzkého režimu a `RatioSplitContainer`. Vlevo je `DaysPanel` a výsledky hledání, vpravo nový `DayPanel`.
- Výchozí poměr je 35:65 (rozsah 20–80 %). Minima jsou 300 a 420 logických px, dělič má 7 px. Identita modulu (`Kalendar`), sidebar, záhlaví, hledání, kopírování týdne a pruh zpráv s vrácením zůstávají.
- **`SelectedDay`** je autoritativní vybraný den, vždy v zobrazeném týdnu a nezávislý na fokusu. Nastavuje se:
  - otevřením modulu (dnešek);
  - fokusem na den, poznámku nebo odkaz „+N“ v týdnu a kliknutím do dne;
  - změnou týdne podle stávajících pravidel `ShowWeek`: zadaný den, jinak dnešek v týdnu, jinak pondělí;
  - tlačítkem Dnes a Ctrl+Home;
  - malým měsícem, výsledkem hledání (den začátku) a položkou přehledu 14 dní;
  - o půlnoci: výběr přejde na nový dnešek jen tehdy, když byl vybraný dosavadní dnešek a nový den je v zobrazeném týdnu.
- Výběr nic nezapisuje (test porovná bajty `calendar.json` a ověří, že `workspace.json` nevznikl). Pravidla konceptu a ukládání se nezměnila.
- Vybraný den v týdnu má tónovaný podklad, tenký akcentní rám, trojúhelníkovou značku a přístupný stav Selected. Dnešek má dál akcentní pruh a text „· dnes“. Fokus má silnější rámeček 2 px. Žádný z těchto stavů se tedy nerozlišuje jen barvou.

### 13.4 Kompaktní levý panel (O8)

- V rozdělené ploše se ve všední den zobrazí nejvýše 5 položek a o víkendu 3 (víkendové řádky jsou nižší). Zbytek zastupuje odkaz „+N další/dalších“. Enter, mezerník nebo klik na odkaz vybere den a přesune fokus na záhlaví panelu dne, kde jsou všechny záznamy. Úzký režim Týden ukazuje celý seznam jako dřív.
- Časované položky mají v týdnu začátek („09:00“) před textem. Celý interval a délka jsou v přístupném názvu a tooltipu.
- Limit 3 o víkendu je rozhodnutí implementace (O8 stanovilo jen všední den). Předkládá se k review.

### 13.5 `DayPanel` a časová osa

- **Záhlaví dne:** název a datum, štítek „Dnes“ v rámečku, svátek, most, jmeniny a informace o změně času z `TimeText.ClockChangeOn` podle pásma `TimeProvider` (např. „v 02:00 se hodiny posunou na 03:00, den má 23 h; osa ukazuje nominální čas“). U dneška je tlačítko Nyní. Záhlaví je cílem F6 a nese přístupný souhrn dne.
- **Celý den a bez času:** vlastní posuvná oblast pro záznamy bez času a vícedenní záznamy (stejné `NoteLine`). Výška je nejvýše asi 35 % panelu, takže osu nevytlačí.
- **Osa 00:00–24:00:**
  - 48 logických px na hodinu, silnější hodinové a jemné tečkované půlhodinové linky;
  - převod minuta ↔ y a přichycení na 15 min (`TimelineScale.Snap`, připraveno pro CAL-S3);
  - výchozí posun 07:00, u dneška hodina před aktuálním časem; přepnutí dne posun zachová.
- **Události:**
  - neutrální zvýšený blok s pruhem v barvě druhu a značkou tvaru, časem a názvem;
  - fokus má akcentní rámeček 2 px a podklad Selected;
  - tooltip uvádí čas, délku, druh, souběh a detail;
  - plná část pruhu odpovídá skutečné délce. Krátké události mají minimální výšku 22 logických px, prodloužení je jen tečkovaný obrys a tooltip ho vysvětlí.
- **Překryvy:** ve sloupcích podle `TimelineLayout`. Nejvýše asi jeden sloupec na 90 logických px. Nad limit „+N“ ve vyhrazeném sloupci s nabídkou skrytých událostí, které otevírá stávající editor. Překryv je informace, ne chyba.
- **Čára aktuálního času** jen u dneška:
  - posouvá ji stávající časovač `_clock` (20 s) a překresluje se jen její pás;
  - na dnech se změnou času zůstává osa nominální;
  - skrytý modul časovač zastaví, po zobrazení se stav hned dorovná.
- **Akce:** klik a Enter na událost otevřou stávající editor v levém dni (O9; časový editor je CAL-S3). Delete a místní nabídka používají stávající cesty, čas ani detail se neztratí. Osa nemá tlačítka pro vytvoření ani nefunkční ovládací prvky.
- **Odchylka od 6.3 (měřením):** pool bloků jako samostatných oken nestačil. Den s 200 událostmi stál ~230 ms jen na zobrazení a skrytí 200 oken. Osa je proto jeden kreslený prvek (`TimelineCanvas`) s položkami `EventItem` a `OverflowItem`. Fokus klávesnice je „aktuální položka“, tooltip se řídí najetím myší, místní nabídka cílí na aktuální událost a čtečka obrazovky dostává podřízené přístupné objekty (název, role, stav Focused/Selected/Offscreen, hranice, výchozí akce, navigace a události Focus/Selection).

### 13.6 Úzký režim a preference

- Rozdělení začne při šířce obsahu aspoň 760 logických px a skončí pod 736 px (hystereze). Okno 840 × 600 je v úzkém režimu s přepínačem Týden | Den a textem vybraného dne. Sidebar zůstává.
- Přepnutí zachová vybraný den i posun obou panelů. Rozepsaný koncept zůstane při změně režimu okna viditelný v týdnu. Přepnutí na Den ho uloží stejně jako jiný odchod z editoru; při chybě se nepřepne.
- Poměr se ukládá do `workspace.json` (`CalendarLayoutStore`) jen po uživatelské změně. Automatické přizpůsobení šířce ani minima ho nepřepíší. Obnovený poměr se přizpůsobí dostupné šířce, ale uložená hodnota zůstane.
- Poškozený soubor znamená výchozí poměr a tlumené hlášení. Soubor se nepřepíše a poznámky fungují.
- Během obnovy dat se poměr neukládá. Po obnově se preference načtou znovu, i s novou revizí.

### 13.7 Klávesnice a přístupnost

- Stávající zkratky platí beze změny.
- **F6 / Shift+F6** přepínají oblasti: malý měsíc, vybraný den v týdnu (nebo výsledky hledání) a záhlaví panelu dne. Skrytý panel se přeskočí. Shell F6 nepoužívá (ověřeno prohledáním zdrojů).
- **V panelu dne:** šipky procházejí záhlaví, celodenní záznamy a pak chronologicky události a „+N“. Home vrátí na záhlaví, End skočí na poslední položku. Enter upraví nebo otevře seznam, Delete smaže, Shift+F10 a klávesa nabídky otevřou nabídku.
- **Přístupné názvy** obsahují čas, druh a skutečný souběh („souběžně s dalšími událostmi: N“, počítáno ze skutečných, ne vizuálních intervalů). Skryté události jsou dosažitelné přes „+N“.

### 13.8 Testy CAL-S2

Nově naměřeno 9. 12. 2026, Debug `artifacts/cal-s2/build`:

| Sada | Výsledek | Poznámka |
| --- | --- | --- |
| Data Calendaru | 77/77 | +10 (`TimelineLayout`, `TimelineScale`, round-trip délek) |
| Obnova (`--restore`) | 29/29 | +5 (`TransferTests.Access`, CAL-R09) |
| UI (`--ui --screenshots`) | 57/59, opakované dva 2/2 | +11 nových (`UiTests.Split`); úprava testu „day grows with notes“ (kompaktní i úzký režim). Dvě selhání „No focused control“ (okno testu ztratilo popředí, popsaná citlivost sady) při opakování prošla. |
| `RadimHub.Tests --ratio-split` | 10/10 | blok B |
| `RadimHub.Tests --radimnexus --only "Calendar\|Kalendar"` | 3/3 | domovská karta, zavření záložky s konceptem, přehled |
| `RadimHub.Tests --settings-composition --only "SPB-07E.4\|RN-02.1"` | 6/6 | zmrazení a uvolnění Calendaru při obnově přes Shell |

- **Sestaveno bez chyb a varování:** Calendar, Shell, `RadimHub.Tests`, `RadimHub.Kalendar.Tests`.
- **Rozsah:** změněny jsou cesty Calendaru (UI a cíl obnovy preferencí) a aditivní třída Controls. Kompletní regresní sada se spustí v CAL-S4.
- **Nové UI testy:**
  - rozdělení a minima;
  - všechny cesty výběru včetně půlnoci a bez zápisu;
  - kompaktní týden a dosažitelnost všech záznamů;
  - geometrie bloků: sloupce, dotyk hran, 1/5/14 min, 00:00–24:00, 23:59–24:00, 50 současných s „+N“ a seznamem, přístupné podřízené objekty;
  - úprava a smazání z osy včetně vrácení;
  - čára času, pauza při skrytí, informace o změně času 29. 3. a 25. 10. 2026;
  - úzký režim s hysterezí, konceptem a posunem;
  - poměr: klávesnice, přizpůsobení bez zápisu, zmrazení, obnovení, poškozený soubor;
  - F6;
  - výkon;
  - opakované skrytí/zobrazení a otevření/zavření s kontrolou počtu handle GDI a USER (76 → 76).

### 13.9 Výkon (proti CAL-S1)

| Scénář | CAL-S2 | CAL-S1 (12.10) | Limit (8.1) |
| --- | --- | --- | --- |
| 5 000 poznámek (stávající test): otevření / týden medián / max / měsíc / hledání / uložení | 588 / 79 / 110 / 140 / 408 / 588 ms | 455 / 107 / 141 / 156 / 388 / 510 ms | < 1 s / < 150 / < 400 / < 300 / < 1 s / < 1 s |
| 5 000 záznamů, 1 500 časovaných: otevření | 730–924 ms | – | < 1 s |
| Přepnutí vybraného dne: medián / max | 35–39 / 53–64 ms | – | < 50 / < 150 ms |
| Změna týdne včetně panelu dne: medián / max | 85–91 / 139–152 ms | – | < 150 / < 400 ms |
| Den s 200 událostmi (50 současných): vykreslení / `TimelineLayout` | 65–67 ms / 1,9–2,1 ms | – | < 150 / < 5 ms |
| 40 rychlých přepnutí dne | 617–705 ms | – | – |

Rozsahy pocházejí ze dvou běhů. Měří se akce a zpracování zpráv včetně překreslení, bez umělého uspání. Uložení a otevření jsou proti CAL-S1 mírně pomalejší, protože vzniká a vykresluje se pravý panel; stále jsou v limitech.

### 13.10 Vizuální kontrola

Snímky jsou v `artifacts/cal-s2/screens/cal-s2` (nepřenáší se gitem):

- široká plocha v obou motivech s dneškem a čarou času (`wide-today-*`);
- vybraný den různý od dneška s překryvy, „+N“ a fokusem na bloku (`wide-selected-overlaps-*`);
- výchozí okno 1180 × 760 s „+N dalších“ (`default-compact-*`);
- minimální okno 840 × 600 v režimech Týden a Den (`min-week-*`, `min-day-*`);
- syntetický list geometrie při 100/125/150/200 % (`timeline-geometry-synthetic-dpi.png`).

Výsledky:

- **Opravená vada:** při kontrole se našlo překrytí data názvem dne v záhlaví panelu (chybné měření textu). Je opravené a znovu ověřené.
- **Fyzické DPI:** testovací počítač má 96 DPI, takže skutečné okno je ověřené jen při 100 %. Pro 125–200 % je to syntetické vykreslení geometrie (stejné výpočty `TimelineLayout` a `TimelineScale` s kontrolou překryvů a minimální výšky), ne skutečné okno.
- **Vzhled:** střídmý desktopový vzhled, neutrální plochy z `ControlTokens` a akcent jen pro výběr, fokus, dnešek a čáru času.

### 13.11 Známé mezery a rizika

- **Fyzické DPI 125–200 %** a skutečná čtečka obrazovky (Narrátor/NVDA) nejsou ověřené. Přístupné objekty kontrolují testy přes `AccessibilityObject`. Doporučeno v CAL-S4.
- **Úpravy z osy:** událost z osy se upravuje ve stávajícím editoru v levém dni (O9). V úzkém režimu Den se proto plocha přepne na Týden. Časový editor a vytváření z osy jsou CAL-S3.
- **Nabídka „+N“** je `ContextMenuStrip`. Test ověřuje její otevření a obsah. Mimo popředí okna ji Windows hned zavře, a proto test nekontroluje její viditelnost.
- **UI testy** zůstávají citlivé na ztrátu popředí okna.
- **Tooltip osy** se mění podle položky pod myší. Při rychlém přejíždění může Windows první zobrazení zpozdit.
- **Rozhodnutí k review:**
  - limit 3 položek o víkendu (13.4);
  - změna Restore enginu pro CAL-R09 (13.1).

### 13.12 Sestavení

Release win-x64, framework-dependent, publikováno 9. 12. 2026 do `artifacts/current` z commitu `cd800bc` (blok C). Ověřené `ProductVersion`: `RadimHub.Shell.exe` 0.6.0+cd800bc6…, `RadimHub.Kalendar.dll` 0.4.0+cd800bc6…, `RadimHub.Controls.dll` 0.3.0+cd800bc6…. Čísla verzí se nezměnila. Pomocné výstupy `artifacts/cal-s2/build` a `artifacts/cal-s2/release-build` byly po sestavení smazány; protokoly testů a snímky v `artifacts/cal-s2` zůstávají. Na jiném počítači je potřeba nové sestavení. Tento commit mění jen dokumentaci, takže kód sestavení odpovídá.

## 14. Realizace CAL-S3

### 14.1 CAL-R10 – skutečný interval v pruhu druhu

- Příčina: `EventItem` dostal výšku plné části jako `YFor(EndMinute) − YFor(VisualStart)`. U krátké události u konce dne, kterou `TimelineLayout` kvůli minimální výšce posune nahoru, tak plná část zabrala celý blok.
- Oprava: `EventItem` nese skutečné souřadnice `RealTop`/`RealBottom` ze `StartMinute`/`EndMinute`. Geometrii pruhu počítá čistá funkce `EventBar.Compute` (stejná pro kreslení i testy):
  - plná část = skutečný interval oříznutý do bloku;
  - vizuální prodloužení před skutečným začátkem (`Before`) a za koncem (`After`) je jen tečkovaný obrys;
  - skutečný interval kratší než 3 logické px (1 minuta má při 100 % 0,8 px) dostane minimální značku na místě skutečného začátku, uvnitř bloku, s vodorovnou ryskou, aby se nedala zaměnit s delší událostí.
- Výsledek: 23:59–24:00 má plnou značku dole u 24:00 a nad ní tečkované prodloužení; 13:00–13:01 značku nahoře; 23:50–24:00 plnou část posledních 10 minut; 00:00–24:00 plný pruh přes celý blok.
- Vizuální kontrola (snímek `late-events-*` v obou motivech, výřez zvětšený 4×): značka 23:59 dole s tečkovaným prodloužením nad ní, 23:50 s plnou částí dole, 13:00 se značkou nahoře. Při kontrole se našlo a opravilo překrytí titulku „Celý den a bez času“ a textu „· žádné záznamy“ v prázdné oblasti (vada z CAL-S2, chybné měření textu).
- Testy: „UI CAL-R10: solid bar follows the real interval…“ (skutečný prvek při 96 DPI) a „…bar geometry at synthetic 100/125/150/200 %“ (stejný výpočet v pixelech daného měřítka, 8 intervalů u hran dne). Ověřují polohu plné části proti skutečnému intervalu, prodloužení před i za ním a to, že plná část není delší než skutečný interval nebo minimální značka.

### 14.2 Jeden editor, dva hostitelé

- **Autoritativní editor:** jediná instance `NoteEditor` pracuje s úplným `NoteDraft` (text, data, druh, začátek, délka, podrobnosti). Rozšířila se o titulek, pole Datum, Druh, Začátek, Konec a Délka, rychlé délky 15/30/60/90 min, rozbalovací Podrobnosti s počítadlem, tlačítka Uložit/Zrušit a přepínač „+ Čas“ / „Bez času“. Druhý editor neexistuje.
- **Hostitelé:** řádek dne v týdnu (`DayRow`, rychlý zápis bez času) a nová oblast `EditorArea` v `DayPanel` nad celodenními záznamy (časované události). Oblast má vlastní posuv a dostane celou potřebnou výšku, pokud pod ní zůstane aspoň 160 logických px pro celodenní záznamy a osu. V nízkém okně má aspoň 200 px a posouvá se.
- **Přesun bez ztráty:** `PlaceEditor` editor jen přeparentuje. Údaje se nekopírují, takže nemohou vzniknout duplicity ani ztráta. Během přesunu `_movingEditor` potlačí uložení při opuštění. `NoteEditor.Generation` se zvýší při každém přesunu, otevření i ukončení, a odložená obsluha `Leave` z předchozího umístění proto nový ani přesunutý koncept nepotvrdí.
- **Přetížení `CalendarBook.Update(id, text, od, do, druh)`** z CAL-S1 (12.5) zůstává jen pro volající bez času a podrobností (datové testy). UI od CAL-S3 ukládá vždy `NoteDraft`.

### 14.3 Umístění (O9)

| Situace | Kde se edituje |
| --- | --- |
| Rychlý zápis bez času (klik do dne, Enter na dni) | inline v týdnu, Enter uloží a pokračuje dalším zápisem |
| „+ Čas“ (Ctrl+T) v rychlém zápisu | koncept se přesune do panelu dne s časovými poli; „Bez času“ ho vrátí do týdne |
| Úprava poznámky bez času | inline v týdnu; Podrobnosti jde rozbalit i zde |
| „+ Událost“, klik do volné osy, úprava události z týdne, osy, „+N“, hledání nebo přehledu | formulář v panelu dne |
| Úzké okno | automaticky se zobrazí panel, ve kterém je editor (Týden, nebo Den) |

- Přepnutí do úzkého režimu, změna šířky ani přepnutí Týden | Den koncept neuloží ani neztratí. Opravený nález: `ApplyPanels` přesouval fokus do záhlaví dne i tehdy, když ho měl editor, a `Leave` pak platný koncept uložil. Fokus aktivního editoru se teď nepřesouvá.
- Výběr jiného dne v týdnu, když je otevřený formulář události, se provede až po úspěšném uložení. Neplatný koncept výběr zastaví (`PanelEditorBlocks`).

### 14.4 Pole a přepočty

- Výchozí délka 60 min. Výchozí začátek: v dnešním dni nejbližší následující čtvrthodina (nejpozději 23:45), jinak 09:00. Rychlé délky nastaví délku a přepočtou konec.
- Změna začátku zachová délku a přepočte konec. Změna konce přepočte délku. Změna délky přepočte konec. Přepočet běží pod zámkem `_syncing`, takže se pole navzájem necyklí. Rozepsaný údaj (například „1“, „13“) se nepřeformátuje a nepřepíše.
- Neplatný údaj nebo interval zvýrazní pole (`InvalidInput`) a zobrazí zprávu pod poli (role Alert) i v pruhu zpráv. Všechny hodnoty zůstanou a nic se nezapíše.
- Uloží se jen začátek a délka (`TimeSlot`), konec se vždy dopočítá.

### 14.5 Hranice dne

- Platné jsou 00:00–24:00 a 23:59–24:00; „0:00“ v konci znamená 24:00. 00:00–00:00, nulová délka, začátek 24:00 a přechod přes půlnoc se odmítnou zprávou „Konec události musí být po začátku. Události přes půlnoc zatím nejsou podporované.“ Převod do UTC se nedělá.
- Výchozí délka přes půlnoc (například začátek 23:30 a 60 min) se tiše nezkrátí. Konec zůstane prázdný a zpráva vyzve k úpravě konce nebo délky.
- „Bez času“ zachová text, datum, druh i podrobnosti. Časová pole se jen skryjí; když se čas znovu přidá, vrátí se.
- Přidání času k vícedennímu konceptu nic nezahodí. Pole „do“ se zvýrazní se zprávou „Tato událost má čas, a proto může trvat jen jeden den. Smažte datum „do“… nebo čas zrušte tlačítkem Bez času.“ a rozhodnutí zůstane na uživateli.

### 14.6 Podrobnosti

- Víceřádkové pole s nejvýše 2 000 znaky Unicode (`CalendarNote.MaxDetailLength`). Konce řádků zůstávají. Prázdné pole znamená „bez podrobností“. Delší text se nezkrátí: počítadlo zčervená a uložení se odmítne se zprávou.
- Pole jde sbalit tlačítkem „Podrobnosti“ nebo Ctrl+D. Při úpravě záznamu s podrobnostmi je rozbalené. Enter v něm vloží nový řádek, uloží Ctrl+Enter nebo tlačítko Uložit.
- Podrobnosti se zobrazují v tooltipech řádku týdne i bloku osy (náhled do 400 znaků) a prohledávají se. Do kopie týdne, kompaktního týdne ani na domovskou obrazovku se nedostanou.

### 14.7 Vytvoření z osy

- Tlačítko „+ Událost“ v záhlaví dne (Enter na záhlaví dělá totéž) otevře formulář s výchozím začátkem.
- Klik do volného místa osy otevře formulář se začátkem přichyceným dolů na 15 min (`TimelineScale.StartAt`). Klik u samého konce osy dá 23:45, nikdy 24:00. Kurzor nad volným místem je kříž.
- Klik na blok upraví událost a klik na „+N“ otevře seznam. Volné místo se pozná podle toho, že pod bodem není žádná položka. Zrušení ani otevření formuláře nic nezapíše. Překryvy jsou povolené.
- Odchylka od návrhu 6.4: místo dvojkliku stačí jeden klik podle zadání CAL-S3 §9.

### 14.8 Cesty úprav a změna data

- Týden, osa, „+N“, hledání i přehled 14 dní otevírají stejnou instanci editoru nad stejným ID. Po uložení se oba panely překreslí ze stejného dokumentu a fokus se vrátí na záznam: u události v panelu dne, jinak v týdnu.
- **Pravidlo změny data:** když záznam po uložení stále pokrývá den, ve kterém se upravoval, výběr zůstane. Jinak se vybere jeho první den v zobrazeném týdnu. Když záznam s týdnem vůbec nesouvisí, zobrazí se týden jeho prvního dne a vybere se ten den. ID, pořadí zápisu, čas i podrobnosti zůstanou.
- Smazání a vrácení (Ctrl+Z, 10 s) zachovají čas i podrobnosti. RH-059 a RH-060 se neimplementovaly.

### 14.9 Ochrana konceptu

Ověřeno pro neplatný koncept (nic se nezapíše a všechna pole zůstanou) i pro platný (uloží se jednou):

- změna vybraného dne, změna týdne, výběr v malém měsíci;
- otevření výsledku hledání a položky přehledu;
- přepnutí Týden | Den a změna šířky okna;
- přesun editoru mezi hostiteli;
- Domů, zavření záložky, ukončení Shellu (`ShutdownAsync`), zmrazení kvůli obnově;
- půlnoc (`CheckClock`);
- selhání zápisu (soubor jen pro čtení) a externí změna.

Nouzová kopie při ukončení s neúspěšným uložením obsahuje všechny údaje (`NoteEditor.Summary`): text, datum, druh, čas a podrobnosti. Dialog se ptá „Zkopírovat všechny její údaje do schránky?“. Zastaralé `Leave` (posté před přesunem nebo novým otevřením) koncept nepotvrdí.

### 14.10 Hledání, přehled, kopie týdne a domovská obrazovka (O10)

- **Hledání:** prohledává text i podrobnosti. Výsledky jsou chronologicky (`CalendarQueries.Order`) a ukazují čas („čt 3. 12. 10:00–11:30“). Výsledek s událostí otevře formulář v panelu.
- **Přehled 14 dní:** ukazuje čas („dnes 08:30–08:45“). Událost otevře formulář.
- **Kopie týdne:** časovaná položka „Jiné – 09:00–10:30 Text“, poznámka bez času beze změny formátu. Slova dat a rozpoznání druhu fungují dál. Vícedenní poznámky se neduplikují.
- **Domovská obrazovka:** `CalendarEntry` nese `TimeSlot`. `HomeDashboard.When` ukáže u dnešní události jen čas („09:00“) a u ostatních den a čas („Zítra 10:00“, „st 9. 12. 08:30“). Neaktuální data mají absolutní den a čas. Pořadí je pořadí `CalendarQueries.Upcoming`. Čtení zůstává asynchronní, limit 5 položek se nemění, nevznikla nová služba ani časovač. Ověřeno ve všech třech režimech s přehledem (Dashboard Workspace, Application Dock, Editorial Workspace) a v obou motivech. Classic Grid přehled nezobrazuje. Změna verze Shellu se navrhne v CAL-S4.

### 14.11 Klávesnice a přístupnost

- Klávesy v editoru:
  - **Ctrl+Enter** uloží;
  - **Enter** uloží mimo Podrobnosti, otevřenou nabídku Druhu a zaměřené tlačítko;
  - **Esc** zruší;
  - **Ctrl+T** přidá nebo zruší čas;
  - **Ctrl+D** rozbalí nebo sbalí Podrobnosti.

  Ve Shellu tyto zkratky nekolidují; Shell používá Ctrl+Tab a F-klávesy.
- Pořadí tabulátoru se nastavuje podle režimu (`ApplyTabOrder`) a odpovídá vizuálnímu pořadí. Při vizuální kontrole se zjistilo, že pevné pořadí vedlo u formuláře z Názvu na Druh přes Datum a na „Bez času“ před Uložit; opraveno a pokryto testem.
  - Formulář: Název → Datum → Druh → (do) → Začátek → Konec → Délka → rychlé délky → Podrobnosti → (text podrobností) → Uložit → Zrušit → Bez času.
  - Rychlý zápis: Text → Druh → (od) → do → + Čas → Podrobnosti → (text podrobností → Uložit → Zrušit).
  - Panel dne: záhlaví → formulář → celodenní záznamy → osa. F6 přepíná oblasti jako v CAL-S2.
- Pole mají přístupné názvy. Formulář se jmenuje „Nová událost“ nebo „Úprava události“, zpráva o problému má roli Alert a tlačítko času popisuje i zkratku. Celý postup jde ovládat jen klávesnicí (testy používají jen klávesy a zprávy okna).

### 14.12 Testy CAL-S3

Nové testy:

- `UiTests.Editor.cs`, 16 testů:
  - pořadí tabulátoru;
  - rychlý zápis (schéma 1) a první událost (převod 1 → 2 s kopií);
  - přepočty polí;
  - hranice dne;
  - osa;
  - cesty úprav;
  - změna data;
  - přesun editoru a zastaralé `Leave`;
  - úzké okno;
  - ochrana konceptu ve všech scénářích 14.9;
  - nouzová kopie;
  - podrobnosti;
  - vrácení smazání;
  - hledání, přehled a kopie;
  - restart, záloha a obnova;
  - výkon.
- CAL-R10: 2 testy.
- `RadimHub.Tests`: 1 logický a 2 UI testy domovské obrazovky (`RadimNexusCalendarTimeTests.cs`).
- Rozšířený test zavření s nabídkou kopie: očekává úplný souhrn.

Výsledky, nově naměřené 9. 12. 2026 na pracovní kopii CAL-S3:

| Sada | Výsledek | Poznámka |
| --- | --- | --- |
| Data (`RadimHub.Kalendar.Tests.exe`) | 77/77 | beze změny počtu; mění se UI, datové invarianty a dotazy už pokrývá CAL-S1/S2 |
| Obnova (`--restore`) | 29/29 | |
| UI (`--ui --clipboard --screenshots`) | 79/80, opakované 1/1 | selhání „No focused control“ v nezměněném testu „5 000 notes keep week change…“ (popředí okna), samostatně prošel |
| Cílené UI `CAL-S1\|CAL-S3` | 18/18 | po úpravě snímkového testu CAL-S1 |
| `RadimHub.Tests --radimnexus` | 50/50 | celá sada domovské obrazovky, včetně 3 nových testů a snímků |
| `RadimHub.Tests --settings-composition` (Calendar, RN-02.1, SPB-07E.4) | 6/6 | ukončení Shellu s rozepsaným zápisem a obnova přes Shell |

- Rozsah: změnilo se UI Calendaru (editor, panel dne, pracovní plocha), proto běžela celá `--ui`. Datová vrstva i formát se nezměnily, data a `--restore` běžely jako regrese ukládání a obnovy. Ve Shellu se změnil jen `HomeDashboard`, proto běžela celá sada `--radimnexus` a cílené testy ukončení. Ostatní moduly a sdílené knihovny (Controls, Storage, Backup, Restore) se nezměnily, jejich testy se nespouštěly.
- Nestabilita: běhy probíhaly, zatímco uživatel pracoval v prohlížeči. Testy, které potřebují fokus okna, proto občas selhaly s „No focused control“. Zasaženy byly různé testy a vždy první test v procesu, který fokus potřeboval. Při opakování všechny prošly (riziko R12).
- Při dlouhých bězích se našla vada snímkového testu CAL-S1: když se Esc nedoručil, neuložitelný koncept zablokoval `Host.Dispose`, protože ten čeká na ukončení blokujícím voláním na vlákně UI. Test teď zavírá editor přímo.

### 14.13 Výkon (5 000 záznamů, z toho 1 500 časovaných)

Kapitola 8.1 limit editoru nestanovuje. Vlastní limity CAL-S3:

- otevření a úprava: medián < 200 ms;
- „Přidat čas“: medián < 250 ms;
- maximum všech tří: < 400 ms.

Limity 8.1 se nemění.

Původní přesun konceptu „Přidat čas“ (medián 222 ms) se zkrátil pozastavením rozvržení týdne a editoru po dobu přepnutí, takže proběhne jediné rozvržení. Teď trvá 120–180 ms.

| Měření | CAL-S3 (rozsah běhů 9. 12. 2026) | CAL-S2 ve stejných bězích |
| --- | --- | --- |
| Nová událost (otevření formuláře) | medián 114–153 ms, max 163–218 ms | — |
| Úprava události | medián 83–125 ms, max 99–197 ms | — |
| „Přidat čas“ | medián 129–180 ms, max 153–317 ms | — |
| Uložení | 295–422 ms (limit 1 s) | — |
| Hledání | 370–605 ms (limit 1 s) | — |
| Přepnutí dne | — | medián 36–42 ms, max 61–83 ms (limit 50/150) |
| Změna týdne | — | medián 86–104 ms, max 143–171 ms (limit 150/400) |
| Otevření 5 000 | — | 672–907 ms (limit 1 s) |

Rozptyl odpovídá zátěži počítače během měření, protože uživatel souběžně pracoval v prohlížeči. Hodnoty CAL-S2 se drží v rozsahu kapitoly 13.9.

### 14.14 Vizuální kontrola

Kontrolované snímky jsou v `artifacts/cal-s3/screens/cal-s3`, vždy v obou motivech. Vznikly ve skutečném okně při 96 DPI (fyzické měřítko 100 %); vyšší DPI ověřuje syntetický test geometrie CAL-R10.

| Snímek | Obsah |
| --- | --- |
| `quick-note-*` | rychlý zápis inline v týdnu |
| `new-event-*` | nová událost z „+ Událost“ |
| `axis-editor-*` | formulář z kliknutí do osy (14:15) |
| `details-expanded-*` | úprava s rozbalenými podrobnostmi |
| `invalid-interval-*` | neplatný interval se zvýrazněným koncem |
| `late-events-*` | události před půlnocí po CAL-R10 |
| `wide-editor-*` | široké okno 1 900 × 1 000 |
| `min-quick-note-*` a `min-event-editor-*` | minimální okno 840 × 600, Týden a automaticky zobrazený Den |
| `overflow-menu-*` | nabídka „+N“ s časy (vykreslená `PrintWindow`, složená do snímku formuláře) |
| `home-timed-{dashboard,dock,editorial}-*` | domovská obrazovka ve skutečném okně 1 920 × 1 080 |

Nálezy kontroly a opravy:

- **Uříznutá tlačítka Uložit a Zrušit** u rozbalených podrobností v okně 1 400 × 860. Původní limit 60 % výšky je schovával pod posuvník. Opraveno pravidlem v 14.2.
- **Pořadí tabulátoru** (14.11).
- **Oříznutá nabídka „+N“ na okraji snímku.** Šlo jen o vadu snímkové pomůcky: plátno teď pokryje okno i nabídku.

Ostatní stavy jsou bez nálezu:

- texty se nepřekrývají a pole jsou zarovnaná do sloupců;
- nápověda a chybová zpráva jsou čitelné a chybová zpráva má barvu chyby motivu;
- fokusový rámeček je vidět v obou motivech;
- domovská obrazovka zarovnává čas jako „Dnes“ a „Zítra“ a podrobnosti nezobrazuje.

V minimálním okně má formulář vlastní posuvník, protože pod ním musí zůstat celodenní záznamy a osa.

### 14.15 Známé mezery a rizika

- **Fyzické DPI 125–200 %** a skutečná čtečka obrazovky zůstávají neověřené, stejně jako v CAL-S2. Doporučeno v CAL-S4.
- **Minimální okno:** formulář události má asi 200–220 px a posouvá se. Tlačítka Uložit a Zrušit jsou pod posuvem, Ctrl+Enter a Esc fungují vždy.
- **Výkon** editoru se měřil na zatíženém počítači (14.13). Vlastní limity editoru jsou nové a 8.1 je nestanovuje; posoudí je review.
- **UI testy** jsou citlivé na ztrátu popředí okna (R12). `Host.Dispose` v testech neumí obsloužit nabídku kopie; testy proto koncept na konci zavírají.
- **Slovo „poznámky“** v titulku domovské karty („Dnes 3 poznámky“) počítá i události. Text Shellu se v CAL-S3 neměnil (beze změny verze Shellu); případná úprava patří do CAL-S4.
- **Zpráva přetížení `CalendarBook.Update` z CAL-S1** stále odkazuje na budoucí editor událostí. UI ji už nepoužívá, takže ji uživatel neuvidí.

### 14.16 Sestavení

- **Publikace:** Release win-x64, framework-dependent, publikováno 9. 12. 2026 do `artifacts/current` z commitu `8d8a657` (blok B).
- **Ověřené `ProductVersion`:**
  - `RadimHub.Shell.exe` 0.6.0+8d8a6579…;
  - `RadimHub.Kalendar.dll` 0.4.0+8d8a6579…;
  - `RadimHub.Controls.dll` 0.3.0+8d8a6579….

  Čísla verzí se nezměnila.
- **Úklid:** smazané pomocné výstupy `artifacts/cal-s3/build` a `release-build` a vedlejší snímky starších sad. Protokoly testů zůstávají v `artifacts/cal-s3/logs`, snímky CAL-S3 v `artifacts/cal-s3/screens/cal-s3`.
- **Jiný počítač:** je potřeba nové sestavení.
- **Shoda kódu:** tento commit mění jen dokumentaci, takže kód sestavení odpovídá.

## 15. Realizace CAL-S4

### 15.0 Převzetí CAL-S4 (10. 12. 2026)

Schválená předávka navazuje na zadání v kap. 1 a na kritéria 8.1. Doplňuje audit místní práce a důkazů před jakýmkoli opakováním, dokončení přerušené regrese, závěrečnou kvalifikaci, Release win-x64 framework-dependent a předání k nezávislému review. Commit a push jsou schválené pro ověřené bloky této větve. Vydání, změny verzí a merge vyžadují zvláštní schválení.

Lokální HEAD, sledovaná větev a skutečná vzdálená větev byly shodně na `6c1d3cd41a950b7e40623b59c9821a2cbad5629f`. Reflog končil blokem A. Index byl prázdný, bez nedokončené Git operace a běžícího buildu či testu. Oba stashe patří starší větvi XML Feed Exploreru. Pracovní strom obsahoval osm změněných souborů a nový `UiTests.Dpi.cs`. Změny tvoří CAL-S4: řádek editoru se přizpůsobí výšce rozbalovacího pole, komentář obnovy je u správné metody, přibyly DPI kontroly a očekávání Shell testu odpovídá kopii celého konceptu. Čtyři dokumenty obsahovaly rozpracované předání, návod, návrh verzí a roadmapu. Stav při převzetí:

| Požadavek | Stav | Zdroj a důkaz | Zbývá |
| --- | --- | --- | --- |
| CAL-R12 a titulek Domů | DONE | `6c1d3cd`, 15.1–15.2, `cal-s4/logs`, Home snímky | Zkontrolovat rozsah obnovy fokusu a převzít výsledky. |
| Rozložení editoru, 96 DPI, oba motivy, tři okna | DONE-LOCAL | `NoteEditor.cs`, `UiTests.Dpi.cs`, `dpi-96.txt` 7/7 a 30 snímků | Ověřit shodu se zdroji a prohlédnout snímky před commitem. |
| Fyzické DPI 125–200 % a skutečná čtečka | BLOCKED | 15.3, aktuální relace 96 DPI. CAL-R10 má syntetické ověření. | Doložit omezení prostředí a zaznamenat mezery pro review. |
| Starší sestavení, schéma 2, zápis, záloha a obnova | VERIFIED | 15.4, `cal-s4/logs/compat.txt` 3/3, zachované zdroje, binárky a syntetická data | Ověřit kontrolu nezměněných bajtů a původ staršího sestavení. |
| Funkční rozsah Calendaru včetně R10, konceptu, restartu a obnovy | VERIFIED | `regression/kalendar-*.txt`, exit 0, data 77/77, obnova 29/29, UI se schránkou 73/73 | Ověřit vazbu na zdroj a vysvětlit výběry testů a snímků. |
| Výkon 5 000/1 500, hustý den, editor a handles | VERIFIED | `regression/kalendar-ui.txt`, 13.9 a 14.13 | Přepsat konečné hodnoty a porovnat s limity. |
| Vizuální scénáře Calendar a Domů | PARTIAL | `cal-s2/screens`, `cal-s3/screens`, `cal-s4/dpi`, `cal-s4/screens` | Převzít platné snímky a doplnit chybějící ověření. |
| Úplná regrese | INTERRUPTED | `regression/summary.txt` končí po Prism Conversion, Prism IC-E bez závěru. XML Feeds a některé Shell běhy skončily chybou volání. | Doplnit nedokončené běhy a opakovat neplatné příkazy. |
| Shell – ochrana konceptu při zavření | REVERIFY | Starší Release test čekal samotný název, pracovní změna čeká i datum a druh. | Sestavit a ověřit upravený test. |
| Audit implementace a CAL-R01–R12 | PARTIAL | 15.5 a rozhodnutí O1–O12, D1–D2 | Dokončit ověření rizik a zaznamenat závěr. |
| Dokumentace, verze a Release | PARTIAL | Pracovní dokumentace. `artifacts/current` je CAL-S3 z `8d8a657`. | Uzavřít výsledek, ověřit novou identitu a publikovat místní kvalifikované sestavení. |

### 15.1 Nestabilita UI testů závislých na fokusu (R12)

- **Rozbor:**
  - Sonda ve třech po sobě vytvořených testovacích oknech potvrdila, že nové okno popředí dostane i při aktivním prohlížeči. Hypotéza o zámku popředí při startu procesu neplatí.
  - Selhání nastane, když uživatel během běhu klikne do jiné aplikace. Okno testu se deaktivuje a Windows vláknu odebere fokus (`GetFocus` = 0). WinForms si přitom aktivní prvek pamatuje (`ActiveControl`), a pomůcka `Key` pak skončí „No focused control“. Totéž platí pro kontroly `Focused`.
  - Simulace `SetFocus(NULL)` stav přesně zopakuje. Selhání tedy nesouvisí s kódem Calendaru: zasahovalo náhodné testy podle okamžiku, kdy uživatel přepnul aplikaci.
- **Oprava (jen testovací pomůcky):** `RestoreThreadFocus` v `Pump`, `Key` a `Focused` vrátí při `GetFocus` = 0 fokus vlákna na prvek zapamatovaný aktivním formulářem, jako když se uživatel do okna vrátí.
  - `ActiveControl` se nemění, takže nevzniká Leave ani Enter a nic se neuloží.
  - Skutečnou chybu fokusu v aplikaci, kdy je fokus na jiném prvku nebo na formuláři, to nezakryje.
  - Každé obnovení se zapíše do protokolu (`[R12] thread focus restored…`), takže zásahy jsou vidět.
- **Test:** „UI CAL-S4 R12: lost window activation restores the remembered focus without Leave or a commit“. Po ztrátě aktivace zůstane rychlý zápis i formulář události beze změny souboru, Esc zápis zruší a Ctrl+Enter uloží událost jednou.
- **Výsledek:** `--ui --clipboard` 73/73 při souběžné práci uživatele. Protokol zaznamenal jedno skutečné obnovení vedle dvou vyvolaných testem, které by dřív vedlo k selhání.
- **Zbývající omezení:** Windows zavře nabídku `ContextMenuStrip` („+N“) při deaktivaci okna. Test „+N“ proto dál ověřuje otevření a obsah, ne trvání nabídky.

### 15.2 Titulek domovské karty: poznámky a události

- `CalendarOverview.TodayEvents` počítá dnešní časované události ze všech načtených záznamů, stejně jako `TodayCount` (RN-04 P3-01).
- Titulek je „Dnes 3 poznámky“, „Dnes 2 události“, nebo „Dnes 1 poznámka a 2 události“. Pro jednotky se používá česká plurálová tvorba a nulová část se vynechá.
- Ve spojeném titulku drží pevné mezery číslo u slova a spojku „a“ u následující části. Úzký sloupec Application Docku zalomí „Dnes 1 poznámka / a 2 události“, ne „a 2 / události“; zjištěno vizuální kontrolou.
- Neaktuální data dnešek dál nepočítají. Ostatní texty karty se nemění; schválený rozsah je jen titulek.
- **Testy:**
  - logický test všech kombinací;
  - titulek ve všech třech režimech s přehledem;
  - snímky v obou motivech;
  - stávající RN-04 beze změny očekávání (`--radimnexus --only CAL-S|RN-04` 10/10).

### 15.3 Škálování DPI 100–200 %

- **Omezení prostředí:** Shell i testy jsou `SystemAware` (výchozí `ApplicationConfiguration`). Měřítko procesu tak určuje systémové DPI při přihlášení a uvnitř běžícího procesu ho nejde změnit. Skutečné 125–200 % proto vyžaduje změnu škálování Windows a nové přihlášení. Na tomto počítači je 100 % (2560 × 1392 px pracovní plochy).
- **Nový kvalifikační běh** `RadimHub.Kalendar.Tests.exe --dpi <složka>` (`UiTests.Dpi.cs`) na škálování nezávisí:
  - okna zadává v logických jednotkách: 840 × 600 (úzký režim), 1 280 × 800 a 1 920 × 1 080, v obou motivech;
  - ověří, že okno skutečně běží se systémovým DPI (`DeviceDpi`);
  - ve stavech týden, rychlý zápis, formulář události s podrobnostmi, neplatný interval a překryvy na ose zkontroluje editor, panel dne, záhlaví dne a záhlaví týdne: prvky uvnitř rodiče, bez vzájemného překryvu, texty tlačítek a popisků bez ořezu (stejné měření jako vykreslení);
  - uloží snímky `{stav}-{okno}-{dpi}-{motiv}.png` a protokol `dpi-{dpi}.txt`. Velikost, která se při daném DPI nevejde na obrazovku, se přeskočí a zapíše.
- **Nalezená a opravená chyba:** rozbalovací pole Druh (výška podle písma, 38 px) bylo o 2 px vyšší než textová pole řádku (36 px), takže zasahovalo 1 px do popisku. `NoteEditor.Flow` teď dává řádku výšku nejvyššího pole a ostatní pole v něm svisle vystředí. Při vyšším DPI by se rozdíl zvětšoval.
- **Výsledek při 100 % (96 DPI):** 7/7, všech šest kombinací okno × motiv bez problému; snímky zkontrolované vizuálně (`artifacts/cal-s4/dpi/`).
- **125, 150 a 200 %: neověřeno, čeká na uživatele.** Postup: nastavit škálování Windows, odhlásit se a přihlásit, spustit `--dpi` a předat složku se snímky k vizuální kontrole. Při 2560 px široké obrazovce se 1 920 × 1 080 nevejde od 150 % a 1 280 × 800 při 200 %; běh je přeskočí a zapíše. Výpočty osy (výška hodiny, minimální blok, pixelově přesný interval) ověřuje nezávisle na skutečném DPI test „UI CAL-R10: bar geometry at synthetic 100/125/150/200 %“ (14.1), který prošel i v této regresi.

### 15.4 Kompatibilita se starším sestavením

- **Postup:** zdroj Calendaru 0.4.0 z `a9342ab` (`git archive` v ignorovaném `artifacts/cal-s4/compat/old`) se sestavil i s jeho testy. Pomocný program nad aktuální datovou vrstvou zapsal soubor schématu 2 s časovanou událostí a podrobnostmi. Starší testovací projekt dostal přepínač `--compat <soubor>` v archivované kopii a všechno běželo v izolovaných dočasných složkách se smyšlenými daty.
- **Výsledky (3/3):**
  - datová vrstva 0.4.0 soubor odmítne: `CanSave = false`, chyba „Soubor kalendáře používá neznámé schéma 2…“, pokus o uložení odmítnutý, soubor nezapsaný;
  - modul 0.4.0 se otevře s chybovou hláškou, rozepsaný text zůstane v editoru a nic se nezapíše;
  - obnova vlastní staré zálohy přes soubor schématu 2 (Replace i Merge) skončí „Místní kalendář nelze bezpečně přečíst. Obnova ho nepřepíše.“; záloha starším sestavením selže („Komponentu Kalendar se nepodařilo exportovat.“) bez změny dat.
  - Testy po operacích kontrolují původní bajty souboru schématu 2 metodou `Assert.SameBytes`.
- **Zjištění bez možnosti opravy:** hláška staršího sestavení radí „Opravte nebo obnovte soubor“, i když soubor poškozený není. Starší verzi nelze změnit; návod v [KALENDAR.md](KALENDAR.md) proto doporučuje aktualizovat všechny počítače. Riziko R1 se potvrdilo v očekávané podobě: bez ztráty dat, ale matoucí.

### 15.5 Závěrečný audit implementace

Prošel se kód měněný v CAL-S1 až CAL-S4 se zaměřením na ochranu konceptu a souběh: `KalendarWorkspace` (`TryCommit`, `ReadDraft`, `ReadTime`, `AfterSave`, `PlaceEditor`, `ToggleTime`, odložený commit při `Leave` s generací konceptu, zmrazení kvůli obnově, `PrepareClose`, mazání a undo), `NoteEditor` (generace, `Moved`, `End`, rozložení), zápis přes `CalendarBook` (zmrazení blokuje i cesty bez kontroly v UI), a výpočet domovské karty v `HomeDashboard`.

- Opraveno: chyba rozložení `Flow` (15.3) a dokumentační komentář `TryFreezeForRestore`, který stál nad `PrepareClose` (jen komentář).
- Navigace opouštějící koncept, smazání, undo a zavření ověřují `TryCommit` a při neúspěchu zachovají koncept. „Přidat čas“ a „Bez času“ přesouvají tentýž koncept bez zápisu a mění jeho generaci, takže odložená událost `Leave` nepotvrdí přesunutý nebo mezitím nahrazený koncept. `TodayCount` a `TodayEvents` se počítají ze stejné množiny záznamů.

### 15.6 Ověření převzatého bloku B

- **Calendar.** Původní Release PDB odpovídají obsahu zdrojů Calendaru včetně změny výšky editoru. Jediný rozdíl v produktovém Calendaru je přesunutý dokumentační komentář v `KalendarWorkspace.cs`. Původní kontrolní součet tohoto souboru je shodný s `6c1d3cd`. Sady data 77/77, obnova 29/29 a UI 73/73 se proto přebírají. Běh UI zahrnul obě zkoušky skutečné schránky Windows.
- **Vizuální kontrola.** Převzato 30 snímků při 96 DPI a běh s 7/7 kontrolami. Na snímcích z obou motivů je vidět oddělení popisků a polí, hranice editoru, fokus, chyby i překryvy. V kompaktním okně se formulář posouvá podle schváleného zadání. Snímky CAL-S2 a CAL-S3 pokrývají také samostatné panely, nabídku „+N“ a interval u 24:00. Jejich vykreslení se změnou editoru nemění.
- **Kompatibilita.** Archiv obsahuje 448 odpovídajících souborů produktu a jeho konfigurace z `a9342ab` po sjednocení konců řádků. Portable PDB staršího Calendaru odpovídá 23/23 souborům z archivu a PDB testů 18/18. Metadata binárky nesou hash vnějšího pracovního repozitáře, protože archiv leží pod jeho kořenem. Původ staršího kódu tedy dokládá shoda obsahu a PDB. Syntetický vstup je `compat/schema2/calendar.json` (SHA-256 `6D9EA4758C05284190CE02D15E6E47DB2CF3D027590724606B92CAC76C50A287`).
- **Shell.** Původní `--ui` a `--shell-ui` běžely před změnou očekávání v `ShellUiTests.cs`. Nové Release sestavení řešení má 0 chyb a 0 upozornění. Na něm prošlo `--shell-ui` 13/13 a `--ui --only Kalendar` 2/2 včetně nabídky kopie konceptu s datem a druhem. Test dále čeká na odpověď, kontroluje, že Shell předčasně nezavřel, a ověřuje právě jednu nabídku.
- **Důkazy a navázání.** Původní protokoly zůstávají v `artifacts/cal-s4/logs` a `regression`. Nové ověření je v `artifacts/cal-s4/takeover`. Další blok doplní běhy regrese, vizuální a výkonnostní mezery, závěrečný závěr a sestavení. Na jiném počítači je potřeba vlastní sestavení.

### 15.7 Návrh verzí

| Komponenta | Větev | Návrh pro vydání | Důvod |
| --- | --- | --- | --- |
| Calendar | 0.4.0 | 0.5.0 (MINOR) | Časované události, podrobnosti a pracovní plocha Týden/Den. Nové schéma 2 chrání starší čtečka odmítnutím zápisu. Nová verze dál čte schéma i payload 1. |
| Controls | 0.3.0 | 0.4.0 (MINOR) | Nový veřejný `RatioSplitContainer`, který rozšiřuje API knihovny. |
| Shell | 0.6.0 | 0.6.1 (PATCH) | Úprava existující karty a zapojení cíle preferencí do existujícího obnovovacího rozhraní. |

Ostatní komponenty využívají dosavadní implementaci. V tomto bloku vydání neprobíhá, proto `<Version>` a changelogy zůstávají ve stávajícím stavu.

### 15.8 Funkční a výkonnostní kvalifikace

Převzaté UI `--ui --clipboard` běželo v Release bez snímkového režimu. Při CAL-S3 přidal přepínač `--screenshots` osm testů a test CAL-R12 ještě nebyl součástí sady. To odpovídá 80 testům CAL-S3 a 73 testům CAL-S4. Po odebrání `--clipboard` má shodná sada CAL-S4 o dva testy méně. `--only` omezuje výběr podle názvu. Příkaz `--dpi` registruje samostatnou sadu.

| Oblast | Důkaz z převzatých testů |
| --- | --- |
| Týden/Den, změna dne, týdne a měsíce | `SelectionPaths`, `MiniMonthNavigation`, `MultiDay`, `NarrowMode` a navigace přes F6. |
| Dělič a stav po restartu | UI Kalendáře ověřuje uživatelský zápis, adaptaci a obnovení poměru. Samostatná sada `--ratio-split` prošla 9/9. |
| Poznámky, události a osa | Přetížení 200 událostí, překryvy a „+N“, intervaly 1/5/14 min, hranice, změna času a CAL-R10. |
| Editor a ochrana konceptu | Rychlé délky 15/30/60/90, přepočty, podrobnosti, datum, přesun mezi hostiteli, chybné hodnoty a uložení, smazání/undo. |
| Hledání, přehled, Domů a schránka | UI Calendaru s reálnou schránkou, navíc `--radimnexus` 51/51. Classic Grid ukazuje běžnou kartu, zbývající tři layouty ukazují také nový souhrn. |
| Data, restart, uložení a obnova | Data 77/77, obnova 29/29, scénář restartu a zachování časů a podrobností v UI. Storage pokrývají datové a obnovovací testy. |

| Měření | Převzatý Release CAL-S4 | Limit |
| --- | --- | --- |
| Otevření 5 000/1 500 | 721 ms | < 1 000 ms |
| Změna týdne | medián 80 ms, max. 134 ms | < 150 / 400 ms |
| Přepnutí dne | medián 38,4 ms, max. 59,5 ms | < 50 / 150 ms |
| Vykreslení dne s 200 událostmi a 50 současnými, výpočet osy | 60 ms a 1,17 ms | < 150 ms a < 5 ms |
| Hledání a uložení | 374 ms a 327 ms | každé < 1 000 ms |
| Nový editor, úprava, přesun „Přidat čas“ | medián/max. 133,9/197,1 ms, 106,2/130,3 ms, 145,3/180,4 ms | medián < 200/200/250 ms, maxima < 400 ms |
| Změna měsíce na 5 000 poznámkách bez času | 156 ms | < 300 ms |
| Otevření/zavření a skrytí/zobrazení | součet GDI + USER 82 → 78 | rozdíl < 60 podle existujícího testu |

Zdroj je `artifacts/cal-s4/regression/kalendar-ui.txt`. Nové cílené ověření v Release prošlo 2/2. Na smíšené sadě 5 000/1 500 změna měsíce trvala 136 ms (limit 300 ms). Po pěti otevřeních a zavřeních a 50 cyklech skrytí a zobrazení zůstalo GDI 56 → 56 a USER 12 → 12. Limit počtu handle zůstal stejný. Protokol je `artifacts/cal-s4/takeover/logs/calendar-month-handles.txt`.

### 15.9 Nálezy a rozsah integrace

| Nález | Závěr |
| --- | --- |
| CAL-R01–R06 | Ověřeno v CAL-S1 a následné regresi. Schéma přechází trvale, kopie chrání právě převáděný obsah, payload umí upgrade z 1, validace odmítá i extrémní délky a editor chrání čas a detail. Referenční data, obnova a UI CAL-S1 byly změřeny před změnou produktu. |
| CAL-R07 | Strukturovaná upozornění zůstávají jako požadavek Backup V2. Zachován stav `unreadable` a vysvětlení v náhledu. |
| CAL-R08 | Opravený round-trip délky 1–1 440 minut. |
| CAL-R09 | Přijaté bezpečné odmítnutí při fyzicky nedostupném cíli preferencí. Volitelné cíle obnovy zůstávají k posouzení v Backup V2. |
| CAL-R10 | Plný pruh sleduje skutečný interval. Prošly kontrola skutečného prvku při 96 DPI a syntetická geometrie 100–200 %. |
| R11 (riziko z kap. 7) | Striktní parser kryjí varianty poškozeného schématu 2 a bajtová shoda schématu 1 v datové sadě. |
| CAL-R12 | Testovací pomůcka zasahuje jen při `GetFocus() == 0` a existujícím zapamatovaném ovladatelném prvku. Fokus na jiném prvku ani chybějící `ActiveControl` sama neopraví. Přímý test kontroluje zachování konceptu před zásahem i následné Esc/Ctrl+Enter. Pomůcka nerozliší jinou příčinu nulového nativního fokusu při zachovaném `ActiveControl`. V procházených cestách Calendaru nebylo nalezeno volání, které by takový stav samo úmyslně vyvolalo. |

Rozhodnutí D1 pro počet položek týdne a D2 pro bezpečnou obnovu zůstávají ověřené. Při samostatné integraci se překrývá úvod a portfolio, kde aktuální `main` už eviduje Harvester jako RH-078. Je třeba převzít aktuální přidělení RH-ID a položku Harvesteru z cílové větve a současně zachovat stav RH-077 z této větve. Ověřeno čtením `docs/ROADMAP.md` z `c4ed6ab` a `c18ec1a`.

### 15.10 Vizuální důkazy a přístupnost

- Při 96 DPI jsou doložené oba motivy, 840 × 600, 1 280 × 800 a 1 920 × 1 080. Pokrytý je Týden/Den, rychlý zápis, formulář, podrobnosti, neplatný interval, hustší osa i rozbalená nabídka „+N“. Převzaté snímky v `artifacts/cal-s2/screens/cal-s2`, `artifacts/cal-s3/screens/cal-s3` a `artifacts/cal-s4/dpi` odpovídají dotčeným částem aktuální implementace. Titulek a čas na Domů mají snímky ve všech třech přehledech a běžná karta je vidět i v Classic Gridu (`artifacts/cal-s4/screens`).
- Nově ověřený snímkový scénář prošel 1/1 při šířce okna 2 560 px. Na obou snímcích je začátek osy, událost 00:00–00:01, minutová značka a fokusovaný blok. Snímky jsou v `artifacts/cal-s4/takeover/screens/calendar`.
- Kontrast byl zkontrolován z barev používaných přímo v `TimelineCanvas`: nejméně 4,64 : 1 pro text bloku, 4,00 : 1 pro pruh druhu a 4,58 : 1 pro čáru času. Výpočet pokrývá výchozí stav, fokus a najetí myší v obou motivech. Číselný výpočet a vstupy jsou v `artifacts/cal-s4/takeover/contrast.txt` a `contrast.py`.
- Fokus je na snímcích zřetelný v editoru, záhlaví dne i na čipu „+N“. Klávesnicové testy prošly pro F6, Shift+F6, navigaci osou, Enter, Delete i přístupné názvy a stav fokusované položky. Ve skutečné relaci je jeden monitor 2 560 × 1 440 při 96 DPI. CAL-R10 pokrývá syntetickou geometrii při 100/125/150/200 %. Skutečné škálování 125/150/200 %, případný přesun mezi monitory a hlasový výstup čtečky vyžadují odpovídající interaktivní testovací relaci.

### 15.11 Regrese RadimHubu

Rozsah pokrývá funkční a UI sady řešení, komponenty v publikačním balíku a regresi před vydáním. Jednotlivé běhy a jejich argumenty jsou v `artifacts/cal-s4/regression/summary.txt` (Claude), `artifacts/cal-s4/takeover/summary-*.jsonl` (Codex) a v odkazovaných protokolech. Zopakoval se neúplný běh, chybné spuštění nebo test dotčený změnou. Stav úspěšných běhů lze převzít díky shodným zdrojům, nastavením projektů a závislostem. Testovací změny po těchto bězích se týkají jednotlivých scénářů v 15.6 a 15.8.

| Oblast | Převzaté | Doplněné |
| --- | --- | --- |
| Calendar, Storage a Clipboard | Data 77/77, obnova 29/29, UI 73/73 se schránkou, kompatibilita 3/3 | Shell scénáře zavření a kopie v 15.6. |
| Shell, Contracts a Controls | Výchozí testy 78/78, Domů `--radimnexus` 51/51, review 6/6, Branding 6/6, RatioSplit 9/9, F11 4/4 | Shell UI 13/13, obě zkoušky zavírání Calendaru ověřené také v obecném režimu `--ui`. |
| Backup, Profiles, Restore, Integration | Backup 14/14, Profiles 14/14, Restore 33/33 | Settings Integration 13/13 a Composition 22/22. |
| Další projekty | ImageProcessing 175/175, ImageDownloading 8 kontrol, XmlProcessing 11 kontrol. ImageBatch 42/42 a 13 funkčních režimů bez selhání. | Image Redesign 18/18 po dokončení dříve přerušeného běhu. |
| XML Feeds | První spouštěč nepředal úplné argumenty. Tyto výsledky se nepřebírají. | 43/43 režimů po opravě parametrů. `d42` použil XmlFeeds 0.3.0 ze `63c2e67` pro větev se schématem v14. Původní implicitní `artifacts/current` zná v15. Další zkoušený archiv předcházel v14. Ověřená sada `d42` má 16 kontrol a exit 0. |
| Settings a publikovaný Shell | — | UI 5/5, Backup UI 1/1, Pathfinder 14/14 a B3.1 5/5, Shell 7/7, Prism 34/34. XML lifecycle 12/12, export 12/12, restore 62/62, apply 9/9, catalog rollback 8/8, file rollback 12/12, publish 6/6, workspace apply 7/7, live validation 7/7. Publikovaný Shell 7/7 včetně skutečného restartu a zotavení. |
| Prism | Pipeline 9/9, Conversion 4/4, Batch UI 25/25, Workspace 28/28 | IC-C 14/14, IC-D 28/28, IC-F 6/6. IC-E 40/43, všechny tři testy tažení ořezu poté 3/3 v cíleném běhu. Stejné tři testy prošly i v neúplném běhu Claudea před přerušením. |

Protokol `--ui` z převzetí má 94/96. Jedno selhání vyřešila oprava očekávání kopie Calendaru podle 15.6. Druhé je zastaralé očekávání verze v záhlaví Pathfinderu (`Workspace header version is stale`), shodné s řádkem 171 stejného testu z kvalifikace Prismu na `main`. Projevuje se i v `--module-design` (14/15). Verze aktivního modulu je od RN-06 ve stavové liště. [Referenční kvalifikace Prismu](PRISM_IC_RELEASE.md)

`--fluent-tabs` běžel původně bez cílového adresáře a spadl do výchozí sady. Správný běh skončil 0/1. Test čeká čtyři záložky nastavení Prismu v `ImageRedesignTests.FluentTabs`. Existující `ConverterSettingsPanel` přidává pátou záložku knihovny. Obě cesty mají proti `a9342ab` shodný kód. `--file-list`, `--converter-workspace-release` a `--rozcestnik-cards` s doplněnými argumenty prošly po jedné kontrole.

`--fluent-controls` se správným adresářem napoprvé prošel 2/3. Otevření nativní nabídky Prismu zkoušené zvlášť pak prošlo 1/1. U nestabilních případů se opakovaly pouze dotčené testy. Výsledky složené z více běhů jsou uvedené po jednotlivých bězích.

V publikovaném Synapse prošlo 25 ze 28 průchodů podle součtu jedinečných názvů. G3 poprvé narazil na časový limit načtení historie na kartě a při izolovaném opakování prošel. F6 dokončil oba kroky včetně restartu po opakování s dostatečným limitem. U F2 první exit 0 postrádal závěrečný důkaz. Opakování potvrdilo známé čekání na dialog „Politika feedu“. F3 („manual singleton selection“) a F31 („XML follows selected row“) skončily na původních výchozích vadách RN-04. Dotčené zdroje Synapse a jeho průchodů se proti `a9342ab` nezměnily. Protokoly jsou v `artifacts/cal-s4/takeover/journeys` a `journeys-retry`. [Referenční výsledky RN-04](RADIMNEXUS.md#průchody-synapse-v-publikovaném-kandidátovi)

Náročné výkonnostní, síťové a distribuční zkoušky mimo Calendar se neopakovaly. Změny RH-077 se nedotýkají jejich algoritmů, časovacích podmínek ani zpracování vstupních formátů. Test nad skutečným vzdáleným SMB/NAS a CSV zkouška v Microsoft Excelu zůstávají mimo ověřený rozsah.

### 15.12 Sestavení a rozhodnutí o vydání

- Release pro Windows x64, framework-dependent (.NET 10 a Windows Desktop), s uzamčeným restore a bez symbolů, je sestavené z produktového commitu `761b56ce9b5633f0e06fadabbbb0ca561016d504`. Pozdější commity doplňují kvalifikaci a dokumentaci. Zkoušky publikovaného EXE proběhly s izolovanými syntetickými daty.
- Ověřená `ProductVersion`: Shell 0.6.0, Calendar 0.4.0, Controls 0.3.0, ve všech případech s příponou `+761b56ce9b5633f0e06fadabbbb0ca561016d504`. SHA-256 Shell EXE je `83530b61ccea9a31c1fb40418a36cabb03f30ae166c8eb556ed775ad20ccfb29`. Manifest 235 souborů je v `artifacts/cal-s4/takeover/release-sha256.json`. Na jiném počítači je nutné sestavení reprodukovat, protože Git složku `artifacts/` nepřenáší.
- Kandidát byl 11. 12. 2026 nasazen do `artifacts/current` pro místní testování. Po přesunu se znovu ověřila architektura, verze i shoda všech 235 souborů s manifestem. Předchozí sestavení CAL-S3 je v `artifacts/cal-s4/previous-current-cal-s3`.
- **GO k nezávislému review, NO-GO k vydání.** Implementace Calendaru, kompatibilita, měřený výkon, regrese dotčených cest a vizuální kontrola při 96 DPI jsou doložené. Vydání čeká na skutečné DPI 125/150/200 %, ověření hlasového výstupu čtečky a rozhodnutí review o zbývajících nesouvisejících výsledcích. Sloučení do `main`, zvýšení verzí a vydání mají samostatnou schvalovací bránu. Backup V2 a Harvester zůstávají v dosavadních etapách.
- Úklid některých pomocných regenerovatelných výstupů v `artifacts/cal-s4/takeover` zablokovala politika spuštění nástroje ve Windows. Protokoly, snímky a důkazní sestavení zůstaly zachované.

### 15.13 CAL-RELEASE – schválení a stav předání (11. 12. 2026)

Uživatel přijal funkční a výkonnostní kvalifikaci CAL-S4 a schválil vydání Calendaru 0.5.0, Controls 0.4.0 a Shellu 0.6.1 a integraci do `main`, podmíněnou ověřením finálního Release sestavení. Historické výsledky a limity v kapitolách 15.8–15.12 zůstávají záznamem tehdejšího kandidáta; jeho rozhodnutí NO-GO již není aktuálním rozhodnutím o vydání.

**Schválená výjimka:** fyzické vykreslení při 125/150/200 % DPI a hlasový výstup skutečné čtečky obrazovky jsou výslovně odloženy. Neproběhly a zůstávají otevřeným kvalifikačním dluhem. Ověření při 96 DPI, syntetická geometrie a testy přístupných objektů je nenahrazují. Známá nesouvisející regresní selhání a nestabilní testy z 15.11 jsou přijaty pro toto vydání, nikoli opraveny. CAL-R07 a CAL-R09 zůstávají požadavky Backup V2.

**Stav předání:** produktový kód od kvalifikovaného commitu `761b56c` se nezměnil; pozdější změny se týkají testů, dokumentace a schválených verzí. Podmínka vydání byla splněna sestavením, kontrolou verzí, obsahu balíku a cílenými smoke testy uvedenými níže. Na jiném počítači je nutné nové sestavení, protože `artifacts/` Git nepřenáší. Další doporučená etapa je SPB-V2-02; její implementace tímto nezačíná.

**Finální ověření integrace:** Release win-x64, framework-dependent, `RestoreLockedMode=true`, publikován z commitu `cbb82b5c6db394bcb8b6f99d3cf4b18aa5f46f47` do `artifacts/current` (235 souborů). `ProductVersion` Shell 0.6.1, Calendar 0.5.0 a Controls 0.4.0 mají shodnou příponu `+cbb82b5c6db394bcb8b6f99d3cf4b18aa5f46f47`. SHA-256 `RadimHub.Shell.exe`: `B33E912138D4D841B46A7699F6B63AD60F168431F7CB42EF60F1639DB1BE1F19`. Předchozí funkční sestavení je v `artifacts/cal-release/previous-current`. Nově naměřeno: cílené UI Calendaru 2/2 (rozdělená plocha a interakce osy), zobrazení verzí v Shell UI 2/2, zkoušky publikovaného Shellu 7/7. Funkční, výkonnostní a vizuální výsledky CAL-S4 z 15.8–15.12 jsou převzaté, nikoli nově měřené; produktový kód se od `761b56c` nezměnil. Úplná kvalifikace se neopakovala. Následující commit pouze aktualizuje dokumentaci vydání, takže identita binárek zůstává identitou posledního produktového commitu.
