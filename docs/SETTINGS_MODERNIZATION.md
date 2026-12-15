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

## Stav předání

Etapa zahájena 15. 12. 2026. SET-A hotovo, probíhá SET-C.
