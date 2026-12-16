# Modernizace Nastavení a Domů (SET-A až SET-F)

Pracovní větev `feature/settings-modernization` z `main` `8de6211` (Pathfinder 1.17.0, Controls 0.5.0, Shell 0.11.0).
Evidence požadavků: [SET-01 až SET-12 a RH-080 v roadmapě](ROADMAP.md#praktické-testování--nastavení-a-domů-14-12-2026).

## Schválené zadání · 15. 12. 2026

Radim schválil realizaci SET-01 až SET-12 a RH-080 v blocích SET-A až SET-F včetně průběžných commitů a pushů pracovní
větve, cíleného testování a lokálního kandidáta v `artifacts/current`. Neschvaluje finální vydání, změnu verzí, tag ani
merge do `main`.

- **Společné zásady:** osobní desktopová aplikace WinForms, minimum nové infrastruktury, stávající Controls, motivy,
  akcenty a lokalizace. Standardem je vektorové vykreslování, PNG experiment (zrušený v `533cac2`) se neobnovuje.
  Zachovat data, kontrakty, výchozí hodnoty, funkce, ochrany, tray, pracovní kontext a zálohování. Formáty záloh a dat
  beze změny, žádné automatické mazání ani oslabení validace. Oba motivy, běžné i menší okno, logické rozměry,
  klávesnice a přístupné názvy. Kompaktní formuláře: popisky vlevo, prvky vpravo, přiměřené šířky, sekce, přepínače,
  posuvník průhlednosti, krátké tooltipy, viditelné infoboxy a technika v Podrobnostech.
- **SET-A (SET-01, SET-12):** společný vizuální jazyk formulářů, ploché levé menu s ikonami (220–250 logických px),
  sekce Vzhled, Obecné, Zálohování a údržba, O aplikaci; nový vektorový symbol Nastavení na stávajících místech. Čtyři
  volby tray a autostartu nezávislé s původními výchozími hodnotami.
- **SET-B (SET-04):** zmapovat centrální správu profilů, chybějící funkce přesunout do modulu (Prism), teprve potom
  odstranit centrální záložku Profily. Knihovny, identifikátory, data a Backup V2 beze změny.
- **SET-C (SET-05 až SET-09):** karty Ruční záloha, Automatické zálohy, Obnova, Diagnostika a úložiště nad stávajícím
  enginem V2. Ruční záloha do AppData nebo vlastní místní složky; jednoduchý formulář automatických záloh; obnova ze
  složky s automatickým ověřením vybraného archivu; diagnostika ze stávající infrastruktury. Zahrnutí Synapse do
  automatických záloh a vlastní cílovou složku automatických záloh pouze prověřit a navrhnout, neimplementovat.
- **SET-D (SET-10, SET-11):** O aplikaci s kartami Přehled aplikace a Historie změn. Skutečné verze z `ComponentVersion`
  a metadat, historie z přibalených `CHANGELOG.md`, offline a bez nové databáze.
- **SET-E (SET-02, SET-03):** Classic Grid a Dashboard Workspace beze změny. Editorial Workspace jako střídmý typografický
  kandidát (směr A) ke kontrole, Application Dock jako vycentrovaný spodní launcher s vlastním vodorovným posuvem.
- **SET-F (RH-080):** nezávislý svislý posuv levých a pravých panelů přednostně společným lokálním řešením v Controls.
- **Testování:** po každém bloku cílené ověření a vizuální kontrola, malé izolované profily a archivy, orientačně nejvýše
  10 minut aktivního běhu na blok mimo build. Bez plošné regrese (posoudí se před SET-RELEASE). Kandidát je kompletní
  Release win-x64 v `artifacts/current` včetně XmlWorkeru s publikovaným smoke testem.
- **Mimo rozsah:** Scribe, Harvester, další moduly, plošný redesign modulů, aktualizační služba, nová databáze historie,
  síťové zálohování.

## SET-A – Nastavení, designový standard a navigace (SET-01, SET-12)

**Hotovo.**

- Ploché levé menu (`SettingsNavItem`, odvozené z `HubButton`; názvy `SettingsSection{Id}` i výběr přes `Primary`
  zůstaly): tematické ikony, tlumený hover, aktivní položka s jemným akcentním podbarvením a svislou linkou, fokus jako
  samostatný obrys. Šipky, Home a End přesouvají fokus, Enter otevírá sekci. Šířka 236 logických px, v úzkém okně 196.
  Nad menu je titulek s novým symbolem Nastavení. Menu je samostatně posuvný panel.
- Nový vektorový symbol Nastavení: geometrické ozubené kolo s osmi zuby a nábojem (`HubDrawing.Gear`) na jediném místě,
  v `HubIcon.Settings`. Odtud ho přebírá záhlaví, záložka Nastavení, menu i karta Nastavení na Domů. Žádné PNG ani
  nová knihovna.
- Formuláře (`SettingsForm.cs`, `SettingsPage`): karty sekcí s ikonou, řádky s popiskem vlevo a prvkem u pravého okraje,
  rozbalovací seznamy 300 logických px, maximální šířka formuláře 880 px, tooltipy, tlumené nápovědy, infoboxy a
  sbalitelné Podrobnosti. Sdílený přepínač `FluentToggle` v Controls (je to `CheckBox`).
- Vzhled: sekce Motiv, Domovská obrazovka, Karty modulů, Pracovní přehled, Hodiny a datum. Všechny dosavadní volby a
  jejich význam zůstaly. Binární volby jsou přepínače, průhlednost artworku je posuvník 0–75 % po 25 % s hodnotou.
  Motiv se nově použije ihned po výběru jako ostatní volby vzhledu (tlačítko Použít motiv odpadlo).
- Obecné: Chování okna (tři nezávislé volby tray) a Spuštění na tomto počítači (autostart). Výchozí hodnoty, okamžité
  ukládání i vracení při chybě zápisu beze změny. Informace o skutečném ukončení je viditelný infobox, místní povaha
  autostartu zůstává u volby.
- Stránky Profily, Úložiště a Diagnostika zůstávají funkční do dokončení SET-B a SET-C.

**Ověření (nově, 15. 12. 2026):**

- `--settings-modernization` 2/2 (12 s): pořadí a ikony menu, šířka, klávesnice; okamžité uložení přepínače,
  posuvníku, karet a motivu do `settings.json`; zobrazení uložených hodnot po návratu; čtyři volby tray s výchozími
  hodnotami a nezávislým uložením; zarovnání přepínačů a ořez v každé sekci, maximální šířka formuláře.
- Snímky v `artifacts/set/shots-a`: tmavý a světlý motiv, 1280 × 860 a 900 × 640, začátek a konec Vzhledu, Obecné,
  fokus menu.
- Cílené regrese prošly: MEM-01B (karta Nastavení), ST-B (tray a restart V2), RN-03.1 (výběr rozložení klávesnicí).
- `UI: settings workspace preserves module…` (`--shell-ui`) prošel až po aserci po kliknutí na Domů. Ta očekává aktivní
  modul a viditelný editor i po `ShowHome`, které od záložek RN-02 modul deaktivuje; `MainForm` ani hlavička se
  neměnily. Známé nesouvisející selhání zastaralého testu. Test byl upraven jen v kontrole Tabu (Tab přesune fokus na
  jinou položku menu) a o kliknutí na zrušené tlačítko Použít motiv.

## SET-C – Zálohování a údržba (SET-05 až SET-09)

**Hotovo.** Zálohování a údržba má čtyři karty: Ruční záloha, Automatické zálohy, Obnova, Diagnostika a úložiště.
Samostatné sekce menu Úložiště a Diagnostika odpadly; ID `SettingsSection4` a `SettingsSection7` zůstala. Bezpečnostní
brány V2 (soukromé složky, ověření integrity, revize evidence, zámky, náhled, potvrzení, body návratu, řízený restart)
jsou beze změny; formát záloh ani evidence se nezměnil.

- **Ruční záloha (SET-07):** sekce Co zálohovat, Kam uložit, Výsledek. Cíl je datová složka (výchozí) nebo vlastní
  složka na místním disku; poslední vlastní složka se pamatuje v `Backups\V2\locations.json` (jen místně, není součástí
  zálohy). Do vlastní složky se zálohuje do soukromé podsložky „RadimNexus zálohy“ (vlastník a SYSTEM), protože
  publikační protokol V2 vyžaduje soukromý adresář a existující složku uživatele nemění. Jádro přijímá jen pevný místní
  disk: síťové umístění, USB flash ani jiné výměnné médium nepodporuje; UI to řekne a volbu odmítne. Jedinečné názvy
  `RadimNexus-yyyyMMdd-NNN` v cílové složce, nic se nepřepisuje. Jedno tlačítko Vytvořit zálohu, ověření integrity po
  zápisu, Otevřít cílovou složku po úspěchu. Viditelná varování: stejný disk jako data, nešifrovaný volný text Synapse
  (výběr Synapse zůstává souhlasem). Při chybě nikdy není hlášen úspěch.
- **Automatické zálohy (SET-08):** v produkci karta Stav (zapnuto/vypnuto, poslední ověřená záloha, další běh, důvod
  pozastavení – čtení evidence nic nezakládá) a karta Plán: přepínač, rozsah a komponenty, Jak často (hodina, 12 h, den,
  3 dny, týden, vlastní), počet, limit v MiB s přesným převodem na GiB a bajty, jedno tlačítko Uložit nastavení. Uložení
  přečte evidenci, při prvním zapnutí ji založí (jen bez neznámých souborů), zkontroluje revizi a uloží jediný plán
  (nahradí stávající s vyšší revizí). Skutečné konflikty (přerušená operace, neznámé soubory, více plánů, změněná revize)
  se zobrazí a nic se neuloží; řeší se v Pokročilých možnostech, kde zůstalo dosavadní ovládání evidence. Předvolby
  Konfigurační a Kompletní jsou v jádře pevné plány, proto každá úprava hodnot přepne rozsah na Vlastní. Výchozí stav
  vypnuto, zastavení na stropu a žádné automatické mazání beze změny.
- **Obnova (SET-09):** Hledat zálohy v datové složce nebo ve vlastní složce (pamatuje se; prohledá ji i její podsložku
  „RadimNexus zálohy“), navíc Otevřít jiný soubor. Seznam se načítá mimo UI vlákno jen z omezeného `manifest.json`
  (nejvýše 4 MiB), řadí se od nejnovějšího podle `createdUtc` manifestu s místním časem a typem; neplatné archivy jsou
  označené a na konci. Po výběru se záloha sama načte a plně ověří; soubor mimo datovou složku se jako dosud nejprve
  zkopíruje jako ověřená kopie (opakovaný výběr nezměněného souboru kopii znovu použije). Tlačítka Načíst a Ověřit
  odpadla, kontroly zůstaly; rychlá změna výběru ověří jen poslední volbu a starší výsledek zahodí. Po ověření datum,
  typ, rozsah, velikost, verze formátu a komponenty. Sloučit (výchozí) nebo Nahradit, náhled, konflikty, potvrzení,
  body návratu a restart beze změny; výběr ani náhled nezapisují do živých dat.
- **Diagnostika a úložiště (SET-05/06):** stav záloh a obnovy, doba běhu, paměť, probíhající úlohy, moduly s verzemi,
  datová složka, velikosti bodů návratu, migračních kopií, záloh V2 a nově dat modulů (měření mimo UI vlákno).
  Obnovit, Otevřít datovou složku, Kopírovat diagnostiku (bez jména uživatele, názvu počítače a cesty k profilu).
  Bezpečné uvolnění místa je jen návod v Podrobnostech, nic se nemaže.
- Formuláře: karta sekce roste i s textem, který se změní po prvním rozvržení, a řádek tlačítek se zalamuje uvnitř karty.

### Průzkum – neimplementováno (SET-08)

**Synapse v automatických zálohách.** Jádro ho záměrně odmítá na třech místech: `DraftPage.Draft`,
`V2Session.ChangeManaged` (Save) a `AutomaticBackups.CheckSelection`. Důvod: volný text Synapse (názvy, popisy, adresy
a cesty zdrojů) jde do nešifrovaného archivu a ruční záloha váže souhlas na otisk konkrétního snímku
(`SettingsXmlApproval`); automatický běh takový souhlas získat nemůže. Minimální bezpečné řešení: trvalý, odvolatelný
souhlas na úrovni plánu („zahrnout volný text Synapse do automatických záloh“) uložený s revizí plánu a zobrazený ve
stavu; jen režim Vlastní/Kompletní (katalog nepatří do 64 MiB konfigurační zálohy). Dopad: nové pole v `ManagedPlan`
(evidence zakazuje neznámé členy, starší verze ji pak nenačtou – změna formátu evidence vyžaduje schválení), úprava
kontrol v jádře a Shellu, testy Backup.Tests a BackupV2. Odhad: střední blok.

**Vlastní cílová složka automatických záloh.** Primární evidence je vázaná na identitu adresáře `Backups\V2\managed`
a její inventuru; přesun primárního umístění nedoporučuji. Jádro už ale umí ověřenou externí kopii (mirror):
`ManagedPlan.Destination`, `TransferManagedAsync`, rozhodnutí `DecideExternalAsync` (Retry, Jen místní, Vzít na
vědomí) a přenos po cyklu v `CheckManagedAsync`; cíl musí být soukromý adresář na pevném disku (`SupportedDestination`).
Produkce to má vypnuté (`V2Live.MirrorDirectory` je null, Pokročilé ovládání kopii nenabízí). Minimální bezpečné
řešení: v produkci povolit kopii do soukromé podsložky „RadimNexus zálohy“ zvolené složky (stejně jako ruční záloha),
primární zálohy ponechat v datové složce, stav kopie a rozhodnutí při chybě zobrazit v kartě Stav. Dopad: override
`MirrorDirectory` a předání cesty plánovači, volba složky ve formuláři, texty stavů kopie, ověření přenosu, chyby a
nedostupného disku v BackupV2 testech; formát evidence se nemění (pole existují). USB a síť zůstanou nepodporované.
Odhad: menší až střední blok.

**Ověření (nově, 15. 12. 2026):**

- Nový scénář `--backup-v2-lab set-c` (produkční kompozice, izolovaný kořen, KB dat; 75–80 s): síťová složka odmítnuta,
  vlastní složka zapamatována, dvě zálohy `-001` a `-002` v soukromé podsložce, varování stejného disku, seznam obnovy
  (2 platné od nejnovější + neplatný označený, nic nepředvybráno), automatické načtení a ověření s jedinou ochrannou
  kopií a nezměněným zdrojem, odmítnutí neplatného archivu, výchozí vypnuto bez založení evidence, uložení zapnutí,
  vypnutí a opětovného zapnutí jako jediného plánu, diagnostika s daty modulů a očištěný text. Prošel 4× po sobě
  (poslední tři běhy po opravách); v jednom dřívějším běhu jednou selhala kontrola po ověření zálohy a už se
  neopakovala – aserce teď vypisuje podrobný stav.
- Snímky `artifacts/spb-v2-cleanup/set-c` (36): všechny čtyři karty v obou motivech, 1180 × 780 i minimální okno,
  začátek i konec stránky, výsledek ruční zálohy a ověřená obnova. Vizuálně zkontrolováno.
- Cílené regrese prošly: `--backup-v2-lab` ui-plain, managed-ui, visual, manual, live (registrace, roundtrip, import,
  odmítnutí, řízené zálohy, pád), live-visual; `--settings-composition` SPB-09 (úložiště), SPB-07E.4 committed restore
  a unsaved draft; `--settings-modernization` 2/2 po změně rozvržení karet.
- Testy upravené na nové ovládání: Synapse varování (LabWindow), čtvrtá karta (LiveTests, ShellPublishedAcceptance,
  ShellBackupTests), výběr položky seznamu a ověření bez tlačítka (ShellRestoreTests), import přes `RestorePage.Open`
  (ShellPublishedAcceptance – publikovaný scénář nyní nespuštěn).
- Laboratoř V2 vyžaduje Release build v `artifacts/spb-v2-cleanup/build` a soukromou ACL této složky (nastaveno).
- Neověřeno: skutečné dialogy výběru složky a souboru myší, USB a síťový disk fyzicky (odmítnutí ověřeno UNC cestou),
  jiné DPI než 100 %.
- Backlog (kosmetika, pre-existující): skryté rozbalovací seznamy konfliktů v kartě Náhled a potvrzení nechávají prázdné
  místo.

## SET-B – Profily v modulech (SET-04)

**Hotovo.**

- Mapa: centrální stránka Profily měla jediného konzumenta, rodinu „Profily konverze“ modulu Prism
  (`HubComponents.Families`). Prism už v modulu uměl výběr, uložení, uložení jako nový, zahození změn, předvolby a
  zapamatování posledního aktivního profilu. Chybělo přejmenování, duplikace, výchozí profil, odstranění, export a import.
- Doplněno do nabídky profilu v Prism (`ConverterWorkspace.ProfileLibrary.cs`): Přejmenovat…, Duplikovat… (kopie uložené
  verze), Nastavit jako výchozí / Zrušit výchozí profil, Odstranit… (s potvrzením; pracovní nastavení zůstane bez
  profilu), Exportovat… (uložená verze, existující soubor se nepřepíše), Importovat… (konflikt ID: nahradit nebo kopie
  pod novým názvem; konflikt názvu: kopie; nahrazení aktivního profilu nemění pracovní nastavení). Vše přes stejný
  `ProfileStore`, jeho validaci, zámek zápisu a pravidla konfliktů; formát profilů ani knihovny se nezměnil.
- Centrální stránka Profily a `SettingsProfiles.cs` odstraněny; menu Nastavení: Vzhled, Obecné, Zálohování a údržba,
  O aplikaci. Rodina profilů dál existuje pro zálohy a obnovu (Backup V2 profilová data Prism zachovává beze změny kódu).
  Jiná rodina profilů bez hostitele v modulu neexistuje, překážka tedy nenastala.

**Ověření (nově, 15. 12. 2026):**

- `--settings-imageconverter`: nový test SET-04 (přejmenování, duplikace s konfliktem názvu, výchozí profil, export bez
  přepsání, import jako kopie, import nahrazením aktivního profilu, odmítnutí poškozeného souboru, odstranění s potvrzením
  a bez něj, použití jiného profilu poté, žádná sekce Profily v Nastavení) a ostatní testy Prism profilů a přenosu
  (SPB-07C.3) – 15/15 po opravě očekávání výchozího profilu v testu.
- `--settings-modernization` 2/2 (menu se čtyřmi sekcemi).
- Snímky `artifacts/set/shots-b`: Prism a nabídka profilu v obou motivech; zkontrolováno.
- Odstraněné testy centrální stránky: SPB-06 (CRUD na stránce Profily) a ST-B veto ukončení z tray kvůli konceptu na
  stránce Profily – obě funkce zanikly se stránkou.
- Neověřeno: skutečné souborové a potvrzovací dialogy myší (testy používají háčky), malé okno pro nabídku.
- Backlog (pre-existující): v nabídce profilu Prism nejsou neaktivní položky barevně odlišené.

## SET-D – O aplikaci a historie změn (SET-10, SET-11)

**Hotovo** (ověření přibalení v publikovaném EXE proběhne při sestavení kandidáta, viz Stav předání).

- O aplikaci má dvě vnitřní karty (`SettingsAbout.cs`). **Přehled aplikace:** logo, verze aplikace (Shell) a odděleně
  „Společné API modulů“ s vysvětlením, že jde o číslo rozhraní, ne o verzi součásti; dlaždice modulů s vektorovým
  artworkem (`ModuleIllustration.DrawFitted`) a verzí z `ModuleInfo.Version`; dlaždice 14 systémových součástí (Shell,
  Core, Contracts, Controls, Backup, Restore, Integration, Storage, Profiles, FileNaming, ImageProcessing, XmlFeeds,
  XmlProcessing, XmlWorker) s ikonou, verzí a popisem. Verze přes `ComponentVersion.Of` z typu každého sestavení,
  XmlWorker z metadat `XmlWorker\RadimHub.XmlWorker.exe` (bez načtení; chybí-li, „není k dispozici“). Žádné dynamické
  načítání DLL. Sloupce 3 / 2 / 1 podle šířky karty, přepočet při změně velikosti okna.
  RadimHub.ImageDownloading nemá vlastní verzi ani CHANGELOG, proto není v přehledu.
- **Historie změn:** 19 souborů CHANGELOG.md je přibaleno do Shellu jako prostředky `RadimHub.Changelog.<Součást>`
  (`RadimHub.Shell.csproj`), čtou se offline až při prvním otevření karty. Parser (`ChangelogCatalog.cs`): nadpis
  `## X.Y.Z …` je vydání, datum je první ISO datum v nadpisu (jinak „datum neuvedeno“, nikdy z času souboru), zbytek je
  název; `###` je kategorie (v současných changelozích žádné nejsou); nadpisy bez verze nebo označené Unreleased /
  nevydáno se i s obsahem přeskočí. Řazení: datum sestupně, nedatované na konci, pak verze. Filtr „Součást“ (Všechny
  součásti + 19 komponent) a počet vydaných verzí.

**Ověření (nově, 15. 12. 2026):**

- `--settings-modernization --only "SET-11|SET-D|SET-A"` 4/4: parser (Unreleased i „nevydáno“ přeskočeny, datum
  z nadpisu i v závorce, nedatované bez data, kategorie, spojení zalomených odrážek, pořadí), 19 přibalených changelogů,
  98 vydaných verzí; Přehled (verze Shellu a API, 5 modulů, 14 součástí se skutečnými verzemi, 3 sloupce v 1280 px,
  2 v 900 px, přepočet při zúžení a rozšíření otevřeného okna, karty obepínají dlaždice, nic nepřesahuje sekci);
  Historie (vše, nejnovější nahoře, filtr Pathfinder = 12 verzí, text se zalamuje v kartě). SET-A beze změny.
- `--shell-ui --only "settings workspace preserves"`: kontroly O aplikaci (`SettingsModuleFake`,
  `SettingsAboutVersions`) prošly; test dál končí známou nesouvisející chybou u HomeButton (viz SET-A).
- Snímky `artifacts/set/shots-d` (přehled nahoře a na konci, historie, historie Pathfinder; oba motivy, 1280 a 900 px);
  zkontrolováno.
- Neověřeno: jiné DPI než 100 %, odečítač obrazovky.

## SET-E – Domů: Editorial a Application Dock (SET-02, SET-03)

**Hotovo** (kandidáti ke kontrole Radimem).

- Classic Grid a Dashboard Workspace beze změny (kód rozložení nedotčen, snímky před a po porovnány).
- **Editorial Workspace (směr A):** moduly jako typografické řádky bez rámečků a artworku – malý identifikační glyph,
  název, jeden řádek popisu, verze vpravo a vlasová linka pod řádkem; připravované moduly utlumeně s přerušovanou linkou.
  Hover a fokus dají tichý podklad a šipku. Přehled a hodiny vpravo jako dosud (`ModuleCard.PaintLine`,
  `PlannedModuleCard.PaintQuiet`).
- **Application Dock:** skutečný spouštěč u spodního okraje (`HomeDock.cs`): pás přes šířku obsahu zůstává dole i při
  svislém posuvu Domů, uvnitř vycentrovaná zaoblená deska široká podle dlaždic. Dlaždice = vektorový glyph 36–44
  logických px nad názvem (šířka podle nejdelšího názvu, bez zkracování), hover/stisk/fokus, oddělovače kategorií,
  připravované moduly utlumené a neaktivní, Nastavení na konci. Když se dlaždice nevejdou, deska se roztáhne a posouvá
  se sama vodorovně (posuvník podle motivu, kolečko myši nad pásem, fokus klávesnicí); Domů se vodorovně nikdy
  neposouvá. Hlavní plocha nad pásem: přehled, připnuté poznámky Memoiru a hodiny vpravo dole nad pásem; InfoCenter
  vpravo jako dosud. Dlaždice jsou stále tytéž ovládací prvky (při Docku se přesunou do pásu a zpět), nic se
  nevytváří ani neruší. Živý údaj Calendaru se v Docku na dlaždici neukazuje – stejný údaj je v přehledu.
- Náhled rozložení v Nastavení › Vzhled a popis „Přehled se spouštěčem modulů dole.“ odpovídají novému Docku.

**Ověření (nově, 15. 12. 2026):**

- `--settings-modernization --only "SET-"` 6/6: nový SET-E snímkový test čtyř rozložení (oba motivy, 1280 a 900 px)
  a funkční test Docku (dlaždice v pásu, vlastní vodorovný posuv kolečkem i fokusem, Domů se při tom neposune, pás
  zůstane dole při stránkování Domů, dlaždice otevře Calendar, návrat dlaždic do Classic Grid).
- `--radimnexus --only "RN-03.1|CAL-S3|CAL-S4|RN-04"` 21/21 – geometrie všech rozložení při 100–200 % (simulované
  měřítko) a velikostech 520–3424 px; pro Dock doplněné kontroly pásu (dole, vycentrovaná deska, dlaždice uvnitř,
  bez svislého posuvu, na konci posuvu je celý obsah nad pásem). Test přepínání rozložení nově porovnává ovládací prvky
  jako množinu: WinForms po vrácení dlaždic srovná pořadí podle nativního z-order (bez viditelného dopadu).
- `--memoir --only "ST-00|MEM-02B: Home board|ST-B|ST-A"` 4/4 (překryvy dlaždic Docku se kontrolují mezi sourozenci
  v pásu).
- Snímky `artifacts/set/shots-e` (čtyři rozložení, oba motivy, 1280 a 900 px), `artifacts/set/shots-e2` (náhledy
  v Nastavení), `artifacts/set/shots-st00`; zkontrolováno.
- Neověřeno: fyzické DPI nad 100 %, skutečné kolečko myši a dotykové posouvání (testy posílají zprávy oknu), vzhled
  posuvníku pásu ve vysokém kontrastu.

## SET-F – Nezávislý posuv bočních panelů (RH-080)

**Hotovo.**

- Společné řešení v Controls: `PanelScroll` (`src/Shared/Controls/PanelScroll.cs`). `Attach(panel)` zapne posuv
  panelu a pohlídá jeho potomky: kolečko nad nezaměřeným rozbalovacím seznamem, posuvníkem, číselníkem nebo datem
  hodnotu nezmění a posune panel (zaměřený prvek kolečko dál ovládá). Seznamy, víceřádková pole a vnořené posuvné
  panely se posouvají samy. Pozice posunu se při skrytí panelu (přepnutí záložky, stránky) uloží a po zobrazení
  obnoví. `ApplyTheme` dá posuvníku světlý nebo tmavý systémový vzhled.
- Pokryté panely: všechny `ModuleSidebar` (Prism včetně nastavení výstupu, Calendar, Memoir, Pathfinder, Synapse),
  menu a stránky Nastavení, InfoCenter (obsah pod pevným názvem a tlačítkem Skrýt), levý panel modulů v Dashboard
  Workspace (nově vlastní posuv, Domů se posouvá zvlášť) a vodorovný pás Application Docku ze SET-E.
- Ponecháno: nadpis menu Nastavení se posouvá spolu se čtyřmi položkami (menu se vejde i do nejmenšího okna);
  hlavní posuvník Domů zůstává systémový bez úpravy motivu.

**Ověření (nově, 15. 12. 2026):**

- `--settings-modernization --only "SET-"` 8/8, z toho nové SET-F: pravidla `PanelScroll` (kolečko pod ukazatelem,
  hodnoty prvků nedotčené, pozice zachovaná při skrytí) a panel Dashboardu, InfoCenter a Nastavení v obou motivech
  (1600×760; panel se posouvá sám, hlavní plocha stojí, záhlaví pevná). Obsah InfoCenteru se dnes vejde i do
  nejmenšího okna (600 px) při 100 %, test proto přetečení simuluje zvětšením rozsahu posuvu.
- `--radimnexus --only "RN-03.1|CAL-S3|CAL-S4|RN-04"` 21/21, `--memoir --only "ST-00|MEM-02B: Home board|ST-B|ST-A"`
  4/4, `--settings-imageconverter` 34/34 (Prism sidebar), `--pathfinder-pfb` 1/1 (pořadí, výběr a hromadné akce
  v Pathfinderu).
- Snímky `artifacts/set/shots-f` (`set-f-dashboard-panel-*`, `set-f-infocenter-*`); zkontrolováno.
- Neověřeno: fyzické DPI nad 100 %, skutečné kolečko a touchpad (testy posílají zprávy oknu), fyzické tažení myší
  v Pathfinderu, Synapse sidebar samostatným UI testem (používá stejný `ModuleSidebar`).

## Integrační ověření a kandidát

**Ověření (nově, 15. 12. 2026, po SET-F):**

- `--settings-composition` 14/14, `--settings-shell` 7/7, `--settings-imageconverter` 34/34, `--settings-modernization
  --only "SET-"` 8/8, `--radimnexus` (RN-03.1, CAL-S3, CAL-S4, RN-04) 21/21, `--memoir` (ST-00, MEM-02B, ST-A, ST-B)
  4/4, `--pathfinder-pfb` 1/1.
- `--shell-ui` 10/13. Tři selhání nesouvisí s touto etapou:
  - „settings workspace preserves…“ (`SettingsUiTests.cs:58`): zastaralá kontrola tlačítka Domů, známá od SET-A;
    části testu pro Nastavení a O aplikaci před ní projdou.
  - „responsive cards…“ (Classic Grid má při 1280 px tři sloupce místo čtyř) a „Tab, Space and Enter…“ (Tab z O aplikaci
    skončí na `HomeDesktop`). Obě selhání trvají i po pokusném odebrání nových ovládacích prvků Domů (pás Docku,
    panel Dashboardu). Hlavička Shellu ani výpočet sloupců Classic Gridu se na větvi nezměnily. Poslední zapsaný
    výsledek 13/13 je starší než MEM-01A, který Classic Grid přeuspořádal. Dál se nezkoumalo.
- Kandidát: `dotnet publish` Release win-x64 framework-dependent přes `artifacts/set/release` do `artifacts/current`
  (236 souborů, stejná sada jako předchozí kandidát, včetně `XmlWorker/RadimHub.XmlWorker.exe`). Před výměnou neběžel
  žádný proces RadimHubu. `RadimHub.Shell.dll` obsahuje všech 19 přibalených changelogů (`RadimHub.Changelog.*`).
- `--pathfinder-published` nad `artifacts/current/RadimHub.Shell.exe` s izolovaným profilem: 1/1 (start a čisté ukončení).
- Plošná regrese se nespouštěla (mimo schválený rozsah, posoudí se před vydáním).

**Návrh verzí (neprovedeno, rozhodne Radim při vydání):** Shell 0.11.0 → 0.12.0 (nové Nastavení, O aplikaci, Domů,
nezávislý posuv), Controls 0.5.0 → 0.6.0 (nový `PanelScroll`, `FluentToggle`, posuv v `ModuleSidebar`), Prism
(ImageConverter.Module) 0.8.0 → 0.9.0 (správa profilů v modulu). Ostatní komponenty se kódově nezměnily.

## SET-R17 – Modernizace vektorových artworků (varianta B)

**Zadání (schváleno 15. 12. 2026):** přepsat schválený návrh varianty B (specifikace, výkresy SVG a náhledy předané
mimo Git) do C# / `Graphics` ve sdíleném rendereru `src/Shared/VisualIdentity` a upravit konzumenty. Bez nových
motivů, rendereru SVG, závislostí a vložených SVG/PNG. Classic Grid ve všech stylech a velikostech, Dashboard,
Editorial a Dock jen s novými glyfy, sidebary, navigace a O aplikaci. Ostatní SET-R01 až SET-R16 nejsou součástí.
Revertovaný pokus `bfddc62` se neobnovuje.

**Hotovo.**

- `ArtworkPalette` (nový): pevné neprůhledné barvy šesti motivů pro tmavé a světlé téma, monochromní paleta
  vysokého kontrastu, gradienty `Body` a `Key` (TileFlipXY, štětec o jednotku větší), pomocný stavitel cest.
- Motivy podle výkresů ve třech variantách (Hero 52 × 40, Compact a malý Compact 40 × 40): Pathfinder
  (`CompassArtwork`, model `CompassGeometry.Default` v nových souřadnicích, střed, poloměr, jehla i cesty se promítají
  do všech režimů), Prism (`PrismArtwork`, nový), Synapse, Calendar, Memoir a Nastavení (`GearArtwork`, nový).
  Hranice malé varianty 24 px zařízení společně pro všechny motivy.
- Background: neprůhledný Hero do dočasné bitmapy v pixelech zařízení, vložený s opacitou 0,16; ořez na `bounds`
  i ořez volajícího zachován. Neutrální motiv neznámých modulů beze změny (otisky `FutureModule` beze změny).
- Nastavení: identita `ShellSettings` / `#Settings` (motiv `Gear` v `ModuleMotif` i `ModuleArtwork`, akcent
  `#38A6D0`). Karta, Dock, Editorial, záložka a nadpis Nastavení mají barevné kolo; tlačítko v záhlaví
  a `HubIcon.Settings` beze změny.
- Karty: Hero při plném krytí (snižuje ho jen průhlednost), Watermark se základem 0,55 zarovnaný vpravo 8 px od
  okraje, šířka textu beze změny. Připravované moduly: glyf 40 % výšky karty ve všech stylech, barva v polovině mezi
  pozadím karty a `Muted`; v Docku a Editorialu stejné ztlumení bez změny velikosti. Prism má vlastní poměr stran
  i vlastní Compact.
- Vysoký kontrast: Dock, Editorial a nadpis Nastavení kreslí monochromní značku (`DrawMono`); karty Classic Grid
  a Dashboard zůstávají bez artworku.
- `Rozcestnik.ico` a `Rozcestnik.png` přegenerovány nástrojem `RadimHub.BrandingAssets pathfinder`. Ikona RadimNexusu
  beze změny.
- Testy: povolené dvě úpravy `ArtworkRegressionTests` (pořadí krytí Background < Hero ≤ Compact; první čtyři otisky
  ImageConverter po vizuálním porovnání se schváleným návrhem). Jiný test neupraven.
- Designový standard: neplatná pravidla (průsvitné vrstvy, opacita 72, popis kompasu a hranice 22 px) nahrazena,
  tabulka akcentů doplněna o Nastavení.

**Ověření (nově, 15. 12. 2026):** sestaveny `RadimHub.Tests` (Shell a všechny moduly), `RadimHub.Kalendar.Tests`
a `RadimHub.BrandingAssets` bez chyb a varování.

- `--module-design` 14/16 (včetně `ArtworkRegressionTests` 4/4: sdílený model ve všech režimech, ořez a DPI 100–200 %,
  otisky, každý rámec ICO z modelu). Dvě selhání:
  - „compact geometry…“: test vyžaduje, aby severní polovina jehly byla přesně barvou akcentu. Specifikace ji plní
    gradientem Key1 → Key2, ve světlém tématu akcent mezi barvami Key vůbec není. Rozpor testu se schváleným
    návrhem, test neupraven (k rozhodnutí Radimovi). Zbylé kontroly testu (obvod ciferníku, oddělení jehly, cesta)
    ověřeny stejným výpočtem mimo test: projdou při 100–200 % v obou tématech, sever je v toleranci 60 od akcentu.
  - „sidebar uses accessible vector artwork…“: hledá verzi modulu v záhlaví, kterou RN-06 (`455efae`) přesunul do
    stavového řádku. Starší nesouvisející selhání.
- `--branding` 6/6, Calendar `--ui --only Artwork` 1/1, `--radimnexus` (RN-03.1, CAL-S3, CAL-S4, RN-04) 21/21,
  `--memoir` (ST-00, MEM-02B, ST-A, ST-B) 4/4, `--settings-modernization --only "SET-"` 8/8.
- `--shell-ui` 10/13: tytéž tři známé odchylky kandidáta SET-A–F (viz výše), žádná nová.
- Vizuální kontrola (snímky v `artifacts/set-r17/snimky`, nejsou v Gitu): sada motivů proti `01-sada`, glyfy 16–48 px
  a monochrom proti `03-male-glyfy`, karty Classic / Watermark / Compact při průhlednosti 0/25/50/75 % včetně
  Nastavení a připravovaného modulu v obou tématech, čtyři rozložení Domů při 1280 a 900 px, O aplikaci, sidebar,
  pozadí pracovní plochy proti `10-pozadi` a náhled rámců ICO 16–256 px. Bez ořezu, překryvu textu a nesouměrnosti.
- Neověřeno: fyzické DPI nad 100 % (jen simulované měřítko v testech), skutečný systémový vysoký kontrast v Shellu
  (monochromní značky ověřeny jen vykreslením), ikona v oznamovací oblasti na reálném panelu (ověřen soubor ICO
  a testy `--branding`).

## SET-R – Dokončení Nastavení a Domů (SET-R01 až SET-R16)

**Zadání (schváleno 16. 12. 2026, z praktického testování 15. 12. 2026):** pokračovat na této větvi od `cb7e347`.
SET-R17 je hotový a vzhled schválen, artworky se nepředělávají. CAL-EVT (roadmapa v `main`) není součástí. Průběžné
commity a push na pracovní větev; bez merge, vydání, tagu, změny verzí a changelogů.

- **A – Nastavení a zálohování:** R01 rychlejší otevření Nastavení (měření před/po, odložení nepotřebných stránek,
  I/O mimo UI vlákno, bezpečnostní kontroly neodkládat; orientačně 500 / 150 ms, ne SLA). R02 Ruční záloha jako tři
  očíslované sekce na jedné stránce, jedna hlavní akce, výsledek s cestou a Otevřít složku. R03 ruční záloha na USB
  v bezpečném rozsahu (jinak zdokumentovat omezení a předložit rozhodnutí; síť mimo rozsah). R04 úklid transakčních
  souborů `.radimhub-v2-*` vlastní dokončené transakce (jen prokazatelně nepotřebné, bez globů, bez změny formátu V2).
  R05 Automatické zálohy: bez trvalého textu o V1, interval 14 dní, vlastní interval číslem a jednotkou, kapacita
  MiB/GiB, jedna akce Uložit nastavení, popis zastavení na limitu, skutečný stav; Synapse a vlastní cíl
  neimplementovat. R06 Obnova ve třech krocích na jedné stránce, výchozí sloučení, bez prázdného místa. R07 Diagnostika
  s malými metrikami a pruhy podílu interních dat. R08 stavový řádek jeden řádek s ellipsis a tooltipem (společné
  chování). R09 O aplikaci bez „Shell“ v záhlaví a odstavce o API. R10 Historie bez textu o zdroji, odkazy Markdown
  jako čitelný text.
- **B – Domů a Controls:** R11 Editorial větší ikony a názvy, kontrast. R12 Dock větší popisky a kontrast přehledu.
  R13 Mastermind do skupiny Katalogy a sbírky (společný zdroj). R14 animovaný `FluentToggle` 150–180 ms, respekt
  k systémovému omezení animací. R15 jemnější tónované pozadí (zjemnění stávajícího efektu; nový parametr intenzity jen
  po potvrzení). R16 Dashboard: levý panel s ikonou vlevo, akcentem, názvem a popisem.
- **C – Ověření a předání:** R17 jen návrh úzké úpravy očekávání testu jehly (bez přepisu jiných testů). Cílené malé
  testy, zálohy na izolovaném profilu, vizuální kontrola obou motivů a zúženého okna. Stav SET-R01–R16 sem. Kandidát
  Release win-x64 v `artifacts/current` po ukončení běžící aplikace, ověření startu a ukončení, push ověřit `ls-remote`.

### Stav SET-R01 až SET-R16

- **SET-R01 – hotovo.** Příčina: každý přidaný řádek `SettingsPage` znovu rozvrhl celou stránku (vnořené AutoSize
  `TableLayoutPanel` a přepočet zalomení), u stránek záloh se stovkou prvků to dělalo sekundy. Oprava: stránka, tabulka
  řádků, karty sekcí a Podrobnosti mají během stavby pozastavené rozvržení a rozvrhnou se jednou při vytvoření handle;
  skrytá stránka dostane před zobrazením konečnou velikost. Zálohování a údržba a O aplikaci se sestaví až při prvním
  otevření sekce (stránky V2 do té doby neexistují stejně jako před prvním otevřením Nastavení; jejich kontroly běží až
  při akci, nic se neobchází). Stav formulářů, koncepty i skrytí/zobrazení záložky beze změny.
  Měření (`--backup-v2-lab set-r01`, izolovaný kořen, Release, stejné PC 16. 12. 2026, 3 běhy; PC zatížené, rozptyl až
  2×): první otevření **12–24 s → 0,8–1,3 s**, opakované otevření (nová instance po zavření záložky) **6–31 s →
  0,3–0,6 s**, sestavení tří stránek V2 4,5–9 s → 0,2–0,3 s. První přepnutí na Zálohování a údržba 1,5–2,4 s (včetně
  líného sestavení), O aplikaci 0,7–1,5 s; návrat na skrytou záložku okamžitě. Orientační cíl 500/150 ms splněn
  není: zbytek je vytvoření oken (každý popisek WinForms je samostatné okno, Vzhled jich má přes sto) a jedno
  rozvržení; další zrychlení by vyžadovalo přestavbu stránek na méně ovládacích prvků (mimo přiměřený rozsah).
  Doplněno po regresi `--memoir` (ST-B volá obnovu V2 po otevření Nastavení bez otevření sekce Zálohování):
  pracovní kontext Nastavení (`SettingsWork`, pravidlo jedné operace, které vidí i plánovač) se k V2 připojí už při
  otevření Nastavení jako dřív; líně vznikají jen stránky.
- **SET-R02 – hotovo.** Ruční záloha má tři očíslované karty (1 Co zálohovat, 2 Kam uložit, 3 Vytvořit zálohu) na
  jedné stránce. Jediná hlavní akce Vytvořit zálohu; po ověřené záloze výsledek s názvem, velikostí a umístěním
  a vedlejší Otevřít složku (jinak skryté). Odmítnutí a neúspěch jsou viditelné varování, varování o stejném disku
  zůstává; vysvětlení rozsahu je v nápovědě, technické poznámky v Podrobnostech. Ochrany V2 beze změny.
- **SET-R03 – částečně, k rozhodnutí.** Externí USB disk, který Windows hlásí jako pevný a je naformátovaný NTFS,
  funguje jako cíl ruční zálohy už nyní. USB flash disk a paměťová karta (výměnné médium) a svazky FAT/exFAT se dál
  odmítají: schválený kontrakt (ACTIVATE-RELEASE: „pevný místní svazek NTFS; výměnná média se bezpečně odmítají“)
  a `PrivateBackupDirectory` vyžadují soukromou složku s ACL a identitu souborů, kterou FAT/exFAT nemá. Bez změny
  bezpečnostního kontraktu to bezpečně rozšířit nejde. Odmítnutí je nyní konkrétní (síť, výměnné médium, jiný systém
  souborů) a radí zálohu vytvořit na místním disku a zkopírovat. **Návrh k rozhodnutí:** povolit výměnné médium
  jen s NTFS jako cíl ruční zálohy a zdroj obnovy (FAT/exFAT nikdy), se stejnými kontrolami ACL a identity;
  vyžaduje souhlas se změnou kontraktu. Fyzické USB médium na tomto PC není (C:, D: pevné NTFS), ověřeno jen pravidlo
  s podvrženým typem svazku.
- **SET-R04 – hotovo.** Po ověřené a dokončené ruční publikaci `BackupFiles.ForgetCompletedManualV2` smaže jen
  záznamy této operace (`.staged`, `.publishing`, `.intent`, `.complete`, nakonec `.lock`), každý přes handle
  s ověřením identity, pod výhradním zámkem a jen když se dokončovací záznam shoduje s výsledkem, archiv má
  očekávanou identitu a délku a nic dalšího (rozhodnutí, `.ready`, staging) neexistuje. Při jakékoli pochybnosti
  nebo chybě zůstane vše. Bez globů, vnější ZIP a formát V2 beze změny; automatické zálohy a import se nemění.
  Ověřeno `RadimHub.Backup.Tests --set-r04` (složka zůstane jen s archivem, cizí soubory i cizí `.radimhub-v2-*`
  zůstanou, archiv se znovu přečte a importuje, opakované volání nic nesmaže, odlišný záznam a přerušení před
  potvrzením nemažou nic) a v laboratoři SET-R (dvě zálohy → jen dva `.rhbackup`, obnova je najde a ověří).
- **SET-R05 – hotovo.** Bez trvalého textu o V1 (podmíněná poznámka o dřívějším plánu zůstává). Interval nabízí
  i Každých 14 dní (336 h); Vlastní = číslo + hodiny/dny/týdny, převod přesný, mez 1 h až 52 týdnů. Limit prostoru
  číslem + MiB/GiB (přesně, 1 MiB až 32 GiB) s přepočtem na bajty. Popisek počtu „Nejvýše záloh“ (rozsah v nápovědě),
  pod limity věta, že se plán zastaví a nic nemaže. Jedna hlavní akce Uložit nastavení. Plán se ukládá dál v hodinách
  a MiB (formát a evidence beze změny); po načtení se zobrazí v největší přesné jednotce. Výchozí stav vypnuto,
  validace a revize beze změny. Synapse a vlastní cíl automatických záloh neimplementovány.
- **SET-R06 – hotovo.** Obnova ve třech krocích (1 Vybrat zálohu – ověří se sama, 2 Co a jak obnovit, 3 Náhled
  a potvrzení). Sloučit (výchozí) a Nahradit jako dvě volby; u Nahradit varování. Řádky konfliktů se skrývají celé,
  bez prázdného místa. Ochranná kopie, úplné ověření, konflikty, náhled, potvrzení, rollback a řízený restart beze
  změny; skutečná obnova uživatelských dat v testech neproběhla.
- **SET-R07 – hotovo.** Stav aplikace: čtyři malé metriky (Doba běhu, Paměť, Probíhající úlohy, Moduly), detail běhu
  v Podrobnostech. Úložiště: pruhy podílu změřených interních dat (Data modulů a nastavení, Zálohy V2, Body návratu,
  případně migrační kopie a evidence obnovy), s výslovnou poznámkou, že nejde o kapacitu disku. Měření běží mimo UI
  vlákno; při opakovaném měření zůstanou poslední pruhy. Řádek stavu ukazuje Připraveno, ne text dokončené úlohy.
  Obnovit, Otevřít datovou složku a Kopírovat diagnostiku zůstávají.
- **SET-R08 – hotovo.** Stavový řádek Shellu (společný pro všechny moduly) kreslí jen první řádek zprávy s výpustkou;
  celý text je v tooltipu. Výška pevná, modul, verze, chyby a stav úloh beze změny.
- **SET-R09 – hotovo.** O aplikaci: výrazná „Verze X“ s logem, bez „Shell“ v záhlaví a bez odstavce o API; číslo
  společného API modulů je v Podrobnostech Technické údaje.
- **SET-R10 – hotovo.** Historie bez věty o zdroji CHANGELOG.md; odkazy Markdown se zobrazují jako čitelný název.
  Všechny odkazy v changelozích míří do dokumentace repozitáře, která se s aplikací nedodává, proto nejsou klikací.
- **Testovací poznámka (A):** laboratoř bez `Application.Run` po `Application.DoEvents` vracela obecný
  `SynchronizationContext`, takže pokračování po `await` běželo mimo vlákno UI a nativní okna neodpovídala stavu
  (Otevřít složku a popisek Hledat zálohy se nevykreslily). V aplikaci kliknutí běží v kontextu WinForms; test SET-R
  proto akce spouští v tomto kontextu a ověřuje i nativní viditelnost tlačítka. Kód aplikace se kvůli tomu neměnil.
  Totéž dostal test SET-C, kde se stejná příčina projevovala občasným selháním „Ověřuji zálohu“.
- **Testy bloku A (16. 12. 2026, Release, izolované profily, nově naměřeno):** `--backup-v2-lab set-r` PASS (36 snímků,
  vizuálně zkontrolovány všechny čtyři záložky, tmavý/světlý motiv, běžné a minimální okno), `--backup-v2-lab set-c`
  2× PASS, `--settings-modernization` 8/8 (snímky O aplikaci a Historie zkontrolovány), `--settings-composition`
  14/14, `--settings-shell` 7/7, `RadimHub.Backup.Tests --set-r04` 1/1. `RadimHub.Backup.Tests --publication`:
  existující test „Production V2 publication…“ selhává až na kroku vytvoření symbolického odkazu (chybí oprávnění
  `SeCreateSymbolicLink` na tomto PC); vše před ním prošlo, změna R04 tento krok nemění – známé prostředím dané
  selhání. Build 0 varování, 0 chyb. Fyzické DPI nad 100 % a USB médium neověřeny.
- **SET-R11 – hotovo.** Editorial: glyf 24 → 28 px, název 16 → 17 px, popis 13 → 14 px (s úrovní velikosti karet),
  popis a verze o krok kontrastnější (30 % od `Muted` k textu), nadpisy skupin 11 px a o 20 % blíž k textu.
  Sekundární řádky přehledu Editorialu stejně kontrastnější. Velké hodiny, plocha a Memoir beze změny, bez karet.
- **SET-R12 – hotovo.** Dock: popisky 11,5 → 12 px (12,5 px se při 1280 px už nevešlo a Dock by se posouval),
  glyf, poloha, samostatný vodorovný posuv a ztlumené připravované moduly beze změny; sekundární text přehledu
  kontrastnější (jako R11).
- **SET-R13 – hotovo.** Mastermind ve skupině Katalogy a sbírky (s Archivistem a MyCookbookem); jediný zdroj
  `HubHome.Category` platí pro všechna čtyři rozložení, ostatní skupiny beze změny. V Docku je oddělovač před
  Mastermindem, ne mezi ním a Archivistem.
- **SET-R14 – hotovo.** `FluentToggle` (Controls): jezdec, výplň, okraj a barva jezdce přejdou za 160 ms
  (ease-out). `Checked`, událost, uložení a klávesnice se mění okamžitě; časovač běží jen během přechodu (i skrytý
  přepínač se zastaví v nejbližším tiku). Při vypnutém „Zobrazit animace ve Windows“ (SPI_GETCLIENTAREAANIMATION)
  a ve vysokém kontrastu se přepne bez animace. Klidový vzhled v obou motivech beze změny. Bez nové knihovny.
  Systémové vypnutí animací ověřeno jen čtením nastavení (na tomto PC zapnuto), ne přepnutím Windows.
- **SET-R15 – hotovo.** Příčina: tónované pozadí Domů používalo přímo barvu `Hover` (tmavá #203A47, světlá #E7F2F3,
  tyrkysový nádech). Nyní je to 45 % mezi plátnem a touto barvou – jemnější a neutrálnější v obou motivech. Vypnuto
  ve výchozím stavu a okamžitá odezva beze změny, žádný nový parametr ani migrace.
- **SET-R16 – hotovo.** Dashboard (prezentace `Row`, jen toto rozvržení): akcentní svislý pruh barvy modulu,
  kompaktní glyf SET-R17 vlevo (36 px + úroveň, rozsah 36–40), název a popis (až dva řádky), jemná plocha karty
  a silnější okraj při najetí/fokusu; bez artworku, takže nic nepřekrývá text. Připravované moduly přerušovaný okraj,
  ztlumený glyf vlevo, bez pruhu. Posuv panelu, fokus, klávesnice a kliknutí beze změny.
- **Testy bloku B (16. 12. 2026, nově):** nový test „SET-R11–R16“ v `--settings-modernization` (rozměry,
  kategorie a oddělovač v Docku, Dock bez posuvníku při 1280 px, odstín tónování mezi plátnem a `Hover`, pruh
  a prázdná pravá čtvrtina řádku Dashboardu, okamžité `Checked`, průběh a zastavení animace) – sada 9/9.
  Vizuálně zkontrolovány snímky čtyř rozložení v obou motivech při 1280 a 900 px a tónované pozadí v obou motivech.
  Regrese dotčených částí: `--radimnexus` 51/51, `--memoir` 17/17 (po opravě R01 výše), `--settings-composition`
  14/14, `--settings-shell` 7/7, `--backup-v2-lab set-r` a `set-c` PASS, `--shell-ui` 10/13 – tytéž tři známé
  nesouvisející odchylky jako u SET-A–F a SET-R17, žádná nová.

- **SET-R17 – test jehly (návrh, neprovedeno).** `ModuleDesignTests.cs` (`--module-design`, „compact geometry…“,
  řádek s „The north half of the needle lost its fill“) vyžaduje přesnou barvu akcentu, schválený návrh plní severní
  polovinu gradientem Key1 → Key2. Návrh úzké úpravy: nahradit jen tuto podmínku kontrolou, že pixel u středu severní
  poloviny leží v toleranci 60 od úsečky Key1–Key2 z `ArtworkPalette` (pro dané téma) a výrazně se liší od pozadí;
  obvod ciferníku, oddělení jehly a cesta zůstávají beze změny. Nic jiného se nemění a test se do schválení
  nevykazuje jako úspěšný. Starší nesouvisející selhání beze změny: `--module-design` „sidebar uses accessible vector
  artwork…“ (verze v záhlaví, přesunutá RN-06), tři testy `--shell-ui`, `RadimHub.Backup.Tests --publication`
  (chybí oprávnění pro symbolický odkaz na tomto PC). SET-R se jich nedotýká (jiné soubory a cesty kódu).
- **Kandidát (16. 12. 2026):** před výměnou neběžel žádný proces RadimNexusu ani XmlWorkeru. `dotnet publish
  src/RadimHub.Shell -c Release -r win-x64 --self-contained false` (bez symbolů, uzamčený restore) přes
  `artifacts/set-r/release` zrcadlen do `artifacts/current`: 236 souborů včetně `XmlWorker/RadimHub.XmlWorker.exe`,
  stejná sada jako předchozí kandidát bez 19 souborů `.pdb`. `RadimHub.Shell.dll` 0.11.0+`9a109b9`.
  `--pathfinder-published` nad `artifacts/current/RadimHub.Shell.exe` s izolovaným profilem 1/1 (start a čisté
  ukončení), po testu žádný běžící proces. Verze, changelogy, merge, tag ani vydání beze změny.

## SET-RELEASE – Schválení a vydání (16. 12. 2026)

**Schválení Radimem:** dokončení a vydání SET-A–F a SET-R01–R17. Prakticky ověřil rychlé otevření Nastavení, animaci
přepínačů, Dashboard, přesun Mastermindu, nové artworky a ruční zálohu s jediným výsledným souborem. Další
optimalizace výkonu R01 se nepožaduje. Schválena úzká změna kontraktu R03, úprava testu jehly R17, verze, merge do
`main` a publikace do `artifacts/current`. Bez tagu a GitHub Release.

- **R03 – hotovo (bez fyzického média).** Místní výměnné médium (`DriveType.Removable`) s NTFS je povolené jako cíl
  ruční zálohy V2 a zdroj „Načíst zálohu“ pro obnovu; příznak `removable` jen pro tyto cesty
  (`PrivateBackupDirectory`, `PublishV2Async`, `ForgetCompletedManualV2`, `ImportV2Async`/`SupportedDestination`).
  Automatické zálohy, zrcadlo, interní archivy a kořen obnovy zůstávají na pevném NTFS. ACL soukromé složky,
  identita souborů a svazku, nepřesměrování, transakční publikace, ověření a ochranné kopie beze změny. FAT/exFAT,
  síťové, optické a neznámé jednotky odmítnuty se srozumitelnou hláškou; po odpojení média se úspěch nehlásí.
  Kontrakt: [dodatek ACTIVATE-RELEASE](BACKUP_FORMAT_V2_ACTIVATE_RELEASE.md#dodatek-set-release--výměnná-média-ntfs-16-12-2026).
  **Fyzický USB flash disk ani paměťová karta nebyly ověřeny** (na zkušebním PC nejsou), jen přes test seam.
- **R17 – hotovo.** V `--module-design` (Dpi test) se severní jehla nově porovnává s úsečkou Key1–Key2 palety motivu
  (`ArtworkPalette.For`, tolerance L1 ≤ 60) a kontrastem k pozadí ≥ 3; ostatní geometrické kontroly beze změny.
  Artworky beze změny. Test SET-D nově odvozuje nejnovější verzi Pathfinderu z historie místo pevného „1.17.0“
  (důsledek schváleného PATCH); test Memoiru čte verzi přes `ComponentVersion`.
- **Verze (diff proti `8de6211`):** Shell 0.11.0 → **0.12.0** (Nastavení, zálohy, Domů, O aplikaci), Controls
  0.5.0 → **0.6.0** (`FluentToggle`, `PanelScroll`, artworky), Backup 2.0.0 → **2.1.0** (výměnné médium NTFS,
  `ForgetCompletedManualV2`, formát V2 beze změny), Prism 0.8.0 → **0.9.0** (profily v modulu SET-B a artwork).
  Kosmetické PATCH kvůli sdíleným vektorovým rendererům `Shared/VisualIdentity` zkompilovaným do modulu: Pathfinder
  1.17.0 → **1.17.1** (také regenerovaná ikona), Synapse 0.7.0 → **0.7.1**, Calendar 0.6.1 → **0.6.2**, Memoir
  0.1.0 → **0.1.1**. Beze změny (žádný diff zdrojů): Integration, Core, Contracts, Restore, Storage, Profiles,
  XmlFeeds, XmlWorker a ostatní knihovny. Každá zvýšená verze má záznam v `CHANGELOG.md`, UI čte verze přes
  `ComponentVersion`.
- **Testy SET-RELEASE (16. 12. 2026, nově naměřené):** úplné sestavení `RadimHub.slnx` Release 0 chyb;
  `RadimHub.Backup.Tests --set-r` 2/2 (R03, R04); `--publication` jen známé selhání symbolického odkazu, R03/R04
  v ní PASS; `--backup-v2-lab set-r` a `set-c` PASS; `--memoir` 17/17; `--settings-modernization` 9/9 (po úpravě
  SET-D); `--settings-composition` 14/14; `--settings-shell` 7/7; `--radimnexus` 51/51; `--module-design` 14/15
  (jen známé „sidebar…verze v záhlaví“, test jehly R17 PASS); `--shell-ui` 10/13 (tytéž tři známé). Převzato
  beze změny kódu: vizuální kontroly SET-R11–R16 a SET-R17, měření R01, praktické ověření Radimem.
- **Neověřeno:** fyzické výměnné médium, fyzické DPI nad 100 %, systémový vysoký kontrast, systémové vypnutí
  animací přepnutím Windows, skutečná obnova uživatelských dat.

## Stav předání

**16. 12. 2026 – SET-RELEASE:** SET-A–F, SET-R01–R17 a úpravy SET-RELEASE (R03, R17) jsou hotové, schválené
Radimem a připravené ke sloučení do `main` (výsledek merge, publikace a úklidu viz závěrečný report níže).
Žádná další etapa bez nového zadání. Synapse v automatických zálohách a vlastní cíl automatických záloh zůstávají
neimplementované návrhy ([Průzkum SET-08](#průzkum--neimplementováno-set-08)). Na jiném počítači je nutné nové
sestavení (`artifacts/` se nepřenáší).

### Závěrečný report SET-RELEASE (16. 12. 2026)

- **Git:** větev `feature/settings-modernization` (`5ebc50c` změny SET-RELEASE, `b1ebf19` merge `origin/main`
  bez konfliktu, dokumentace CAL-EVT v ROADMAP zachována) a `main` fast-forward na `b1ebf19`, ověřeno
  `git ls-remote`. Bez force push, tagu a GitHub Release.
- **Sestavení z `main` `b1ebf19`:** Release win-x64 framework-dependent v `artifacts/set-release/release`,
  236 souborů včetně `XmlWorker/RadimHub.XmlWorker.exe`, stejná sada souborů jako dosavadní `artifacts/current`,
  19 přibalených changelogů. Verze souborů: Shell 0.12.0, Controls 0.6.0, Backup 2.1.0, Prism 0.9.0, Pathfinder
  1.17.1, Synapse 0.7.1, Calendar 0.6.2, Memoir 0.1.1 (vše `+b1ebf19`).
- **Publikace `artifacts/current` – hotovo.** Výměna proběhla po ukončení Radimovy instance (bez násilného ukončení;
  před zrcadlením neběžel žádný proces RadimNexusu ani XmlWorkeru). `robocopy /MIR` z `artifacts/set-release/release`
  bez chyb, obsah obou složek ověřen shodnými SHA-256 (236 souborů). `--pathfinder-published` nad
  `artifacts/current/RadimHub.Shell.exe` s izolovaným profilem 1/1 (start a čisté ukončení), po testu žádný proces.
  Sestavení odpovídá kódu `b1ebf19`; pozdější commity obsahují jen tento report.
- **Úklid:** odstraněno `artifacts/set-r` (build, release, evidence předchozího kandidáta), ze
  `artifacts/spb-v2-cleanup` snímky `set-r`, `set-c`, `set-r-shell`, `set-r-home-before`, testovací profily `live`,
  `work-r04`, `work-r03` a laboratorní sestavení `build` (složka `spb-v2-cleanup` je prázdná), dále
  `artifacts/set-release/build`. Ponecháno: `artifacts/current`, `artifacts/set-release/release` (kopie shodná
  s `current`) a `evidence`, `evidence-current` (důkazy testu startu) – lze smazat na pokyn.
- **GO.** SET je vydaný; žádná další etapa bez nového zadání. Na jiném počítači je nutné nové sestavení.

### Předchozí stav (SET-R, před schválením)

Etapa zahájena 15. 12. 2026. SET-A až SET-F hotovo a ověřeno podle sekcí výše. SET-R17 (artworky varianty B) hotovo,
vzhled schválen. **SET-R (16. 12. 2026):** SET-R01, R02 a R04–R16 hotovo a ověřeno cílenými testy a vizuální
kontrolou (sekce Stav SET-R01 až SET-R16); SET-R03 částečně – externí USB disk NTFS hlášený jako pevný funguje,
USB flash a paměťové karty čekají na rozhodnutí o změně bezpečnostního kontraktu. Projekt jde sestavit (0 varování,
0 chyb); kandidát se SET-R je v `artifacts/current` (kód `9a109b9`). Na jiném počítači je nutné sestavení
zopakovat. Verze nezměněny, bez merge, tagu a vydání.

- K rozhodnutí Radimem: (1) SET-R03 – povolit výměnné médium s NTFS jako cíl ruční zálohy a zdroj obnovy (změna
  kontraktu ACTIVATE-RELEASE, FAT/exFAT dál odmítnuty); (2) SET-R17 – úzká úprava očekávání testu jehly (viz výše);
  (3) verze a vydání. Návrh verzí (neprovedeno): dřívější návrh Shell 0.11.0 → 0.12.0 a Controls 0.5.0 → 0.6.0
  pokrývá i SET-R (Shell: Nastavení, zálohy, Domů; Controls: animace `FluentToggle`); Backup 2.0.0 → 2.1.0 (nový
  úklid záznamů dokončené ruční publikace `ForgetCompletedManualV2`, formát V2 beze změny).
- Neověřeno: fyzické DPI nad 100 %, fyzické USB médium, systémové vypnutí animací přepnutím Windows (jen čtení
  nastavení), skutečné kolečko, touchpad a tažení myší, systémový vysoký kontrast u nových posuvníků, řádků
  Dashboardu a animovaného přepínače, skutečná obnova uživatelských dat (jen izolované profily).
- Známá nesouvisející selhání: tři testy `--shell-ui`, `--module-design` „sidebar…“, `--publication` (symbolický
  odkaz) – viz výše. Test jehly SET-R17 čeká na rozhodnutí.
- Plošná regrese, benchmarky ani zátěžové testy se nespouštěly (mimo schválený rozsah); měření R01 je orientační.
- Navržená rozšíření k samostatnému schválení beze změny: Synapse v automatických zálohách a vlastní cílová složka
  automatických záloh, viz [Průzkum SET-08](#průzkum--neimplementováno-set-08).
- Doporučený další krok: Radim prakticky vyzkouší `artifacts/current/RadimHub.Shell.exe` (Nastavení › Zálohování,
  Obnova, Diagnostika, O aplikaci, čtyři rozložení Domů, tónované pozadí, přepínače) a rozhodne o bodech výše.
