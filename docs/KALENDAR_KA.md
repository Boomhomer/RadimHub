# Kalendář – etapa K-A (vylepšení 0.2.0)

## Stav předání

**Rozpracováno. Blok 0 (dokumentace a vydání 0.1.0) je hotový, bloky 1–4 čekají.**

- **Dokončené požadavky:**
  - Blok 0: `docs/KALENDAR.md` uvádí sloučení do `main` (merge `ea5a121`), aktuální doporučený krok, skutečné umístění snímků a jmeniny jako RH-054. Kalendář 0.1.0 je vydaný s datem 2026-12-03 (`CHANGELOG.md`, roadmapa, přehled verzování). `docs/ROADMAP.md` má sekci Kalendář (RH-054 až RH-060, RH-062), RH-061 v Shellu, etapu K za etapou 0, 62 požadavků, další volné ID RH-063 a revizi 3. 12. 2026 s referenčním stavem `main` `81b0746`.
- **Rozpracované požadavky:** žádné.
- **Zbývající požadavky:** bloky 1–4 a vydání (viz Zadání).
- **Testy:** blok 0 mění jen dokumentaci, testy se nespouštěly.
- **Známá omezení a neověřené oblasti:** ověření Kalendáře 0.1.0 při 125–200 % v reálném okně provede uživatel.
- **Pracovní kopie:** se souhlasem uživatele (3. 12. 2026) se pracuje v dočasném worktree `artifacts/worktrees/kalendar-0.2`, protože hlavní pracovní kopie obsahuje neuložené změny jiné etapy na větvi `feature/xml-feed-explorer-workflow-refinement`. Worktree se po etapě odstraní. Na jiném počítači stačí běžný checkout větve.
- **Souhlas s commitem a pushem:** udělen 3. 12. 2026 pro průběžné commity a push na větvi `feature/kalendar-0.2`, nikoli pro `main`.
- **Výchozí větev:** `feature/kalendar-0.2`, založená z `main` `81b0746` (Merge roadmap 2.0).
- **Sestavení:** zatím žádné. Git obsah `artifacts/` nepřenáší, na jiném počítači je potřeba nové sestavení.
- **Doporučený další krok:** blok 1 – jmeniny (RH-054).

## Zadání

