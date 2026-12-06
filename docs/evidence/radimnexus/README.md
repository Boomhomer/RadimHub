# RadimNexus – vizuální důkazy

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
