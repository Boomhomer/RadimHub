# Oficiální identita RadimHubu

- `radimhub-icon.png`: samostatná čtvercová ikona, 1254 × 1254 px, RGBA. Používá se v hlavičce a jako zdroj Windows ikony.
- `radimhub-logo-horizontal.png`: horizontální logo s názvem, 2172 × 724 px, RGBA. Používá se v dialogu O aplikaci.
- `radimhub.ico`: 32bitové průhledné PNG snímky 16, 24, 32, 48, 64, 128 a 256 px v jednom ICO souboru.

Oba PNG soubory jsou přesné kopie oficiálních podkladů dodaných pro tuto integraci, bez změny barev, proporcí nebo průhlednosti. SHA-256:

```text
1148eb9675a171059ddbb32efab7b3e10ad7e3ee13e4cedb770fcddeaf717e04  radimhub-icon.png
4231987e13e54f4bc065f8c42bcddc6a118d3211d9e33d8840f7a8fb587a3d4e  radimhub-logo-horizontal.png
```

ICO lze znovu vytvořit z kořene repozitáře bez dalších balíčků:

```cmd
dotnet run --project tools/RadimHub.BrandingAssets --configuration Release -- assets/branding/radimhub-icon.png assets/branding/radimhub.ico docs/screenshots/branding-icon-sizes.png
```

Generátor převádí celý čtverec kvalitním bikubickým zmenšením, zachovává alfa kanál a nic neořezává. Náhled ukazuje malé velikosti na světlém i tmavém pozadí a jejich zvětšení; velikosti nad 64 px jsou v horní řadě omezené na 64 px. Identita zůstává shodná i v 16 a 24 px, bez přidané alternativní kresby.

`ApplicationIcon` projektu Shell vkládá ICO také do nativních prostředků výsledného EXE. ICO a oba PNG jsou navíc vložené prostředky assembly. Obrázky jsou vykreslovány se zachováním poměru stran. Protože dodané horizontální logo obsahuje tmavý text, dialog jej v obou motivech zobrazuje na světlé podkladové ploše bez přebarvování loga.

Shell nemá vlastní tray ikonu. Tray integrovaného Rozcestníku i jeho ostatní ikony zůstávají beze změny.
