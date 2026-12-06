# RadimNexus – vizuální důkazy

## RN-04 – Release Qualification

Skutečná okna 1920 × 1080 px při 96 DPI zachycená přes `PrintWindow` testem `UI RN-04: capture the corrected
overview and the released versions` (`--radimnexus --screenshots`). Poznámky Calendaru a stav záloh jsou syntetické
a přehled je viditelně označuje („Izolovaný testovací host · syntetická data“). Hodiny ukazují skutečný čas pořízení.
Rozměry a popis jsou v [rn04-sizes.txt](rn04-sizes.txt).

| Snímek | Tmavý | Světlý | Ověřuje |
| --- | --- | --- | --- |
| Classic Grid s verzemi vydání | [Snímek](rn04-classic-grid-versions-dark.png) | [Snímek](rn04-classic-grid-versions-light.png) | Verze na kartách z `ModuleInfo.Version`: Pathfinder 1.15.0, Prism 0.6.0, Synapse 0.7.0, Calendar 0.4.0 |
| Přehled – počet dnešních poznámek (P3-01) | [Snímek](rn04-dashboard-today-count-dark.png) | [Snímek](rn04-dashboard-today-count-light.png) | Nadpis „Dnes 7 poznámek“ z celého výsledku včetně vícedenní poznámky, pět zobrazených a „a 4 další“ |
| Přehled – neaktuální data (P3-02) | [Snímek](rn04-dashboard-stale-dark.png) | [Snímek](rn04-dashboard-stale-light.png) | Po selhání čtení absolutní data místo „Dnes“, nadpis „Poznámky načtené …“ a upozornění na neaktuálnost |

![Přehled – počet dnešních poznámek, tmavý motiv](rn04-dashboard-today-count-dark.png)
![Přehled – neaktuální data, světlý motiv](rn04-dashboard-stale-light.png)
![Classic Grid s verzemi vydání, světlý motiv](rn04-classic-grid-versions-light.png)

## RN-03.1 – Adaptive Workspace & Dashboard

Snímky vytváří test `--radimnexus --screenshots <složka>` (`UI RN-03.1: capture the four layouts …`). Zachycují
výhradně aplikaci: skutečné okno Shellu (PrintWindow klientské oblasti) nebo plochu Domů vykreslenou vlastními
ovládacími prvky přes `DrawToBitmap`, nikdy plochu Windows ani jiná okna. Fyzické a logické rozměry každého snímku
uvádí [rn031-sizes.txt](rn031-sizes.txt).

**Syntetická testová data:** poznámky Calendaru a stav automatických záloh ve snímcích pocházejí z testovacích zdrojů
(`HomeSources.Synthetic`); přehled to sám uvádí řádkem „Izolovaný testovací host · syntetická data“. Moduly, verze,
stav aplikace a úlohy jsou skutečné hodnoty testovacího Shellu.

Skutečné okno (obrazovka testovacího počítače 2560 × 1440 při 100 %):

