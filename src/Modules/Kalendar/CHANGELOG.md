# Kalendář – změny

## 0.8.1 – 2026-12-25

- **Bezpečné ukončování Shellu (`PLAT-F01`):** doplněna jednotná integrace pro uložení nebo zahození rozepsané poznámky při dvoufázovém zavírání RadimNexusu.

## 0.8.0 – 2026-12-18

- CAL-VIS: pokročilá vizualizace událostí se zachováním rozdělené týdenní plochy a datového formátu (schéma 1–3 i Zálohy V2 beze změny).
- Plnohodnotný měsíční přehled (přepínač `Týden | Měsíc` v sidebaru): souvislé vodorovné pruhy vícedenních událostí (celodenních i časovaných `≥ 24 h`), jedna dráha v rámci týdne, zaoblení jen skutečných konců, nebarevné indikace pokračování (`‹`/`›`) a přístupné přetečení „+N další“.
- Týdenní přehled: souvislé svislé pruhy vícedenních událostí podél levého seznamu dnů navázané na skutečné proměnlivé výšky řádků dnů, limit drah podle šířky a přístupné přetečení `+N`.
- Kompaktní celodenní a vícedenní oblast nad časovou osou dne s indikací průběhu (např. „Dovolená · 3. den z 5“); krátké přesahy půlnoci (`< 24 h`) zůstávají na časové ose s indikací pokračování (`→`/`↳`).
- Sjednocený vzhled kategorií v tmavém i světlém motivu (kontrast textu ≥ 4,5:1), bohaté tooltipy dostupné myší i klávesnicí a jedna klávesová zastávka na událost.

## 0.7.0 – 2026-12-17

- V panelu dne můžete upravit událost, celodenní událost i poznámku v jednom editoru. Časované události mohou pokračovat přes půlnoc i několik dní.
- Týden slouží k přehledu a výběru dne. Poznámky i události můžete zkopírovat do jiného týdne s náhledem a volbou pro shodné položky.
- Uložení celodenní nebo vícedenní časované události vyžaduje schéma 3. Před převodem existujícího souboru vznikne ověřená kopie. Pro čtení i obnovu těchto dat aktualizujte Calendar na všech počítačích.

## 0.6.2 – 2026-12-16

- Nový vektorový artwork Calendaru (SET-R17); funkce beze změny.

## 0.6.1 – 2026-12-14

- Čtecí sonda rozepsané neuložené poznámky, aby se ruční záloha V2 před vytvořením zeptala (SPB-V2-CLEANUP-00).

## 0.6.0 – 2026-12-13

- Podpora záloh V2: upozornění na nečitelné rozložení v záloze a možnost obnovit poznámky bez rozložení, když je cílový `workspace.json` nečitelný (CAL-R09 zachováno).

## 0.5.0 – 2026-12-11

- RH-077: časované události s délkou a podrobnostmi, rozdělená plocha Týden/Den, hodinová osa, jediný editor a integrace do hledání, přehledu, kopie týdne a Domů.
- Schéma kalendáře 2 a payload zálohy 2; zachováno čtení starších dat a bezpečné odmítnutí zápisu starší verzí. Rozložení se ukládá do `workspace.json`.
- Vydáno se schválenou výjimkou: fyzické DPI 125/150/200 % a hlasový výstup čtečky zůstávají neověřené; viz [kvalifikace](../../../docs/CALENDAR_RH077.md).

## 0.4.0 – 2026-12-06

- Modul se zobrazuje jako Calendar s popisem „Poznámky a plánování.“ (RH-066 RadimNexus); ID, data a schéma `calendar.json` se nemění.
- Zavření záložky v RadimNexusu uloží rozepsanou poznámku jako Enter, nebo zavření odmítne s důvodem; uvolní pracovní plochu a další otevření vytvoří novou.
- Ve volném místě pod poznámkami týdne (obvykle víkend) se zobrazuje tlumený motiv pracovní plochy (RN-05); záhlaví dnů, poznámky ani nápovědu pro přidání nepřekrývá.
- 17. listopadu zobrazuje úplný název „Den boje za svobodu a demokracii a Mezinárodní den studentstva“.

## 0.3.0 – 2026-12-05

- Poznámky jsou součástí globální zálohy a obnovy RadimHubu se zachováním ID a pořadí.
- Ochrana před zastaralým zápisem: soubor změněný jiným programem nebo obnovou Kalendář nepřepíše. Zápis zablokuje a rozepsanou poznámku nabídne ke zkopírování.
- Schéma `calendar.json` se nemění.

## 0.2.0 – 2026-12-03

- Jmeniny podle českého občanského kalendáře jako pevný seznam v modulu:
  pod datem dne, v tooltipu malého měsíce, pro čtečku a v řádku
  „Dnes má svátek …“ v sidebaru (RH-054).
- Mosty (jednodenní pracovní den mezi dny volna) se štítkem „most“ v týdnu
  a značkou v malém měsíci, nezávisle na barvě (RH-055).
- ISO čísla týdnů v malém měsíci; klik, Enter a šipky otevřou týden. Šipka
  vlevo z pondělí nově vybere číslo týdne (RH-056).
- Kopírování zobrazeného týdne jako prostého textu tlačítkem v záhlaví
  nebo Ctrl+Shift+C; rozepsaná poznámka se předtím uloží (RH-057).
- Data slovy v polích „od“ a „do“: dnes, zítra a pozítří vůči dnešku,
  názvy dnů, zkratky po–ne a +N vůči začátku; slovo se nahradí datem (RH-058).
- Opravy: záhlaví týdne po zmenšení okna zbytečně narostlo; datum zapsané
  jinými než ASCII číslicemi způsobilo výjimku při ukládání.
- Schéma `calendar.json` se nemění.
  [Zadání a stav etapy](../../../docs/KALENDAR_KA.md)

## 0.1.0 – 2026-12-03

- První verze modulu: týdenní poznámky s rychlým zápisem (klik, text, Enter),
  druhy Volno, Home office, Lékař a Jiné s předvyplněním podle textu,
  vícedenní poznámky, úprava, smazání s možností vrácení do 10 sekund
  a ovládání klávesnicí.
- ISO týdny od pondělí, české dny pracovního klidu včetně Velikonoc
  a zvýraznění dneška, které se po půlnoci samo posune.
- Sidebar s malým měsícem, přehledem na 14 dní a legendou druhů. Hledání
  ve všech týdnech bez ohledu na velikost písmen a diakritiku.
- Bezpečné ukládání do `calendar.json` přes dočasný soubor. Poškozený,
  neznámý nebo externě změněný soubor se nepřepíše. Rozepsaný text se při
  zavírání uloží, nebo se nabídne jeho zkopírování.
  [Zadání a stav etapy](../../../docs/KALENDAR.md)
