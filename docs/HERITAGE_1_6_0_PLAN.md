# Heritage 1.6.0: editace záznamu a údaje o místě

**Stav: vydáno 28. 12. 2026 jako Heritage 1.6.0** a sloučeno do `main`, viz Vydání 1.6.0. Schváleno 28. 12. 2026. Radim vybral rozložení A (velký obrázek vlevo, úzký formulář vpravo), požádal o český i německý název místa a o samostatný popis místa a schválil rozsah, testy i akceptaci. Schválil také výjimku ze Střídání agentů: Heritage 1.6.0 programuje cloudové vlákno projektu RadimHUB na větvi `claude/project-thread-xsru71`. Agent na PC mezitím Heritage nemění. Výjimka končí sloučením. Sloučení a vydání schvaluje Radim zvlášť.

Ověřeno čtením kódu na `main` e88e313 (Heritage 1.5.0, `Archivist.Data` 1.4.0). Nic se nespouštělo.

## Záměr

Radim popisuje naskenovanou pohlednici: čte z obrázku a vyplňuje údaje. Dnes jsou krátká pole přes půl okna, u některých je druhá polovina řádku prázdná, prázdný rub zabírá stejně místa jako líc a náhled je malý. I v okně 2322 × 1276 se musí posouvat. Nové rozložení dá obrázku co nejvíc místa a polím šířku podle obsahu.

## Makety

| Stav | Snímek |
|---|---|
| Velké okno, rub chybí | [png](design/heritage-160/velke-okno-tma.png) |
| Zobrazený rub, vyplněno, světlý režim | [png](design/heritage-160/rub-svetlo.png) |
| Okno 1280 × 800 | [png](design/heritage-160/male-okno-tma.png) |

Makety určují rozložení a texty. Písmo, výšky prvků a barvy se berou ze sdílených Controls. Obrázky a údaje jsou vymyšlené.

## Rozsah

### A. Rozložení editoru

1. **Vlevo velký obrázek** vybrané strany, pod ním náhledy líce a rubu. Kliknutí nebo klávesnice přepne stranu. Nahradit, Odebrat a Vrátit platí pro zobrazenou stranu.
2. **Chybějící strana** je jen malé místo pro přetažení s tlačítkem Vybrat soubor. Přetáhnout soubor jde na oba náhledy i na velký obrázek; velký obrázek přijme soubor pro zobrazenou stranu.
3. **Vpravo formulář** široký nejvýš 860 logických px: typ, kategorie, období a stav exempláře v jednom řádku, pak název, město, štítky a poznámky, samostatný oddíl Místo, pošta v jednom řádku, Hledám a součásti dokumentu.
4. **Výška:** volné místo si rozdělí Poznámky a Popis místa. Když se formulář nevejde, posouvá se jen on, obrázek zůstává na místě.
5. **Hledám:** poznámka a zdroj se ukážou po zaškrtnutí, nebo když už je v nich uložená hodnota.
6. **Ostatní typy dokumentů** mají stejné rozložení. Jejich vlastní údaje jsou v oddílu Údaje dokumentu, krátká pole po dvou až třech v řádku. Stav exempláře je u všech typů v prvním řádku. Strany a panely se spravují jako dnes.
7. **Úzké okno:** když se vedle formuláře (nejméně 560 logických px) nevejde obrázek široký aspoň 420, je obrázek nad formulářem a posouvá se celá stránka.
8. **Ostrost:** náhled se dnes načítá s delší stranou 360 logických px. Velký obrázek se načte podle skutečné velikosti plochy, mimo UI vlákno, a při změně velikosti okna se zbytečně nenačítá znovu.

### B. Město a místo

Město a místo jsou dvě různé věci (upřesnil Radim 28. 12. 2026). **Město** se vyplňuje v základních údajích. **Místo** je konkrétní budova, náměstí, ulice a podobně a má vlastní oddíl s názvem, německým názvem, popisem a polohou.

| Pole | Uložení | Změna |
|---|---|---|
| Město | `city` | beze změny, základní údaje |
| Město německy | `germanName` | dnes „Německý název“, mění se jen popisek |
| Země | `country` | beze změny, základní údaje |
| Název místa | `location.label` | dnes „Popis místa“, mění se popisek a přibude nápověda „budova, náměstí, ulice…“; uložené hodnoty zůstávají |
| Název místa německy | `location.germanLabel` | **nové** |
| Popis místa | `location.description` | **nové**, víceřádkový text |

- Uložené hodnoty se samy nikam nepřesouvají, protože jazyk názvu nejde spolehlivě poznat.
- **Navrhnout název** použije český název místa, a když je prázdný, německý.
- **Hledání** najde i nová pole. **Detail záznamu** ukáže oba názvy i popis.
- **Statistika a filtr** „Bez popisu lokality“ se přejmenují na „Bez názvu místa“. Místo s jediným, německým názvem se za chybějící nepočítá a ve statistice míst se uvede pod ním.
- **Tisk záznamu** použije český název, a když chybí, německý. Štítky se nemění.
- **Hromadné úpravy** dostanou Název místa německy. Popis místa ne, je pro každou pohlednici jiný.
- Pole mají stejné typy jako dnes oddíl Místo: pohlednice a fotografie.
- Nová pole se zapíšou, až když je uživatel vyplní. Starší záznamy se otevřením ani uložením jiného údaje nezmění.
- **Export pro starou aplikaci 1.7.0** nová pole nezná. Ohlásí je jako ztrátu a zeptá se, stejně jako u dnešních neznámých údajů.