| Režim | Velikost | Tmavý | Světlý |
| --- | --- | --- | --- |
| Classic Grid | 840 × 600 (minimum) | [Snímek](rn031-classic-grid-840x600-dark.png) | [Snímek](rn031-classic-grid-840x600-light.png) |
| Classic Grid | 1280 × 720 | [Snímek](rn031-classic-grid-1280x720-dark.png) | [Snímek](rn031-classic-grid-1280x720-light.png) |
| Classic Grid | 1920 × 1080 | [Snímek](rn031-classic-grid-1920x1080-dark.png) | [Snímek](rn031-classic-grid-1920x1080-light.png) |
| Classic Grid | 2560 × 1440 | [Snímek](rn031-classic-grid-2560x1440-dark.png) | [Snímek](rn031-classic-grid-2560x1440-light.png) |
| Classic Grid | 1920 × 1080 se třemi záložkami | [Snímek](rn031-classic-grid-tabs-dark.png) | [Snímek](rn031-classic-grid-tabs-light.png) |
| Dashboard Workspace | 840 × 600 (minimum) | [Snímek](rn031-dashboard-workspace-840x600-dark.png) | [Snímek](rn031-dashboard-workspace-840x600-light.png) |
| Dashboard Workspace | 1280 × 720 | [Snímek](rn031-dashboard-workspace-1280x720-dark.png) | [Snímek](rn031-dashboard-workspace-1280x720-light.png) |
| Dashboard Workspace | 1920 × 1080 | [Snímek](rn031-dashboard-workspace-1920x1080-dark.png) | [Snímek](rn031-dashboard-workspace-1920x1080-light.png) |
| Dashboard Workspace | 2560 × 1440 | [Snímek](rn031-dashboard-workspace-2560x1440-dark.png) | [Snímek](rn031-dashboard-workspace-2560x1440-light.png) |
| Dashboard Workspace | 1920 × 1080 se třemi záložkami | [Snímek](rn031-dashboard-workspace-tabs-dark.png) | [Snímek](rn031-dashboard-workspace-tabs-light.png) |
| Application Dock | 840 × 600 (minimum) | [Snímek](rn031-application-dock-840x600-dark.png) | [Snímek](rn031-application-dock-840x600-light.png) |
| Application Dock | 1280 × 720 | [Snímek](rn031-application-dock-1280x720-dark.png) | [Snímek](rn031-application-dock-1280x720-light.png) |
| Application Dock | 1920 × 1080 | [Snímek](rn031-application-dock-1920x1080-dark.png) | [Snímek](rn031-application-dock-1920x1080-light.png) |
| Application Dock | 2560 × 1440 | [Snímek](rn031-application-dock-2560x1440-dark.png) | [Snímek](rn031-application-dock-2560x1440-light.png) |
| Application Dock | 1920 × 1080 se třemi záložkami | [Snímek](rn031-application-dock-tabs-dark.png) | [Snímek](rn031-application-dock-tabs-light.png) |
| Editorial Workspace | 840 × 600 (minimum) | [Snímek](rn031-editorial-workspace-840x600-dark.png) | [Snímek](rn031-editorial-workspace-840x600-light.png) |
| Editorial Workspace | 1280 × 720 | [Snímek](rn031-editorial-workspace-1280x720-dark.png) | [Snímek](rn031-editorial-workspace-1280x720-light.png) |
| Editorial Workspace | 1920 × 1080 | [Snímek](rn031-editorial-workspace-1920x1080-dark.png) | [Snímek](rn031-editorial-workspace-1920x1080-light.png) |
| Editorial Workspace | 2560 × 1440 | [Snímek](rn031-editorial-workspace-2560x1440-dark.png) | [Snímek](rn031-editorial-workspace-2560x1440-light.png) |
| Editorial Workspace | 1920 × 1080 se třemi záložkami | [Snímek](rn031-editorial-workspace-tabs-dark.png) | [Snímek](rn031-editorial-workspace-tabs-light.png) |
| Nastavení › Vzhled › Domovská obrazovka | 1280 × 860 | [Snímek](rn031-settings-home-layout-dark.png) | [Snímek](rn031-settings-home-layout-light.png) |

Plocha Domů maximalizovaného okna, vykreslená ovládacími prvky (okno této velikosti nelze na testovací obrazovce
otevřít; header a stavovou lištu pokrývají testy RN-02 a RN-02.1):

