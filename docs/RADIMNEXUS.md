# RH-066 – RadimNexus

Pracovní větev `feature/radimnexus`, založená z `origin/main` `66cf0b1` (RH-050 uzavřená, RH-067 evidována jako kandidát).
Commit a push této větve jsou pro etapu schválené. Merge do `main` schválený není.

## Schválené zadání (6. 12. 2026)

Cílem je nová vizuální identita, nové zobrazované názvy a postupná modernizace Shellu. Zachovává se stávající
architektura, funkčnost a kompatibilita uživatelských dat.

### Předávací bloky

| Blok | Náplň | Stav |
| --- | --- | --- |
| RN-01 | Rebranding, grafické podklady a placeholdery budoucích modulů | Implementováno, čeká na převzetí |
| RN-02 | Modernizace headeru a navigace | Neschváleno k zahájení |
| RN-03 | Modernizace domovské obrazovky včetně velkých aktuálních hodin a data | Neschváleno k zahájení |
| RN-04 | Kvalifikace, dokumentace a finální sestavení | Neschváleno k zahájení |

Po dokončení RN-01 se práce zastaví a předloží se výsledky. Další blok se nezahajuje automaticky.

### Schválené zobrazované názvy

| Dosavadní název | Nový zobrazovaný název | Technické ID (beze změny) |
| --- | --- | --- |
| RadimHub | RadimNexus | `RadimHub.*` assemblies, `RadimHub.Shell.exe`, `%LOCALAPPDATA%\RadimHub` |
| Rozcestník | Pathfinder | `Rozcestnik` |
| Image Converter | Prism | `ImageConverter` |
| XML Feed Explorer | Synapse | `XmlFeedExplorer` |
| Kalendář / Calendar | Calendar | `Kalendar` |
| PDF Converter | Scribe | budoucí modul, předběžné ID `PdfConverter` |
| Archive Tool | Singularity | budoucí modul, předběžné ID `ArchiveTool` |
| Kontakty | AddressBook | budoucí modul, předběžné ID `AddressBook` |
| Myšlenkové mapy | Mastermind | budoucí modul, předběžné ID `Mastermind` |

### Požadavky RN-01

1. **Grafické podklady.** Dodané podklady jsou autoritativní. Originály se ukládají beze změny. Produkční prostředky
   využívají existující umístění `assets/branding` a mechanismus vložených prostředků Shellu, bez paralelní infrastruktury.
   Geometrie, typografie, proporce a barevnost se zachovávají; grafika se nepřekresluje ani nepřegenerovává.
   Pro Windows a WinForms se použije PNG a vícevelikostní ICO s ověřenou průhledností, kvalitou a škálováním.
   Prostředky musí být dostupné v portable distribuci.
   Referenční obrázek nové podoby Shellu se ukládá jako podklad pro RN-02 a RN-03, nikoli jako pokyn k redesignu.
2. **Rebranding.** Konzistentní zobrazované názvy v titulku okna, headeru, domovské obrazovce, kartách, nadpisech modulů,
   nastavení, dialozích a hlášeních, v informacích o aplikaci a o verzích. Rozlišovat zobrazované názvy od technických
   identifikátorů, žádná slepá globální náhrada.
3. **Ikona a logo.** Ikona RadimNexus v EXE, hlavním okně, hlavním panelu, Alt+Tab a Průzkumníku. Horizontální logo ve
   stávajícím headeru, varianta pro světlý a tmavý motiv, bez deformace, ořezu a náhrady textem jiného fontu, se správnou
   správou životního cyklu. Rozsáhlejší změna rozložení headeru patří do RN-02.
4. **Existující moduly.** Pathfinder, Prism, Synapse a Calendar zůstávají plně funkční včetně artworku, nastavení, profilů,
   dat a společných služeb. Mění se jen nezbytné zobrazované názvy.
