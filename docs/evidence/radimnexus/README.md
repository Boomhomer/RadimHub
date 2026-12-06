# RadimNexus – vizuální důkazy RN-01

Snímky jsou skutečné klientské plochy otevřené aplikace zachycené přes Windows `PrintWindow` při 96 DPI, nikoli
makety. Vznikly během testu `--radimnexus` s izolovanými dočasnými daty (Pathfinder, Prism a Calendar; Synapse se pro
snímky nespouští, jeho karta se vykresluje stejnou komponentou).

```cmd
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --radimnexus --screenshots docs/evidence/radimnexus
```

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
