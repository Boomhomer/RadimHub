# IC-E – Prism Preview, File Naming & Workspace Experience

**Stav: rozpracováno** (zahájeno 8. 12. 2026). Pracovní větev `feature/prism-modernization`, bez merge do `main` a bez
změny verzí. Navazuje na uzavřené etapy IC-B ([PRISM_IC_B.md](PRISM_IC_B.md)), IC-C ([PRISM_IC_C.md](PRISM_IC_C.md)) a
IC-D ([PRISM_IC_D.md](PRISM_IC_D.md)). Referenční uzavírací commit IC-D je `145e0f2`, poslední produkční commit IC-D
`2fe6667`. Audit: [PRISM_AUDIT.md](PRISM_AUDIT.md), roadmapa: [ROADMAP.md](ROADMAP.md).

## 1. Schválené zadání (8. 12. 2026)

Cílem je dokončit praktické uživatelské workflow Prismu, ne přidat izolované funkce. Rozsah:

| RH / K | Požadavek |
| --- | --- |
| RH-023 | Interaktivní porovnání před/po (výsledkový náhled) |
| — | Grafický editor ručního ořezu navržený v IC-C |
| RH-025 | Hromadné přejmenování |
| RH-045 | Šablony názvů s proměnnými |
| RH-042 | Náhled plánovaných změn (dry run) v rozsahu Prismu |
| RH-070 / K-03 | Import obrázků z URL |
| RH-073 / K-04 | Vestavěné konverzní předvolby |
| RH-074 / K-05 | Zachování seznamu a výsledků |
| RH-075 / K-06 | Vyhledávání a filtrování |
| RH-076 / K-07 | Otevření originálu a umístění |

### 1.1 Principy (kap. 3 a 14 zadání)

- Využít ImageProcessing, ImageEditPipeline, ImageBatchEngine, PrismConversionService, ImageDownloading, FileNaming,
  TaskService, Profiles, Storage, Backup, Restore a společné UI komponenty; žádná druhá implementace existující funkce.
- Zachovat ochranu originálů, atomickou publikaci, rezervace výstupů, kolizní politiky, bezpečné dekódování, neměnný
  snapshot dávky, řaditelné operace pipeline, integritu knihovny podkladů, limity dekódovaných podkladů, cílovou
  kompresi, neinteraktivní zpracování a kompatibilitu profilů, záloh, pracovního nastavení, Synapse a dosavadních
  konzumentů ImageProcessing, ImageDownloading, FileNaming a TaskService.
- Společný engine nezávisí na UI Prismu. Žádný globální redesign RadimNexusu (ADX následuje po Prismu), žádné
  spekulativní vrstvy pro budoucí moduly. Nové vlastnosti datových kontraktů ukládat kompatibilně; migraci jen
  s technickým důvodem, ochrannou kopií, validací a návratem. Starší sestavení nesmí neznámé funkce tiše ignorovat.

### 1.2 E1 – výsledkový náhled (RH-023, kap. 4 zadání)

- Zobrazit originál, náhled výsledku a porovnání. Náhled používá skutečný ImageProcessing a stejnou pipeline jako
  konverze (pořadí, zapnuté kroky, ořezy, rozměry, převzorkování, plátno, okraje, grafika, krytí a alfa, formát,
  kvalita, pozadí JPEG, cílová velikost); žádné aproximované paralelní algoritmy; odhad označit jako odhad.
- Náhled rozpracovaných (nepoužitých) změn rozšířených nastavení bez jejich potvrzení; rozlišit použité nastavení,
  rozpracované nastavení a skutečný výsledek dokončené konverze; Zrušit obnoví nastavení i náhled; dávka dál používá
  poslední použité nastavení (IC-C).
- Režimy: jen originál, jen výsledek, vedle sebe, posuvná dělicí čára (myš, případně klávesnice). Jednoznačné chování
  při rozdílných rozměrech či poměru stran bez zavádějící deformace; vedle sebe vždy dostupné.
- Zoom: přizpůsobit ploše, 1:1 (skutečný vztah obrazových a zobrazovacích pixelů), plynulé přibližování k kurzoru,
  posun, návrat; synchronizace porovnání, je-li geometricky smysluplná, s definovaným významem při rozdílných
  rozměrech; DPI a více monitorů.
- Informace: rozměry originálu a výsledku, formát, velikost originálu a zakódovaného výsledku, změna v %, kvalita,
  splnění cílové velikosti, zmenšení, varování; rozlišit predikci, odhad, skutečně zakódovanou velikost a údaje
  publikovaného souboru; velikost zmenšeného náhledu nevydávat za přesnou.
- Výkon: asynchronně, debounce, rušení zastaralých požadavků, generace, omezený souběh a cache, ruční přesný přepočet
  u náročných operací (AVIF, cílová komprese – ne desítky pokusů po každém pohybu posuvníku); starší výsledek nepřepíše
  novější; uvolňování prostředků; integrita a identita snapshotu podkladů.
- Životní cyklus: nepublikuje, nemění originál, nevytváří dávku ani záznam TaskService, nemění výsledky, nevyvolává
  kolizní dialogy, nevytváří trvalé soubory; uvolnění a zrušení při zavření; zachovat opravu F-06 (IC-B).
- Chyby: zachovat originální náhled, srozumitelný důvod, neoznačit položku za neúspěšnou konverzi, umožnit opravu;
  rozlišit neplatnou konfiguraci, chybějící podklad, nedostupný originál, zrušení a chybu dekódování.

### 1.3 E2 – grafický editor ručního ořezu (kap. 5 zadání)

- Rozšíření existujícího kroku Ruční ořez (CropOperation), žádný nový typ operace; numerické zadání zůstává; grafická
  i numerická editace pracují se stejnými hodnotami.
- Editor zobrazuje obraz na vstupu editovaného kroku (výsledek předchozích zapnutých kroků skutečným enginem), nikoli
  bez upozornění originál; následující kroky nejsou součástí vstupu.
- Tažení nového obdélníku, přesun, změna velikosti za rohy a hrany, úchyty, rozměry, odlišení ořezané oblasti; bez
  překročení hranic obrazu; geometrické limity, zaokrouhlení a převod px/% podle IC-C.
- Volný, uzamčený, přednastavený a vlastní poměr stran bez deformace obrazu.
- Převod souřadnic se zoomem, posunem, DPI, letterboxingem, skutečnými rozměry vstupu kroku a sníženým rozlišením
  pracovního náhledu; ověřit liché a malé rozměry a vysoké přiblížení.
- Upozornit, že absolutní souřadnice nemusí sedět na jiných rozměrech; nabídnout procenta, nevytvářet skryté parametry
  po položkách (individuální úpravy po položkách nejsou v rozsahu).
- Editace mění pracovní koncept, Použít/Zrušit podle IC-C (Zrušit vrátí i ořez); opakované kroky ořezu podle
  stabilního ID; preferovat integraci do výsledkového náhledu, samostatný režim jen se zdůvodněním.

### 1.4 E3 – šablony názvů a hromadné přejmenování (RH-025, RH-045, kap. 6 zadání)

- Rozšířit FileNaming o skutečně potřebné obecné schopnosti, žádný paralelní generátor; zachovat chování Synapse.
- Výchozí pojmenování beze změny, volitelné šablony výstupních názvů; proměnné minimálně původní název, původní
  přípona, výstupní formát, pořadové číslo, datum, šířka a výška výsledku; jednotná dokumentovaná syntaxe, přehled
  proměnných a snadné vložení.
- Pořadová čísla: počáteční hodnota, počet číslic, deterministické pořadí podle připravené dávky (ne podle dokončení
  pracovníků); stabilní při retry; odlišit od číslování kolizí.
- Rozměry závislé na pixelech (automatický ořez, cílová komprese) nevydávat za známé: pozdní dokončení názvu
  s rezervací a kontrolou kolizí, nebo proměnnou pro danou kombinaci odmítnout; žádná výjimka z ochrany originálů a
  rezervací; rozhodnutí zdokumentovat.
- Validace: neplatné znaky, rezervovaná jména, prázdný název, délka názvu a cesty, tečky a mezery na konci, Unicode a
  diakritika, velikost písmen, neznámé proměnné, pokus o cestu; žádný únik z výstupní složky; přípona podle
  skutečného formátu.
- Samostatný režim přejmenování bez konverze: šablona, prefix, suffix, nahrazení, číslování, velikost písmen,
  zachování přípony; nemění obsah; přejmenování přípony není konverze.
- Ochrana: jasně odděleno od konverze; před zápisem úplný plán, kolize, dostupnost zdrojů, konflikty v dávce a
  potvrzení; ošetřit existující cíl, výměnu A↔B, cykly, změnu jen velikosti písmen, změnu po plánu, přerušení,
  částečné selhání, zamčené soubory, symlinky a síťová úložiště v rozsahu stávající podpory; nikdy nepřepsat;
  mezikroky jen s jednoznačnou diagnostikou a zotavením, jinak plán odmítnout; vícesouborovou operaci nevydávat za
  atomickou.
- Výsledky: původní, plánovaná a skutečná cesta, výsledek, chyba či varování; aktualizace seznamu a referencí; při
  částečném selhání skutečný stav disku; žádná obecná historie ani Undo/Redo (návrat jen s ohledem na nové kolize).
- Profily: konverzní šablona v profilu; nastavení přejmenování oddělené od pipeline; běžná konverze nikdy nepřejmenuje
  originály; kompatibilita starších profilů.

### 1.5 E4 – náhled plánovaných změn (RH-042, kap. 7 zadání)

- Dry run konverze nad existujícím OutputPlanning a BatchPlan (žádný druhý plánovací engine): zdroj, plánovaná cesta,
  formát, předpokládané rozměry, šablona, kolize a její předpokládané řešení, neplatná konfigurace, chybějící podklad,
  další zjistitelné problémy; žádné finální soubory; údaje známé až při konverzi označit jako neznámé.
- Dry run přejmenování: původní a nový název, stav, důvod; snadná změna pravidla a přepočet; shoda plánu a provedení
  při nezměněném disku.
- Náhled neopravňuje obejít pozdější validaci; změny zdroje, cíle, složky, kolize, nastavení či podkladu po plánu
  skutečná operace zohlední nebo zastaralý plán odmítne; nikdy nepřepsat cizí soubor podle neaktuálního náhledu.

### 1.6 E5 – import z URL a vestavěné předvolby (RH-070, RH-073, kap. 8 a 9 zadání)

- Jedna i více URL, přehled úspěšných a neúspěšných, zrušení; existující ImageDownloading, žádný druhý správce
  stahování; zachovat protokoly, síťovou politiku, přesměrování, časové a velikostní limity, souběh, kontrolu
  skutečného formátu, bezpečné dekódování a deduplikaci enginu; neovlivnit TLS; žádné spouštění stažených souborů,
  scraping galerií ani obcházení přístupu; srozumitelná chyba pro neobrazovou URL.
- Stažené zdroje mají jednoznačné umístění a životní cyklus ve spravovaném úložišti; rozlišit externí soubor,
  stažený spravovaný zdroj, dočasný soubor a publikovaný výsledek; nesmí se ztratit, dokud jsou v uloženém seznamu;
  retence s RH-074; nemazat externí originály; citlivé části URL nelogovat ani nezálohovat bez ochrany.
- Bezpečný výchozí název (chybějící název, parametry, stejné názvy z různých URL, neplatné názvy, duplicitní obsah) a
  přípona podle skutečného formátu.
- Předvolby z ImageConversionPresets (minimálně Produktové fotografie a Energetické štítky) bez vymýšlení parametrů;
  rozlišit tovární předvolbu, uživatelský profil a pracovní nastavení; předvolby needitovat ani nemazat, aplikovat na
  pracovní nastavení, upravenou kopii uložit jako profil; bez kopií při každém startu; ochrana neuložených změn.

### 1.7 E6 – trvalý pracovní seznam a výsledky (RH-074, kap. 10 zadání)

- Po zavření záložky nebo restartu najít pracovní plochu ve smysluplném stavu: seznam, pořadí, identita, technické
  údaje, poslední výsledky, skutečné výstupní cesty, stavy a diagnostika, údaje o URL zdrojích; posoudit výběr a
  rozložení; žádná obecná obnova všech záložek.
- Samostatný verzovaný pracovní stav oddělený od nastavení, profilů, náhledů, cache a aktivních úloh; Storage a
  bezpečné dokumentové ukládání; žádné dekódované obrázky ani snapshoty podkladů v JSON; žádná neomezená historie
  (RH-039 zůstává širším požadavkem).
- Ukládání průběžné s omezením frekvence, atomické, odolné proti přerušení a neplatnému dokumentu, diagnostikovatelné,
  bez tiché ztráty, s ochranou před souběžnými zapisovateli.
- Obnovení bez automatické konverze či stahování, bez blokování UI a synchronního dekódování; postupná validace.
- Chybějící, přesunuté, přejmenované, změněné či nedostupné zdroje zůstanou se stavem; kontrola, odebrání, případně
  nová cesta; historický výsledek po změně zdroje není aktuální.
- Přerušené dávky po restartu nepůsobí aktivně; žádný úspěch z pouhé existence souboru; nejistá publikace bez
  automatického retry; o novém zpracování rozhoduje uživatel.
- Záloha: posoudit vztah k RH-050, zachovat rozlišení konfigurace, uživatelských a provozních dat, cache a dočasných
  souborů; objemná obrazová data do standardní zálohy nezahrnovat; nepředstírat přenos dat, která záloha neobsahuje.
- Úklid jen spravovaného úložiště Prismu, nikdy souborů v seznamu, aktivní dávce, náhledu nebo opakování; odebrání
  položky nemaže externí originál; jednoznačná retence.

### 1.7a IC-E6.1 – opravy po review E6 (zadání 9. 12. 2026)

Výchozí commit `0ff4a2e`; zachovat schválenou architekturu a funkční rozsah IC-E6, nezahajovat IC-E7, neměnit verze,
neslučovat do `main`. Nálezy k prověření a vyřešení:

- **E6-R01** Optimalizace beze změny obsahu v `PrismWorklistStore.Save` nesmí dovolit úklid nad zastaralou revizí.
  Kontrolu revize, publikaci a mazání koordinovat; při konfliktu nebo nejasnosti nic nemazat.