5. **Placeholdery budoucích modulů.** Scribe (PDF dokumenty), Singularity (archivy), AddressBook (kontakty, osoby,
   organizace) a Mastermind (myšlenkové mapy) na domovské obrazovce. Standard modulových karet, schválený název, stručný
   český popis, decentní označení „Připravujeme“, vizuální odlišení bez plošného zašednutí, oba motivy, DPI. Nelze je
   spustit, nevyvolávají chyby ani úlohy, nenarušují navigaci, klávesnici ani registraci a jsou snadno nahraditelné.
   Bez samostatných projektů, falešných modulů, úložišť, profilů, zálohovacích kontraktů a závislostí. Chybějící artwork
   nahrazuje decentní dočasná grafika podle designového standardu, která není finálním artworkem. Disk Explorer (RH-067)
   se nepřidává.
6. **Technická identita a kompatibilita.** Beze změny zůstávají název repozitáře, solution, projekty, assemblies,
   namespaces, ID modulů a registrací, datové adresáře, konfigurační soubory, schémata, SQLite databáze a katalogy,
   rodiny a ID profilů, formáty a kontrakty záloh a obnovy. Žádný nový prázdný datový adresář, žádné migrace kvůli
   názvům. Portable provoz bez administrátorských oprávnění.
7. **Hranice RN-01.** Bez redesignu Shellu, nového rozložení domovské obrazovky, hodin a data, centra oznámení,
   příkazové palety, nových funkcí přehledu úloh, živého obsahu karet, funkčních budoucích modulů, nesouvisejícího
   refaktoringu a změn architektury bez odůvodnění.
8. **Dokončení.** Aktualizovat tento dokument, roadmapu a dokumentaci vizuální identity, posoudit verzování, zapsat
   změny, testy, vizuální důkazy, omezení a dluh, připravit `artifacts/current`, commit a push `feature/radimnexus`.

### Akceptační kritéria RN-01

| Kritérium | Stav |
| --- | --- |
| Aplikace se prezentuje jako RadimNexus | Splněno: okno, header, O aplikaci, nastavení, dialogy, metadata EXE |
| Zobrazované názvy jsou konzistentní | Splněno, viz „Rebranding“ a výjimky níže |
| Logo a ikona odpovídají dodaným podkladům | Splněno; světlá varianta loga je schváleným odvozením |
| Prostředky jsou v portable sestavení | Splněno: vložené prostředky a nativní ikona EXE, test balíčku bez `assets` |
| Světlý a tmavý motiv | Splněno, snímky obou motivů |
| Grafika při relevantních DPI | Automaticky 100/125/150/200 % pro logo a ICO 16–256 px; fyzický monitor s jiným DPI neověřen |
| Čtyři existující moduly jsou funkční | Splněno podle regresních sad, viz „Testy“ |
| Čtyři neaktivní placeholdery | Splněno |
| Placeholdery nenarušují registraci, navigaci a služby | Splněno, cílený UI test |
| Kompatibilita nastavení, profilů, dat, záloh a obnovy | Splněno: ID, cesty a kontrakty beze změny, testy záloh a obnovy |
| Bez neodůvodněných regresí | Splněno; jedno evidované nesouvisející selhání |
| Změny jsou zdokumentované | Tento dokument, roadmapa, branding, architektura |

## Rozhodnutí uživatele během RN-01

- Podklady byly předány jako přílohy zadání (tři PNG a SVG reference), ne jako soubor `RadimNexus_Assets_v1.zip`.
  Tyto přílohy jsou autoritativním zdrojem.
- Dodané průhledné logo má bílé „Radim“ a je čitelné jen na tmavém povrchu. Pro světlý motiv uživatel schválil
  strojově odvozenou variantu: pouze neutrální světlé pixely písma „Radim“ se přebarví na tmavě modrou `#0B1626`.
  Alfa kanál, geometrie, symbol i modré „Nexus“ zůstávají bitově shodné. Podklad dodaného `1.png` je přibližně `#010518`.
- Zdrojem ikony Windows je samostatný symbol (`2.png`), nikoli N z horizontálního loga.

## Implementace RN-01

### Grafické podklady

