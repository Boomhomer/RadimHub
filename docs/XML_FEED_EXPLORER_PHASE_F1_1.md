# F1.1 – Unified Module Layout & Sidebar

Výchozí F1 je commit `e6554f0d65f70ff81e4026f518a297ad9eddb670` na větvi
`feature/xml-feed-explorer-ui`. F1.1 sjednocuje sidebar Rozcestníku,
Image Converteru a XML Feed Exploreru.

## Původní rozložení

| Modul | Šířka při 96 DPI | Hlavička a obsah před F1.1 |
| --- | --- | --- |
| Rozcestník | 236 px | Velká dekorativní síť zasahovala do zóny malé značky a textů. Skupiny používaly vlastní vykreslovaná tlačítka a tmavý sidebar v obou motivech. |
| Image Converter | 264 px | Vlastní hlavička malovala malou značku, text a vrstvy fotografií do jedné oblasti. Základní nastavení mělo pevné šířky a samostatné odsazení. |
| XML Feed Explorer | 186 px | Úzká hlavička kombinovala malou značku s dekorativním dokumentem za názvem. Navigace měla vlastní výšku, mezery a vykreslování stavů. |

## Sdílené rozložení

- `ModuleLayoutTokens` určuje šířku 232 px, odsazení 14 px, hlavičku 186 px,
  plochu ilustrace 112 px a odstup od názvu 8 px. Položka má 42 px výšky,
  mezeru 4 px, ikonu 19 px a vnitřní odsazení 12 px při 96 DPI.
- `ModuleSidebar` skládá branding, obsah a volitelnou dolní akci.
  `ModuleSidebarStack` přizpůsobí prvky šířce výřezu a poskytne svislý posuv.
- `ModuleBrandHeader` kreslí motiv v jeho vlastní oblasti s pevným poměrem
  stran. Název a případný podtitul mají samostatné typografické řádky. Artwork
  používá roli Graphic a vynechává klávesový focus.
- `ModuleNavigationItem` sdílí výchozí, hover, aktivní, focus a disabled
  stav. Používá klávesové chování `FluentButton`, přístupný název a označení
  aktivní sekce. Delší text může využít druhý řádek.

Neutrální podklad v obou motivech poskytují `ControlTokens`. Modulové akcenty
čerpají ze stávajících profilů identity. Hlavičky vykreslují jednu vektorovou
ilustraci ze stejného rendereru jako domovské karty.
[Rozměry, navigační stavy a postup pro nový modul](MODULE_DESIGN_GUIDELINES.md)

## Použití podle modulu

Rozcestník zachovává skupiny a jejich ikony, správu skupin, podtitul a dolní
Nastavení. Image Converter vkládá základní nastavení výstupu a dolní akci
Rozšířená nastavení. XML Feed Explorer používá sedm stávajících navigačních
položek. Sidebar patří pracovní ploše modulu a přebírá motiv od Shellu.

Kontrola je zaměřená na sdílené komponenty a jejich tři konzumenty.
Předchozí provozní evidence XML a obou stávajících modulů je uvedena zvlášť.
F1.1 je kandidát pro nezávislé vizuální review a uživatelské schválení.
Samostatné vydání komponent se v této etapě neplánuje, protože změna je součástí
společného vizuálního předání.
[Výsledky, screenshoty a jejich umístění](evidence/xml-feed-explorer-phase-f1-1/README.md)

## Změněné soubory

| Oblast | Soubory |
| --- | --- |
| `src/Shared/Controls/` | `ModuleSidebar.cs`, `ModuleNavigationItem.cs`, `RadimHub.Controls.csproj` |
| `src/Modules/Rozcestnik/Rozcestnik.Module/` | `Legacy/Form1.cs`, `Legacy/ModulePalette.cs`, `Legacy/ThemeBindings.cs`, `Legacy/UiTheme.cs`. Odebrány `Presentation/ModuleBrandMark.cs` a `Presentation/ModuleBrandPanel.cs`. |
| `src/Modules/ImageConverter/ImageConverter.Module/` | `ConverterArtwork.cs`, `ConverterSettingsPanel.cs`, `ConverterWorkspace.Layout.cs`, `ConverterWorkspace.cs` |
| `src/Modules/XmlFeedExplorer/` | `ExplorerWorkspace.cs`. Odebrán `ExplorerNavigation.cs`. |
| `tests/RadimHub.Tests/` | `ModuleLayoutTests.cs`, `ModuleDesignTests.cs`, `ImageWorkspaceTests.cs`, `RozcestnikThemeTests.cs`, `Program.cs` |
| `docs/` | `ARCHITECTURE.md`, `MODULE_DESIGN_GUIDELINES.md`, `MODULE_VISUAL_IDENTITY.md`, `ROADMAP.md`, `XML_FEED_EXPLORER_PLAN.md`, `XML_FEED_EXPLORER_PHASE_F1_1.md`, `evidence/xml-feed-explorer-phase-f1-1/README.md` |