- **E6-R02** Umístění v `downloads\` není důkaz vlastnictví. Minimální bezpečný záznam vlastnictví; ověřit skutečné
  cesty, přesměrování a identitu, chránit cizí data, neidentifikované soubory ponechat.
- **E6-R03** Ochrana stažených zdrojů potřebných k obnově poškozeného seznamu musí přetrvat restart i znovuotevření;
  nový platný seznam není souhlas se smazáním dřívějších dat.
- **E6-R04** Zastaralý snímek `CanClean`: úklid nesmí odstranit zdroje potřebné pro právě zahájený import, stahování
  nebo jiný proces; ochranná lhůta nenahrazuje koordinaci.
- **E6-R05** Viditelné oznámení selhání ukládání včetně posledního zápisu při zavření; odlišit dokončení pracovníka od
  úspěšné publikace; zachovat ochranu před cizí změnou.
- **E6-R06** Pořadí spuštění dávky a publikace záznamu o startu: odstranit nebo bezpečně ošetřit okno, kdy mohou vznikat
  výstupy a uložený seznam o nich neví; žádné blokující I/O na UI vlákně.
- **E6-R07** Opravit slité řádky technických údajů v úplném detailu.
- Cílené regresní testy (konflikt revize s nezměněným snímkem, cizí soubory v `downloads\`, restart po poškozeném
  seznamu, souběh úklidu a importu, selhání posledního zápisu), ostatní testy podle AGENTS.md; aktualizovat tento
  dokument; aktuální Release win-x64 do `artifacts/current`; zachovat logy a snímky IC-E6 do uzavření review; commit
  a push do pracovní větve.

### 1.7b IC-E6.2 – závěrečná korekce po review (zadání 9. 12. 2026)

Výchozí commit `e224f61`; bez změny verzí, merge do `main` a zahájení IC-E7.

1. **R06** Při trvale zablokovaném ukládání pracovního seznamu vyžadovat před spuštěním dávky bez trvalého záznamu
   explicitní potvrzení uživatele; práci v této situaci zachovat, ale ne bez vědomého souhlasu.
2. **R02** Prověřit doplnění SHA-256 do evidence vlastněných stažených souborů po vzoru `LocalBackupFile`; při mazání
   ověřit obsah přes stejný chráněný handle. Starší záznamy bez dostatečných důkazů vlastnictví nesmějí umožnit
   nebezpečné mazání. Odmítnout neplatné nebo nulové ID souboru.
3. **R05** Oznámení neúspěšného posledního zápisu skutečně zobrazit před ukončením aplikace, ne jen zařadit do fronty UI;
   zachovat možnost aplikaci ukončit.

Doplnit cílené testy, regrese podle AGENTS.md, aktualizovat tento dokument, Release win-x64 do `artifacts/current`,
commit a push do pracovní větve.

### 1.8 E7 – vyhledávání, filtry a kontextové akce (RH-075, RH-076, kap. 11 a 12 zadání)

- Vyhledávání podle názvu, cesty, přípony či formátu (posoudit výsledné názvy a chyby); nemění seznam, pořadí ani
  identitu; vymazání obnoví pohled se zachováním ostatních filtrů.
- Stavové filtry: vše, čekající, dokončené, s varováním, chybové (návrat „jen chyby“), nedostupné zdroje; stavy podle
  skutečného výsledkového modelu.
- Kombinace hledání a filtru; počty všech, zobrazených a vybraných; filtr nesmí nepozorovaně změnit rozsah dávky;
  rozlišit celý seznam, vybrané a zobrazené položky.
- Výkon u tisíců položek bez přestavby celého modelu po každém znaku, bez náhledů, dekódování a sítě při filtrování.
- Kontextové akce: otevřít originál, zobrazit originál v Průzkumníku (s označením souboru), otevřít výsledek, zobrazit
  výsledek v Průzkumníku, kopírovat cestu, název, případně URL; bez závislosti na UI Pathfinderu; chybějící soubor,
  nedostupná či síťová složka, neplatná cesta, nepublikovaný výsledek, nejistá publikace; nic se nespouští jako
  nekontrolovaný příkaz.

### 1.8a IC-E7 – vyhledávání, filtrování, rozsah dávky a kontextové akce (zadání 9. 12. 2026)

Výchozí commit `539514c` (IC-E6, IC-E6.1 a IC-E6.2 prošly nezávislým review a byly přijaty). Bez změny verzí, merge do
`main`, zahájení IC-E8 bez review a schválení a bez neschválených funkcí mimo rozsah.

1. **Vyhledávání a filtrování (RH-075, K-06):** pole hledání v pracovní ploše; hledání podle názvu a cesty; filtry podle
   vlastností obrázků a stavů zpracování podle kap. 1.8; kombinace hledání a filtrů; snadné vymazání a obnovení; počty
   všech, filtrovaných a vybraných položek; plynulost u rozsáhlých seznamů. Filtrování nemění pracovní seznam, data,
   výsledky ani evidenci vlastnictví.
2. **Rozsah dávky:** Vše / Vybrané / Filtrované; rozsah viditelný před spuštěním včetně počtu způsobilých zdrojů; náhled
   plánu i skutečné spuštění používají stejnou logiku výběru zdrojů; zachovat validaci, retry, pořadí, číslování,
   mapování kořenů, kolize a pravidla nejisté publikace. Prázdný rozsah nesmí automaticky přejít na celý seznam. Při
   spuštění vznikne neměnný snímek rozsahu; pozdější změna filtru běžící dávku neovlivní.
3. **Výběr:** podle identity položky, ne indexu; hledání, filtr ani řazení výběr nežádoucím způsobem nemění;
   srozumitelně vyřešit výběr částečně skrytý filtrem; ověřit kompatibilitu s pracovním seznamem IC-E6; případné
   rozšíření kontraktu verzovat a zabezpečit.
4. **Kontextové akce (RH-076, K-07):** otevřít původní soubor; zobrazit originál v Průzkumníku s označením souboru;
   kontextová nabídka pracovního seznamu; navázat na stávající akce skutečných výstupních souborů a složek; prověřit
   infrastrukturu Pathfinderu nebo sdílených služeb bez duplicitní implementace a bez přímé závislosti mezi moduly;
   ošetřit chybějící, přesunuté a nedostupné soubory; akce nesmějí automaticky spustit konverzi, stahování ani změnit
   zdrojová data.
5. **Bezpečnost:** zachovat mechanismy IC-E6.1 a IC-E6.2 (ochrana revizí, evidence vlastnictví s SHA-256, koordinace
   úklidu, záznam startu před výstupy, souhlas s dávkou bez záznamu, oznámení neuloženého zápisu, ochrana externích
   originálů a publikovaných výsledků). Filtrování nebo skrytí položky ji neodstraní ze seznamu, evidence ani úložiště.
6. **UI a testy:** vizuální systém Prism/RadimNexus; ověřit světlý a tmavý motiv, kompaktní rozložení, klávesnici,
   kontextové nabídky a čitelnost rozsahu; cílené testy nových funkcí a interakcí s IC-E6; ostatní regrese podle
   AGENTS.md.
7. **Předání:** aktualizovat tento dokument a dotčenou dokumentaci (rozhodnutí, testy, omezení, stav předání); Release
   win-x64 do `artifacts/current`; zachovat logy a snímky pro závěrečnou kvalifikaci; commit a push do pracovní větve.

### 1.8b IC-E7.1 – cílené dokončení po review (zadání 9. 12. 2026)

Výchozí commit `c95739e`; E7 je architektonicky přijato. Bez změny verzí, merge do `main` a zahájení IC-E8.

1. **E7-R01 – synchronizace čekajícího hledání:** prověřit souběh debounce (200 ms) a okamžité akce; před vytvořením
   rozsahu dávky, kontrolou plánu a akcemi závislými na filtrovaném seznamu zajistit konzistenci textu hledání,
   použitého filtru, zobrazených položek a výběru (zvlášť odebrání, přejmenování výběru, retry). Test skutečné změny
   textového pole bez čekání na debounce s okamžitou akcí (ne jen `SetSearch`). Debounce při psaní zachovat.
2. **E7-R02 – cílová položka kontextové nabídky:** ověřit pravé kliknutí na jiný řádek, vícenásobný výběr, kliknutí do
   prázdné plochy a otevření nabídky klávesnicí; akce nad jedním souborem musí jednoznačně odpovídat zamýšlené položce.
3. **E7-R03 – skutečná systémová kvalifikace bez háčku:** otevření originálu a skutečného výsledku, označení obou
   v Průzkumníku, otevření existující rodičovské složky u chybějícího souboru; cesty s mezerami, diakritikou a běžnými
   speciálními znaky; syntetická data. Co prostředí neumožní ověřit, zapsat jako zbývající ruční kvalifikaci.

Zachovat mechanismy IC-E6 až IC-E6.2; regrese podle AGENTS.md; aktualizovat tento dokument, Release win-x64 do
`artifacts/current`, commit a push.

### 1.8c IC-E8 – závěrečná kvalifikace etapy IC-E (zadání 9. 12. 2026)

Výchozí commit `84e5214`; IC-E0 až IC-E7 včetně IC-E6.1, IC-E6.2 a IC-E7.1 přijaty, review IC-E7.1 bez blokujících
nálezů.

1. Kvalifikovat E1–E7 včetně vzájemných interakcí.
2. Integrované scénáře se syntetickými daty: místní a URL import, filtrování, výběr, nastavení konverze, náhled plánu,
   dávka, otevření výsledku; grafický ořez, grafické operace, cílová velikost, šablona názvu, skutečný výstup; uložení
   předvolby, změna pracovního nastavení, zavření modulu, restart aplikace; obnova seznamu včetně historie, původu URL
   a skrytého výběru; přejmenování zdrojů, filtrování, změna řazení, číslování a konverze; přerušená a zrušená dávka,
   retry, chybějící zdroje, kolize, neurčitá publikace.
3. Bezpečnostní kvalifikace: ochrana revizí seznamu, nečitelných a novějších dokumentů, evidence vlastnictví se SHA-256,
   mazání ověřeným handlem, koordinace úklidu, importu, stahování a přejmenování, ochrana externích originálů
   a publikovaných výsledků, trvalý záznam startu dávky, výslovný souhlas s dávkou bez záznamu, viditelné oznámení
   selhání uložení, konzistence čekajícího hledání, výběru a rozsahu akcí. Žádná další paralelní bezpečnostní
   infrastruktura.
4. UI: světlý a tmavý motiv, kompaktní a standardní rozložení, relevantní DPI, čitelnost, kontextové nabídky
   a zkratky, přepínání a znovuotevření záložek, chování za běžících operací; využít platné dřívější důkazy, nové jen
   podle potřeby.
5. Systémová integrace: důkazy `--prism-shell-live` s rozlišením všech pěti dílčích kontrol (VERIFIED/NOT VERIFIED;
   souhrn 1/1 nestačí); dopady sdíleného `RadimHub.Controls.ShellLocations`; kompatibilita se Shell, Storage, Profiles,
   Backup a ostatními moduly.
6. Testy podle AGENTS.md; odlišit nové testy, převzaté platné výsledky, neověřené scénáře, skutečné chyby a omezení
   prostředí; znovu posoudit dřívější environmentální selhání; bez zbytečných plošných regresí (úplná kvalifikace
   Prismu je IC-F).
7. Dokumentace: PRISM_IC_E, PRISM_AUDIT, ROADMAP a dotčené uživatelské a architektonické dokumenty; skutečný stav všech
   požadavků IC-E včetně RH-070, RH-073 až RH-076; zachovat novější dokumentační změny z `main`, nepřepisovat
   nesouvisející plánování a schválené priority; přehled omezení, technického dluhu a otevřených bodů pro IC-F.
8. Zřejmé drobné vady v rozsahu IC-E opravit s testem; při zásadním architektonickém problému, riziku ztráty dat nebo
   překročení rozsahu se zastavit. Release win-x64 do `artifacts/current`, ověřit identitu sestavení a zapsat commit;
   zachovat logy, snímky a důkazy; commit a push do pracovní větve. Neměnit verze, žádný merge do `main`, IC-F až po
   nezávislém review a schválení. Na závěr doporučení GO / NO-GO pro uzavření IC-E.

### 1.9 UI, kvalifikace, dokumentace a organizace (kap. 13, 15–20 zadání)

- Desktopový charakter, MODULE_DESIGN_GUIDELINES, společné prvky, tokeny, oba motivy, DPI, klávesnice, hustota,
  přístupnost; přehledná plocha bez řady tlačítek (hlavní akce, kontextové nabídky, seskupené příkazy, panely,
  zkratky); nerozbít nemodální rozšířená nastavení a Použít/Zrušit; bez zbytečných potvrzení, u destruktivních
  operací výslovné rozhodnutí.
- Kvalifikace podle AGENTS.md (náhled, ořez, pojmenování, přejmenování, URL, pracovní seznam, filtry, regrese
  dotčených komponent podle diffu, vizuální kontrola); testy neoslabovat; kompletní kvalifikace Prismu v IC-F.
- Aktualizovat PRISM_IC_E, PRISM_AUDIT, ROADMAP, IMAGE_PROCESSING_ARCHITECTURE, IMAGE_CONVERTER_USER_GUIDE,
  SETTINGS_PROFILES_BACKUP; přesně evidovat stav RH požadavků.
- Schváleno: implementace IC-E, dokumentace, průběžné commity a push na `feature/prism-modernization`, aktualizace
  `artifacts/current` po dokončení. Neměnit verze, žádný merge do `main`, žádný force push. Zastavit se při zásadním
  architektonickém konfliktu, riziku ztráty dat nebo potřebě překročit rozsah. Novější dokumentační commity v `main`
  (Mastermind `28436aa`, `2a26256`, `812ab02`) nesynchronizovat; při finální integraci nesmí být ztraceny.
- Finální Release win-x64 framework-dependent do `artifacts/current` podle existujícího postupu, shoda s finálním
  produkčním commitem; self-contained distribuce jen evidovat (IC-F nebo samostatné rozhodnutí); izolovaná testovací
  data, žádná migrace skutečných uživatelských dat.
- Mimo rozsah: IC-F, perceptuální podobnost, RH-039, RH-041, ADX, InfoCenter, System Tray, Scribe, nové moduly;
  K-01, K-02, K-08, K-09, K-10 v backlogu; otevřené body IC-F zůstávají (souhrnná paměť souběžných dávek s grafikou,
  snapshoty v programovém PrismConversionSession, závěrečná kompatibilita a kvalifikace, známá omezení). Žádné
  nefunkční placeholdery. Po dokončení výstupní report (kap. 20 zadání), zastavení a předání k review; pořadí
  IC-E → IC-F → ADX → System Tray → Scribe.

## 2. Výchozí analýza (E0)

### 2.1 Engine

- **Konverze** (`ImageProcessor.ConvertPageAsync`): preflight, dekódování, orientace, sRGB, pipeline
  (`ImageEditPipeline.Apply`) nebo pevné trim → resize, metadata, kódování, případně `EncodeToTarget` (cílová
  velikost). Výstup do libovolného streamu; nic nepublikuje. Na tomto vstupu lze postavit výsledkový náhled bez
  paralelního algoritmu: stejné volání do paměti, pak bezpečné dekódování vlastního výstupu do omezeného PNG.
- **Náhled zdroje** (`ImageSourceCatalog.ReadPreviewAsync`) dnes dělá právě to pro originál: PNG vměstnaný do
  640 × 420 px. Pro 1:1 je potřeba nastavitelná horní mez rozlišení.
- **Plánování dávky** (`BatchPlan.Create`): výstupní název je pevně `původní název + přípona formátu`
  (`PlannedSource.Requested`); `OutputPlanner.FindConflicts`/`Assign` pak v pořadí dávky hledají a rezervují konflikty.
  Šablona názvu se proto zapojí do jediného místa výpočtu požadovaného názvu a zbytek (kolize, rezervace, publikace)
  zůstává beze změny. Dry run potřebuje `Assign` bez rezervací.
- **Predikce rozměrů** (`ImageEditPipeline.PredictSize`) vrací null u kroků závislých na pixelech (bílý a automatický
  ořez); cílová komprese může rozměry zmenšit jen s povoleným zmenšením.
- **Vícestránkový TIFF** do jednotlivých souborů přidává k plánovanému názvu `-p001`.
- **Předvolby** `ImageConversionPresets.ProductPhoto` (JPEG 90, bílý ořez 250/2, vměstnat 1000 × 1000 px) a
  `EnergyLabel` (JPEG 80) existují jen v enginu; Prism je nepoužívá.

### 2.2 FileNaming a ImageDownloading

- `RadimHub.FileNaming` (bez verze a CHANGELOG) obsahuje jen produktový plánovač `ImageNamePlanner` (Synapse,
  ImageDownloading): syntaxe `{EAN}`, `{SKU}`, `{Custom:x}`, čištění komponenty názvu (`Component`: neplatné znaky,
  rezervovaná jména, tečky a mezery, NFC, délka). Obecné proměnné (název, počítadlo, datum, rozměry) chybí.
- `ImageDownloadEngine` (Synapse) stahuje dávku URL do kořenové složky s pojmenováním přes `ImageNamePlanner`
  (`{Custom:…}` umožní obecný název), kolizní politikou, limity, kontrolou formátu, SHA-256 a deduplikací v rámci
  dávky; originál zachová (`PreserveOriginal`). Přijímá i formáty, které Prism nečte (SVG, ICO, HEIF).

### 2.3 Prism

- Seznam (`ConverterWorkspace`, virtuální `ListView`) drží `ImageSourceItem` a výsledky `_outcomes` po cestě; filtr
  a hledání byly odstraněny v 0.3.0 (U-13), uživatelský návod je zastaralý.
- Náhled zdroje je jediná bitmapa bez zoomu (`ConverterPreview`), generace a rušení přes `WorkspaceJobs`; F-06
  (rušení a uvolnění náhledu) platí.
- Rozšířená nastavení jsou nemodální panel s pracovním konceptem (`_settings.Settings`) a použitým nastavením
  (`Committed`); dávka startuje z použitého (IC-C).
- Pracovní stav `workspace.json` (Storage `DocumentFile`, revize, blokace při cizí změně) obsahuje koncept, parametry
  dávky a rozložení náhledu; seznam souborů a výsledky se neukládají.
- „Otevřít výstup“ otevírá složku přes `explorer.exe`; společná služba pro označení souboru v Průzkumníku neexistuje.

### 2.4 Závěry

- Žádná z požadovaných funkcí nemá v repozitáři druhou implementaci, kterou by bylo třeba sjednotit; navazuje se na
  existující body uvedené výše.
- Nejrizikovější části: samostatné přejmenování (mění originální soubory), pojmenování s proměnnými závislými na
  výsledku a obnova seznamu po restartu (přerušené dávky, nejistá publikace).

## 3. Architektonická rozhodnutí

### 3.1 Výsledkový náhled (E1)

- Engine dostane veřejné API náhledu (`ImagePreviewRenderer` v ImageProcessing, bez UI): pro zdrojový soubor a snapshot
  nastavení provede **skutečnou konverzi do paměti** stejnou cestou jako dávka (`ConvertPageAsync`, první stránka) a
  zakódovaný výstup bezpečně dekóduje zpět do omezeného PNG. Zobrazené pixely jsou tedy pixely skutečně zakódovaného
  souboru (včetně ztrátové komprese, pozadí JPEG a cílové velikosti). Velikost zakódovaného výstupu je přesná pro daný
  snapshot a plné rozlišení – náhled nikdy nekóduje zmenšenou kopii.
- Zobrazovací PNG má horní mez rozlišení (`ImagePreviewRequest.DefaultDisplayPixels` = 4 Mpx); větší výsledek se
  pro zobrazení zmenší a náhled to uvádí (1:1 pak není pixelově přesné a je tak označeno). Originál se vykresluje
  stejnou cestou bez úprav. Mez 4 Mpx vychází z paměťového limitu enginu 192 MiB: při 16 Mpx se zdroj 24 Mpx
  s cílovým obrazem nevešel do paměti, pixel cache přešla na disk a náhled trval desítky sekund (měřeno v E1;
  při 8 Mpx 8 s, při 4 Mpx asi 4 s originál a 5 s výsledek JPEG, UI bez prodlev nad 110 ms).
- Rychlý a přesný režim: bez cílové velikosti je náhled vždy přesný (jedno kódování). S cílovou velikostí automatický
  náhled kóduje jen jednou při nejvyšší povolené kvalitě a je výslovně označen jako odhad; přesný přepočet (celé
  hledání kvality) spouští uživatel tlačítkem.
- Vstup kroku pro editor ořezu: pipeline zkrácená před zvolený krok (podle stabilního ID), bezztrátově (PNG), bez
  následujících kroků.
- Prism: náhled běží přes `WorkspaceJobs` (interní úloha, ne TaskService), s debounce, generací, zrušením zastaralé
  práce a jednou aktivní úlohou; podklady se rozlišují ze snapshotu knihovny jako u dávky.
- Prohlížeč `PrismCompareView`: režimy Originál, Výsledek, Vedle sebe a Posuvník (dělicí čára). Vedle sebe sdílí
  relativní zoom a normalizovanou polohu; 1:1 znamená skutečné pixely v každém panelu. Dělicí čára je jen pro
  stejný poměr stran (tolerance 1 %), jinak se zobrazí vedle sebe – překrytí různých geometrií by klamalo.
- Zdroj výsledku: použité nastavení (dávky), rozpracované nastavení otevřeného panelu (bez použití) nebo publikovaný
  soubor poslední konverze. Text pod náhledem odlišuje přesné, odhadované a jen předpokládané hodnoty.

### 3.1a Grafický editor ořezu (E2)

- Integrovaný do výsledkového náhledu (žádný samostatný dialog): tlačítko „Upravit výřez v náhledu“ u vybraného
  ručního ořezu (okraje nebo obdélník) přepne náhled na **vstup kroku** (`ImagePreviewKind.StepInput`, předchozí
  zapnuté kroky skutečným enginem, následující kroky ne) a nad něj položí `PrismCropOverlay`.
- Editor mění stejný `CropOperation` konceptu podle stabilního ID (`ConverterSettingsPanel.SetDraftCrop`) jako
  numerický editor; obě strany se navzájem sledují. Použít/Zrušit panelu rozhodují i o ořezu, Zrušit ho vrací.
- Geometrie patří enginu: `CropGeometry.Area` (oblast, kterou konverze skutečně vyřízne, s validací a zaokrouhlením
  IC-C) a `CropGeometry.FromArea` (hodnoty téhož režimu a jednotky, které vyříznou přesně danou oblast; procenta
  s nejmenším počtem desetinných míst 2–6, který pixely reprodukuje). Do 10 000 px stačí vždy 2 desetinná místa;
  numerický editor zobrazuje 2 místa, přesnější hodnotu ale zachová, dokud se pole nepřepíše ručně.
- Souřadnice editoru jsou vždy skutečné pixely vstupu kroku nezávisle na zoomu, posunu, DPI, letterboxingu a
  zmenšeném zobrazení; obraz začíná na celém pixelu zařízení, takže vykreslení a souřadnice se shodují.
- Poměr stran: volný, zamknout současný, předvolby a vlastní; Shift při tažení zamkne současný tvar. Poměrový ořez
  (kotva) nemá volnou oblast – editor ho jen zobrazí.
- Klíč náhledu vstupu kroku obsahuje jen kroky před ním, takže úprava ořezu vstup znovu nepočítá.
- Absolutní pixely: panel i informace pod náhledem upozorňují, že platí pro všechny obrázky stejně, a nabízejí
  procenta; u menšího obrázku editor oblast nevymýšlí a ukáže důvod (výřez přesahuje). Parametry po položkách nevznikají.
- Prostor: editor rozbalí náhled na celou výšku pracovní plochy; na úzké ploše (panel by ji celou zakryl) se panel
  během úpravy dočasně skryje a „Hotovo“ (nebo Esc v náhledu) ho vrátí; koncept zůstává otevřený.

### 3.2 Šablony názvů (E3)

- FileNaming dostane obecný `FileNameTemplate` (parsování, validace, expanze) se stejnou syntaxí složených závorek
  jako produktové šablony; `ImageNamePlanner` zůstává beze změny chování (Synapse).
- Proměnné `{Name}`, `{Extension}`, `{Format}`, `{Counter}`, `{Date}`, `{Width}`, `{Height}`; počítadlo s počátkem a
  počtem číslic; deterministické podle pořadí položky v připravené dávce (pořadí se při retry přenáší).
- `{Width}`/`{Height}` jen tam, kde jsou rozměry předem známé (predikce pipeline a cílová komprese bez zmenšení).
  Pro kroky závislé na pixelech se šablona odmítne před dávkou s vysvětlením (bez pozdního dokončení názvu – zachová
  plánování a rezervace před konverzí beze změny).
- Šablona tvoří jen název souboru bez cesty; přípona vždy podle výstupního formátu; výsledek prochází validací
  komponenty názvu (neplatné znaky, rezervovaná jména, tečky a mezery, délka).
- Upřesnění při implementaci (E3):
  - `ImageBatchSettings.Naming` (`ImageOutputNaming`: šablona, počátek, počet číslic, datum) je volitelné; `null`
    zachovává dosavadní názvy beze změny cest enginu. `ImageBatchInput.Ordinal` nese pořadí položky.
  - `{Width}`/`{Height}` se odmítnou při zapnutém ořezu bílých okrajů nebo automatickém ořezu a u cílové velikosti se
    zmenšováním; jinak se rozměry předpovídají z inspekce zdroje (inspekce se pro takovou šablonu spustí vždy).
  - Pořadové číslo v Prismu odpovídá pořadí v seznamu tak, jak je zobrazen (aktuální řazení), ne pořadí importu ani
    dokončení. Datum `{Date}` se určí při spuštění dávky. Retry přenáší pořadí i datum z původní dávky
    (`ImageBatchCsvRow.Ordinal`, datum v uloženém snímku nastavení); chyby z dávek s různým datem se při šabloně
    s `{Date}` neopakují společně.
  - Číslování kolizí (` (1)`) zůstává samostatné a řídí ho volba „Při shodě názvů“; šablona bez `{Name}` a `{Counter}`
    v panelu upozorní, že všechny výstupy dostanou stejný název.
  - Profil: volitelné `Output.Naming` (`ConverterNaming`) se ukládá jen pro jinou než výchozí šablonu, takže profil bez
    šablony je beze změny a starší sestavení profil se šablonou odmítne (neznámý člen), místo aby ji tiše ignorovalo.
    Datum se do profilu neukládá.

### 3.3 Samostatné přejmenování (E3)

- Plán a provedení v modulu Prism nad šablonou FileNaming; nikdy nepřepisuje (přesun bez nahrazení), kontrola identity
  a změn zdroje proti plánu, řetězce v topologickém pořadí, cykly přes jednoznačně pojmenovaný dočasný název ve stejné
  složce se zotavením; výsledky po položkách se skutečnou cestou. Operace je označena jako neatomická.
- Upřesnění při implementaci (E3):
  - Pravidlo `FileRenameRule` (FileNaming): šablona → nahrazení → předpona a přípona názvu → velikost písmen (cs-CZ) →
    validace komponenty; přípona souboru zůstává. `{Width}`, `{Height}` a `{Format}` se odmítnou (obsah se nemění).
  - Plán (`PrismRenamer.Plan`) blokuje: stejný nový název pro více souborů (žádné automatické číslování), existující cíl,
    který neodchází, chybějící soubor, symbolický odkaz a jiný bod znovuzpracování, neplatné pravidlo. Změna jen
    velikosti písmen je povolená.
  - Provedení (`PrismRenamer.Execute`) ověří délku a časy souboru proti plánu, přesouvá bez nahrazení, cykly řeší
    dočasným názvem `~prism-rename-…` ve stejné složce; při selhání vrací původní název, a když to nejde, hlásí dočasný
    název. Zrušení dokončí rozpracovaný cyklus a další soubory přeskočí.
  - Dialog „Přejmenovat soubory…“ (nabídka Další) přepočítá plán z disku před provedením a zastaralý plán odmítne,
    teprve potom žádá potvrzení. Po provedení je pravidlo zamčené; seznam, výběr a výsledky dávky sledují skutečné nové
    cesty. Pořadová čísla podle zobrazeného pořadí seznamu.

### 3.3a Náhled plánu dávky (E4)

- Engine: `ImageBatchEngine.PreviewAsync` projde stejné plánování jako dávka (`BatchPlan.Create` s validací nastavení,
  kontrola výstupních složek bez vytváření, inspekce všech zdrojů, názvy podle šablony, `OutputPlanner`) a vrátí
  `ImageBatchPreview` s položkami `ImageBatchPreviewItem` (plánovaná cesta, výsledek `BatchPreviewOutcome`, kolize,
  předpokládané rozměry, počet stránek, problém). Žádný druhý plánovač: `OutputPlanner.Assign` má režim bez rezervací
  (`reserve: false`), který rozhoduje stejně, ale nic nerezervuje; výchozí cesta dávky je beze změny.
- U politiky Dotázat se náhled hlásí kolize jako dotazy (rozhodne uživatel při spuštění). Rozměry po ořezu podle obsahu
  jsou neznámé s vysvětlením, u cílové velikosti se zmenšením je uvedeno, že se mohou zmenšit.
- Prism: `PrismConversionService.PreviewAsync` použije stejný engine, stejné mapování politiky a stejné načtení
  grafických podkladů jako konverze (chybějící podklad je chyba plánu). Pracovní plocha skládá požadavek společnou
  metodou s dávkou (`PrepareBatch`, `ComposeBatch`: zdroje, validace, pořadí, datum šablony) a spouští kontrolu jako
  sledovanou úlohu. Dialog umí spustit dávku; dávka plánuje znovu a plán ze změněného nastavení nebo seznamu nespustí.
- Náhled přejmenování (RH-042 pro přejmenování) je plán dialogu E3, přepočítávaný při změně pravidla a ověřovaný před
  provedením.

### 3.3b Import z URL a tovární předvolby (E5)

- Stahování provádí výhradně existující `ImageDownloadEngine` (RadimHub.ImageDownloading) beze změny: jeho síťová
  politika (jen https, http jen s povolením, žádné privátní ani místní adresy), přesměrování, limity velikosti, rozměrů
  a počtu, souběh, kontrola formátu, bezpečné dekódování a deduplikace. Prism jen sestaví požadavky
  (`PrismUrlImport`), nic nestahuje sám, neprohledává stránky a nic staženého nespouští. Jediná změna knihovny je
  `InternalsVisibleTo` pro testy Prismu (testovací transport místo sítě).
- Nastavení enginu pro Prism: originál beze změny (`PreserveOriginal`), název `{Custom:Name}` bez číslování, kolize
  názvů `Unique` (číslování), všechny adresy jedné skupiny s `GalleryDuplicatePolicy.SkipIdentical`: stejný obsah
  z více adres se uloží a přidá jednou, opakovaná adresa se stáhne jednou.
- Spravované úložiště: `downloads\<yyyyMMdd-HHmmss>-<id>\` v datové složce Prismu, jedna nová podsložka pro každé
  stažení, takže stejné názvy z různých stahování nikdy nekolidují. Podsložka, která zůstane prázdná, se hned odstraní;
  jinak Prism ve spravovaném úložišti nic nemaže (úklid podle pracovního seznamu je E6). Úložiště není součástí
  standardní zálohy (`ImageConverterTransfer` zálohuje jen workspace, profily a podklady).
- Kategorie souborů: externí soubor uživatele (`Origin` null), stažený spravovaný zdroj (cesta v `downloads\`, původ
  v `_origins`), dočasný soubor enginu (staging, uklízí engine) a publikovaný výsledek konverze. Dávka odmítne ukládat
  výsledky vedle stažených zdrojů i do spravovaného úložiště, aby výsledky uživatele nikdy nepatřily úklidu úložiště.
- Názvy: poslední segment cesty adresy bez dotazu a přípony, dekódovaný a očištěný od nepovolených znaků, nejvýše 80
  znaků; bez použitelného názvu `obrazek-N` (N = řádek). Přípona odpovídá skutečnému formátu podle obsahu.
  Rezervované názvy Windows řeší `ImageNamePlanner`.
- Adresy se zobrazují a uchovávají jen ve tvaru schéma, server, port a cesta; uživatelské jméno, heslo, dotaz
  a fragment (typicky přístupové klíče) se nezobrazují, neukládají ani nezálohují; dotaz naznačí „?…“. Diagnostika
  enginu obsahuje jen kódy a autoritu.
- Stažení běží jako sledovaná úloha (`WorkspaceJobs.Start`, panel úloh) s průběhem a zrušením; zavření dialogu během
  stahování ho zruší a počká na skutečné dokončení. Úspěšné soubory se přidají běžným importem (stejná inspekce
  a deduplikace jako u souborů). Formát, který engine přijme, ale Prism nepřevádí (SVG, ICO, HEIF), se hlásí jako
  selhání a do seznamu se nepřidá.
- Předvolby: `ImageConversionPresets.ProductPhoto` a `EnergyLabel` beze změny parametrů (popis se čte z definice).
  Jsou pevné v kódu, nelze je upravit ani odstranit a nevytvářejí profil ani kopii při startu. Použití nahradí jen
  konverzi pracovního nastavení (formát, kvalita, ořez bílých okrajů, rozměry; kroky úprav se vrátí do výchozího
  pořadí, cílová velikost se vypne); výstup, šablona názvu a kolize zůstávají. Nastavení mimo profil nebo neuložené
  změny profilu nahradí až po potvrzení. S připojeným profilem vzniknou neuložené změny, které uživatel uloží, uloží
  jako nový profil, nebo zahodí; stav profilu ukazuje, že nastavení odpovídá tovární předvolbě.

### 3.4 Pracovní seznam (E6)

- Samostatný dokument `worklist.json` v datové složce Prismu (Storage `DocumentFile`, verze formátu, revize, blokace
  při cizí změně), oddělený od `workspace.json`; jen metadata, žádná obrazová data; ukládání s omezením frekvence.
- Stažené zdroje ve spravovaném úložišti `downloads\` datové složky Prismu; maže se jen soubor, na který už nic
  neodkazuje. Pracovní seznam ani stažené soubory nejsou součástí standardní zálohy (provozní data).

Upřesnění implementace E6 (`PrismWorklist.cs`, `ConverterWorkspace.Worklist.cs`):

- **Dokument.** Formát `radimhub-imageconverter-worklist` verze 3 (od IC-E6.2, čte i verze 1 a 2), nejvýše 20 000 položek. Položka: cesta, kořen
  importu, délka a čas poslední změny zdroje při inspekci, technické údaje (formát, rozměry, bitová hloubka, alfa,
  orientace, barevný prostor, ICC, počet stránek), chyba inspekce (kód, text, detail), zobrazitelná adresa
  staženého zdroje a poslední výsledek (stav, skutečná výstupní cesta či stránky, požadovaný cíl, kód a text chyby,
  rozměry a velikost výsledku, splnění cílové velikosti, čas, délka a čas zdroje při výsledku, příznak
  `interrupted`). Dále výběr, řazení a evidence vlastních souborů Prismu ve spravovaném úložišti (`managed`:
  cesta, sériové číslo svazku, ID souboru, délka, od formátu 3 SHA-256 obsahu; `managedFolders`). Rozložení a nastavení zůstávají v `workspace.json`.
- **Čtení.** Striktní (`UnmappedMemberHandling.Disallow`, výčty jen jménem, úplné cesty, jedinečné cesty). Nečitelný
  dokument se nejdřív přesně zkopíruje vedle (`worklist.unreadable-*.json`, ověřeno porovnáním bajtů), pak začne
  prázdný seznam; bez kopie se nezapisuje. Novější verze se nečte ani nepřepíše. Cizí změna (revize) zablokuje
  zápis do konce relace s důvodem ve stavovém řádku. Prázdný seznam bez existujícího dokumentu se nezapisuje.
- **Zápis.** Snímek seznamu vzniká na UI vlákně (jen záznamy), kódování a atomický zápis běží na pozadí, vždy jen
  nejnovější snímek, nejvýše jednou za 2 s; před spuštěním a po dokončení dávky ihned; při zavření záložky a aplikace
  finálně (zavření na zápis čeká). Každý zápis vrací výsledek publikace (IC-E6.1): nezměněný obsah se nepřepisuje, ale
  za publikovaný platí jen tehdy, když soubor má stále revizi, kterou relace zapsala nebo načetla. Zápis používá sdílenou bránu obnovy přímo: reentrantní brána modulu by souběžný
  zápis z jiného vlákna odmítla a kolidovala by s ukládáním nastavení. Během zmrazení kvůli obnově se zápis odkládá.
- **Přerušená dávka.** Zdroje běžící dávky se ukládají jako `interrupted` (výsledek neznámý) a teprve skutečný
  výsledek je nahradí. Od IC-E6.1 se dávka spustí až po publikaci seznamu s těmito značkami (viz 3.4a, E6-R06). Pád nebo vynucené ukončení během dávky proto po obnově ukáže „Přerušeno · výsledek neznámý“.
  Při řádném ukončení aplikace během dávky se po jejím skončení (zrušení službou dávek) zapíší skutečné výsledky.
  Nic se automaticky neopakuje; o nové dávce rozhoduje uživatel. Nejistá publikace z dřívější relace blokuje dávku
  stejně jako v relaci, kdy vznikla (položku je nutné po ručním ověření odebrat).
- **Historické výsledky** (předpona „Dříve“) jsou jen informace: nespouštějí ani nepřeskakují práci, nejdou do CSV,
  retry ani výsledkového náhledu. Výsledek je označen jako neaktuální, když se zdroj od výsledku změnil (délka, čas),
  a „výstup chybí“, když výstupní soubor zmizel. Nová dávka historický výsledek položky nahradí.
- **Obnova a kontrola.** Obnova nic nedekóduje, nepřevádí ani nestahuje; seznam se zobrazí hned z uložených údajů
  a dostupnost zdrojů a výstupů se ověří na pozadí (`FileInfo`, `File.Exists`). Chybějící či nedostupný zdroj zůstane
  v seznamu se stavem, nezařadí se do dávky ani mezi chráněné zdroje (plán dávky by jinak odmítl celý seznam) a nové
  načtení ho vynechá. Během kontroly nelze spustit dávku ani plán. **Další → Zkontrolovat soubory** zopakuje
  kontrolu a dostupné zdroje znovu načte (inspekce enginem). Nová cesta pro přesunutý soubor se nenabízí: položku lze
  odebrat a soubor přidat znovu.
- **Spravované stažené zdroje** (pravidla od IC-E6.1, viz 3.4a). Soubor v `downloads\` existuje, dokud na něj
  odkazuje uložený seznam. Odstranit lze jen soubor, který Prism sám vytvořil a zapsal do evidence s identitou, a jen
  když na něj publikovaný seznam neodkazuje. Úklid běží po publikaci seznamu (při otevření Prismu s neprázdnou evidencí
  a po odebrání či vymazání položek se staženými zdroji), nikdy během stahování, načítání nebo dialogu přejmenování.
  Chrání se položky seznamu, jejich výstupy, stažené soubory na cestě do seznamu a náhled. Odkazy a spojení (junction)
  se nenásledují ani nemažou; odstraní se jen prázdné podsložky zapsané v evidenci. Externí originály ani výsledky
  v úložišti neleží (dávka do něj zapisovat odmítá), odebrání položky externí soubor nikdy nemaže.
- **Engine.** Aditivně `ImageSourceItem.LastWriteUtc` (čas zdroje při inspekci); stávající cesty beze změny.

### 3.4a Opravy IC-E6.1 (nálezy review E6)

| Nález | Příčina v E6 | Oprava |
| --- | --- | --- |
| E6-R01 | `Save` vrátil úspěch pro stejné bajty bez kontroly souboru; úklid pak běžel nad seznamem, který mezitím přepsal jiný zapisovatel. | `Save` vrací `WorklistSaveResult(Published, Changed, Error)`; nezměněný obsah ověří revizi souboru, cizí revize zablokuje úložiště. Úklid běží jen přes `PrismWorklistStore.CleanIfCurrent`: pod sdílenou bránou obnovy, zámkem úložiště a zámkem zapisovatele dokumentu (`.write.lock`) ověří, že úklid vychází přesně z naposledy publikovaného seznamu a soubor má stále jeho revizi; jinak nesmaže nic. |
| E6-R02 | Mazal se každý starý soubor v `downloads\`, na který nic neodkazovalo. | Evidence vlastních souborů ve formátu 2 (`ManagedFile`: cesta, svazek, ID souboru, délka), zapsaná hned po stažení (`ManagedFiles.Identify` přes handle bez následování odkazů). Mazání (`ManagedFiles.Delete`) otevře soubor handlem bez sdílení a bez následování reparse pointu, ověří běžný soubor s jediným názvem (bez hard linku), skutečnou (finální) cestu uvnitř úložiště bez odkazu či junction na cestě, shodu svazku, ID a délky, a smaže tentýž handle (`FileDispositionInfo`). Soubor bez záznamu, s jinou identitou, s dalším názvem nebo za odkazem zůstane; záznam cizího souboru se zahodí, takže se už nikdy nemaže. Složka se maže jen zapsaná, prázdná a bez odkazu. |
| E6-R03 | Ochrana po nečitelném seznamu platila jen v dané relaci. | Nečitelný seznam nemá evidenci, nový seznam začíná s prázdnou; soubory, na které mohl odkazovat, proto nejsou Prismu známé jako vlastní a neodstraní se v žádné další relaci. Stejně se nikdy nemažou soubory ze seznamů formátu 1 a z doby před E6.1. |
| E6-R04 | `CanClean` se vyhodnotil při snímku; import nebo stahování zahájené později úklid nezastavily, ochranná lhůta 10 min. | `PrismCleanupGate`: import (od spuštění do převzetí výsledku), stahování a dialog přejmenování drží bránu; každá změna seznamu posune verzi. Každé jednotlivé odstranění běží pod zámkem brány jen bez držitelů a při verzi snímku; jinak se úklid přeruší a zopakuje po dalším uložení. Lhůta 10 min zrušena. |
| E6-R05 | Chyba se ukázala až při dalším ukládání; selhání posledního zápisu při zavření nikdo neviděl; dokončení pracovníka se považovalo za uložení. | `Submit` vrací úlohu s výsledkem publikace (i pro snímek nahrazený novějším). Chyba v relaci se ukáže ve stavovém řádku hned po zápisu. Při zavření záložky i aplikace se čeká na výsledek posledního zápisu; neúspěch ukáže samostatné okno se zprávou (odeslané na UI vlákno, zavření nečeká a nikdy kvůli tomu neselže). Ochrana před cizí změnou zachována. |
| E6-R06 | Dávka se spustila a teprve pak se seznam se značkami `interrupted` uložil na pozadí. | Dávka se nejdřív složí, stav „spouští se“ (`BatchRunning`, zamčené úpravy, lze zrušit), snímek se značkami se publikuje na pozadí (UI vlákno neblokuje) a služba dávek se spustí až po úspěšné publikaci. Selhání zápisu start odmítne s důvodem; úložiště zablokované pro celou relaci (cizí změna, novější formát) start nezablokuje, stav uvede, že dávka není zaznamenaná. Zrušení nebo ukončení před startem nic nespustí; neúspěšný start značky vrátí dalším zápisem. Výsledek zápisu se na UI vlákno vrací výslovně (`WindowsFormsSynchronizationContext`), ne přes ambientní kontext. |
| E6-R07 | `Details` spojoval řádky znakem `\n`, víceřádkový TextBox detailu ho nezalomí. | `\r\n` v technických údajích i v panelu detailu. |

### 3.4b Korekce IC-E6.2

| Bod | Stav v E6.1 | Řešení |
| --- | --- | --- |
| R06 – souhlas s dávkou bez záznamu | Při trvale zablokovaném seznamu (cizí změna, novější formát, nečitelný bez kopie) se dávka spustila jen s poznámkou ve stavovém řádku. | Dávka se spustí jen po výslovném potvrzení (okno Ano/Ne, výchozí Ne) s vysvětlením, že se začátek ani výsledky nezapíší a přerušení po pádu nepůjde poznat. Ptá se před každou takovou dávkou: když je seznam zablokovaný už před startem, i když se zablokuje teprve zápisem záznamu o startu (cizí změna zjištěná při tomto zápisu). Bez souhlasu se nic nespustí; přechodné selhání zápisu dál start odmítne bez dotazu. |
| R02 – SHA-256 v evidenci | Identita = svazek, ID souboru a délka; obsah se neověřoval. | Formát 3: `ManagedFile.Sha256` (malá šestnáctková). Hash se při stažení počítá přes handle otevřený jen pro čtení bez sdílení zápisu. Mazání po vzoru `LocalBackupFile`: handle `GENERIC_READ | DELETE`, sdílení jen pro čtení, bez následování reparse pointu; ověří běžný soubor s jedním názvem, finální cestu, svazek, nenulové ID a délku, přečte obsah týmž handlem, porovná SHA-256 v konstantním čase a smaže týmž handlem. Záznam bez úplného důkazu (`Proven`: šestnáctkový svazek, šestnáctkové nenulové ID, SHA-256) nikdy nemaže – záznamy formátu 2 bez hashe se jen vyřadí z evidence a soubor zůstane. Nulové ID souboru (svazek bez ID) se nezaznamená ani nepřijme. SHA-256 je ve formátu 2 neplatný člen; neplatný hash ve formátu 3 dokument odmítne. |
| R05 – oznámení před ukončením | Oznámení se zařadilo do fronty UI a při ukončení aplikace se nemuselo zobrazit (smyčka zpráv končí s hlavním oknem). | `PrismNotice`: okno zprávy běží na vlastním vlákně v popředí (STA, `MessageBoxW` nahoře a v popředí), spuštěném ještě před dokončením zavírání. Zavírání na něj nečeká (limit 2 s pro moduly platí dál), ale proces neskončí, dokud ho uživatel nezavře. Platí pro zavření záložky i aplikace a pro relaci se zablokovaným seznamem, jejíž změny se neuložily. |

### 3.5 Vyhledávání, filtry, rozsah dávky a kontextové akce (IC-E7)

| Oblast | Rozhodnutí |
| --- | --- |
| Model pohledu | Hledání a filtry jsou jen pohled. `_items` (celý seznam) se nemění; `_sorted` je celý seznam v pořadí řazení, `_visible` jeho vyfiltrovaná část v řádcích virtuálního seznamu. Úhoz klávesy (po 200 ms pauze, Enter ihned) jen znovu vyfiltruje `_sorted`: neřadí, nečte soubory, nevytváří náhledy ani nepoužívá síť; porovnává jen údaje v paměti. Výsledky dávky, kontrola souborů a jiné změny seznamu filtr znovu použijí (položka může z pohledu odejít, např. dokončená z filtru Čekající). |
| Hledání | Bez ohledu na velikost písmen v názvu, celé cestě (složky), příponě a formátu zdroje, skutečném výstupu, textu stavu (včetně chyby) a zobrazitelné adrese URL staženého zdroje. Prázdné hledání ostatní filtry zachová. Esc v poli hledání ho vymaže, Ctrl+F do něj přejde, šipka dolů do seznamu. |
| Stavové filtry | Všechny stavy, Čekající, Dokončené, S varováním, Chybové, Nedostupné zdroje – podle výsledkového modelu: nejdřív výsledek aktuální relace, pak dřívější výsledek z pracovního seznamu. Chybové = `HasError` (chyba zdroje, nedostupný zdroj, chybový výsledek – dřívější „jen chyby“). Nedostupné = poslední kontrola zdroj nenašla (jsou i mezi chybovými). Čekající = bez chyby a bez konečného výsledku (nezpracované, v dávce, přerušené). Dokončené = dokončené bez varování. S varováním = dokončené s nesplněnou cílovou velikostí nebo s varováním enginu, přeskočené, zrušené a dřívější výsledek, jehož zdroj se od té doby změnil. Filtr podle vlastnosti obrázku: formát zdroje (nabídka z formátů v seznamu). |
| Počty | Souhrn pod seznamem: všechny položky, při aktivním filtru „zobrazeno N“, vybrané (u skrytých „N skryto filtrem, akce je nezahrnou“), chyby. Tlačítko Zrušit filtry je aktivní jen při aktivním filtru. |
| Výběr | Výběr patří položkám (cestám), ne řádkům. Řazení, hledání ani filtr ho nemění; vybraná položka skrytá filtrem zůstává vybraná a po změně filtru se znovu ukáže. Klepnutí do zobrazených řádků mění jen výběr zobrazených. Akce nad výběrem (odebrat, opakovat chyby, rozsah Vybrané, přejmenování výběru, kopírování, otevření, výstupní složka) berou jen vybrané **zobrazené** položky; skryté nikdy nezahrnou, souhrn to uvádí. Pracovní seznam ukládá celý výběr včetně skrytých položek. |
| Rozsah dávky | Výběr vedle Spustit konverzi: Rozsah: celý seznam (výchozí, i položky skryté filtrem), vybrané (vybrané zobrazené), zobrazené (všechny zobrazené). Vedle něj počet platných zdrojů v rozsahu („N ke konverzi“, u celého seznamu s filtrem „vč. skrytých“; úplné znění v popisku). Prázdný rozsah: tlačítko je neaktivní a dávka i kontrola plánu se odmítnou s důvodem, nikdy nepřejde na celý seznam. Kontrola plánu i start používají stejnou funkci `ScopeSources`; potvrzení plánu porovná i zdroje rozsahu. Při startu vznikne neměnné pole zdrojů; změna filtru, výběru nebo rozsahu během zápisu záznamu startu ani během dávky ho neovlivní. Číslování podle pořadí celého seřazeného seznamu (filtr ho nemění); validace, retry (vybrané zobrazené opakovatelné chyby), mapování kořenů, kolize a chráněné zdroje (celý seznam) beze změny. Pravidlo neurčité publikace platí dál pro celý seznam (neurčitá publikace kdekoli v seznamu blokuje každou dávku). Rozsah ani filtr se neukládají (nová relace začíná celým seznamem bez filtru). |
| Kontrakt | Pracovní seznam beze změny formátu (3): filtr, hledání a rozsah jsou stav pohledu a neukládají se; `Selected` už dřív ukládal množinu cest, skryté vybrané položky v něm zůstávají. Evidence vlastnictví, úklid a ochrana revizí nejsou filtrem dotčené (filtr položku nikdy neodebere). |
| Kontextové akce | Kontextová nabídka seznamu `ImageItemActions`: Otevřít originál (Enter), Zobrazit originál v Průzkumníku, Otevřít výsledek, Zobrazit výsledek v Průzkumníku, Kopírovat cestu/cesty (Ctrl+Shift+C), název/názvy, adresu URL (jen stažené zdroje; zobrazitelná adresa bez přihlašovacích údajů), Úplný detail, Odebrat ze seznamu (Del). Příkazy seznamu (kontrola plánu, CSV, Otevřít výstup, přejmenování, kontrola souborů…) zůstávají v nabídce Další. Akce cílí na zaměřenou vybranou položku; kopírování na všechny vybrané zobrazené v pořadí seznamu. Výsledek = skutečný publikovaný výstup (u vícestránkového první stránka) aktuální relace, jinak dřívější výsledek; nepublikovaný, neurčitý, přerušený a běžící výsledek akci neumožní (důvod v popisku a ve stavu). |
| Sdílená infrastruktura | Pathfinder (Rozcestník) nemá znovupoužitelnou službu pro Průzkumník (spouští cíle odkazů přes ShellExecute, což je pro soubory Prismu nevhodné), ostatní moduly volají `explorer.exe` ad hoc. Nově sdílená `RadimHub.Controls.ShellLocations` (sestavení, na které už moduly odkazují; žádná závislost mezi moduly): `Check` (úplná cesta, neplatné znaky, zařízení `\\?\`, `\\.\`, soubor × složka, chybí – s existující složkou, nedostupné), `OpenFile` (jen existující soubor typu, který volající přijme – Prism jen obrazové přípony; ShellExecute se slovesem „open“ nad dokumentem), `ShowInFolder` (shell namespace `SHParseDisplayName` + `SHOpenFolderAndSelectItems` na vlastním STA vlákně, bez příkazové řádky), `OpenFolder`. Otevřít výstup přešlo z `explorer.exe` s argumentem na `OpenFolder` (cesta se nikdy neinterpretuje jako přepínače). Kontrola i akce běží na pozadí (síťové umístění může odpovídat pomalu); soubor, který už neexistuje, se u akce Zobrazit nahradí otevřením jeho složky, pokud existuje, a stav to uvede. Pathfinder se nemigruje (mimo rozsah). |

### 3.5a Dokončení IC-E7.1 (nálezy review E7)

| Bod | Stav v E7 | Řešení |
| --- | --- | --- |
| E7-R01 – čekající hledání | Text pole se použil až po 200 ms pauze; akce spuštěná v té době četla starý pohled, zatímco text už ukazoval jiné hledání. | `CommitPendingSearch`: akce nad pohledem nejdřív použije čekající hledání, takže text, použitý filtr, zobrazené řádky a výběr souhlasí. Pokud tím změnila zobrazené řádky, akce se nevykoná a stavový řádek řekne proč („Hledání se právě uplatnilo a změnilo zobrazené položky…“) – nikdy nepracuje s řádky, které uživatel ještě neviděl. Platí pro rozsah Vybrané a Zobrazené (start i kontrola plánu), retry, odebrání, přejmenování, kopírování, akce položky (Enter, Ctrl+Shift+C, Del), otevření nabídky položky a Otevřít výstup. Celý seznam na pohledu nezávisí: čekající hledání se použije a dávka běží. Úplný detail a rozšířená nastavení hledání jen použijí. Hledání, které zobrazené řádky nezmění, akci nezdrží. Debounce při psaní beze změny. |
| E7-R02 – cíl nabídky | Cíl = zaměřený vybraný řádek v okamžiku klepnutí na příkaz. Nativní seznam při pravém kliknutí přesune fokus na klepnutý řádek (ve vícenásobném výběru výběr ponechá) a v prázdné ploše výběr zruší (ověřeno a zalogováno testem), takže zadané scénáře cílily správně; cíl se však mohl mezi otevřením nabídky a klepnutím změnit (změna fokusu, výběru). | Cíl se zafixuje při otevření: `ConverterFileList` zaznamená polohu `WM_CONTEXTMENU` (−1 = klávesnice). Myší = řádek pod ukazatelem (nevybraný se stane jediným vybraným, jako v Průzkumníku); prázdná plocha = žádná položka, akce nad jedním souborem neaktivní; klávesnicí (Menu, Shift+F10) nebo programově = zaměřený vybraný řádek, jinak první vybraný zobrazený. Záhlaví nabídky (`ItemMenuTarget`) ukazuje název cílového souboru (celou cestu v popisku), jinak „Žádná položka (pod ukazatelem)“. Příkazy nabídky pracují se zafixovaným cílem; kopírování a odebrání dál s vybranými zobrazenými položkami. |
| E7-R03 – systémová kvalifikace | Shell v testech nahrazen háčkem. | Samostatný test `--prism-shell-live` bez háčku nad skutečným shellem (viz 5.3i). Kód akcí beze změny. |

### 3.6 Zjištění závěrečné kvalifikace (IC-E8)

Produktový kód se v IC-E8 neměnil (rozdíl proti `84e5214`: testy a dokumentace). Zjištění a jejich zařazení:

| Zjištění | Zařazení | Řešení |
| --- | --- | --- |
| Test enginu „B3 UI-free assembly and public API“ selhal: `RadimHub.ImageProcessing` od IC-E3 odkazuje na `RadimHub.FileNaming`, test zakazoval jakoukoli referenci `RadimHub.*`. Sada `RadimHub.ImageProcessing.Tests` se v E3 nespouštěla (spuštěna jen výchozí sada `RadimHub.ImageBatch.Tests`), proto to dříve nevyšlo najevo. | Zastaralý test po schválené změně, mezera v rozsahu testů E3; ne produktová chyba. Dokumentované pravidlo (IMAGE_PROCESSING_ARCHITECTURE: engine neodkazuje na Contracts, Core, Shell ani moduly) dodrženo. | Test upřesněn: povolen jen `RadimHub.FileNaming` a nově se ověřuje, že FileNaming sám nemá WinForms ani reference `RadimHub.*`. Závislost doplněna do architektury a auditu. |
| `--prism-ice` E2 („zoomed view…“, „crop overlay…“) při jednom běhu selhaly, při opakování jednou z dvou. Editor při tahu čte skutečný stav klávesy Shift (`Control.ModifierKeys`, zámek poměru). Výsledek 450 × 450 přesně odpovídá tahu se zámkem: plocha začíná 1 × 1 (poměr 1 : 1) a čtverec omezí zbývající výška 500 − 50. | Rušení ze sdílené interaktivní plochy (fyzicky držený modifikátor během testu), ne produktová chyba: zámek poměru Shiftem je záměrné chování. | Pomocník testu před simulovanou událostí myši počká na uvolnění modifikátorů a zapíše `INFO`. Poté 4 × 4/4 a celá sada bez `INFO`. |
| Číslování v užším rozsahu: integrovaný test očekával čísla podle pozice v celém seznamu včetně skrytých položek; dávka čísluje své zdroje souvisle od počátku v pořadí celého seřazeného seznamu. | Chybné očekávání testu. Chování odpovídá E3 (číslo = pořadí položky v připravené dávce podle zobrazeného řazení) i testu IC-E7 „batch scope“ (`Ordinal` = index mezi zdroji dávky v pořadí `_sorted`). | Test opraven; formulace „číslování podle pořadí celého seřazeného seznamu“ v kap. 3.5 znamená pořadí, ne mezery po skrytých položkách – upřesněno v uživatelské příručce (bod 14). |
| Kontrola souborů znovu prověří zdroj změněný po importu; poškozený soubor tak vypadne už při kontrole, ne až v dávce. | Očekávané chování E6 (změněný zdroj se načte znovu); test pořadí kroků upraven. | Bez změny kódu. |
| Uživatelská příručka popisovala jen E6 a E7; funkce E1–E5 (náhled, editor ořezu, šablony, přejmenování, plán, URL, předvolby) chyběly, přestože je zadání (kap. 1.9) vyžadovalo. | Mezera v dokumentaci etap E1–E5. | Doplněny body 12–17 příručky podle skutečných textů UI. |

## 4. Implementační plán a bloky

| Blok | Obsah | Hlavní komponenty |
| --- | --- | --- |
| E0 | Analýza, rozhodnutí, plán (tento dokument) | dokumentace |
| E1 | Engine náhledu výsledku a vstupu kroku; prohlížeč porovnání (režimy, zoom, posun, dělicí čára); integrace s konceptem | ImageProcessing, Prism |
| E2 | Grafický editor ručního ořezu nad vstupem kroku | Prism |
| E3 | Šablony názvů ve FileNaming, napojení na plánování dávky a profil; samostatné přejmenování | FileNaming, ImageProcessing, Prism |
| E4 | Dry run konverze (plánovač bez rezervací) a přejmenování | ImageProcessing, Prism |
| E5 | Import z URL přes ImageDownloading; vestavěné předvolby | Prism |
| E6 | Trvalý pracovní seznam a výsledky, přerušené dávky, spravované stažené zdroje | Prism |
| E7 | Vyhledávání, filtry, rozsah dávky, kontextové akce | Prism |
| E8 | Kvalifikace, dokumentace, sestavení `artifacts/current` | vše dotčené |

## 5. Stav předání

### 5.1 Dokončeno

- E0: analýza a plán (kap. 2–4).
- E1 (RH-023, výsledkový náhled):
  - Engine: `ImagePreviewRenderer` (`ImagePreviewKind` Original, Result, StepInput; `ImagePreviewRequest`,
    `ImageRenderedPreview`). Výsledek je skutečné zakódování stejnou cestou jako dávka a zpětné dekódování; nic se
    nezapisuje na disk; chyby se vracejí jako výsledek, zrušení vyhazuje výjimku.
  - Prism: `PrismCompareView` (režimy, zoom kolečkem kolem kurzoru, posun, Přizpůsobit, 1:1, dělicí čára myší i
    Shift+šipkami, klávesy +/−, 0, 1, šipky) a lišta náhledu (`ConverterWorkspace.Preview.cs`): režim, zdroj
    výsledku, Přesně (celé hledání cílové velikosti), Zvětšit (skryje seznam). Rozhraní `ICompareOverlay` je
    připravené pro editor ořezu E2.
  - Rozložení: otevřený panel rozšířených nastavení stojí vedle pracovní plochy (dříve ji překrýval) a úzké rozložení
    dává náhledu nejméně 150 px výšky.
  - Odstraněn nepoužívaný ovládací prvek `ConverterPreview` (`ConverterArtwork.cs`), nahrazený `PrismCompareView`.
- E2 (grafický editor ručního ořezu, kap. 3.1a):
  - Engine: `CropGeometry` (`Area`, `FromArea`) a `ImageCropArea`.
  - Prism: `PrismCropOverlay` (nový výřez, posun, 8 úchytů, ztmavení ořezané části, třetiny, rozměry, klávesnice,
    poměr stran), `ConverterWorkspace.Crop.cs` (lišta: poměr, vlastní poměr, px/%, Celý obrázek, Vrátit, Hotovo),
    panel: tlačítko „Upravit výřez v náhledu“, upozornění na absolutní pixely, `DraftCrop`/`SetDraftCrop`.
  - `PrismCompareView` zarovnává počátek obrazu na celý pixel zařízení (shoda vykreslení a souřadnic).
- E3 (RH-045 šablony názvů, RH-025 hromadné přejmenování, kap. 3.2 a 3.3):
  - FileNaming: `FileNameTemplate` (syntaxe, proměnné, validace, expanze) a `FileRenameRule`; `ImageNamePlanner`
    beze změny (Synapse).
  - Engine: `ImageOutputNaming`, `ImageBatchInput.Ordinal`, názvy v `BatchPlan` (včetně předpovědi rozměrů),
    `ImageBatchCsvRow.Ordinal`.
  - Prism: pole šablony na záložce Výstup (vložení proměnné, počátek a počet číslic jen s `{Counter}`, příklad,
    důvod odmítnutí, upozornění na stejné názvy), profil `Output.Naming`, validace pracovního nastavení, pořadí a datum
    dávky a retry, dialog přejmenování (`PrismRenamer`, `PrismRenameDialog`, `ConverterWorkspace.Rename.cs`).

- E4 (RH-042 náhled plánovaných změn, kap. 3.3a): `ImageBatchPreview.cs`, `ImageBatchEngine.PreviewAsync`, režim
  bez rezervací v `OutputPlanning.cs`; Prism `PrismConversionService.PreviewAsync`, `ConverterWorkspace.Plan.cs`
  (nabídka Další → Zkontrolovat plán dávky…), `PrismPlanDialog`; společná příprava dávky `PrepareBatch`/`ComposeBatch`.
- E5 (RH-070 import z URL, RH-073 předvolby, kap. 3.3b): `PrismUrlImport` (rozbor adres, zobrazitelná adresa, název,
  nastavení enginu, stažení do `downloads\`), `PrismUrlDialog`, `ConverterWorkspace.Urls.cs` (Přidat → Stáhnout
  z adres URL…, původ staženého zdroje v detailu, ochrana spravovaného úložiště v `PrepareBatch`),
  `ConverterWorkspace.Presets.cs` (šipka u Uložit do profilu → Použít předvolbu …); reference modulu na
  ImageDownloading.
- E6 (RH-074 trvalý pracovní seznam a výsledky, kap. 3.4): převzatý rozpracovaný `PrismWorklist.cs` (úložiště
  `PrismWorklistStore`, dokončeno a rozšířeno) s ukládáním na pozadí `PrismWorklistSaver` a úklidem
  `PrismDownloadStore`; `ConverterWorkspace.Worklist.cs` (obnova, snímek, omezené ukládání, kontrola dostupnosti,
  historické a přerušené výsledky, Další → Zkontrolovat soubory); napojení v `ConverterWorkspace.cs`
  (konstruktor, načtení, přestavba, odebrání, ukončení, zmrazení), `ConverterWorkspace.Batch.cs` (stavy, detail,
  vyloučení nedostupných zdrojů, okamžité uložení dávky), `ConverterWorkspace.Urls.cs` (stažené soubory na cestě do
  seznamu), `ConverterWorkspace.Rename.cs`; `ImageConverterServices.SharedWriter`; engine
  `ImageSourceItem.LastWriteUtc` (aditivně).

- IC-E6.1 (opravy nálezů review E6, kap. 1.7a a 3.4a): `PrismManagedStore.cs` (nový: `ManagedFile`,
  `PrismCleanupGate`, `PrismDownloadStore` nad evidencí, `ManagedFiles` – identita a mazání přes handle),
  `PrismWorklist.cs` (formát 2, `WorklistSaveResult`, ověřený `Save`, `CleanIfCurrent`, ukladač s výsledkem publikace
  a bez ochranné lhůty), `ConverterWorkspace.Worklist.cs` (evidence, brána, hlášení chyb, poslední zápis),
  `ConverterWorkspace.Batch.cs` (start dávky po publikaci záznamu), `ConverterWorkspace.cs` (držení brány importem,
  `BatchRunning` ve stavech úprav a zavírání, `\r\n`), `ConverterWorkspace.Urls.cs`, `ConverterWorkspace.Rename.cs`,
  `PrismUrlImport.cs` (identita stažených souborů).

- IC-E6.2 (kap. 1.7b a 3.4b): `PrismManagedStore.cs` (`ManagedFile.Sha256` a `Proven`, ověření obsahu a mazání
  chráněným handlem, odmítnutí nulového ID), `PrismWorklist.cs` (formát 3), `PrismNotice.cs` (nový: oznámení na vlastním
  vlákně v popředí), `ConverterWorkspace.Worklist.cs` (oznámení posledního zápisu), `ConverterWorkspace.Batch.cs`
  (potvrzení dávky bez záznamu).

- IC-E7 (RH-075, RH-076, kap. 1.8a a 3.5): `ConverterWorkspace.Filter.cs` (nový: model pohledu, hledání, filtry, počty,
  rozsah dávky), `ConverterWorkspace.ItemActions.cs` (nový: kontextová nabídka položky), `src/Shared/Controls/ShellLocations.cs`
  (nový: sdílené řízené akce Průzkumníku), `ConverterWorkspace.cs` (výběr podle identity, přestavba přes `_sorted`,
  odebrání jen zobrazeného výběru, souhrn), `ConverterWorkspace.Batch.cs` (`ScopeSources`, číslování podle celého
  seznamu, Otevřít výstup přes `ShellLocations`), `ConverterWorkspace.Plan.cs`, `ConverterWorkspace.Rename.cs`,
  `ConverterWorkspace.Layout.cs` (rozsah u Spustit, Ctrl+F, nabídka seznamu, motivy); testy `IceFilterUiTests.cs`.

- IC-E7.1 (kap. 1.8b a 3.5a): `ConverterWorkspace.Filter.cs` (`CommitPendingSearch`, `PendingViewChanged`),
  `ConverterWorkspace.ItemActions.cs` (zafixovaný cíl a záhlaví nabídky), `ConverterFileList.cs` (poloha žádosti
  o nabídku), `ConverterWorkspace.Batch.cs`, `ConverterWorkspace.cs`, `ConverterWorkspace.Rename.cs`,
  `ConverterWorkspace.Layout.cs` (použití čekajícího hledání); testy `IceFilterUiTests.cs` (Pending, MenuTarget)
  a `IceShellLiveTests.cs` (nový, `--prism-shell-live`).

- IC-E8 (kap. 1.8c a 3.6, bez změny produktového kódu): `IceQualificationTests.cs` (nový: 5 integrovaných scénářů
  a test logického měřítka lišty filtrů, registrace v `--prism-ice`), `IceCropUiTests.cs` (čekání na uvolnění
  modifikátorů, pomocníci ořezu dostupní pro integrovaný test), `IcdPanelTests.cs` a `ImageRedesignTests.cs` (pomocníci
  dostupní), `RadimHub.ImageProcessing.Tests/StreamAndFileTests.cs` (test B3 upřesněn); dokumentace PRISM_IC_E,
  PRISM_AUDIT (Doplnění po IC-E), ROADMAP (jen řádky Prismu), IMAGE_PROCESSING_ARCHITECTURE (rozšíření enginu IC-E),
  IMAGE_CONVERTER_USER_GUIDE (body 12–17), SETTINGS_PROFILES_BACKUP (šablona v profilu, předvolby).

### 5.2 Rozpracováno a zbývá

- Nic rozpracovaného. IC-E je implementováno a kvalifikováno; uzavření etapy, vydání verzí a merge do `main` čekají
  na nezávislé review IC-E8 a rozhodnutí uživatele. IC-F nezahájeno.

### 5.2a Stav požadavků IC-E (po IC-E8)

| Požadavek | Stav | Doklad |
| --- | --- | --- |
| RH-023 výsledkový náhled a porovnání (E1) | Implementováno, ověřeno | 5.3, 5.3j |
| Grafický editor ručního ořezu (E2, rozšíření RH-006) | Implementováno, ověřeno | 5.3a, 5.3j |
| RH-045 šablony názvů výstupů (E3) | Implementováno pro Prism, ověřeno | 5.3b, 5.3j |
| RH-025 hromadné přejmenování zdrojů (E3) | Implementováno pro Prism (bez Undo), ověřeno | 5.3b, 5.3j |
| RH-042 náhled plánovaných změn (E4) | Implementováno pro Prism (plán dávky); obecný dry run jiných modulů zůstává | 5.3c, 5.3j |
| RH-070 import z URL (E5, K-03) | Implementováno, ověřeno přes testovací transport (bez skutečné sítě) | 5.3d, 5.3j |
| RH-073 vestavěné předvolby (E5, K-04) | Implementováno, ověřeno | 5.3d, 5.3j |
| RH-074 trvalý pracovní seznam a výsledky (E6, IC-E6.1, IC-E6.2, K-05) | Implementováno, ověřeno | 5.3e–5.3g, 5.3j |
| RH-075 vyhledávání, filtry a rozsah dávky (E7, IC-E7.1, K-06) | Implementováno, ověřeno | 5.3h, 5.3i, 5.3j |
| RH-076 otevřít a zobrazit v Průzkumníku (E7, IC-E7.1, K-07) | Implementováno pro Prism, ověřeno háčkem i skutečným shellem; Pathfinder nemigrován | 5.3h, 5.3i, 5.3j |
| Aktualizace uživatelského návodu a dokumentace | Hotovo v IC-E8 | 5.1 |
| RH-039 trvalá historie zpracování | Mimo rozsah (beze změny); pracovní seznam drží jen poslední výsledek položky | – |

### 5.3 Testy (E1, nově naměřeno)

- `RadimHub.ImageBatch.Tests --ice-preview` 4/4: shoda pixelů, velikosti a varování náhledu s výstupem dávky pro
  JPEG, WebP, bezztrátový WebP, AVIF, PNG, GIF, TIFF a BMP; vstup kroku a vypnutý krok; cílová velikost přesně
  a odhadem; zmenšené zobrazení; EXIF orientace; chybějící, poškozený a neznámý vstup; zrušení; 8 souběžných náhledů.
- `RadimHub.Tests --prism-ice` 5/5 včetně snímků Light/Dark, vedle sebe, posuvník, koncept a nejmenší okno.
- Regrese dotčeného rozložení a náhledu: `--prism-icc --ui` 14/14, `--prism-icd --ui` 28/28, `--image-redesign`
  18/18, `--image-workspace` 28/28, `--image-batch-layout` 1/1, `--preview-panel` 1/1.
- Upravené existující testy:
  - `--image-workspace` D1 „24 megapixel preview“: místo náhledu 640 × 420 ověřuje mez zobrazení enginu,
    poměr stran, označení zmenšení, vykreslení výsledku a odezvu UI (nejhorší prodleva < 1 s).
  - D1 „malformed inputs“ hledá `PrismCompareView` místo odstraněného `ConverterPreview`.
  - `--image-redesign` D3 Geometry: počet záložek panelu 5 místo 4. Test byl zastaralý od IC-D (záložka Grafika),
    sada se v IC-D nespouštěla; nesouvisí s E1, oprava umožnila ověřit, že se panel vejde i po změně rozložení.
- Vizuální kontrola snímků `artifacts/ice/shots/e1` (Light, Dark, nejmenší okno): bez překryvů a ořezů, lišta
  náhledu v nejmenším okně na dvou řádcích.
- Při ladění se jednou omylem spustila výchozí sada `RadimHub.Tests` (`--no-build` po neúspěšném buildu): 36
  úspěšných, 3 známá nesouvisející selhání C3; vytvořila ignorovaný report `TestResults` v kořeni repozitáře.

### 5.3a Testy (E2, nově naměřeno)

- `RadimHub.ImageBatch.Tests --ice-crop` 3/3: 2 520 oblastí (rozměry 1 × 1 až 16 384 × 16 384, liché a velmi malé)
  v okrajích i obdélníku, v px i % se zpět vyříznou přesně (nejvýše 3 desetinná místa, do 10 000 px nejvýše 2);
  poměrový ořez, oblasti mimo vstup a neplatné kroky; skutečná konverze s uloženým ořezem vyřízne pixelově shodnou
  oblast vstupu kroku (po zmenšení na 61 %, lichý rozměr).
- `RadimHub.Tests --prism-ice` 10/10 (E1 5 + E2 5): vstup kroku, nový výřez, posun, roh, hrana za okraj, předvolba
  a zámek poměru, převod jednotek, numerický editor oběma směry, Vrátit, Hotovo; zoom 4× a klávesnice; menší obrázek
  s absolutními pixely; Zrušit a Použít (výsledek má rozměr výřezu); zmenšené zobrazení 1000 × 500 přes bitmapu
  100 × 50, vstup 3 × 5, limit zoomu, zámek poměru na rohu a hraně, jen pro čtení; dva kroky ořezu podle ID,
  přesná procenta po úpravě jiného pole, poměrový ořez, odebrání kroku; snímky Light/Dark, panel a nejmenší okno.
- Regrese (změna panelu, rozložení a transformace náhledu): `--prism-icc --ui` 14/14 (se snímky 15/15),
  `--prism-icd --ui` 28/28, `--image-redesign` 18/18, `--image-workspace` 28/28, `--preview-panel` 1/1.
- Vizuální kontrola `artifacts/ice/shots/e2` a `e2-icc`: editor v Light/Dark, panel s tlačítkem a upozorněním,
  nejmenší okno (panel během úpravy skrytý, editor použitelný); poměrový ořez bez tlačítka.
- Při ladění se podruhé omylem spustila výchozí sada `RadimHub.ImageBatch.Tests` po neúspěšném buildu (36/39, stejná
  3 známá selhání C3); spouštění testů je od té doby podmíněné úspěšným buildem.

### 5.3b Testy (E3, nově naměřeno)

- `RadimHub.ImageBatch.Tests --ice-naming` 5/5: syntaxe a validace šablon (neznámá proměnná, cesta, neplatné znaky,
  rezervovaná jména, prázdný název, délka, Unicode), pravidlo přejmenování, názvy dávky podle pořadí a stabilní
  pořadí při retry, kolize šablonou, rozměry (předpověď i odmítnutí u ořezu podle obsahu a cílové velikosti se
  zmenšením).
- `RadimHub.Tests --prism-ice` 14/14 (E1 5 + E2 5 + E3 4 bez snímků; se snímky 7 testů E3): plán přejmenování
  (předpona, pořadí, velikost písmen, duplicitní názvy, existující cíl, chybějící soubor, 6 odmítnutých pravidel, plán
  nic nezapíše), řetězec, výměna A↔B, cyklus tří souborů, změna jen velikosti písmen bez zbylých dočasných názvů,
  změna souboru po plánu, cíl vzniklý po plánu (nepřepsán), zamčený soubor ve výměně (návrat původních názvů),
  zamčený odkládaný soubor, zrušení; profil (výchozí šablona se neukládá, kulatá cesta, validace, zrcadlo panelu a
  `Effective`); dávka v Prismu (názvy podle zobrazeného řazení, datum dávky, retry zachová číslo); dialog (rozsah
  výběr/vše, živý plán, zastaralý plán odmítnut, odmítnuté potvrzení, výsledky, zamčené pravidlo, seznam a výběr
  sledují nové cesty).
- Regrese (panel nastavení, profil, spuštění dávky a retry, engine plánování): `--settings-imageconverter` 34/34
  (včetně kontroly klasifikace všech vlastností nastavení), `--image-batch-retry` 5/5, `--image-batch-ui` 25/25,
  `--prism-icc --ui` 14/14, `--prism-icd --ui` 28/28, `--image-workspace` 28/28, `--prism-conversion` 4/4,
  výchozí sada `RadimHub.ImageBatch.Tests` 36/39: 3 známá nesouvisející selhání prostředí (C1 symbolické odkazy bez
  oprávnění, chyba 1314, a C3 registrace DragDrop v testovacím vlákně); kód těchto testů ani dotčené cesty E3 nemění.
- Sestavení celého řešení (všichni konzumenti FileNaming a ImageProcessing včetně ImageDownloading a Synapse) bez chyb a
  upozornění. Testy ImageDownloading se nespouštěly: `ImageNamePlanner` ani jiný existující kód FileNaming se nezměnil,
  přibyly jen nové soubory.
- Vizuální kontrola `artifacts/ice/shots/e3`: šablona na záložce Výstup (Light, Dark, nejmenší okno), dialog
  přejmenování (Light, Dark, nejmenší velikost). Opraveno při kontrole: barvy rozbalovacích seznamů dialogu v tmavém
  motivu a šířky sloupců (všechny sloupce viditelné i v nejmenším dialogu).

### 5.3c Testy (E4, nově naměřeno)

- `RadimHub.ImageBatch.Tests --ice-dryrun` 2/2: náhled se shoduje s následnou dávkou (plánované cesty, číslování
  duplicit v dávce i existujícího souboru, předpokládané rozměry = skutečné), nic nezapíše ani nerezervuje
  (strom složek beze změny, 0 rezervací); politiky přeskočit, přepsat, dotázat se, výstup = zdroj; neznámé rozměry po
  ořezu podle obsahu, poznámka u cílové velikosti se zmenšením; neplatné nastavení a chybějící zdroj jako chyba plánu;
  šablona s rozměry; zrušení.
- `RadimHub.Tests --prism-ice` 16/16 (E4 2 bez snímků, se snímky 3): dialog plánu (řádky, výsledky, rozměry, souhrn,
  nic nezapsáno), dávka spuštěná z dialogu vytvoří přesně plánované soubory, soubor poškozený po importu selže už
  v plánu; politika Dotázat se, zrušení dialogu nic nespustí, plán ze změněného nastavení dávku nespustí, neplatná
  šablona se odmítne před prací, chybějící grafický podklad.
- Regrese (plánovač dávky, refaktor spuštění dávky, dotazování úloh): výchozí sada `RadimHub.ImageBatch.Tests` 36/39 se
  stejnými 3 známými selháními prostředí jako v E3, `--ice-naming` 5/5, `--image-batch-retry` 5/5,
  `--image-batch-ui` 25/25, `--prism-icd --ui` 28/28, `--image-workspace` 28/28, `--prism-conversion` 4/4; celé
  řešení bez chyb a upozornění.
- Vizuální kontrola `artifacts/ice/shots/e4` (Light, Dark, nejmenší dialog). Opraveno při kontrole: automatická šířka
  sloupce rozložení vytlačila tlačítka z nejmenšího dialogu, nezalamované popisky, zastaralý vodorovný posuvník
  seznamu (stejná pojistka doplněna do dialogu přejmenování), plánovaný výstup zobrazuje název (celá cesta v popisku).

### 5.3d Testy (E5, nově naměřeno)

- `RadimHub.Tests --prism-ice` 20/20 (E5 4 bez snímků, se snímky 5): rozbor adres (prázdné řádky, opakování, limit
  200), zobrazená adresa bez jména, hesla, dotazu a fragmentu, bezpečné názvy (dekódování, nepovolené znaky, bez
  názvu, tečky, délka); stažení přes testovací transport enginu: soubor podle názvu z adresy, přípona podle skutečného
  formátu, stránka HTML odmítnuta bez stahování odkazů, 404, http odmítnuto bez požadavku, stejný obsah z jiné adresy
  přidán jednou, soubory v nové podsložce `downloads\`, import do seznamu, původ adresy, žádná citlivá část v JSON
  souborech Prismu, zdroje beze změny; zrušení (sledovaná úloha, seznam beze změny), odmítnutí výstupu vedle staženého
  zdroje a do úložiště, dávka do jiné složky; předvolby (dotaz u neuložených změn a jeho odmítnutí, parametry
  ProductPhoto a EnergyLabel, výstup zachován, žádný profil nevznikne, zahození, čistý profil bez dotazu, uložení jako
  nový profil, upravená předvolba už není předvolbou).
- Regrese (pracovní plocha, příprava dávky, ovládání profilů, detail položky): `--image-workspace` 28/28,
  `--settings-imageconverter` 34/34, `--image-batch-ui` 25/25, `--prism-icd --ui` 28/28, `--prism-icc --ui` 14/14,
  `--image-batch-retry` 5/5, `--prism-conversion` 4/4; celé řešení bez chyb a upozornění. Testy ImageDownloading se
  nespouštěly: knihovna se nezměnila kromě `InternalsVisibleTo`.
- Vizuální kontrola `artifacts/ice/shots/e5` (dialog Light, Dark, nejmenší; použitá předvolba v pracovní ploše).
  Opraveno při kontrole: oříznutý stav profilu (název předvolby přesunut do popisku), dlouhá cesta úložiště v poznámce
  (přesunuta do popisku), stísněný seznam výsledků v nejmenším dialogu (sdílená výška zadání a výsledků).

### 5.3e Testy (E6, nově naměřeno 9. 12. 2026)

- `RadimHub.Tests --prism-ice --only IC-E6` 6/6 (5 bez snímků + snímky), nová sada `IceWorklistUiTests`:
  - Úložiště: formát a verze, kulatá cesta všech metadat, prázdný seznam bez dokumentu se nezapíše; druhý zapisovatel
    (revize) zablokuje první bez přepsání cizího dokumentu; novější verze se nečte ani nepřepíše; nečitelný dokument,
    neznámý člen a relativní cesta → přesná kopie `worklist.unreadable-*`, pak prázdný seznam.
  - Zavření záložky a restart: seznam, pořadí, výběr, řazení, technické údaje, historické výsledky se skutečnými
    výstupy; obnova nic nepřevede; mezi relacemi smazaný výstup („výstup chybí“), změněný zdroj („zdroj se změnil“),
    smazaný zdroj („Zdroj nebyl nalezen“, zůstane v seznamu, vynechán z dávky, dávka ostatních proběhne a nahradí
    historii); Zkontrolovat soubory po návratu souboru znovu načte zdroj a starý výsledek označí jako neaktuální.
  - Přerušená dávka: při spuštění se zdroje hned uloží jako přerušené, po dokončení skutečné výsledky; čistá funkce
    pro výsledky dávky při ukončení aplikace; simulovaný pád → „Přerušeno · výsledek neznámý“, nic se samo nespustí;
    nejistá publikace z dřívější relace blokuje dávku; po odebrání ji uživatel spustí, originál zůstane.
  - Stažené zdroje: původ adresy po zavření a otevření (bez citlivé části v JSON); úklid při otevření odstraní starý
    neodkazovaný soubor a prázdnou složku, ponechá odkazovaný, čerstvý (do 10 min), spojení (junction) i soubor za ním;
    odebrání stažené položky ho odstraní až po uložení seznamu, externí originály zůstanou; po nečitelném seznamu se
    v dané relaci nic nemaže.
  - Záloha (skutečný `BackupEngine` exportu): neobsahuje seznam, cesty zdrojů ani stažené soubory. Omezení
    frekvence: 40 změn řazení → 1–5 zápisů, zápis na pozadí.
- Regrese (změněné cesty pracovní plochy: konstruktor, načtení, přestavba seznamu, stavy, příprava a skládání dávky,
  ukončení, zmrazení, stahování, přejmenování; sdílená brána zápisu): `--prism-ice` 31/31 se snímky (E1–E6),
  `--image-workspace` 28/28, `--image-batch-ui` 25/25, `--image-batch-retry` 5/5, `--prism-icd --ui` 28/28,
  `--prism-icc --ui` 14/14, `--settings-imageconverter` 34/34 (nastavení, profily, přenos, centrální správa,
  zmrazení), `--prism-conversion` 4/4, `--settings-composition` 22/22 (skutečná brána obnovy, potvrzená, vrácená,
  zablokovaná a odložená obnova, `CheckForIllegalCrossThreadCalls`). Celé řešení i testy bez chyb a upozornění.
- Po regresích se změnily jen cesty obnovy (úklid vypnutý po nečitelném seznamu, text pod lištou po obnově); ověřeno
  opakovaným `--prism-ice --only IC-E6` 6/6.
- Nespouštěno: testy ImageDownloading (knihovna beze změny), `RadimHub.ImageBatch.Tests` (engine změněn jen aditivní
  vlastností `LastWriteUtc`, stávající cesty beze změny; sestavení všech konzumentů proběhlo), kompletní regresní sada
  (není finální vydání).
- Vizuální kontrola `artifacts/ice/shots/e6` (obnovený seznam Light a Dark se stavy Dříve, Zdroj nebyl nalezen,
  výstup chybí a Přerušeno; vybraná přerušená položka; detail): bez překryvů a ořezů, dlouhé stavy zkrácené
  výpustkou (celý text v popisku a detailu). Opraveno při kontrole: text pod lištou po obnově. Kontextová nabídka se
  snímkem okna nezachytí (samostatné okno), příkaz Zkontrolovat soubory ověřen asercí. Zjištěno, nesouvisí s E6:
  v úplném detailu se slévají řádky technických údajů („KiB8 bitů“), protože `Details` používá `\n` v TextBoxu.

- Release win-x64 (E6): framework-dependent ze zdrojů commitu `347f2ce` (po něm jen dokumentace), příkazem z IC-D
  (`dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/ice/build
  -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false
  -o artifacts/ice/publish`). Bez chyb a varování, lock soubory beze změny; 235 souborů, stejná sada jako předchozí
  `artifacts/current`; `ProductVersion` Shell i Prism `0.6.0+347f2ce…` (verze beze změny podle zadání). Zrcadleno do
  `artifacts/current` (SHA-256 všech souborů shodné), mezivýstupy publikace smazány. Sestavení se nespouštělo na
  skutečných uživatelských datech; na jiném počítači je pro ruční test potřeba nové sestavení stejným příkazem.

### 5.3f Testy (IC-E6.1, nově naměřeno 9. 12. 2026)

- `RadimHub.Tests --prism-ice --only IC-E6` 8/8 se snímky (7 bez snímků, opakovaně), upravená sada `IceWorklistUiTests`:
  - Úložiště (E6-R01): formát 2, čtení formátu 1, evidence ve formátu 1 odmítnuta; nezměněný snímek nad revizí, kterou
    mezitím zapsal jiný zapisovatel → nepublikováno, úložiště zablokované, cizí dokument zachován, úklid se nespustí;
    úklid odmítnut pro jiný než publikovaný seznam a po změně revize mezi zápisem a úklidem (funkce úklidu nezavolána).
  - Stažené zdroje (E6-R02, E6-R04): 4 stažené soubory v evidenci se svazkem, ID a délkou, evidence v JSON bez
    citlivé části adresy; po odebrání tří položek smazán jen nedotčený vlastní soubor; soubor nahrazený pod
    zapsaným názvem (jiné ID), soubor s druhým názvem mimo úložiště (hard link), neevidovaný starý soubor, spojení
    (junction) a soubor za ním zůstaly; nahrazený a sdílený soubor vypadly z evidence. Import zahájený v okamžiku
    přípravy úklidu (háček na pracovním vlákně spustí import na UI vlákně) úklid zastaví; soubor zůstal i po dalších
    úklidech a je znovu v seznamu.
  - Nečitelný seznam (E6-R03): soubor ze seznamu, který se mezi relacemi poškodil, zůstal po dvou restartech
    i po zavření a otevření záložky, i když nové stažené soubory se mezitím po odebrání mazaly; přesná kopie
    nečitelného seznamu zachována. Cizí změna seznamu za běhu (E6-R01 ve workspace) → stav „jiný program“, úklid po
    odebrání nic nesmaže, cizí dokument zůstane.
  - Selhání ukládání (E6-R05, E6-R06): se zamčeným `.write.lock` se chyba ukáže ve stavovém řádku hned; dávka se bez
    záznamu startu nespustí (žádný výstup, důvod ve stavu); zavření záložky i ukončení aplikace proběhnou a oznámení
    o neuloženém seznamu se zobrazí (testovací háček místo okna); seznam na disku beze změny.
  - Start dávky (E6-R06): v okamžiku spuštění služby dávek už soubor obsahuje značky `interrupted` všech zdrojů;
    během zápisu dávka „běží“ bez sezení; zrušení před startem nic nespustí a značky nezanechá.
  - Detail (E6-R07): úplný detail nemá samostatné `\n`, za „KiB“ následuje nový řádek s bitovou hloubkou.
- Regrese (změněné cesty: start a stav dávky, `CanEdit`, zavírání, import, stahování, přejmenování, detail, úložiště
  seznamu): `--prism-ice` 27/27, `--image-batch-ui` 25/25, `--image-batch-retry` 5/5 (třikrát), `--image-workspace`
  28/28, `--image-redesign` 18/18, `--prism-icd --ui` 28/28, `--prism-icc --ui` 14/14, `--settings-imageconverter`
  34/34, `--settings-composition` 22/22, `--prism-conversion` 4/4, `--image-batch-layout` 1/1.
- Nalezeno a opraveno během regresí: první verze startu dávky pokračovala po `await` na ambientním kontextu, který
  v testovacím vlákně po zavřených oknech chyběl; dávka se pak spustila mimo UI vlákno a výsledek nikdo nepřevzal
  (`--image-batch-retry` nestabilně 4/5). Výsledky zápisů se proto vracejí na UI vlákno výslovně přes
  `WindowsFormsSynchronizationContext` vytvořený pracovní plochou. Upravený existující test: `--prism-icc` „IC-C panel“
  čekal na požadavek dávky synchronně po kliknutí; nově počká na zápis záznamu startu (záměrná změna E6-R06).
- Nespouštěno: testy ImageDownloading a `RadimHub.ImageBatch.Tests` (knihovny ani engine se nezměnily), kompletní
  regresní sada (není finální vydání).
- Vizuální kontrola `artifacts/ice/shots/e61` (obnovený seznam Light/Dark, vybraná přerušená položka, úplný detail):
  technické údaje v detailu na samostatných řádcích, jinak beze změny proti E6. Okno s oznámením neuloženého seznamu je
  standardní systémové okno zprávy (ověřeno háčkem, snímek se nepořizuje). Logy `artifacts/ice/e61-logs`; logy a snímky
  E6 (`e6-logs`, `shots/e6`) zachovány do uzavření review.
- Release win-x64 (E6.1): framework-dependent ze zdrojů commitu `038c972`, stejným příkazem jako v E6. Bez chyb
  a varování, lock soubory beze změny; 235 souborů; `ProductVersion` Shell i Prism `0.6.0+038c972…` (verze beze
  změny podle zadání). Zrcadleno do `artifacts/current` po zavření běžící aplikace uživatelem (SHA-256 všech souborů
  shodné), mezivýstupy publikace smazány. Na jiném počítači je pro ruční test potřeba nové sestavení.

### 5.3g Testy (IC-E6.2, nově naměřeno 9. 12. 2026)

- `RadimHub.Tests --prism-ice --only IC-E6` 9/9 dvakrát, se snímky 10/10; nové a upravené testy:
  - „IC-E6.2 ownership proof“ (R02): SHA-256 při identifikaci odpovídá obsahu; soubor přepsaný na místě (stejné ID
    i délka, jiný obsah) se nesmaže („obsah souboru se od stažení změnil“); záznam formátu 2 bez hashe, záznam s nulovým
    a s neplatným ID se nesmažou („nemá dostatečný důkaz vlastnictví“) a vypadnou z evidence; soubor otevřený jinde pro
    zápis zůstane v evidenci a smaže se, až je volný; smaže se jen soubor s úplným důkazem. Úložiště: formát 3, záznam
    formátu 2 se čte jako neprokázaný, SHA-256 ve formátu 2 a neplatný hash ve formátu 3 dokument odmítnou.
  - „IC-E6.2 consent“ (R06): cizí změna zjištěná až zápisem záznamu o startu → dotaz, bez souhlasu se nic nespustí
    (žádný výstup, důvod ve stavu); seznam zablokovaný už před startem → dotaz před startem, bez souhlasu nic; se
    souhlasem dávka proběhne (2 výstupy), cizí seznam zůstane beze změny i po ukončení aplikace.
  - „IC-E6.1 failed saves“ (R05): po zavření záložky i po ukončení aplikace (hlavní okno už neexistuje) je okno
    oznámení skutečně na obrazovce (nalezeno podle titulku, viditelné, patří procesu testu), jeho vlákno běží v popředí
    (proces by bez zavření okna neskončil); test ho zavře a vlákno skončí. Totéž ověřeno při ukončení relace se
    zablokovaným seznamem („IC-E6.1 unreadable list“ a „consent“).
  - Evidence ve skutečném stažení obsahuje `sha256` a formát 3 („IC-E6.1 managed downloads“).
- Regrese (změněné cesty: start dávky se zablokovaným seznamem, mazání ve spravovaném úložišti, formát seznamu,
  oznámení při zavírání): `--prism-ice` 29/29, `--image-batch-ui` 25/25, `--image-batch-retry` 5/5, `--image-workspace`
  28/28, `--image-redesign` 18/18, `--prism-icd --ui` 28/28, `--prism-icc --ui` 14/14, `--settings-imageconverter` 34/34,
  `--settings-composition` 22/22, `--prism-conversion` 4/4, `--image-batch-layout` 1/1. Žádný testovací proces nezůstal
  viset na oznámení (sady skončily samy).
- Nalezeno během testů: první verze testů nechávala po relacích se zablokovaným seznamem otevřené oznámení a proces
  testů proto správně neskončil; testy je nyní ověří a zavřou.
- Nespouštěno: testy ImageDownloading a `RadimHub.ImageBatch.Tests` (beze změny), kompletní regresní sada (není
  finální vydání).
- Vizuální kontrola `artifacts/ice/shots/e62`: okno oznámení po zavření záložky, po ukončení aplikace a po relaci se
  zablokovaným seznamem (systémové okno zprávy s ikonou varování, text čitelný a zalomený, tlačítko OK); obnovený
  seznam a detail beze změny proti E6.1. Dotaz na dávku bez záznamu je standardní systémové okno Ano/Ne (výchozí Ne),
  v testech nahrazené háčkem. Logy `artifacts/ice/e62-logs`; logy a snímky E6 a E6.1 zachovány.
- Release win-x64 (E6.2): framework-dependent ze zdrojů commitu `58fcfcf`, stejným příkazem jako v E6. Bez chyb
  a varování, lock soubory beze změny; 235 souborů; `ProductVersion` Shell i Prism `0.6.0+58fcfcf…` (verze beze změny).
  Zrcadleno do `artifacts/current` (SHA-256 všech souborů shodné), mezivýstupy publikace smazány. Na jiném počítači je
  pro ruční test potřeba nové sestavení.

### 5.3h Testy (IC-E7, nově naměřeno 9. 12. 2026)

- Nové cílené testy `IceFilterUiTests` (`--prism-ice --only "IC-E7"`), 7/7 (s `--screenshots`):
  - „search and filters“: hledání podle názvu, formátu, cesty a stavu, žádná shoda, kombinace hledání a formátu,
    vymazání hledání zachová filtr, řazení pod filtrem, stavové filtry Nedostupné/Chybové/Čekající/Dokončené po kontrole
    souborů, Zrušit filtry obnoví pohled i výběr; výběr podle identity (skrytá vybraná položka zůstane vybraná, souhrn
    „zobrazeno 2 · 2 vybráno (1 skryto filtrem…)“); uložený pracovní seznam se filtrem nezmění a obsahuje celý seznam
    i výběr; odebrání pod filtrem odebere jen zobrazenou vybranou položku, zdroj zůstane na disku.
  - „batch scope“: výchozí celý seznam; Vybrané se skrytým výběrem je prázdné (tlačítko neaktivní, start i kontrola
    plánu odmítnuty, nic nepřešlo na celý seznam); celý seznam pod filtrem počítá i skryté; Zobrazené – plán i dávka mají
    přesně zobrazené zdroje; zrušení filtru během zápisu záznamu startu dávku nezmění (snímek); Vybrané se dvěma
    položkami – čísla pořadí podle celého seřazeného seznamu; filtr skrývající vše rozsah Zobrazené vyprázdní.
  - „context actions“ (shell nahrazen háčkem): bez výběru jsou akce neaktivní; originál otevřít/zobrazit, výsledek před
    dávkou odmítnut s důvodem, po dávce otevřít/zobrazit skutečný výstup, smazaný výstup → otevře se jeho složka,
    přesunutý originál → nic se neotevře, důvod ve stavu; Enter otevře originál; kopírování cest a názvů v pořadí
    seznamu, pod filtrem jen zobrazené; akce nic nepřevedly, zdroje mají stejné SHA-256.
  - „shared shell locations“: odmítnutí prázdné, relativní, `\\?\` a `\\.\` cesty, neplatného znaku; soubor × složka;
    chybějící soubor se složkou i bez ní; `OpenFile` odmítne `.cmd` (nepřijatý typ) i chybějící soubor.
  - „work list“: po restartu se obnoví celý seznam i skrytá vybraná položka, filtr ani rozsah se neukládají.
  - „2000 items“: 18–27 ms na úhoz (filtr, řádky, výběr) bez nového řazení; hledání čeká na pauzu.
- Upravené starší aserce podle schváleného zadání (ne oslabené): `FileListTests.VerifyWorkspace` zakazoval pole hledání
  z rozhodnutí `a720c59` – nyní vyžaduje lištu filtrů nad seznamem uvnitř panelu seznamu a dál, že seznam přímo navazuje
  na akce; `ImageRedesignTests.Menus` – tři primární tlačítka plus výběr rozsahu a počet, kontextová nabídka seznamu je
  nabídka položky (Další zůstává); `IceWorklistUiTests.Captures` – Zkontrolovat soubory hledá v nabídce Další.
- Nalezeno a opraveno během testů: popisek počtu v liště byl o 4 px užší, než vyžaduje kontrola ořezu, a na minimální
  šířce okna lišta přetékala → popisek má výšku tlačítek, lišta při nedostatku místa zkrátí názvy rozsahu a pak skryje
  počet (zůstane v popisku). Test hledání „02“ mohl náhodně trefit GUID dočasné složky → hledá se „ier-02“.
- Regrese (změněné cesty: přestavba seznamu a výběr, příprava a číslování dávky, plán, přejmenování, Otevřít výstup,
  lišta akcí, kontextová nabídka): `--prism-ice` 42/42 (se snímky), `--image-batch-ui` 25/25, `--image-batch-retry` 5/5,
  `--image-workspace` 28/28, `--image-redesign` 18/18, `--prism-icd --ui` 28/28, `--prism-icc --ui` 14/14,
  `--image-batch-layout` 1/1, `--converter-workspace-release` 1/1, `--preview-panel` 1/1, `--file-list` 1/1. Celé řešení
  (včetně Pathfinderu nad změněným `RadimHub.Controls`) sestaveno bez chyb a varování.
- Nespouštěno: nastavení a profily (`--settings-*`), `--prism-conversion`, ImageDownloading, engine – beze změny cest;
  `ShellLocations` přidává jen nový soubor (Pathfinder ho nepoužívá). Skutečné otevření aplikace a Průzkumníku se
  v automatických testech nahrazuje háčkem; `ShowInFolder`/`OpenFile` nad skutečným shellem jsou neověřené automaticky
  (k ruční kontrole v Release).
- Vizuální kontrola `artifacts/ice/shots/e7`: lišta filtrů, rozsah a počet ve světlém i tmavém motivu, kompaktní okno
  940 × 660 (filtr Čekající, rozsah Zobrazené), kontextová nabídka položky v obou motivech (neaktivní akce výsledku
  čitelně potlačené). Logy `artifacts/ice/e7-logs` (`run1` = první běh s nálezy výše).
- Release win-x64 (IC-E7): framework-dependent ze zdrojů commitu `fa7d4ea`, stejným příkazem jako v E6. Bez chyb,
  lock soubory beze změny; 235 souborů; `ProductVersion` Shell `0.6.0+fa7d4ea…` (verze beze změny). Zrcadleno do
  `artifacts/current` (SHA-256 všech souborů shodné), mezivýstupy publikace smazány. Na jiném počítači je pro ruční
  test potřeba nové sestavení. K ruční kontrole: Otevřít/Zobrazit v Průzkumníku nad skutečným shellem.

### 5.3i Testy (IC-E7.1, nově naměřeno 9. 12. 2026)

- Nové cílené testy v `IceFilterUiTests` (`--prism-ice --only "IC-E7.1"`), 2/2:
  - „typed search still waiting“ (E7-R01): text se zapisuje přímo do skutečného pole `ImageSearch` (ne `SetSearch`)
    a akce se spustí hned, před uplynutím pauzy. Ověřeno: psaní samo nefiltruje (debounce zůstal); rozsah Vybrané –
    start odmítnut, poté text, filtr, zobrazené řádky a výběr souhlasí a počet rozsahu je přepočtený; rozsah Zobrazené –
    kontrola plánu odmítnuta; retry odmítnut; přejmenování se neotevře, druhý pokus nabídne jen zobrazený výběr;
    celý seznam – dávka proběhne se všemi 3 zdroji; nabídka položky z klávesnice se neotevře; hledání, které zobrazené
    řádky nemění, kopírování nezdrží; odebrání – první pokus odmítnut, druhý odebere jen zobrazenou vybranou položku;
    bez akce se hledání použije po pauze.
  - „context menu target“ (E7-R02): pravé kliknutí zprávami myši (`WM_RBUTTONDOWN`/`UP`) na jiný řádek – cílem je
    klepnutý řádek a je jediný vybraný, Otevřít originál otevře jeho soubor; vícenásobný výběr a pravé kliknutí na
    vybraný řádek bez fokusu – cílem je klepnutý řádek, výběr zůstane, „Kopírovat cesty (2)“; prázdná plocha – žádný
    cíl, akce nad jedním souborem neaktivní, záhlaví „Žádná položka…“; klávesnice (`WM_CONTEXTMENU` −1) – zaměřený
    vybraný řádek; změna fokusu po otevření nabídky cíl nezmění. Zalogované chování nativního seznamu: pravé kliknutí
    na vybraný řádek přesune fokus na něj a ponechá výběr 2; prázdná plocha zruší výběr.
- Skutečná systémová kvalifikace bez háčku (E7-R03, `--prism-shell-live`, 1/1, záznam
  `artifacts/ice/e71-logs/ice-shell-live.txt`): složka `Zkouška – mezery & (závorky), #1 ü+@[x]'!`, soubor
  `Žluťoučký kůň – 01 (kopie) & spol, č. 2.png`, výstup do `Výstup – č. 1 & spol` (.jpg). Ověřeno (VERIFIED, 5/5):
  Zobrazit originál i výsledek v Průzkumníku – okno Průzkumníku dané složky s právě tímto souborem označeným (zjištěno
  přes Shell.Application: složka a vybrané položky); Otevřít originál i výsledek – nové okno aplikace Fotky (`Photos`)
  s názvem souboru v titulku; chybějící výsledek – otevřené okno Průzkumníku existující výstupní složky a stav
  „Soubor na tomto místě už není… Otevřena je jeho původní složka…“. Otevřená okna test zavřel; dotaz na asociaci
  přípon vrací u aplikace Fotky (UWP) „bez spustitelného souboru“, ověření proto stojí na nalezeném okně. Proces
  Fotky zůstal po zavření okna v pozadí (chování aplikace). Ověřeno na tomto počítači (Windows 11, interaktivní
  plocha); na jiném počítači závisí na výchozí aplikaci pro obrázky.