Originály jsou beze změny v `assets/branding/source/`, produkční odvozeniny v `assets/branding/`. Podrobnosti,
SHA-256 a reprodukovatelný postup jsou v [seznamu podkladů](../assets/branding/README.md). Odvození provádí rozšířený
existující nástroj `tools/RadimHub.BrandingAssets` (režim `radimnexus`); nepřibyl nový nástroj ani runtime závislost.

- `radimnexus-logo-dark.png` je přesný výřez průhledného loga: odstraní se jen průhledný okraj, zůstává jednotný
  bezpečný okraj 2 % výšky. Test ověřuje, že výřez obsahuje všechny viditelné pixely originálu.
- `radimnexus-logo-light.png` je stejný výřez se schváleným přebarvením písma „Radim“.
- `radimnexus-icon.png` je čtverec 941 × 941 px vystředěný na tvar symbolu. Odstraněna je jen průhledná plocha.
- `radimnexus.ico` obsahuje 16, 24, 32, 48, 64, 128 a 256 px jako 32bitové PNG snímky.
- Původní `radimhub-*` prostředky byly z produkce odstraněny; zůstávají v historii Gitu.
- Referenční obrázek pro RN-02 a RN-03: [shell-reference.svg](evidence/radimnexus/shell-reference.svg).

### Shell

- `BrandingAssets.ProductName` je jediný zdroj zobrazovaného názvu aplikace v Shellu.
- Titulek okna, header (přístupný název), O aplikaci, Nastavení, stavový dialog a hlášení používají RadimNexus.
- Projekt Shell nastavuje `Product` a `AssemblyTitle` na RadimNexus. Průzkumník a seskupení na hlavním panelu tak
  zobrazují RadimNexus, přitom název assembly, EXE a datové cesty zůstávají. Shell nepoužívá `Application.ProductName`
  ani `UserAppDataPath`, proto metadata neovlivňují umístění dat.
- Header na domovské obrazovce místo symbolu a textového popisku vykresluje horizontální logo (28 logických px výšky)
  v variantě podle motivu. `LogoCache` drží variantu motivu a jednu kopii předškálovanou na aktuální DPI; při změně
  motivu nebo DPI starou kopii uvolní. Logo se nikdy nekreslí pod tlačítka nastavení a informací. Uvnitř modulu se
  header nemění.
- O aplikaci zobrazuje logo podle motivu na povrchu motivu (dosavadní bílá plocha byla nutná jen pro tmavé písmo
  starého loga) a verze „RadimNexus Shell“ a modulů podle jejich nových názvů.

### Rebranding modulů

Mění se jen zobrazované řetězce: `ModuleInfo.Name`, hlavička sidebaru, přístupné názvy, názvy úloh a uživatelská
hlášení. Synapse se v češtině neskloňuje a v hlášeních používá spojení „modul Synapse“. Pathfinder, Prism a RadimNexus
se skloňují (Pathfinderu, Prismu, RadimNexusu). Ikonka skupiny „Kalendář“ v Pathfinderu je typ ikony, ne název modulu,
a zůstává. Tray Pathfinderu má text „Pathfinder“ a zachovává svou původní ikonu.

Úmyslně beze změny zůstávají technické řetězce: datová složka `RadimHub`, mutexy a události Pathfinderu, názvy
vložených prostředků, `RadimHub.XmlWorker.exe`, User-Agent `RadimHub-ImageDownloading/1.0`, popis KTM transakce,
interní značky analytiky a kvality, název listu v XML schránce Synapse a historické CHANGELOGy.

### Placeholdery budoucích modulů

`src/RadimHub.Shell/UI/PlannedModules.cs` obsahuje jediný katalog `PlannedModules.All` a kartu `PlannedModuleCard`.
Domovská obrazovka je zobrazuje pod funkčními moduly v sekci „Připravujeme“ se stejnou mřížkou a metrikou karet.

- Karta není tlačítko: nemá focus, není v pořadí Tab, nemá akci, úlohu ani dialog; čtečka ji čte jako statický text
  „Scribe, připravujeme“ s popisem „Modul se připravuje a zatím ho nelze otevřít“.
- Vizuální odlišení: čárkovaný obrys, štítek „Připravujeme“ místo verze a „Zatím nelze otevřít“ místo akce. Typografie,
  povrch a rozměry odpovídají funkčním kartám.
