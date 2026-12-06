# Oficiální logo a ikona RadimHubu

> **Historický dokument.** Od RH-066 (RN-01, 6. 12. 2026) se aplikace zobrazuje jako **RadimNexus** s novým logem
> a ikonou. Aktuální podklady a jejich odvození popisuje [seznam podkladů](../assets/branding/README.md), zadání
> a rozhodnutí [RadimNexus](RADIMNEXUS.md). Níže popsaný mechanismus (vložené prostředky, `ApplicationIcon`, ICO
> generátor, obnova ikony při změně DPI, testy nativních prostředků EXE) zůstává; mění se soubory, světlá plocha
> za logem v O aplikaci a symbol v headeru, který nahradilo horizontální logo.

Pracovní větev: `feature/radimhub-branding`, základ `8cc2d8319a975f852b803470b9f7b18790b4533c`.

## Integrace

Původní složka `assets/branding` v tomto základu neexistovala. Byly do ní převzaty
oba dodané oficiální PNG soubory v přesném původním znění. Jejich rozlišení,
průhlednost, kontrolní součty a reprodukovatelný postup vytvoření ICO popisuje
[seznam podkladů](../assets/branding/README.md).

Čtvercová ikona je zdrojem sedmi Windows velikostí (16, 24, 32, 48, 64, 128 a
256 px). `ApplicationIcon` projektu Shell vkládá ICO do nativních prostředků EXE.
Hlavní okno předává Windows stejnou ikonu pro titulek a hlavní panel; při změně
DPI obnovuje odpovídající velikost. Prostředky zůstávají živé i při odmítnutém
zavření a uvolňují se při skutečném bezpečném ukončení.

Hlavička na domovské obrazovce používá oficiální čtvercový symbol namísto
geometrické kresby. Nový dialog O aplikaci zachovává informace o verzích všech
součástí a společném API. Zobrazuje celé horizontální logo na světlé ploše,
protože jeho oficiální tmavé písmo by na tmavém pozadí nebylo čitelné. Logo se
nepřebarvuje, nedeformuje ani neořezává. Verze lze vybrat a kopírovat; dialog
podporuje klávesnici a přístupné názvy.

Oba PNG soubory i ICO jsou vložené prostředky assembly. Aplikace při spuštění
nepotřebuje soubory v `assets` ani původní obrázky na ploše uživatele. Pomocný
generátor ICO používá pouze existující .NET/Windows grafické API; nepřidává
runtime závislost aplikace.

Shell nemá vlastní tray ikonu. Stávající tray patří Rozcestníku a zachovává jeho
vlastní původní ikonu. Modulové UI, API, ukládání, schémata ani bezpečnostní
pravidla životního cyklu se nemění. Při této etapě brandingu zůstaly verze
Shell 0.2.0, Rozcestník 1.10.0, Core/Contracts/Image Converter 0.1.0.
Aktuální integrovaný Rozcestník má po navazující finalizaci vizuální identity
verzi 1.11.0; zdejší snímky zachycují původní brandingový review build.

## Ověření

```cmd
dotnet build RadimHub.slnx --configuration Release --no-restore
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --ui
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --branding --screenshots docs/screenshots
```

Skutečné výsledky závěrečného ověření na Windows, .NET SDK 10.0.403:

| Ověření | Výsledek |
| --- | --- |
| Release sestavení celé solution | 0 chyb, 0 upozornění |
| Všechny servisní regrese | 56 úspěšných, 0 chyb |
| Všechny UI regrese | 43 úspěšných, 0 chyb |
| Cílený běh brandingu a pořízení snímků | 6 úspěšných, 0 chyb |

Šest brandingových scénářů je součástí úplných sad (2 servisní, 4 UI).

`BrandingTests` kontrolují přesné SHA-256 dodaných PNG, rozměry a alfa kanál,
obsah všech sedmi ICO snímků a jejich skutečné dekódování Windows. Přímo
v sestaveném EXE čtou nativní `RT_GROUP_ICON`/`RT_ICON` a porovnávají všechny
snímky s ICO, bajt po bajtu. UI test kontroluje nativní `WM_GETICON` okna,
zachování ikony při odmítnutém zavření, původní tray Rozcestníku, hlavičku,
oba motivy, obsah a vykreslení dialogu i zavření klávesou Escape. Další proces
ověřuje stejnou aplikaci z izolovaného balíčku, který vůbec neobsahuje `assets`.
Uživatelské soubory se nepoužívají; všechna testovací data jsou dočasná.

Snímky níže jsou zachycené klientské plochy skutečných otevřených oken přes
Windows `PrintWindow`, nikoli makety. Náhled malých ikon je samostatný kontaktní
list generovaný přímo ze snímků ICO.

![Hlavička a domovská obrazovka – tmavý motiv](screenshots/branding-home-dark.png)
![Hlavička a domovská obrazovka – světlý motiv](screenshots/branding-home-light.png)
![O aplikaci – tmavý motiv](screenshots/branding-about-dark.png)
![O aplikaci – světlý motiv](screenshots/branding-about-light.png)
![Velikosti Windows ikony](screenshots/branding-icon-sizes.png)

Fyzický přesun mezi monitory s různým DPI a ikony již připnutých zástupců
v cache Průzkumníka nejsou automatickými testy simulované. Nativní prostředky
EXE a ikony předané běžícím oknem Windows jsou ověřené přímo.