- Regrese (změněné cesty: příprava dávky, odebrání, přejmenování, akce položky, kontextová nabídka seznamu, detail,
  Otevřít výstup, rozšířená nastavení): `--prism-ice` 44/44 (se snímky), `--image-batch-ui` 25/25,
  `--image-batch-retry` 5/5, `--image-workspace` 28/28, `--image-redesign` 18/18, `--prism-icd --ui` 28/28,
  `--prism-icc --ui` 14/14, `--converter-workspace-release` 1/1, `--file-list` 1/1. Rozložení se neměnilo
  (`--image-batch-layout`, `--preview-panel` nespouštěny); nastavení, konverzní služba a engine beze změny.
- Nalezeno: snímky kontextové nabídky ze záznamu `PrintWindow` byly během animace rozbalení černé (vada snímání
  v testu, ne UI); test nyní počká na zobrazení, ověří cíl v záhlaví a snímá z obrazovky. Vizuální kontrola
  `artifacts/ice/shots/e71`: nabídka se záhlavím cílového souboru ve světlém i tmavém motivu, lišta filtrů a rozsahu
  beze změny proti E7. Logy `artifacts/ice/e71-logs`.
- Release win-x64 (IC-E7.1): framework-dependent ze zdrojů commitu `ef63cb4`, stejným příkazem jako v E6. Bez chyb,
  lock soubory beze změny; 235 souborů; `ProductVersion` Shell `0.6.0+ef63cb4…` (verze beze změny). Zrcadleno do
  `artifacts/current` (SHA-256 všech souborů shodné), mezivýstupy publikace smazány. Na jiném počítači je pro ruční
  test potřeba nové sestavení.