- Barvy přebírá z neutrálního fallbacku `ModuleIdentity`; nevznikly nové profily ani motivy. Dočasné glyfy
  (`HubIcon.Document`, `Archive`, `Contacts`, `MindMap`) nejsou finálním artworkem modulů.
- Nahrazení: jakmile Shell zaregistruje modul se stejným ID, placeholder zmizí automaticky (`PlannedModules.Except`).
  Položku katalogu pak stačí smazat. Placeholdery nejsou v `ModuleHost`, registru záloh, profilech ani O aplikaci.

## Verzování

Číslo verze se v RN-01 nemění; podle AGENTS.md se zvyšuje až při schváleném vydání (RN-04). Návrh:

| Komponenta | Dnes | Návrh při vydání | Důvod |
| --- | --- | --- | --- |
| Shell | 0.5.0 | 0.6.0 | Nová identita, logo a ikona, placeholdery a sekce domovské obrazovky (MINOR) |
| Rozcestník → Pathfinder | 1.14.0 | 1.14.1 | Jen zobrazované texty (PATCH) |
| Image Converter → Prism | 0.5.0 | 0.5.1 | Jen zobrazované texty (PATCH) |
| XML Feed Explorer → Synapse | 0.6.0 | 0.6.1 | Jen zobrazované texty (PATCH) |
| Kalendář → Calendar | 0.3.0 | 0.3.1 | Jen zobrazované texty (PATCH) |
| RadimHub.Restore | 1.0.0 | 1.0.1 | Jedno hlášení brány obnovy (PATCH) |
| Core, Contracts, Controls, ostatní knihovny | — | beze změny | Kód se nezměnil |

Pokud RN-02 a RN-03 proběhnou před vydáním, Shell 0.6.0 je pokryje. Modulové API zůstává 1.

## Testy RN-01

Release build celé solution: 0 chyb, 0 upozornění (TreatWarningsAsErrors). Všechny výsledky jsou nově naměřené
na této větvi 6. 12. 2026, Windows 11, .NET SDK 10. Data jsou dočasná a izolovaná; uživatelská data se nečetla.

Rozsah: změna zasáhla Shell (header, domovskou obrazovku, O aplikaci, branding) a zobrazované řetězce všech čtyř modulů
a knihovny Restore. Proto běžely cílené sady RN-01 a brandingu, servisní a UI sada hlavního projektu, testy Kalendáře
a sady, jejichž očekávání se kvůli přejmenování měnila. Ostatní testovací projekty (ImageProcessing, XmlFeeds,
XmlProcessing, Backup, Profiles, ImageDownloading, ImageBatch) změny nezasáhly a nespouštěly se.

| Sada | Výsledek |
| --- | --- |
| `--radimnexus` (nová, 4 servisní + 3 UI) | 7/7 |
| `--branding` (včetně balíčku bez `assets` a nativních ikon EXE) | 6/6 |
| Servisní sada `RadimHub.Tests` (obsahuje 4 servisní testy RN-01) | 66/66 (po úpravě testu ICO, viz níže) |
| `--ui` (obsahuje 2 UI testy RN-01) | 56/57, selhání R2 viz níže |
| `RadimHub.Kalendar.Tests` | 44/44 |
| `RadimHub.Restore.Tests` (změněné hlášení brány obnovy) | 33/33 |
| `--settings-composition` (obnova, hlášení modulů při zmrazení) | 21/21 |
| `--settings-imageconverter` (Prism v centrální správě profilů) | 34/34 |
| `--settings-ui`, `--settings-backup-ui` (názvy komponent v zálohách) | 5/5, 1/1 |
| `--converter-workspace-release` (verze v O aplikaci) | 1/1 |
| `--settings-published` nad `artifacts/current/RadimHub.Shell.exe` (titulky dialogů zotavení a restartu) | 7/7 |

Ikona: `--branding` čte nativní `RT_GROUP_ICON`/`RT_ICON` z EXE (zdroj ikony Průzkumníka) a `WM_GETICON` okna
(hlavní panel a Alt+Tab) a porovnává je s ICO. Metadata EXE (`ProductName`, `FileDescription`) ověřuje `--radimnexus`.

