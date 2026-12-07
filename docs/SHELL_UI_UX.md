# Prostředí RadimHub Shellu

Pracovní větev: `feature/shell-ui-ux`, základ `62691c8`.

## Návrh

Shell používá kompaktní header (56 logických px), pracovní plochu bez globálního
sidebaru a stavovou lištu (34 px). Domovská obrazovka (od RH-066 RN-03 „Command Center“)
má úvod s velkými hodinami, oddělovač, celoplošně klikatelné karty v adaptivní mřížce
a pod nimi kompaktní sekci připravovaných modulů. Od RN-03.1 se rozložení odvozuje
ze skutečné logické plochy (okraje 4 % šířky, stupeň velikosti podle šířky i výšky,
karta s minimem a maximem, šířka obsahu nejvýše 2 × výška a 3000 px), takže okno
využívá plochu bez roztažení na ultrawide. Počet řádků není omezený; výška řádku
odpovídá nejvyšší kartě a na nízkém okně je obsah dostupný vertikálním scrollováním.
Rozšířené RN-03.1 přidává volbu rozložení v Nastavení (Vzhled › Domovská obrazovka):
Classic Grid (výchozí mřížka), Dashboard Workspace (aplikační panel vlevo a přehled),
Application Dock (dominantní přehled a pás aplikací dole) a Editorial Workspace
(typografický seznam a přehled ve dvou sloupcích). Hodiny jsou ve všech režimech
vpravo dole; přepnutí se projeví bez restartu a zachová záložky i práci.
Podrobnosti v [RadimNexus](RADIMNEXUS.md).

