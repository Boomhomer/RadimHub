# Sjednocení vizuální identity Rozcestníku

Pracovní větev: `feature/module-visual-identity`. Výchozí `main`:
`fabf0da19d5740fe073098e75a7f86830d97c08d`, včetně schváleného oficiálního brandingu RH.

## Rozsah změny

Hlavička sidebaru Rozcestníku používá vektorovou kompaktní síť s dominantním
středem a čtyřmi okolními uzly. Tentýž znak je v malém poli domovské karty.
Sdílí polohy uzlů, barvy i kreslicí kód s původní velkou ilustrací. Malá značka
vynechává vnitřní detaily, oběžné spojnice a dekorace velké varianty.

`Legacy/Form1.cs` pouze vyměňuje PictureBox za `ModuleBrandMark` a odstraňuje
nepotřebné načítání a uvolňování `_applicationLogo`. `AppIcon`, původní vložené
PNG/ICO i původní tray ikona zůstávají zachované. Beze změn jsou také texty,
šířka sidebaru, skupiny, navigace, hledání, data a bezpečné ukončování.

Stávající `ModuleVisualProfile` a `ModuleIllustration` jsou adaptéry nad jediným
zdrojem `src/Shared/VisualIdentity`. Dva malé interní zdrojové soubory se linkují
do Shellu a modulu, takže nevzniká nová runtime assembly ani závislost modulu
na Shellu. Jde o úmyslný kompromis sdílení zdrojů namísto širšího refaktoringu.
Závazná pravidla jsou v [designovém standardu](MODULE_DESIGN_GUIDELINES.md).

Oficiální RH, EXE a ikony hlavního okna se nemění. Image Converter zůstává
dosavadním placeholderem a jeho UI se nemění. Jeho profil má připravený motiv
vrstev i kompaktní variantu pro budoucí skutečnou pracovní plochu.

## Ověření

```cmd
dotnet build RadimHub.slnx --configuration Release --no-restore
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --ui
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --module-design --screenshots docs/screenshots
```

Skutečné výsledky závěrečného ověření na Windows / .NET 10:

| Ověření | Výsledek |
| --- | --- |
| Release build celé solution | 0 chyb, 0 upozornění |
| Všechny servisní regrese | 58 úspěšných, 0 chyb |
| Všechny UI regrese | 46 úspěšných, 0 chyb |
| Cílený běh identity včetně snímků | 6 úspěšných, 0 chyb |
| Pixelové porovnání velkých ilustrací s výchozím main | 36 shodných vykreslení |

Nové regrese jsou zahrnuté v úplných sadách (2 servisní a 3 UI); cílený běh
navíc pořizuje skutečné screenshoty.

`ModuleDesignTests` ověřují shodu sdílených profilů v obou assembly, fallback,
nepřítomnost závislosti modulu na Shellu, vykreslení značek při 100/125/150/200 %,
čitelnost všech pěti uzlů, kontrast a bezpečné okraje. UI testy kontrolují nový
znak, nepřítomnost starého PictureBoxu, dostupnost původních prostředků a ikony,
texty, oba motivy, zachování instance/stavu i původních bajtů `links.json`.
Rozložení se kontroluje při minimu Shellu i rozměrech 1280 × 920 a 1600 × 1000.
Stávající brandingové a tray regrese navíc ověřují původní skutečnou NotifyIcon
a bezpečné zavírání. Vše používá izolovaná dočasná data bez skutečného hotkey.

Jednorázové pixelové porovnání proti kódu z výchozího `main` ověřilo 36 velkých
ilustrací (3 profily × 2 motivy × běžný/zvýrazněný stav × 3 rozměry). Všechny
jsou pixelově shodné; přesun kresby tedy nemění velké ilustrace ani Image Converter.

Testy měří geometrii při čtyřech měřítkách vykreslení. Přesun mezi fyzickými
monitory s různým DPI nebyl simulován; vyžaduje samostatnou ruční kontrolu.

## Skutečné screenshoty

Následující snímky pocházejí z otevřeného WinForms okna přes `PrintWindow`.
Sidebar a karta jsou přesné výřezy klientské plochy téhož okna, nikoli makety.
Zobrazené položky a cesty jsou výhradně testovací.

| Motiv | Sidebar | Pracovní plocha | Domovská karta |
| --- | --- | --- | --- |
| Tmavý | [Snímek](screenshots/module-identity-sidebar-dark.png) | [Snímek](screenshots/module-identity-workspace-dark.png) | [Snímek](screenshots/module-identity-card-dark.png) |
| Světlý | [Snímek](screenshots/module-identity-sidebar-light.png) | [Snímek](screenshots/module-identity-workspace-light.png) | [Snímek](screenshots/module-identity-card-light.png) |

## Verze

Verze jsou beze změny: Shell 0.2.0, Rozcestník 1.10.0 a ostatní komponenty 0.1.0.
Pro samostatné schválení při review je navržena verze integrovaného Rozcestníku
**1.11.0**, protože se viditelně mění jeho značka a způsob sdílení identity.
Navýšení ani úprava CHANGELOG se v této etapě neprovádí.