Nové testy `RadimNexusTests` ověřují SHA-256 originálů, že produkční PNG jsou přesným výřezem originálů a světlá
varianta mění jen pixely písma na `#0B1626` se stejným alfa kanálem, bajtovou shodu vložených prostředků, nové názvy
při nezměněných ID, datových cestách, ID záloh a názvu EXE, metadata EXE, katalog placeholderů a jejich nahrazení
registrovaným modulem, logo při 100–200 % bez deformace, variantu loga v headeru obou motivů, neaktivní placeholdery
(klik myší i programový klik nic neotevře ani nespustí, Tab je přeskočí, kontrast textů ≥ 4,5 : 1).

Upravená očekávání existujících testů: nové názvy v textech, `BrandingTests` ověřují nové SHA-256, povrch motivu
za logem v O aplikaci a variantu písma. Kontrola středového pixelu ICO byla nahrazena podílem plně krytých pixelů,
protože symbol RadimNexus má středem diagonální mezeru (při 16 px tam padne antialiasovaný okraj).

Známé nesouvisející selhání: `UI: item card clicks open, buttons copy and show the menu` („Tile: body click must open
once“) selhalo v `--ui` i samostatně. Test pracuje jen s nezměněným `ItemCard` v samostatném okně TopMost a vyžaduje,
aby okno bylo nahoře v daném bodě obrazovky. Diff Pathfinderu mění pouze texty; `ItemCard.cs` ani test změněny nejsou.
Selhání je evidované jako R2 v [kvalifikaci RH-050](RH-050_QUALIFICATION.md).

## Vizuální důkazy

Skutečné snímky otevřené aplikace (PrintWindow), [přehled](evidence/radimnexus/README.md).

![Domů – tmavý motiv](evidence/radimnexus/rn01-home-dark.png)
![Připravované moduly – světlý motiv](evidence/radimnexus/rn01-home-planned-light.png)

## Známá omezení a technický dluh

- Tmavé boční plochy symbolu mají na tmavém hlavním panelu Windows nízký kontrast. Jde o vlastnost dodaného návrhu,
  ikona se neupravovala.
- Záře viditelná v náhledu `2.png` není součástí alfa kanálu originálu; ikona je proto bez záře.
- Ikony již připnutých zástupců mohou do obnovy cache Průzkumníka ukazovat starou ikonu.
- Fyzický přesun mezi monitory s různým DPI a skutečná čtečka obrazovky nebyly ověřeny.
- Dočasné glyfy placeholderů nejsou finálním artworkem; finální motiv vznikne s každým modulem.
- Popisy funkčních modulů na kartách se nezměnily; návrh nových popisů z reference patří do RN-03.

## Stav předání

### Stav k 6. 12. 2026 – RN-01

- **Hotovo:** příprava větve, dokument etapy, roadmapa, podklady, rebranding, ikona, logo, placeholdery, testy, snímky.
- **Rozpracováno:** nic.
- **Zbývá:** převzetí RN-01 uživatelem; RN-02 až RN-04 nejsou schválené k zahájení.
- **Sestavení:** `artifacts/current` obsahuje Release win-x64 (235 souborů, framework-dependent, bez symbolů) z commitu
  RN-01 této větve; seznam souborů je shodný s předchozím sestavením RH-050. Git obsah `artifacts/` nepřenáší; na jiném
  počítači je nutné nové sestavení stejným postupem jako v RH-050:
  `dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path artifacts/rn01/publish-build
  -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o artifacts/current`.
- **Úklid:** pracovní výstupy RN-01 v `artifacts/rn01` (kandidát, oddělený build, data testů) byly po ověření smazány.
  Starší složky jiných etap v `artifacts/` zůstaly beze změny.
- **Doporučený další krok:** ruční kontrola `artifacts/current/RadimHub.Shell.exe` (hlavní panel, Alt+Tab, Průzkumník,
  vyšší DPI), poté schválení RN-02.