Tmavá paleta odpovídá zadání (#101D2B, #172A3B, #203549, #28566A,
#21B7AA, #70DDD0, #F2F5F7, #ACBDCB, #304354). Světlý motiv používá světlé
pozadí, bílé povrchy, tmavý text a tmavší tyrkysový akcent. Border je neutrální;
akcent zdůrazňuje ikony, akce a klávesnicový focus. Ikony jsou vykreslené
vektory na společné mřížce, bez závislosti na fontových symbolech nebo emoji.
Značku v hlavičce následně nahradila [oficiální ikona RadimHubu](RADIMHUB_BRANDING.md);
stejná integrace přidává logo do dialogu O aplikaci a ikonu Windows do EXE.

## Rozdělení komponent

- `ShellPalette` a `HubDrawing`: pouze barvy Shellu, geometrie a vektorové ikony.
- `HubButton` / `HubIconButton`: vlastní vykreslování nad standardním WinForms
  Button; zachovaná aktivace Enter/mezerníkem, Tab, UI Automation a accessible name.
- `ModuleCard`: metadata modulu, výpočet výšky podle textu, hover a focus.
- `ModuleVisualProfile` / `ModuleIllustration`: vizuální identity pouze ve vrstvě
  prezentace; nyní adaptéry nad sdíleným zdrojem `src/Shared/VisualIdentity`.
  Stejná kompaktní kresba propojuje kartu a sidebar Rozcestníku podle
  [designového standardu modulů](MODULE_DESIGN_GUIDELINES.md).
  Rozcestník používá teal #21B7AA / #70DDD0 a propojené uzly s cestami;
  Image Converter fialovou #8B8CF8 a vrstvené obrazové rámečky. Neznámé ID dostane
  neutrální modrý profil s motivem pracovní plochy. Ilustrace jsou vektorové,
  oddělené od textu a nezavádějí další ovládací prvky ani časovače. Hover zesílí
  vlastní akcent a kresbu, focus zvýrazní obrys barvou daného profilu. Karta
  s fokusem má obrys vždy viditelný, nezávisle na systémovém skrytí klávesových nápověd.
- `HubHome`: rozložení úvodu, hodin, karet a placeholderů, scrollování.
- `HubClock`: hodiny domovské obrazovky s vlastním životním cyklem timeru (RN-03).
- `HubHeader`: značka, návrat Domů, jméno a verze modulu, nastavení a informace.
- `HubStatusBar`: aktuální stav, počet běžících úloh a poslední úloha. Kompletní
  chyby zůstávají v tooltipu, popisu přístupnosti a kopírovatelném dialogu
  Podrobnosti se scrollováním. Dostupné jsou i po odmítnutém ukončení.

Rozměry a vlastní vykreslování pracují s DeviceDpi; MainForm upravuje výšku lišt
a minimum pracovní plochy při změně DPI. Šířka karet se počítá z dostupné plochy.
Fonty, štětce, pera, cesty a tooltipy mají vymezenou životnost a uvolňování.

`MainForm` skládá komponenty a předává existující navigační, theme a status
události. Stavový automat bezpečného ukončení, časové limity, tray a aktivační
mechanismus se nemění. Shell nepřebarvuje strom ovládacích prvků modulů;
volá jejich dosavadní ApplyTheme. `Legacy/Form1.cs`, ModuleHost, TaskService,
modulové API, ukládání a datová schémata zůstávají beze změn v rámci samotného
redesignu Shellu. Následnou úpravu palety modulu popisuje
[sladění Rozcestníku](ROZCESTNIK_UI_ALIGNMENT.md).

## Ověření

```text
dotnet build RadimHub.slnx --configuration Release --no-restore
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --ui
```

Nové scénáře v `ShellUiTests` ověřují skutečné moduly a izolovaná dočasná data:
navigaci kartami a Domů bez ztráty stavu, oba motivy a hranici vzhledu modulů,
potvrzení/storno dialogu nastavení, devět karet s dlouhými texty při šířkách
1280/800/520 px, minimální velikost okna, Tab/Enter/mezerník a úplnou chybu
delší než 2 000 znaků v dialogu Podrobnosti.
`ModuleIdentityTests` navíc kontrolují přiřazení i fallback profilů, odlišnost
akcentů, kontrast důležitých textů a CTA proti vykreslenému povrchu v obou motivech
a při hoveru (minimálně 4,5 : 1), skutečné vykreslení focus ringu a vyplnění řádku
dvěma kartami v širokém okně. Kontrast primárních tlačítek má vlastní kontrolu;
v tmavém motivu používají tmavý text na tyrkysové místo bílého.

Původní servisní a UI scénáře jsou zachované. Screenshoty jsou skutečné výřezy
otevřeného WinForms okna získané přes PrintWindow (klientská plocha), nikoli
návrhy nebo makety. Překrývající aplikace se do snímků nedostávají.
Reprodukce (vyžaduje přístupnou a odemčenou Windows plochu):

```text
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --shell-ui --screenshots docs/screenshots
```

Výsledky ověření na Windows / .NET 10:
- Release build: 0 chyb, 0 upozornění.
- Servisní regrese: 54 úspěšných, 0 chyb.
- Celý UI běh: 33 úspěšných, 0 chyb (22 původních + 11 scénářů Shellu,
  včetně 4 scénářů vizuálních identit).

Snímky zachycují schválený redesign Shellu před aktualizací modulu na 1.10.0;
verze Rozcestníku na kartách odpovídá tehdejšímu sestavení 1.9.0.

![Domů – tmavý motiv](screenshots/home-dark.png)
![Domů – světlý motiv](screenshots/home-light.png)

Přesuny mezi fyzickými monitory s různým DPI a ovládání skutečnou čtečkou
obrazovky vyžadují ruční ověření; automatické testy tyto kombinace nesimulují.

## Verze

Redesign prostředí (`feature/shell-ui-ux`) vyšel jako Shell **0.2.0**; Core a Contracts tehdy zůstaly 0.1.0,
Rozcestník měl 1.11.0 a Image Converter 0.1.0. RH-066 RadimNexus připravuje Shell **0.6.0** (identita RadimNexus,
záložky, Command Center se čtyřmi režimy); aktuální verze všech komponent uvádí
[nezávislé verzování](MODULE_VERSIONING.md) a jejich zdůvodnění [RadimNexus](RADIMNEXUS.md#verzování).