### 5.3j Testy (IC-E8, závěrečná kvalifikace, 9. 12. 2026)

Rozsah: produktový kód se od `84e5214` (a od `ef63cb4`) nezměnil; IC-E jako celek změnilo modul Prism, engine
`RadimHub.ImageProcessing`, FileNaming (nové soubory), `RadimHub.ImageDownloading.csproj` (`InternalsVisibleTo`)
a sdílený `RadimHub.Controls` (nový soubor `ShellLocations`). Shell, Core, Contracts, knihovna profilů, Backup ani
úložiště se v IC-E neměnily (`git diff 145e0f2..HEAD -- src`). Proto: celá sada IC-E, sady enginu a jeho konzumentů
jednou za etapu, sestavení celého řešení; nastavení a UI regresní sady převzaty (kód beze změny od jejich běhu).
Logy `artifacts/ice/e8-logs`, snímky `artifacts/ice/shots/e8`.

**Nově naměřeno:**

- Integrované scénáře `--prism-ice --only "IC-E8"` (`IceQualificationTests`), syntetická data v dočasných složkách:
  1. Místní import 3 souborů + stažení 2 obrázků přes dialog URL (testovací transport, adresy s tajným dotazem) →
     hledání podle původu („katalog“ je jen v adrese) → výběr → JPEG, kvalita 80 → rozsah Vybrané → kontrola plánu →
     dávka z plánu: převedeny přesně 2 vybrané zdroje do cest z plánu → Otevřít výsledek (háček: „open“ skutečný
     výstup) → skrytý výběr (lokální a stažený, hledání skryje lokální) → restart: seznam 5, filtr neobnoven, výběr
     včetně skrytého, původ URL, historie s výstupní cestou, nic nepřevedeno; výsledek z historie se otevře; odebrání
     stažených položek smaže jen vlastní stažené soubory, publikovaný výsledek a místní originály zůstanou (SHA-256).
  2. Grafický ořez tažením v náhledu (40, 30 → 200, 150) → Hotovo → grafika z knihovny vlevo nahoře → JPEG s cílovou
     velikostí 6 kB → šablona `produkt-{Counter}-{Width}x{Height}` → Použít → plán → dávka: plán i výstup
     `produkt-001-160x120.jpg`, `produkt-002-160x120.jpg`; soubory ≤ 6 000 B, cíl splněn, rozměry 160 × 120,
     zelená grafika v rohu a ne mimo něj; zdroje beze změny.
  3. Předvolba Produktová fotografie → Uložit jako nový profil → změna kvality 72 (neuložené změny) → zavření
     a znovuotevření záložky → restart: pracovní nastavení (JPEG, 72, kroky předvolby), aktivní profil i stav
     „neuložené změny“ zachovány; Zahodit vrátí 90; po dalším restartu čistý profil.
  4. Přejmenování všech 4 zdrojů šablonou `produkt-{Counter}` (obsah se přesune s názvy, výběr a pracovní seznam
     sledují nové cesty) → filtr formátu PNG → řazení sestupně → šablona výstupu `vystup-{Counter}` → rozsah
     Zobrazené: převedeny 3 zobrazené, čísla 1–3 v novém pořadí, skrytý JPEG nepřeveden.
  5. Existující `a.jpg` ve výstupu → Číslovat (`a (1).jpg`, cizí soubor beze změny); chybějící zdroj vyřazen
     kontrolou souborů a do dávky nevstoupí; zdroj poškozený až po kontrole selže v dávce → oprava → filtr Chybové
     (ukáže chybu i nedostupný zdroj) → retry vybraných: opakuje se jen opravitelná chyba; neurčitá publikace jiné
     položky zablokuje dávku i v rozsahu Zobrazené, který ji neobsahuje; odebrání položky originál nesmaže; 150
     souborů – zrušení dávky za běhu: hotové výstupy zůstanou, žádná značka přerušení, další dávka (Přeskočit)
     doplní přesně zbytek bez duplicit.
  Výsledek 5/5 (po opravě dvou chybných očekávání testu, kap. 3.6; první běh `run1.log`).
