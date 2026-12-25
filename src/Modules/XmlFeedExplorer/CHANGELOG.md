# XML Feed Explorer – změny

## 0.7.2 – 2026-12-25

- **Deterministické uvolnění Win32 prostředků (`PLAT-F09`):** opraveno uvolňování 7 nepřipojených `FluentComboBox`ů a kontextových menu v `QualitySection`, `HistorySection`, `SearchRecordPane` a `XmlTreePane` – odstraněn lineární nárůst USER/`ComboLBox` handlů při zavírání a znovuotevírání karty Synapse.
- **Bezpečné ukončování Shellu (`PLAT-F01`):** doplněno hlášení blokujících oken při zavírání aplikace.

## 0.7.1 – 2026-12-16

- Nový vektorový artwork Synapse (SET-R17); funkce beze změny.

## 0.7.0 – 2026-12-06

- Modul se zobrazuje jako Synapse (RH-066 RadimNexus); ID, katalog v15 a data se nemění.
- Přehled a další sekce bez roztaženého obsahu zobrazují pod obsahem tlumený motiv pracovní plochy (RN-05).
- Zavření záložky v RadimNexusu nejdřív uloží čekající změnu nastavení pracovní plochy; otevřené modální okno modulu, neuložitelná změna nebo běžící úloha zavření odmítnou. Pracovní plocha se ukončí jako při ukončení aplikace a další otevření vytvoří novou, takže automatická aktualizace feedů běží jen při otevřeném modulu.

## 0.6.0 – 2026-12-05

- **Důležité: jednosměrná migrace katalogu XML v14 → v15.** Při prvním otevření XML Feed Exploreru 0.6.0 se katalog `feed.db` převede na schéma v15. Před převodem RadimHub uloží ověřenou ochrannou kopii stavu v14 do `%LOCALAPPDATA%\RadimHub\Recovery\catalog-migration`. Starší verze RadimHubu převedený katalog neotevřou. Před aktualizací doporučujeme vytvořit ruční zálohu RadimHubu.
  Migraci lze před jejím dokončením zrušit, katalog pak zůstane ve v14 beze změny. Migrace drží bránu zápisů RadimHubu a u velkého katalogu může trvat minuty.
- Logická záloha a obnova konfigurace (feedy, skupiny, zdroje bez tajných údajů, mapování, politiky a nastavení) v globální záloze RadimHubu. Místní důkazy, potvrzení a oprávnění se nepřenášejí. Obnova vyžaduje katalog v15.
- Otevírání katalogu ukazuje svou fázi a lze ho bezpečně zrušit.
- Zápisy katalogu a nastavení chrání společná brána zápisů RadimHubu.
  [Provozní postupy](../../../docs/RECOVERY_OPERATIONS.md)

## 0.5.0 – 2026-12-03

- Výběr pracovního feedu předvyplní rozsah v navazujících sekcích. Přehled
  ukazuje stav feedu a navrhuje konkrétní další krok.
- Mapovací editor pracuje s nejnovějším snapshotem a nabízí uložení s indexací.
  Detail produktu zpřístupňuje historii hodnot a analytické tabulky používají
  jednotné ovládání výběru, detailu a dočítání.
- Editor měří délky zdrojových hodnot v UTF-16. Překročení limitu může ukončit
  indexaci nebo vynechat hodnotu s diagnostikou. Hledání, analýzy a exporty
  odlišují vynechání od prázdné nebo chybějící hodnoty.
- Načtení staršího katalogu provede jednosměrnou migraci z v12 na v14.
  [Stav předání](../../../docs/XML_FEED_EXPLORER_WORKFLOW_REFINEMENT.md)

## 0.4.0 – 2026-12-02

- Mapovací editor má svislý scroll, automaticky rozbalí záznamovou
  cestu a zpřístupní náhled při ověření. Potvrzenou revizi lze výslovně
  použít pro další sémantickou indexaci.
- Detail feedu slouží přímo k úpravě konfigurace. Neúspěšné pokusy uvádějí
  bezpečný diagnostický kód, fázi a související identifikátory.
- Vazby umožňují nastavit limit délky a přidat předponu či příponu.
  Sémantické schéma obsahuje záruku. Správce obrázků slučuje přesně shodné
  výsledné URL před číslováním. Obohacování produktových parametrů vyžaduje
  doloženou porovnatelnost pro výběr bez konfliktu.
  [Technická zpráva H3](../../../docs/XML_FEED_EXPLORER_PHASE_H3.md)

## 0.3.1 – 2026-12-01

- Mapovací editor zarovnává XML strom a tabulku sémantických polí. Kompaktní
  hlavička a náhled nechávají více místa mapování. Přizpůsobení příček
  i ostatní nastavení pracovního prostoru se ukládají.
- Strom označuje uzly použité v aktuálním mapování a v tooltipu uvádí
  všechna cílová pole a produktové parametry. Volitelný filtr ponechává
  větve s dosud nenamapovanými potomky.
  [Technická dokumentace H2.1](../../../docs/XML_FEED_EXPLORER_PHASE_H2_1.md)

## 0.3.0 – 2026-12-01

- Prohlížeč a mapovací editor sdílejí XML strom se strukturou a ukázkou
  konkrétních výskytů. Editor používá vyvážené pracovní plochy a ukládá rozložení.
- Mapování připraví výchozí sémantické schéma při prvním použití. Přiřazení
  uzlu nabízí vyhledat cílové pole. Opravené sdílené textové pole používá
  správnou geometrii v obou motivech.
- Produktové parametry podporují pojmenované vazby s vlastními typy,
  transformacemi a jednotkami. Kolekce je dostupná v indexu, detailu produktu,
  porovnání, obohacování a exportu. [Technická dokumentace H2](../../../docs/XML_FEED_EXPLORER_PHASE_H2.md)

## 0.2.0 – 2026-12-01

- Přidána správa knihovny feedů se zdroji, skupinami, aktualizacemi a historií.
- Prohlížeč XML podporuje hledání ve stromu, stránkování záznamů a registraci
  otevřeného souboru nebo URL do knihovny.
- Přidáno vizuální mapování, vyhledávání záznamů, normalizace jednotek a analýza
  rozdílů mezi feedy.
- Zjednodušeno první stažení, bezpečné zadávání HTTPS zdrojů a změna priority
  alternativních zdrojů.

## 0.1.0

- F1 přidává registraci v Shellu, navigaci, přehled katalogu a provoz plánovače
  v životním cyklu modulu.
