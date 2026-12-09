# Backup Format V2 — nezávislé review Claude

Pracovní dokument · 9. 12. 2026 · posuzovaná verze: [BACKUP_FORMAT_V2.md](BACKUP_FORMAT_V2.md) na `main`, commit `93357af`

Doporučení, nikoli schválená rozhodnutí. Nemění schválený směr ani plán SPB-V2 a není souhlasem se zahájením SPB-V2-02 nebo implementace. Doporučení se do dokumentu V2 přenášejí až po společném vyhodnocení s uživatelem, a to jednotlivě.

## 1. Ověření auditu

Namátkově ověřeno proti kódu na `main` (`93357af`), všechna tvrzení odpovídají:

- `BackupLimits` v `src/RadimHub.Backup/BackupFormat.cs`: 64 MiB dokument, 32 MiB payload, 64 komponent, hloubka JSON 48 (BV2-01).
- `AutomaticBackups.cs`: pevná cesta `radimhub-auto-{id}.json` a evidence `automatic-state.json` (BV2-05).
- `VerifiedRecoveryCopy.ReadAllBytes()` vrací `byte[]` (BV2-10).
- `RestoreJournal.MaxTargets = 128`.

## 2. Celkový dojem

Audit je kvalitní a poctivý. Přesně pojmenovává místa, kde dnešní kód drží celou zálohu v paměti (BV2-02 až BV2-10), a správně rozlišuje, co zachovat a co rozšířit. Velmi dobrá rozhodnutí:

- Local First a externí kopie evidovaná odděleně (výpadek NAS nezneplatní lokální zálohu).
- SQLite přes podporovaný backup mechanismus, ne kopií aktivního souboru.
- Nečekat na RH-049 / RHA.
- Zachovat čtení V1 a nepřepnout výchozí zápis na V2 před kvalifikací obnovy.
- Výslovné upozornění, že SHA-256 je integrita, ne autentizace.

**Hlavní výhrada: proporce.** Dvanáct bloků s celkovým součtem odhadů přibližně 87 bodů je víc než Mastermind V1. Cíle prototypu (100 GiB, položka 32 GiB, 100 000 položek) odpovídají podnikovému zálohovacímu produktu, nikoli osobní aplikaci s jedním uživatelem. Plán také porušuje vlastní princip „žádné nové vrstvy bez skutečného konzumenta“: jediným reálným konzumentem je Mastermind, Archivist a Cookbook zatím neexistují, a přesto plán počítá s obecnými binárními kolekcemi a databázovými snímky (SPB-V2-09).

## 3. Doporučení

| ID | Doporučení | Priorita |
|---|---|---|
| B1 | Položka zálohy = celý soubor | Vysoká |
| B2 | Obnova kolekce výměnou složky | Vysoká |
| B3 | Vztah k otevřeným dokumentům a autosave | Vysoká |
| B4 | Rozhodnout obsah automatických záloh v SPB-V2-02 | Vysoká |
| B5 | Zmenšit cíle prototypu | Střední |
| B6 | Odložit databázové snímky do vzniku konzumenta | Střední |
| B7 | Komprese podle typu položky | Nízká |
| B8 | Neblokovat Mastermind V1 na V2 | Střední |

### B1 — Položka zálohy = celý soubor

Místo obecného binárního adaptéru se streamy, kolekcemi a skupinovou sémantikou: komponenta deklaruje seznam souborů (allowlist, žádné procházení datových adresářů), každý soubor je v kontejneru jednou neprůhlednou položkou s logickým ID, velikostí a SHA-256. Doménový význam nese soubor sám — `.mmind` je samostatně validovaný kontejner a záloha do něj nemusí vidět. Doménová validace proběhne při obnově přes adaptér komponenty. Zjednoduší se BV2-04 i významná část SPB-V2-07.

### B2 — Obnova kolekce výměnou složky

Dokument správně upozorňuje na limit `RestoreJournal.MaxTargets = 128`, ale nenabízí řešení. Návrh pro kolekce (např. knihovna Mastermindu):

1. Rozbalit kolekci do stagingu **na stejném svazku** jako živá data.
2. Ověřit hashe a doménovou validitu, kapacitu a oprávnění.
3. Přejmenovat živou složku na ochrannou kopii, staging na živou složku.

V žurnálu jde o jeden cíl; rollback je jedno přejmenování zpět. Přejmenování v rámci svazku NTFS je prakticky atomické. Režim Merge (slučování jednotlivých souborů) proběhne uvnitř stagingu před výměnou. Ověřit chování při otevřených handle a na síťových/přenosných svazcích.