- Celá sada `--prism-ice` (E1–E8 bez snímků): 43/43 (`prism-ice-final.log`, 319 s). Předchozí běhy: 40/42 s dvěma
  selháními E2 rušenými klávesou Shift (`prism-ice.log`), opakování E2 4/4 a 3/4 (`e2-rerun*.log`), po úpravě
  pomocníka 4 × 4/4 (`e2-guard*.log`) a celá sada 42/42 (`prism-ice-2.log`, před přidáním testu měřítka).
- Logické měřítko 100, 125, 150 a 200 % × Light/Dark × okno 1100 × 760 a nejmenší (840 × 600 vnější): lišta filtrů
  celá uvnitř, bez překryvů, text výběrů a tlačítka Zrušit filtry neoříznutý, pole hledání čitelné, lišta uvnitř
  seznamu, rozsah Zobrazené 1 (16/16 kombinací, `scaled.log`). Vizuální kontrola 8 snímků 150 % a 200 %: čitelné, bez
  překryvů; v nejmenším okně se popisek rozsahu adaptivně skryje. Artefakty metody (ne vady): sloupce seznamu se
  logickým měřítkem nepřepočítají a pole hledání je vyšší než výběry (skutečné DPI škáluje oboje); okno větší než
  obrazovka nechá na snímku prázdný pás.