| Režim | 3440 × 1440, 100 % | 3840 × 2160, 100 % | 2560 × 1440, 150 % | 3840 × 2160, 200 % |
| --- | --- | --- | --- | --- |
| Classic Grid | [tmavý](rn031-classic-grid-home-3440x1440-dark.png) · [světlý](rn031-classic-grid-home-3440x1440-light.png) | [tmavý](rn031-classic-grid-home-3840x2160-dark.png) · [světlý](rn031-classic-grid-home-3840x2160-light.png) | [tmavý](rn031-classic-grid-home-2560x1440-150-dark.png) · [světlý](rn031-classic-grid-home-2560x1440-150-light.png) | [tmavý](rn031-classic-grid-home-3840x2160-200-dark.png) · [světlý](rn031-classic-grid-home-3840x2160-200-light.png) |
| Dashboard Workspace | [tmavý](rn031-dashboard-workspace-home-3440x1440-dark.png) · [světlý](rn031-dashboard-workspace-home-3440x1440-light.png) | [tmavý](rn031-dashboard-workspace-home-3840x2160-dark.png) · [světlý](rn031-dashboard-workspace-home-3840x2160-light.png) | [tmavý](rn031-dashboard-workspace-home-2560x1440-150-dark.png) · [světlý](rn031-dashboard-workspace-home-2560x1440-150-light.png) | [tmavý](rn031-dashboard-workspace-home-3840x2160-200-dark.png) · [světlý](rn031-dashboard-workspace-home-3840x2160-200-light.png) |
| Application Dock | [tmavý](rn031-application-dock-home-3440x1440-dark.png) · [světlý](rn031-application-dock-home-3440x1440-light.png) | [tmavý](rn031-application-dock-home-3840x2160-dark.png) · [světlý](rn031-application-dock-home-3840x2160-light.png) | [tmavý](rn031-application-dock-home-2560x1440-150-dark.png) · [světlý](rn031-application-dock-home-2560x1440-150-light.png) | [tmavý](rn031-application-dock-home-3840x2160-200-dark.png) · [světlý](rn031-application-dock-home-3840x2160-200-light.png) |
| Editorial Workspace | [tmavý](rn031-editorial-workspace-home-3440x1440-dark.png) · [světlý](rn031-editorial-workspace-home-3440x1440-light.png) | [tmavý](rn031-editorial-workspace-home-3840x2160-dark.png) · [světlý](rn031-editorial-workspace-home-3840x2160-light.png) | [tmavý](rn031-editorial-workspace-home-2560x1440-150-dark.png) · [světlý](rn031-editorial-workspace-home-2560x1440-150-light.png) | [tmavý](rn031-editorial-workspace-home-3840x2160-200-dark.png) · [světlý](rn031-editorial-workspace-home-3840x2160-200-light.png) |

Hodiny s nejdelším názvem svátku (17. 11. 2026, plocha Domů okna 1920 × 1080, tmavý motiv):
[Classic Grid](rn031-classic-grid-home-holiday-17-11-dark.png) ·
[Dashboard Workspace](rn031-dashboard-workspace-home-holiday-17-11-dark.png) ·
[Application Dock](rn031-application-dock-home-holiday-17-11-dark.png) ·
[Editorial Workspace](rn031-editorial-workspace-home-holiday-17-11-dark.png).
Calendar v týdnu 47 z adaptivního základu: [tmavý](rn031-calendar-17-11-dark.png) · [světlý](rn031-calendar-17-11-light.png).

![Classic Grid 1920 × 1080 – tmavý motiv](rn031-classic-grid-1920x1080-dark.png)
![Dashboard Workspace 1920 × 1080 – tmavý motiv](rn031-dashboard-workspace-1920x1080-dark.png)
![Application Dock 1920 × 1080 – světlý motiv](rn031-application-dock-1920x1080-light.png)
![Editorial Workspace 1920 × 1080 – světlý motiv](rn031-editorial-workspace-1920x1080-light.png)
![Nastavení › Domovská obrazovka – tmavý motiv](rn031-settings-home-layout-dark.png)
![Hodiny se svátkem 17. 11. – Editorial Workspace](rn031-editorial-workspace-home-holiday-17-11-dark.png)

Snímky prvního zadání RN-03.1 (hodiny vedle úvodu) byly nahrazeny; jejich stav popisuje historie Gitu (`be4eb6c`).

## RN-03 – Command Center