### B3 — Otevřené dokumenty a autosave

Dokument neřeší zálohu během editace. Doporučeno výslovně stanovit:

- Záloha bere poslední **publikovaný** soubor (`.mmind`), nikoli zotavovací žurnál.
- Autosave žurnály (Mastermind R9) se nezálohují.
- Neuložené změny nejsou součástí zálohy; Shell to uvede v náhledu zálohy.
- Čtení souboru pro zálohu je konzistentní vůči souběžné publikaci (revize před a po čtení, případně opakování).

Bez toho hrozí buď nekonzistentní snímek, nebo zbytečně složitá koordinace s editory.

### B4 — Obsah automatických záloh

Pokud by každá plánovaná záloha kopírovala desítky GB, retence zahltí disk. Dokument to odsouvá do SPB-V2-08, ale jde o architektonické rozhodnutí. Varianty:

- **a)** Automatické zálohy obsahují konfiguraci a malá data; plnou zálohu s binárními daty spouští uživatel ručně nebo v delším intervalu.
- **b)** Deduplikace podle SHA-256 napříč zálohami (hash se počítá i tak).

Varianta a) je řádově jednodušší a pro jednoho uživatele dostačující. Rozhodnout v SPB-V2-02.

### B5 — Cíle prototypu

| Scénář | Navrženo | Nyní v dokumentu |
|---|---:|---:|
| Celková velikost | 10 GiB | 100 GiB |
| Jednotlivá položka | 4 GiB (ověří hranici ZIP64) | 32 GiB |
| Počet položek | 10 000 | 100 000 |
| Dodatečná RAM | 256 MiB | 256 MiB |

Větší scénáře až v SPB-V2-11 a jen tehdy, pokud existuje konzument, který je potřebuje.

### B6 — Databázové snímky

SPB-V2-09 (8/10) odložit do vzniku prvního modulu, jehož SQLite data mají být plně zálohována. XML Feed Explorer podle samotného auditu plný snímek DB nepotřebuje.

### B7 — Komprese

JSON komprimovat; `.mmind`, JPG, PNG, ZIP a jiná již komprimovaná data ukládat bez komprese (`CompressionLevel.NoCompression` po položkách v `System.IO.Compression`). Šetří CPU a zjednodušuje rozpočet rozbalených bajtů. Poznámka: SharpZipLib je již závislostí `RadimHub.XmlFeeds`; pokud `System.IO.Compression` v prototypu narazí, existuje náhrada bez nové závislosti.

### B8 — Mastermind V1 nečekat na V2

Specifikace Mastermindu řadí Backup V2 do MM-F / V0.5 — zachovat. Pokud bude knihovna map složkový model (review Mastermindu R10), může Mastermind V1 zálohovat index a nastavení přes stávající JSON V1; samotné mapy jsou soubory ve složce viditelné uživateli a Shell na to jasně upozorní.

## 4. Navržený užší plán

Stejné principy, menší rozsah:

| Blok | Obsah |
|---|---|
| V2-A | Specifikace a prototyp: ZIP64, manifest, položka = soubor, bezpečné čtení, cíle dle B5, rozhodnutí B4 |
| V2-B | Streamovaný zápis a čtení kontejneru, V1 JSON payloady uvnitř, čtečka V1 |
| V2-C | Obnova: staging, výměna složky (B2), ochranné kopie, kapacita, otevřené dokumenty (B3) |
| V2-D | Automatika: evidence V1/V2 s 64bitovými velikostmi, retence dle B4 |
| V2-E | Shell UI, kvalifikace NAS a přenosných úložišť, nezávislé review, vydání |

Do backlogu s podmínkou „až bude konzument“: databázové snímky, obecné binární kolekce, deduplikace, scénáře nad 10 GiB.

## Stav předání

- Dokončeno: review dokumentu ve stavu `93357af`, namátkové ověření nálezů auditu v kódu.
- Neověřeno: žádný prototyp, build ani měření; doporučení B2 (atomičnost přejmenování na síťových a přenosných svazcích) a B7 je nutné ověřit v SPB-V2-02.
- Další krok: společné vyhodnocení B1–B8 s uživatelem, poté případná úprava [BACKUP_FORMAT_V2.md](BACKUP_FORMAT_V2.md) a plánu SPB-V2.