- Skutečný shell `--prism-shell-live` (`ice-shell-live.txt`), všech pět dílčích kontrol samostatně:
  VERIFIED zobrazit originál v Průzkumníku (okno složky `Zkouška – mezery & (závorky), #1 ü+@[x]'!` s označeným
  souborem); VERIFIED zobrazit výsledek v Průzkumníku (`Výstup – č. 1 & spol`, soubor označen); VERIFIED otevřít
  originál (okno aplikace Fotky s názvem souboru); VERIFIED otevřít výsledek (okno Fotky); VERIFIED chybějící
  výsledek otevře existující složku a stav to uvede. INFO: asociace přípon u UWP aplikace Fotky „none (0x80070483)“,
  ověření proto stojí na nalezeném okně. Souhrn 1/1. Shoda s E7.1 (kód akcí beze změny).
- Engine a konzumenti (jednou za etapu, engine se v IC-E měnil v E1–E4 a E6): `RadimHub.ImageBatch.Tests`
  `--ice-preview` 4/4, `--ice-crop` 3/3, `--ice-naming` 5/5, `--ice-dryrun` 2/2; výchozí sada 36/39 (tři známá
  selhání, viz níže); `RadimHub.ImageProcessing.Tests` 174/175 → po upřesnění testu B3 175/175;
  `RadimHub.ImageDownloading.Tests --checks-only` 8/8 sad.