Snímky vytváří test `--radimnexus --screenshots <složka>` (`UI RN-03: capture …`). Zachycují jen okno aplikace
(PrintWindow) nebo její vlastní ovládací prvek, nikdy plochu Windows ani jiné aplikace. Data jsou izolovaná a dočasná.
Okno Shellu ukazuje skutečný čas pořízení. Samostatné vykreslení domovské obrazovky (150 %, 200 %, úzká plocha) používá
pevný čas 6. 12. 2026 21:53 a testovací měřítko.

| Motiv | Domů 1280 × 860 | Minimální velikost 840 × 600 | Domů s několika záložkami | Karta s fokusem | 150 % | 200 % | Úzká plocha 520 px |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Tmavý | [Snímek](rn03-home-dark.png) | [Snímek](rn03-home-minimum-dark.png) | [Snímek](rn03-home-tabs-dark.png) | [Snímek](rn03-card-focus-dark.png) | [Snímek](rn03-home-150-dark.png) | [Snímek](rn03-home-200-dark.png) | [Snímek](rn03-home-narrow-dark.png) |
| Světlý | [Snímek](rn03-home-light.png) | [Snímek](rn03-home-minimum-light.png) | [Snímek](rn03-home-tabs-light.png) | [Snímek](rn03-card-focus-light.png) | [Snímek](rn03-home-150-light.png) | [Snímek](rn03-home-200-light.png) | [Snímek](rn03-home-narrow-light.png) |

„Úzká plocha“ je užší než okno Shellu dovoluje a ukazuje hodiny pod úvodem a dva sloupce karet. Snímky RN-02.1 níže
jsou historické: stejný příkaz je nyní vytváří s domovskou obrazovkou RN-03.

![Domů – tmavý motiv](rn03-home-dark.png)
![Domů se záložkami – světlý motiv](rn03-home-tabs-light.png)
![Minimální velikost – tmavý motiv](rn03-home-minimum-dark.png)

## RN-02.1 – dynamické záložky modulů

Snímky vytváří test `--radimnexus --screenshots` (PrintWindow, 96 DPI, okno 1280 × 860, izolovaná dočasná data). Snímky
nabídek se skládají z vykreslení headeru a vlastního vykreslení nabídky aplikací (`DrawToBitmap`); plocha Windows se
nesnímá, takže se do důkazů nedostane nic mimo aplikaci.

| Motiv | Jen Domů | Jeden modul | Několik modulů | Všechny moduly | Header všech | Kontextová nabídka | Přetažení | Minimální šířka | Přetečení (9 testovacích modulů) |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Tmavý | [Snímek](rn021-home-dark.png) | [Snímek](rn021-one-dark.png) | [Snímek](rn021-several-dark.png) | [Snímek](rn021-all-dark.png) | [Snímek](rn021-header-all-dark.png) | [Snímek](rn021-menu-dark.png) | [Snímek](rn021-drag-dark.png) | [Snímek](rn021-compact-dark.png) | [Snímek](rn021-overflow-dark.png) |
| Světlý | [Snímek](rn021-home-light.png) | [Snímek](rn021-one-light.png) | [Snímek](rn021-several-light.png) | [Snímek](rn021-all-light.png) | [Snímek](rn021-header-all-light.png) | [Snímek](rn021-menu-light.png) | [Snímek](rn021-drag-light.png) | [Snímek](rn021-compact-light.png) | [Snímek](rn021-overflow-light.png) |

„Přetažení“ zachycuje přesun záložky Calendar s ukazatelem cílové pozice mezi Pathfinderem a Prismem. „Minimální šířka“
je okno o šířce 840 px se všemi čtyřmi moduly (zúžené záložky). „Přetečení“ ukazuje devět testovacích modulů při
minimální šířce: viditelné záložky, aktivní záložka a nabídka zbývajících.

[Odmítnutá obnova](rn021-restore-faulted.png) při modulu po selhání uvolnění (tmavý motiv) vytváří `--settings-composition --only "RN-02.1" --screenshots <složka>`.

Snímky RN-02 níže jsou historické: test RN-02.1 je nahradil a stejný příkaz už vytváří jen soubory `rn021-*`.