## Technické řešení

- Mění se `Archivist.Module/UI` (hlavně `RecordEditor`, `ImageDropSlot`, texty, detail, statistika, hromadné úpravy) a `Archivist.Data` (`RecordSchema`, hledání, návrh názvu, hromadné úpravy, statistika).
- Verze formátu katalogu, Backup V2, záloha galerie, Shell a sdílené Controls se nemění. Kdyby to bylo nutné, práce se zastaví a vyžádá si souhlas.
- Starší Heritage (1.5.0) nová pole neukáže. Že je při uložení zachová, ověří test.
- Verze při vydání: Heritage 1.5.0 na 1.6.0, `Archivist.Data` 1.4.0 na 1.5.0.

## Mimo rozsah

Zoom a posouvání obrázku v editoru, otočení a úpravy obrázku, rozpoznání textu, slovník názvů míst, automatický překlad, hromadný přesun starých hodnot do německého pole a změna detailu záznamu nad rámec nových polí. Nápady zůstávají pro backlog.

## Testy

- Dosavadní testy editoru, katalogu, hledání, statistik a zálohy Heritage. Testy, které ověřují rozmístění karet, se upraví na nové rozložení, ne oslabí.
- Nové testy: přepnutí líc a rub, přetažení na náhled i velký obrázek, odebrání a vrácení strany, zachování rozepsaných změn; nová pole od uložení přes znovuotevření, hledání, detail a návrh názvu po hromadnou úpravu; záznam bez nových polí zůstane po uložení jiného údaje bez nich; záloha a obnova Backup V2 s novými poli.
- Snímky ve světlém i tmavém režimu v 2322 × 1276, 1280 × 800 a v úzkém okně, k tomu 150 % DPI a vysoký kontrast; pohlednice, dopis a kniha.
- Ručně na Windows: přetažení souboru myší, průchod klávesou Tab, uložení skutečného záznamu na kopii katalogu.
- Plná regrese se vynechává, protože se mění jen jeden modul.

## Akceptace

- [x] V okně 2322 × 1276 je při 100 % celý formulář pohlednice vidět bez posouvání, i s vyplněným Hledám.
- [x] Obrázek využívá volné místo vlevo, je ostrý a při posouvání formuláře zůstává vidět.
- [x] Všechny dnešní údaje a akce editoru jsou dostupné u všech typů dokumentů.
- [x] Město a místo jsou oddělené. Místo má český název, německý název a popis; všechno se uloží, najde hledáním a ukáže v detailu.
- [x] Dosavadní záznamy, zálohy a hodnoty „Popis místa“ zůstaly beze změny.
- [x] Žádný text není oříznutý při 100 a 150 % DPI.
- [x] Radim potvrdí vzhled na skutečných snímcích nebo v kandidátovi.

## Pořadí

1. Blok A: rozložení editoru a snímky k potvrzení.
2. Blok B: údaje o místě.
3. Kontrola na Windows. Sloučení a vydání schvaluje Radim zvlášť.

## Stav předání

Bloky A a B jsou naprogramované na větvi `claude/project-thread-xsru71`. Kontrola na Windows proběhla 28. 12. 2026, Radim potom potvrdil vzhled a schválil sloučení a vydání.

### Ověřeno v cloudu (Linux, Wine, 28. 12. 2026)

- **Nové testy HER-160, 5 z 5:** přepínání stran, přetažení na náhled i velký obrázek, odebrání a vrácení, zachování rozepsaných změn a ostrost; okna 2322 × 1276, 1280 × 800 a nejmenší okno pro pohlednici, dopis a knihu v obou režimech; nová pole od formuláře po hledání, detail, návrh názvu a hromadnou úpravu; Backup V2 a obnova; uložení záznamu knihovnou verze 1.5.0.
- **Rozložení editoru ve 100, 125, 150 a 200 %** v obou režimech a třech oknech (HER-12-REVIEW-FIX, HER-12-C) prošlo. Ve cloudu bylo nutné vynechat kontrolu barvy vykreslené karty a vodorovného posuvníku, protože Wine je hlásí špatně i na dnešní verzi.
- **Dosavadní testy Heritage:** z 20 vybraných selhalo v cloudu 7, a to stejně i na `main` 84f2f96. Dva z nich jsou výše uvedené testy rozložení, zbývá AR-04B (ořez), AR-05A-03 (neobvyklé záznamy a neuložené změny), AR-05B (hromadné úpravy po restartu) a AR-05C (statistiky). Tyto testy musí potvrdit Windows.
- **Datové testy** (hledání, úpravy záznamu, hromadné úpravy, statistiky, záloha): 51 z 55. Zbylé 4 selhávají v cloudu stejně i na `main`.
- Upravený očekávaný výsledek: počet polí pohlednice a fotografie (+2), text „Bez názvu místa“, testy rozložení podle nového uspořádání.