- Sestavení celého řešení `RadimHub.slnx` (Debug): bez chyb a upozornění – všichni konzumenti `RadimHub.Controls`
  (nový `ShellLocations`), FileNaming (Synapse) a enginu.

**Přehodnocení dřívějších environmentálních selhání** (`batch-default.log`):

- „C1 real symlink and junction aliases…“ a „C1 source symlink node…“: `CreateSymbolicLinkW` vrací 1314
  (`ERROR_PRIVILEGE_NOT_HELD`) – účet nemá oprávnění vytvářet symbolické odkazy (bez vývojářského režimu či
  administrátora). Omezení prostředí, beze změny proti IMAGE_CONVERTER E1/E1A/E2 a IC-D; produktové cesty symlinků
  tím zůstávají na tomto počítači neověřené (junction část prvního testu se nedostane ke slovu).
- „C3 module navigation…“: „Registrace DragDrop se nezdařila“ s `ThreadStateException` – testovací program má
  `async Task Main`, UI kód tedy běží ve vlákně MTA; aplikace i UI sady `RadimHub.Tests` běží v STA. Vada
  testovacího hostitele (ne produktu, ne prostředí); IC-E cestu registrace drag & drop neměnilo. Návrh pro IC-F:
  spouštět tento test v STA vlákně.