![Všechny moduly – tmavý motiv](rn021-header-all-dark.png)
![Kontextová nabídka – tmavý motiv](rn021-menu-dark.png)
![Přetažení – tmavý motiv](rn021-drag-dark.png)
![Přetečení – světlý motiv](rn021-overflow-light.png)

## RN-02 – header a navigace

Snímky vytváří test `--radimnexus --screenshots` (PrintWindow, 96 DPI, okno 1280 × 860, izolovaná dočasná data).
Synapse je registrovaný, ale pro snímky se neotevírá.

| Motiv | Domů | Aktivní modul | Header Domů | Header modul | Header Nastavení | Minimální šířka | Zhuštěný header | O aplikaci |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| Tmavý | [Snímek](rn02-home-dark.png) | [Snímek](rn02-module-dark.png) | [Snímek](rn02-header-home-dark.png) | [Snímek](rn02-header-module-dark.png) | [Snímek](rn02-header-settings-dark.png) | [Snímek](rn02-header-narrow-dark.png) | [Snímek](rn02-header-compact-dark.png) | [Snímek](rn02-about-dark.png) |
| Světlý | [Snímek](rn02-home-light.png) | [Snímek](rn02-module-light.png) | [Snímek](rn02-header-home-light.png) | [Snímek](rn02-header-module-light.png) | [Snímek](rn02-header-settings-light.png) | [Snímek](rn02-header-narrow-light.png) | [Snímek](rn02-header-compact-light.png) | [Snímek](rn02-about-light.png) |

„Zhuštěný header“ je samostatná instance stejné komponenty o šířce 560 px, užší než dovoluje okno Shellu: neaktivní
záložky bez textu, aktivní Prism s textem.

```cmd
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --radimnexus --screenshots docs/evidence/radimnexus
```

![Domů – tmavý motiv](rn02-home-dark.png)
![Aktivní modul – světlý motiv](rn02-module-light.png)
![Header v nastavení – tmavý motiv](rn02-header-settings-dark.png)
![Zhuštěný header – tmavý motiv](rn02-header-compact-dark.png)

## RN-01 – identita a placeholdery

Snímky `rn01-*` zachycují stav commitu `b2b4b0c` (header před RN-02). Test snímků teď vytváří sadu `rn02-*`;
snímky RN-01 zůstávají jako historický doklad.

Snímky jsou skutečné klientské plochy otevřené aplikace zachycené přes Windows `PrintWindow` při 96 DPI, nikoli
makety. Vznikly během testu `--radimnexus` s izolovanými dočasnými daty (Pathfinder, Prism a Calendar).

| Motiv | Domů | Připravované moduly | Header | O aplikaci |
| --- | --- | --- | --- | --- |
| Tmavý | [Snímek](rn01-home-dark.png) | [Snímek](rn01-home-planned-dark.png) | [Snímek](rn01-header-dark.png) | [Snímek](rn01-about-dark.png) |
| Světlý | [Snímek](rn01-home-light.png) | [Snímek](rn01-home-planned-light.png) | [Snímek](rn01-header-light.png) | [Snímek](rn01-about-light.png) |

[Velikosti Windows ikony 16–256 px](rn01-icon-sizes.png) jsou kontaktní list přímo ze snímků ICO (nativní velikost na
světlém i tmavém pozadí a zvětšení nejbližším sousedem).

[shell-reference.svg](shell-reference.svg) je dodaný referenční návrh budoucí podoby Shellu. Slouží jako podklad pro
RN-02 (header a navigace) a RN-03 (domovská obrazovka). V RN-01 se podle něj neimplementuje.

![Domů – tmavý motiv](rn01-home-dark.png)
![Domů – světlý motiv](rn01-home-light.png)
![Připravované moduly – tmavý motiv](rn01-home-planned-dark.png)
![O aplikaci – světlý motiv](rn01-about-light.png)
![Velikosti ikony](rn01-icon-sizes.png)