Cloudová kopie měla kvůli Wine upravené přístupové kontroly složek, přejmenování přes otevřený soubor a pořizování snímků. Tyto úpravy v repozitáři nejsou.

### Kontrola na Windows (28. 12. 2026)

Sestavení Release bez varování. Základ pro srovnání je `main` e88e313; novější `main` se liší jen dokumentací.

**Opravené vady:**

- Po delším záznamu nebo po změně velikosti okna zůstávaly ve formuláři zbytečné posuvníky, takže se pohlednice v okně 2322 × 1276 posouvala, i když se vešla. HER-160 to teď hlídá, i při změně velikosti za otevřeného editoru.
- S aktivním hledáním nad editorem se formulář s vyplněným Hledám nevešel o 33 px. Poznámky a Popis místa se nyní smějí zúžit na dva řádky, když se tím formulář vejde celý, a Poznámka k hledání je nižší. HER-160 zkouší i editor s aktivním hledáním.
- Klávesa Tab se zastavovala na ploše velkého obrázku, kde není co ovládat. Teď zastaví jen na jejích tlačítkách.
- V rozbaleném seznamu typů se zkracoval „Vícestránkový dokument“, protože pole typu je užší než v 1.5.0. Seznam je teď široký podle nejdelšího typu.

**Testy:**

- HER-160: 5 z 5, včetně uložení knihovnami 1.5.0. HER-12-REVIEW-FIX editor, HER-12-C, HER-13-01 a AR-06B GPS prošly také po opravách, HER-DETAIL jen před nimi (detail se neměnil).
- AR-05A-03, AR-05B a AR-05C: 14 z 18. Případy, kterých se opravy týkají, prošly i po nich.
- Pět selhání je na `main` stejných, se stejnou zprávou: AR-04B (ořez Seznam při 956 × 721 × 1,25), AR-05A-03 neobvyklé záznamy (neznámý typ) a neuložené změny (časový limit), AR-05B hromadné úpravy po restartu a AR-05C statistiky (text štítku Hledám). Větev je nezpůsobila.
- Datové testy: 228 z 228. V prvním běhu souběžně s kopírováním médií selhal AR06A-PERF-R3 (dávkové přejmenování); samostatně prošel 4 ze 4 a v opakovaném úplném běhu také.

**V kandidátovi na kopii katalogu a médií, skutečnou myší a klávesnicí:**

- Přetažení z Průzkumníka na malý líc, malý rub i velký obrázek, dotaz před nahrazením, Vrátit a Odebrat; po vrácení všeho je stav „Beze změn“.
- Průchod klávesou Tab v pořadí čtení a přepnutí strany Enterem.
- Název místa, německý název a popis: uložení, nové otevření po restartu a hledání podle německého názvu a popisu. V souboru katalogu se změnila jen tato pole a `updatedAt`.
- Starší záznam: po změně poznámky se v katalogu změnila jen poznámka a `updatedAt`, nová pole nepřibyla.
- Okna 2322 × 1276 a 1280 × 800, skutečných 150 % DPI a skutečný vysoký kontrast Windows. Pohlednice, dopis a kniha (kniha jako neuložená změna typu, v katalogu žádná není).
- Ostrý profil a jeho média zůstaly beze změny (srovnání velikostí a časů souborů před a po).

### Neověřeno

- Uložení přetaženého obrázku v kandidátovi; ověřuje ho jen test HER-12-C. Čtečka obrazovky.
- Světlý režim v kandidátovi; ověřují ho jen testy.

### Další krok

Žádný povinný, viz Vydání 1.6.0.

## Vydání 1.6.0 (28. 12. 2026)

- Vzhled potvrdil a sloučení i vydání schválil Radim 28. 12. 2026. Vydání proti ověřenému kódu mění jen verze, CHANGELOG a dokumenty.
- S verzí 1.6.0 znovu prošly HER-160 (5 z 5) a `--settings-modernization` s kontrolou changelogů a stránky O aplikaci (9 z 9). Kompletní regrese neběžela, mění se jen Heritage.
- **Sestavení k vydání:** `artifacts/current` nahrazeno 28. 12. 2026 sestavením z `main` (cd808ea), soubory jsou podle SHA-256 shodné s publikovaným výstupem. Izolované sestavení stejného kódu se spustilo nad prázdnými daty a Heritage hlásí verzi 1.6.0. Samotné `artifacts/current` agent nespouštěl, protože používá ostrý profil.
- **Úklid:** kandidát i kopie katalogu a médií jsou smazané. Zůstává `artifacts/her160/heritage-1.5.0`, kterou potřebuje HER-160-B.
- **Další krok:** žádný povinný. Na jiném počítači je potřeba nové sestavení.