Platí [AGENTS.md](../AGENTS.md), [designový standard modulů](MODULE_DESIGN_GUIDELINES.md) a pravidla soukromí z [KALENDAR.md](KALENDAR.md#soukromí). Požadavky jsou v [roadmapě](ROADMAP.md#kalendář).

- **Etapa:** K-A, cílová verze Kalendáře 0.2.0.
- **Větev:** `feature/kalendar-0.2` z aktuálního `main`. Souhlas s průběžnými commity a pushem na této větvi, ne do `main`.

### Omezení celé etapy

- Neměnit schéma `calendar.json` ani soubory `Data/CalendarStore.cs` a `Data/CalendarDocument.cs`. Paralelně je mění větev `feature/settings-profiles-backup`.
- Neměnit Contracts, Controls ani Shell kromě sestavení a verze při vydání.
- Nepřidávat balíčky. Vše funguje bez internetu.
- Každý blok ukončit cílenými testy, vizuální kontrolou v obou motivech, commitem, pushem a aktualizací Stavu předání.

### Blok 0 – dokumentace a vydání 0.1.0 (bez kódu)

- `docs/KALENDAR.md`, Stav předání: modul je sloučený do `main` (merge `ea5a121`). Opravit zastaralý „Doporučený další krok“ a větu o přiložení snímků. Ověření 125–200 % zůstává jako zbývající, provede ho uživatel.
- Uživatel schválil vydání Kalendáře 0.1.0: doplnit datum do `CHANGELOG.md` a upravit dokumenty, které vydání zmiňují.
- `docs/ROADMAP.md`: sekce Kalendář s požadavky RH-054 Jmeniny, RH-055 Mosty, RH-056 Čísla týdnů v malém měsíci, RH-057 Kopírování týdne jako text, RH-058 Zadávání dat slovy (etapa K-A), RH-059 Přesun a duplikace přes nabídku, RH-060 Vrácení úpravy (etapa K-B), RH-062 Přetažení myší a našeptávání (Odloženo). Do Shellu RH-061 volitelný kontrakt živého obsahu karet modulů (etapa 3, S-A). Etapu Kalendáře zařadit za etapu 0. Další volné ID RH-063, upravit počet požadavků, revizi a referenční stav `main`.
- `docs/KALENDAR.md`, Mimo rozsah: jmeniny jsou nově RH-054.

### Blok 1 – jmeniny (RH-054)

- Seznam podle českého občanského kalendáře jako pevná data v kódu. Ve Stavu předání uvést zdroj, se kterým byl seznam ověřen.
- Zvláštní dny (státní svátek místo jména, více jmen, 29. 2.) zjistit, zdokumentovat a otestovat. Nevymýšlet jména tam, kde žádné není.
- Zobrazení: v záhlaví dne pod datem, vedle případného názvu svátku, menším písmem (svátek má přednost a zůstane výraznější); v tooltipu dne v malém měsíci; v sidebaru řádek „Dnes má svátek …“, který se změní o půlnoci. Doplnit názvy pro čtečku obrazovky.
- Ověřit den se svátkem i jmeninami, dlouhá jména a minimální okno.

### Blok 2 – mosty a čísla týdnů (RH-055, RH-056)

- Most = pracovní den (po–pá, ne svátek), který má z obou stran nepracovní den (víkend nebo svátek). Jen jednodenní mosty.
- Označit ho jemně v týdnu i v malém měsíci, nezávisle na barvě (tvar nebo popisek), s tooltipem „Most – vhodný den na volno“ a v názvu pro čtečku. Nesmí kolidovat se zvýrazněním dneška, tečkami poznámek ani pruhem zobrazeného týdne.
- Malý měsíc: úzký sloupec s ISO čísly týdnů vlevo, klik nebo Enter otevře týden. Ověřit minimální šířku okna a DPI.
- Testy: mosty kolem Velikonoc, 1. a 8. 5., 5.–6. 7., 28. 9., 28. 10., 17. 11. a Vánoc v letech 2025–2028; přelom roku.

### Blok 3 – kopírování týdne (RH-057)

- Tlačítko nebo položka v záhlaví týdne a zkratka Ctrl+Shift+C.
- Prostý text: první řádek „Týden 49 (30. 11. – 6. 12. 2026)“, pak jen dny s poznámkou nebo svátkem ve tvaru „Po 30. 11.: Volno – text“; více poznámek oddělit „; “. Vícedenní poznámka u každého dne s rozsahem v závorce. Svátek uvést u dne. Jmeniny nevkládat.
- Potvrzení „Týden zkopírován“ v pruhu zpráv. Text poznámek nelogovat.

### Blok 4 – zadávání dat slovy (RH-058)

- V polích „od“ a „do“ kromě dnešních formátů přijmout: dnes, zítra, pozítří, názvy dní (pondělí–neděle, zkratky po–ne, s diakritikou i bez, libovolná velikost písmen) a +N (počet dní).
- Výchozí bod: pro „do“ datum začátku poznámky, pro „od“ den, do kterého se zapisuje. „zítra“ = výchozí bod + 1, název dne = nejbližší takový den po výchozím bodu (ne tentýž den), +N = výchozí bod + N.
- Po opuštění pole nebo uložení se slovo nahradí skutečným datem, aby bylo vidět, co se uložilo. Neplatný vstup se chová jako dosud.
- Pravidla rozsahu (nejvýše 366 dní, konec ne před začátkem) platí beze změny. Otestovat přelom týdne, měsíce a roku.

### Vydání

- Po dokončení bloků navrhnout verzi Kalendáře 0.2.0 a posoudit dopad na verzi Shellu podle [MODULE_VERSIONING.md](MODULE_VERSIONING.md). Zvýšit je až po schválení uživatelem.
- Připravit build do `artifacts/current`. Pokud obsahuje novější XML Feed Explorer, předem upozornit uživatele na zálohu jeho dat.
- Neslučovat do `main` bez schválení.
- Report na konci každého bloku: co je hotové, testy a výsledky, vizuální kontrola, commit a co čeká na rozhodnutí uživatele.
