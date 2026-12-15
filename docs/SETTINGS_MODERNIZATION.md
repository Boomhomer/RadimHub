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

## Stav předání

Etapa zahájena 15. 12. 2026. Probíhá SET-A.