- Nestabilita `--image-batch-retry` z IC-E6.1 byla produktová a opravená tehdy; v IC-E8 se sada nespouštěla (kód beze
  změny od posledního běhu 5/5).

**Bezpečnostní kvalifikace** (žádná nová infrastruktura; mechanismy IC-E6 až IC-E7.1 beze změny, doklady v celé sadě
43/43):

| Mechanismus | Doklad (test v `--prism-ice`) |
| --- | --- |
| Ochrana revizí seznamu, nečitelný a novější dokument | IC-E6 store; IC-E6.1 unreadable list; IC-E6.2 consent |
| Evidence vlastnictví se SHA-256, mazání ověřeným handlem | IC-E6.2 ownership proof; IC-E6.1 managed downloads; IC-E8 scénář 1 |
| Koordinace úklidu s importem a stahováním | IC-E6.1 managed downloads (import zastaví připravený úklid); stahování a přejmenování drží stejnou bránu `Gate.Hold()` (ověřeno kódem, přímý test souběhu jen pro import) |
| Ochrana externích originálů a publikovaných výsledků | IC-E6.1 managed downloads; IC-E7 context actions; IC-E8 scénáře 1, 2 a 5 (SHA-256 originálů, výsledek po odebrání položky) |
| Trvalý záznam startu dávky | IC-E6 interrupted batch; IC-E6.1 failed saves |
| Výslovný souhlas s dávkou bez záznamu | IC-E6.2 consent |
| Viditelné oznámení selhání uložení | IC-E6.1 failed saves (relace, zavření záložky, ukončení) |
| Konzistence čekajícího hledání, výběru a rozsahu | IC-E7.1 typed search; IC-E7 batch scope; IC-E8 scénáře 1, 4 a 5 |
| Zálohy a obnova nepřenášejí seznam ani stažené soubory | IC-E6 backup |

**UI kvalifikace** (převzaté platné důkazy; produktové UI se od nich neměnilo):

| Oblast | Doklad |
| --- | --- |
| Světlý a tmavý motiv | snímky `shots/e1`–`e71` (každá etapa oba motivy), `shots/e8` |
| Kompaktní a standardní rozložení, nejmenší okno | `shots/e1`, `e3`, `e4`, `e7`; `--image-redesign` D3 Geometry (100–200 %, tři velikosti, lišta akcí včetně rozsahu, E7.1: 18/18) |
| DPI | logické měřítko 100–200 % (`--image-redesign` a IC-E8 lišta filtrů); fyzický přechod mezi monitory s různým DPI neověřen (oba monitory 96 DPI) |
| Kontextové nabídky a zkratky | IC-E7 context actions, IC-E7.1 menu target, `shots/e71` (záhlaví cíle v obou motivech); Ctrl+F, Esc, Enter, Ctrl+Shift+C, Del, Ctrl+Enter |
| Přepínání a znovuotevření záložek | IC-E6 list and results, IC-E1 closing while rendering (F-06), IC-E8 scénář 3 |
| Chování za běžících operací | IC-E1 stale preview, IC-E5 cancellation, IC-E6.1 failed saves, IC-E7 scope (snímek při startu), IC-E8 scénář 5 (zrušení dávky) |

**Převzaté výsledky** (doloženě beze změny kódu od jejich běhu): `--settings-imageconverter` 34/34,
`--settings-composition` 22/22, `--prism-conversion` 4/4 (IC-E6.2, nastavení a služba konverze od té doby beze změny);
`--image-batch-ui` 25/25, `--image-batch-retry` 5/5, `--image-workspace` 28/28, `--image-redesign` 18/18,
`--prism-icd --ui` 28/28, `--prism-icc --ui` 14/14, `--converter-workspace-release` 1/1, `--file-list` 1/1 (IC-E7.1,
produktový kód od `ef63cb4` beze změny); `--image-batch-layout` 1/1 a `--preview-panel` 1/1 (IC-E7).

**Neprovedeno:** kompletní regresní sada RadimHubu (finální kvalifikace Prismu je IC-F, IC-E neměnilo Shell ani
ostatní moduly), testy Synapse (FileNaming jen nové soubory), fyzický přechod mezi monitory s různým DPI, skutečné
stahování ze sítě (jen testovací transport enginu), symlinky (oprávnění), síťové a NAS umístění, dlouhodobé zátěžové
a distribuční testy (nedotčené).

- Release win-x64 (IC-E8): framework-dependent ze zdrojů commitu `44ec36a`, stejným příkazem jako v E6. Bez chyb,
  lock soubory beze změny; 235 souborů; `ProductVersion` Shell i Prism `0.6.0+44ec36a…` (verze beze změny).
  Zrcadleno do `artifacts/current` (SHA-256 všech 235 souborů shodné), mezivýstupy publikace smazány. Produktový kód
  je shodný s `ef63cb4`; sestavení se nespouštělo na skutečných uživatelských datech. Na jiném počítači je pro ruční
  test potřeba nové sestavení. Logy a snímky všech etap (`artifacts/ice/e*-logs`, `artifacts/ice/shots`) zůstávají
  jako důkazy do uzavření review.

### 5.4 Známá omezení

- Vyhledávání a filtry (IC-E7): hledá se v údajích v paměti (název, cesta, formát, výstup, stav, adresa URL), ne
  v metadatech souboru; filtr vlastností obrázku je jen formát. Filtr, hledání a rozsah se neukládají. Vybrané položky
  skryté filtrem zůstávají vybrané, ale akce je nezahrnou (souhrn to uvádí); pro jejich zrušení je zobrazte. Neurčitá
  publikace kdekoli v seznamu blokuje dávku i v užším rozsahu (zachované pravidlo). Kontextové akce: Otevřít originál
  a výsledek jen pro obrazové přípony; vícestránkový výsledek otevře první stránku; nedostupné síťové umístění se
  ohlásí až po časovém limitu systému (na pozadí, další akce položky mezitím čekají). Přesunutý soubor se nehledá na
  nové cestě. Přejmenování („všechny“) dál pracuje s celým seznamem, výběr jen se zobrazenými položkami.

- Obrázky nad 4 Mpx se pro zobrazení zmenšují; 1:1 u nich není pixelově přesné (náhled to uvádí).
- Vícestránkové zdroje: náhled ukazuje první stránku.
- Náhled 24 Mpx trvá jednotky sekund (běží na pozadí, UI zůstává plynulé).
- Editor ořezu: pod měřítkem 1:1 pokrývá bod obrazovky více pixelů obrazu, přesné pixely se zadají zoomem,
  klávesnicí nebo numericky. Poměrový ořez (kotva) se graficky needituje, jen zobrazí. Individuální ořez po
  položkách není v rozsahu.
- Šablony: `{Width}`/`{Height}` nejsou dostupné s ořezem podle obsahu a cílovou velikostí se zmenšováním (odmítnuto
  předem, bez pozdního dokončení názvu).
- Přejmenování: identita souboru se ověřuje délkou a časy (ne obsahem); v plánu se dlouhý důvod zkracuje (celý je
  v popisku řádku). Návrat přejmenování (Undo) není v rozsahu. Symbolické odkazy se nepřejmenovávají.
- Náhled plánu: velikost výsledného souboru a rozměry po ořezu podle obsahu určí až konverze; u vícestránkových zdrojů
  uvádí počet stránek, názvy jednotlivých stránek neplánuje. Náhled přečte a dekóduje hlavičky všech zdrojů (u velkých
  dávek trvá úměrně inspekci před dávkou).
- Import z URL: najednou nejvýše 200 adres; zobrazená adresa skrývá dotaz, ale citlivé části v samotné cestě adresy
  rozpoznat nelze. Opakované stažení téže adresy v jiném stažení vytvoří nový soubor (deduplikace enginu platí v rámci
  jednoho stažení). Předvolby jsou dostupné ze šipky profilu; s nedostupnou knihovnou profilů se nabídka nezobrazí.

- Pracovní seznam (E6): opakování jen chyb z dřívější relace (retry) ani CSV historických výsledků nejsou k dispozici;
  novou dávku spouští uživatel nad celým seznamem (rozsah dávky přinese E7). Přesunutý zdroj nelze přiřadit k nové
  cestě (odebrat a přidat znovu). Změna zdroje se pozná podle délky a času poslední změny, ne podle obsahu. Při
  vynuceném ukončení může chybět posledních ≤ 2 s změn seznamu (dávka se ukládá ihned). Zápis seznamu po cizí změně
  je do konce relace zablokovaný (stejně jako `workspace.json`) a v této relaci se pak nic neuklízí. Kontrola
  dostupnosti nedostupné síťové cesty trvá podle časového limitu systému (běží na pozadí, dávku lze spustit až po ní).
- Spravované úložiště (IC-E6.1, IC-E6.2): Prism odstraňuje jen soubory ze své evidence s úplným důkazem (identita
  a SHA-256). Stažené soubory z doby před IC-E6.1, ze seznamů formátu 1 a 2 (bez hashe) a z nečitelného seznamu zůstávají
  ve složce `downloads\` trvale (uživatel je může smazat ručně). Ověření obsahu přečte celý soubor (stažené soubory
  jsou omezené limitem stahování).
  Soubor, jehož identitu nelze při stažení prokázat (např. datová složka na namapované jednotce `subst` nebo za
  odkazem), se do evidence nezapíše a také zůstane. Záznam se zahodí i u souboru, který jiný program nahradil, opatřil
  dalším názvem nebo přesunul. Soubor zamčený jiným programem zůstane v evidenci a zkusí se při dalším úklidu. Prázdná
  podsložka, ve které zůstal cizí soubor, se neodstraní. Během úklidu (krátce, pod zámkem zapisovatele) může souběžný
  zápis seznamu z jiného okna selhat jako přechodná chyba a zopakuje se dalším uložením.
- Start dávky (IC-E6.1) čeká na zápis seznamu na pozadí; při selhání zápisu se dávka nespustí (stavový řádek uvede
  důvod), lze ji spustit znovu. Se zablokovaným seznamem se Prism ptá před každou dávkou (souhlas se nepamatuje).
- Oznámení o neuloženém seznamu (IC-E6.2) se při ukončení aplikace zobrazí i po zavření hlavního okna; proces skončí
  až po jeho zavření. V relaci se zablokovaným seznamem se zobrazí při každém zavření, i když se od zablokování nic
  nezměnilo.

- Kvalifikace (IC-E8): DPI ověřeno logickým měřítkem 100–200 %, ne fyzickým přechodem mezi monitory s různým DPI.
  Import z URL ověřen testovacím transportem enginu, ne skutečnou sítí. Symbolické odkazy na tomto počítači neověřitelné
  (oprávnění). Otevření v aplikaci ověřeno s aplikací Fotky (Windows 11); jiný výchozí program se může chovat jinak.
  UI testy sdílejí interaktivní plochu: fyzicky držená klávesa nebo zásah do oken je může ovlivnit (editor ořezu na
  modifikátory čeká, ostatní testy ne).

### 5.4a Technický dluh a otevřené body pro IC-F

- Otevřené body převzaté z IC-D a zadání IC-E (kap. 1.9): souhrnná paměť souběžných dávek s grafikou, životní cyklus
  snapshotů podkladů v programovém `PrismConversionSession`, závěrečná kompatibilita a kvalifikace Prismu, výkon,
  příprava vydání (verze Prismu a enginu, CHANGELOG), rozhodnutí o self-contained distribuci.
- Kompletní regresní sada RadimHubu před vydáním (v IC-E záměrně neprovedena).
- Testovací hostitel `RadimHub.ImageBatch.Tests` běží v MTA (`async Task Main`), test „C3 module navigation“ proto
  vždy selže; spouštět ho v STA vlákně. Testy symlinků vyžadují oprávnění (vývojářský režim nebo samostatné ověření).
- Rozsah testů enginu: při změně `RadimHub.ImageProcessing` spouštět i `RadimHub.ImageProcessing.Tests` (mezera z E3,
  kap. 3.6).
- Funkční omezení IC-E k rozhodnutí v IC-F nebo backlogu (kap. 5.4): Undo přejmenování; retry a CSV historických
  výsledků; přiřazení přesunutého zdroje k nové cestě; ukládání filtru a rozsahu; filtr podle vlastností obrázku;
  individuální ořez po položkách; migrace Pathfinderu na `ShellLocations` (RH-076 v Pathfinderu, RH-001); obecný dry
  run pro další moduly (RH-042); trvalá historie zpracování (RH-039).
- Rozhraní pro testy (`…ForTest` háčky) v modulu Prism přibyla v každé etapě; jsou interní, ale stojí za revizi při
  vydání.
- Integrace s `main`: `origin/main` (`d39577b`) má novější dokumentaci včetně konsolidované ROADMAP 3.0 (Prism
  zachycen ke commitu `a994981`, přidělena RH-077). Větev mění v ROADMAP jen řádky Prismu; při finální integraci
  sloučit věcně podle poznámky v ROADMAP na `main` (zachovat obě strany, ověřit úplnost RH-ID a odkazů), nepřepisovat
  starší kopií. Ostatní dokumenty měněné v IC-E (PRISM_AUDIT, příručka, architektura, SETTINGS_PROFILES_BACKUP)
  `main` od rozvětvení (`34698ec`) neměnil; jediný překryv je ROADMAP.

Vyřešeno v IC-F ([PRISM_IC_F.md](PRISM_IC_F.md)): paměť souběžných dávek a snímky (kap. 3), test C3 v STA a
výsledek NOT VERIFIED u symlinků (kap. 7), kompletní regrese (kap. 8), návrh verzí a distribuce (kap. 10). Funkční
omezení IC-E zůstávají v backlogu beze změny.

### 5.5 Doporučený další krok

- Nezávislé review IC-E8 a rozhodnutí o uzavření IC-E. Doporučení: **GO** pro uzavření IC-E – všechny požadavky
  etapy jsou implementované a kvalifikované (kap. 5.2a, 5.3j), bez otevřených produktových chyb; zjištění IC-E8 byla
  zastaralý test, chybná očekávání testů, rušení ze sdílené plochy a mezera v příručce (kap. 3.6), vše vyřešeno.
  Zbývající rizika jsou omezení prostředí a ověření (kap. 5.4) a body pro IC-F (kap. 5.4a).
- Po schválení: vydání verzí a merge do `main` podle rozhodnutí uživatele; IC-F až po schválení.
- Na jiném počítači stačí běžné sestavení; `artifacts/` Git nepřenáší. Pracovní seznam je místní provozní stav,
  mezi počítači se nepřenáší (ani zálohou).
