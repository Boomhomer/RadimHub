# XML Feed Explorer – F3.1 Viewer Hardening

## Zavření dokumentu

Akce **Zavřít dokument** používá stejný postup uvolnění relace jako otevření dalšího zdroje a ukončení modulu. Okamžitě zneplatní výsledek staré relace, požádá o zrušení analýzy a čtení a vrátí ovládací prvky do výchozího stavu. Na konec práce čeká asynchronně. Potom uvolní handle zdrojového souboru nebo snapshotu a dočasné soubory s příznakem `DeleteOnClose`. Další otevření na uvolnění počká.

## Úplnost hodnot

Čtečka rozlišuje zkrácený text od omezení celého výřezu. V okamžiku dosažení hranice výřezu označí jen elementy, které zůstaly otevřené. Projekce tabulky sleduje příznaky konkrétních hodnot a globální maxima výskytů používá jako horní hranici pro odhad, zda může ještě existovat další hodnota na stejné cestě.

| Stav | Tabulka, detail a kopírování |
| --- | --- |
| Úplná hodnota | Kopíruje se původní text včetně mezer a počátečních nul. Vizuální zkrácení v buňce má běžnou výpustku. |
| Zkrácená hodnota | Před hodnotou stojí `[Zkráceno]` v tabulce, detailu i kopírovaném textu. |
| Omezený výřez | `[Možná neúplné]` označuje potenciálně neúplný obsah. `[Možná neúplný seznam]` označuje možná chybějící opakování. Zobrazený počet v takovém seznamu je dolní hranice a upozornění je součástí kopie. |
| Neznámá přítomnost | `[Přítomnost neznámá]` označuje pole, jehož výskyt výřez nedokázal potvrdit. |
| Prázdná a chybějící hodnota | Tabulka zobrazuje `(prázdné)` a pomlčku. Kopie je prázdná u prázdné hodnoty a obsahuje `[Chybí]` u potvrzeného chybějícího pole. |

Formát cache a hranice 512 uzlů a 64 KiB na výřez zůstávají z F3. Konkrétní text stále podléhá stropu 4 096 jednotek UTF‑16. Výřez může vynutit konzervativní označení úplnosti. Hromadná kopie zachovává dosavadní TSV a ochranu před interpretací vzorců.

## První a poslední záznam

Tlačítka **První** a **Poslední** se řídí pořadím vybraného řádku. Cíl na načtené stránce se vybere přímo. Při přechodu mimo stránku se načte odpovídající výřez z cache. Vybraný řádek, pořadové číslo, detail a rekonstruované XML sledují stejný výběr. Předchozí a Další se řídí hranicemi stránek.

## Ověření a zveřejnění

[Cílené testy a snímek](evidence/xml-feed-explorer-phase-f3-1/README.md) doplňují schválenou [evidenci F3](evidence/xml-feed-explorer-phase-f3/README.md). Release Windows x64 s přibaleným workerem je v `artifacts/current/RadimHub.Shell.exe`. Etapa je předáním oprav k technickému review a nevyžaduje samostatné vydání ani změnu verzí.
