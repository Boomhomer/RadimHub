# Heritage – prezentační detail pohlednice

**Schválený vizuální návrh · 21. 12. 2026 · realizace nezahájena**

Uživatel návrh schválil 21. 12. 2026 beze změn („prezentace v detailu pohlednice je dobrý nápad, všechno se mi líbí“), včetně náhledů součástí pod snímky a zvýrazněných kolekcí pod hlavičkou. Dokument je podklad pro realizaci. Není zadáním etapy, změnou verzí ani souhlasem s implementací; ty se schvalují samostatně podle AGENTS.md.

- Pracovní plátno: [Heritage – detail pohlednice](https://claude.ai/artifact/7es6urtpHCZgfprcAYYz1X) (soukromý artefakt uživatele).
- Makety v repozitáři: [`evidence/heritage-detail/`](evidence/heritage-detail/). Všechny jsou návrhy, ne snímky implementace. Ilustrace pohlednic jsou kreslené zástupné obrázky.

## 1. Proč

Detail záznamu (`RecordProfile`) je po HER-12 jeden svislý list: hero hlavička, snímky a pod nimi `FactSheet` se sekcemi z `CatalogText.Item`. Snímky a údaje soupeří o stejný sloupec, pohlednice nepůsobí jako hlavní obsah a uživatel detail hodnotí jako nevzhledný (otevřený bod 1.2.0). Návrh mění detail na **prezentaci**: pohlednice vlevo jako fyzický předmět, údaje vpravo jako přehledný popis.

## 2. Makety

| Světlý motiv 1280 × 860 | Tmavý motiv 1280 × 860 |
| --- | --- |
| ![Detail – světlý](evidence/heritage-detail/heritage-detail-light.png) | ![Detail – tmavý](evidence/heritage-detail/heritage-detail-dark.png) |

| Malé okno 840 × 600 | Stavy obrazové plochy |
| --- | --- |
| ![Detail – malé okno](evidence/heritage-detail/heritage-detail-small.png) | ![Stavy obrazové plochy](evidence/heritage-detail/heritage-detail-states.png) |

## 3. Rozložení

### Lišta záznamu (výška 60 px)

- Vlevo „‹ Katalog“ (návrat se zachovaným filtrem, řazením, výběrem, stránkou a posuvem) a drobečková navigace s popisem aktivního filtru a ID.
- Vpravo listování v rámci aktuálního výběru galerie („12 z 38“, ‹ ›), dále **Na mapě**, **Tisk**, hlavní akce **Upravit** (akcentová výplň) a menu **•••** se Smazat… a Poloha….
- Pod 1000 px šířky modulu se Na mapě a Tisk přesouvají do •••.

### Obrazová plocha (vlevo, 736 px při 1280 × 860)

- Tlumené pozadí (`#E9EDF5` světlý, `#070C17` tmavý), snímky jako fyzické karty: zachovaný poměr stran, bez ořezu, tenký okraj a stín.
- Přepínač **Líc a rub / Jen líc / Jen rub**. Pohlednice na šířku: líc nad rubem; na výšku: vedle sebe. Při „Jen líc/rub“ dostane strana celou plochu.
- Štítek strany (Líc/Rub) v levém horním rohu, tlačítko zvětšení vpravo nahoře; klik na snímek otevře existující `ImageViewerForm`.
- Dole řádek **Součásti**: náhled „Líc a rub“ a dalších součástí (obálka, strany). Vybraná součást má akcentový rámeček.
- Informativní řádek vpravo nahoře (orientace, případně rozměr, jen pokud je v datech; nic se nevymýšlí).

### Panel údajů (vpravo, zbytek šířky, jeden svislý posuvník)

Pořadí shora:

1. **Hlavička:** štítek typu (např. POHLEDNICE), ID (neproporcionální písmo), název 26 px tučně, řádek místa (město tučně · německý název · země s kódem ISO-2) a období, stylované štítky (`TagPaint`).
2. **Kolekce:** zvýrazněný blok s odkazy na kolekce (titulní snímek, název, počet). Klik otevře detail kolekce.
3. **Pošta:** čtyři dlaždice Odesláno (datum), Známka, Razítko, Popsáno. Hodnota „Ano/Ne“ nebo údaj, chybějící údaj jako „neuvedeno“, nikdy jako nula nebo Ne.
4. **Lokalita:** malá mapka s bodem a výsečí směru pohledu, vedle Popis, Souřadnice, Pohled (směr a záběr), Přesnost; odkaz „Otevřít na mapě“. Bez souřadnic se mapka nezobrazuje.
5. **Korespondence:** Odesílatel, Příjemce, Text (kurzívou, zkrácený, celý po rozbalení).
6. **Poznámky.**
7. **Patička:** Vytvořeno · Změněno · odkaz **Všechna pole záznamu** (zbytek dnešního `FactSheet`: Údaje dokumentu, Součásti, Obrázky, Další zachovaná pole, původ ID). Žádný údaj nesmí zmizet.

Sekce bez dat se nezobrazují.

## 4. Stavy obrazové plochy

| Stav | Chování |
| --- | --- |
| Jen líc (rub chybí) | Líc ve větší velikosti, vedle úzká přerušovaná výzva „Rub nenaskenován · Přidat v editoru“. Rub nezabírá polovinu plochy. |
| Dokument bez snímku | Prázdný stav s ikonou dokumentu, větou „Všechny údaje záznamu jsou vpravo“ a tlačítkem „Upravit a přidat snímek“. |
| Hledám (WANTED) | Páska WANTED v rohu plochy, štítek HLEDÁM v hlavičce, v panelu Zdroj a Poznámka k hledání; hlavní akce **Získáno…** (existující akce získání) místo Upravit. WANTED zůstává anglicky záměrně. |
| Vícedílný dokument | Jedna strana ve velikosti, šipky ‹ › a klávesy ←/→, náhledy stran a obálky v řádku Součásti, štítek „Strana 2 z 4“. |
| Chybějící soubor | Rám se zástupnou plochou a stavem z `RecordImageStrip.StatusText`, odkaz na diagnostiku médií. |

## 5. Malé okno (840 × 600)

Lišta zkrácená na ‹, ID, listování, Upravit a •••. Obrazová plocha nahoře (snímky vedle sebe), panel údajů pod ní, celé v **jednom** svislém posuvníku. Žádné vodorovné posouvání.

## 6. Vizuální tokeny

Ze stávajícího kódu, nic nového:

- `ControlTokens` světlý/tmavý (Canvas, Surface, Raised, Border, Text, Muted); akcent Heritage z `ModuleIdentity.For("Archivist")` (světlý `#B0452A`, tmavý `#E9795D`, ink `#8F3520` / `#FFC2AE`).
- Písmo Segoe UI (makety používají Inter jako náhradu), nadpis záznamu 26 px tučně, nadpisy sekcí 12 px tučně verzálkami s prostrkáním, text 13 px.
- Tlačítka `FluentButton` 34 px, hlavní akce `Primary`.
- Barvy dlaždic Pošty: zelená ikona jen pro „Ano“, šedá pro „Ne/neuvedeno“; kontrast textu min. 4,5 : 1.

## 7. Návrh realizace (ke schválení)

- Přestavět `RecordProfile` na dvousloupcové rozložení: nový vnitřní panel obrazové plochy (snímky, přepínač, součásti) a panel údajů. Využít existující: `RecordImageStrip.ExtractSlots`, asynchronní načítání se zrušením a generací (`_pending`, `_generation`), `ImageViewerForm`, `TagPaint`, `CatalogText`, `FactSheet` pro „Všechna pole záznamu“ a pro čtečku obrazovky / Ctrl+C.
- Dlaždice Pošty, blok Kolekcí a Lokality jako nové malé ovládací prvky uvnitř modulu; mapka z existující cache dlaždic mapy, bez síťového požadavku při vykreslení.
- Lišta záznamu: využít existující `_back`, `_earlier`, `_later`, `_more`, `_edit`.
- Bez změny dat, katalogu JSON, R3/R4, Backup V2 a ostatních modulů. Bez nových datových polí.

## 8. Ověření (návrh)

- Cílené testy rozložení: 1280 × 860 a 840 × 600, světlý/tmavý, DPI 100/125/150/200 %, high contrast.
- Syntetické záznamy: pohlednice na šířku i na výšku, jen líc, bez snímku, Hledám, vícedílný dopis, chybějící soubor, dlouhý název, mnoho štítků, záznam bez lokality a pošty.
- Funkčně: návrat do galerie se zachovaným kontextem, listování, zvětšení, přepínač stran, součásti, „Všechna pole záznamu“, klávesnice a čtečka obrazovky.
- Výkon: otevření detailu nesmí zhoršit dnešní měření profilu z HER-12 o více než 10 %.
