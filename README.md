# RadimHub

Osobní pracovní centrum pro Windows 11, C# / .NET 10 / WinForms.
Aktuální verze komponent jsou v [přehledu verzování](docs/MODULE_VERSIONING.md);
zdrojem je vždy `<Version>` v příslušném `.csproj`.

| Komponenta | Verze | Popis |
| --- | --- | --- |
| Shell | 0.4.0 | Domovská obrazovka, navigace, motivy, úlohy a sdílené ovládací prvky |
| Rozcestník | 1.12.1 | Integrovaný Rozcestník (zdroj 1.8.0), schéma 4, původní `links.json` |
| Image Converter | 0.4.0 | Dávkový převod obrázků pro místní testování na Windows x64 |
| XML Feed Explorer | 0.4.0 | Knihovna XML feedů, prohlížeč, mapování, hledání, analytika a export |
| Kalendář | 0.1.0 | Týdenní poznámky s rychlým zápisem, přehledem na 14 dní a hledáním (vývoj na `feature/kalendar`) |

Všechny moduly používají společnou vizuální identitu Hero / Background / Compact
a sdílené ovládací prvky z `src/Shared/Controls`.
Rozcestník po otevření karty používá původní osobní links.json; nejde o import kopie.
Před použitím čtěte docs/ROZCESTNIK_INTEGRATION.md včetně hranic souběhové ochrany.

[Instalace a ovládání Image Converteru](docs/IMAGE_CONVERTER_USER_GUIDE.md)
popisují práci s dávkou, kolizemi a CSV. Výsledky a rozhodnutí o vydání jsou
v [reportu E2](docs/IMAGE_CONVERTER_PHASE_E2.md).

**XML Feed Explorer** spravuje XML feedy, jejich aktualizace a generace,
zobrazuje strom i zdroj, mapuje záznamy na sémantické schéma, indexuje
v SQLite FTS5 a nabízí hledání, analytiku a export. Analýza XML běží
v izolovaném procesu `RadimHub.XmlWorker`. Postup vývoje popisuje
[fázový plán](docs/XML_FEED_EXPLORER_PLAN.md), poslední etapu
[H3](docs/XML_FEED_EXPLORER_PHASE_H3.md). Verze 0.4.0 převádí katalog
na schéma v12, které starší sestavení neotevře. Před prvním spuštěním
nového sestavení zazálohujte `%LOCALAPPDATA%\RadimHub\Modules\XmlFeedExplorer`.

**Kalendář** nahrazuje papírový týdenní kalendář: klik do dne, text, Enter.
Poznámky mají druh (Volno, Home office, Lékař, Jiné), mohou trvat více dní
a ukládají se do jediného souboru `calendar.json`.
[Návod, zadání a stav](docs/KALENDAR.md)

## Spuštění
Vyžaduje Windows a .NET 10 SDK:
```cmd
dotnet build RadimHub.slnx --configuration Release
dotnet run --project src/RadimHub.Shell --configuration Release
```
Pro místní testování se celé sestavení Release pro Windows x64 publikuje do
`artifacts/current/` a spouští se `artifacts/current/RadimHub.Shell.exe`
(viz [AGENTS.md](AGENTS.md)). Adresář `artifacts/` Git nepřenáší, na jiném
počítači je potřeba sestavení publikovat znovu.
Pro přenos na jiný počítač použijte celý výstup včetně podsložky `XmlWorker`,
nikoli pouze EXE.

## Společný obrazový engine — fáze B a C

`src/RadimHub.ImageProcessing` obsahuje samostatnou knihovnu 0.1.0 pro
8bitové JPG/PNG/WebP/AVIF/TIFF/BMP a statický GIF a dávkový engine s bounded frontou. Modul jej eviduje
přes TaskService. Schválená [D1 pracovní plocha](docs/IMAGE_CONVERTER_PHASE_D1.md)
umožňuje přípravu dávky, nastavení, virtuální seznam a náhled.
[D2](docs/IMAGE_CONVERTER_PHASE_D2.md) přidává skutečné spuštění, rušení,
neblokující průběh, výsledky, vybraný retry a bezpečný CSV export.
Knihovna je bez WinForms; native engine vyžaduje Windows x64.
Dávkové file API podporuje místní NTFS. Explicitní overwrite potřebuje
TxF pouze pro nahrazení již existujícího místního cíle. Nové cíle fungují bez
transakce; default nepřepisuje. [C4](docs/IMAGE_ENGINE_PHASE_C4.md) zatím nemá
dokončenou vzdálenou SMB kvalifikaci; produkční remote profil zůstává uzavřený.

```cmd
tests\RadimHub.ImageBatch.Tests\run-phase-c.cmd
```

[API a omezení](src/RadimHub.ImageProcessing/README.md),
[report B](docs/IMAGE_ENGINE_PHASE_B.md),
[report C a bezpečnostní důkazy](docs/IMAGE_ENGINE_PHASE_C.md),
[distribuce a LGPL zdrojový doprovod](docs/IMAGE_PROCESSING_DISTRIBUTION.md).
Před přenosem použít popsaný win-x64 publish se všemi notices a odpovídajícím
zdrojovým doprovodem; nepřenášet pouze EXE nebo libovolný AnyCPU build adresář.

## Testy
Bez externích testovacích balíčků, nenulový návratový kód při selhání:
```cmd
dotnet run --project tests/RadimHub.Tests --configuration Release
dotnet run --project tests/RadimHub.Tests --configuration Release -- --ui
```
Druhý běh vyžaduje interaktivní Windows relaci a krátce otevírá skutečné formuláře.
Každý test má vlastní dočasný kořen dat. Uživatelská data RadimHubu ani Rozcestníku nemění.
Testy zahrnují obě verze modulů, schéma 4 a odmítnutí migrací, izolovaný singleton
ve dvou procesech, původní sidebar a dialog skupin, odkazy, režimy a přepínání modulů.
Systémové tray a hotkey efekty jsou v testovacích instancích vypnuté.
Výjimkou jsou izolované tray regresní scénáře, které krátce zobrazí testovací ikonu.
Převzaté testy a opravy po review popisuje `docs/ROZCESTNIK_REVIEW_TESTS.md`.
Nové komponenty Shellu, responzivní rozložení a skutečné screenshoty obou motivů
popisuje [dokumentace UI](docs/SHELL_UI_UX.md).
Synchronizaci vzhledu Rozcestníku a její ověření popisuje
[sladění modulu se Shellem](docs/ROZCESTNIK_UI_ALIGNMENT.md).
Jednotnou identitu karty a pracovního prostředí upravuje závazný
[designový standard modulů](docs/MODULE_DESIGN_GUIDELINES.md).
Konkrétní implementaci a screenshoty popisuje
[sjednocení identity Rozcestníku](docs/MODULE_VISUAL_IDENTITY.md).

## Ovládání
Aplikace vždy začíná kartami modulů. Kliknutí otevře modul v celé pracovní ploše.
Domů vrací nabídku bez zahození stavu. Hledání a výběr Rozcestníku i připravený
seznam, nastavení, filtr a výběr Image Converteru zůstávají v paměti.
Image Converter přijímá místní soubory a složky také přetažením; inspekce
a náhled jsou evidované skutečné úlohy. Ctrl+A vybere zobrazené obrázky,
Delete odebere výběr ze seznamu, Ctrl+F přejde na hledání. Zdrojové soubory
se při přípravě nemění. Přidat nabízí soubory, složky a volbu podsložek.
Sidebar obsahuje formát, kvalitu a režim rozměrů; další volby otevřete přes
Rozšířená nastavení. Pravý panel zavřete X nebo Escape bez ztráty nastavení.
Výstupní umístění se mění nad seznamem. Použijte Spustit konverzi. Dávka znovu
ověří aktuální soubory, zachová importní kořeny a nebude přidávat nové děti
původních složek. Zrušení čeká na skutečný konec práce. Zavření okna Průběh
jen skryje dialog; hlavní průběh je přímo dole v modulu. Výsledky a úplné chyby
jsou dostupné v seznamu a přes Další → Úplný detail; nabídka Další obsahuje
také retry, CSV, otevření výstupu a odebrání / vymazání seznamu.
Chybné položky lze filtrovat a vybrané opakovat s aktuálním
nastavením. CSV používá UTF-8, středník a pouze nový soubor. Síťová kvalifikace
C4d zůstává otevřená a produkční SMB není povolené. Neurčitá publikace vyžaduje
ruční ověření; UI ji automaticky neopakuje.

[D2d](docs/IMAGE_CONVERTER_PHASE_D2D.md) opravuje stabilitu cílových labelů při
retry stejně pojmenovaných kořenů; zachovává původní mapu a ověřuje identitu.
Výchozí CSV export odmítne celý report při známých rizikových prefixech
včetně skrytých a fullwidth variant; chyba uvede řádek a sloupec. Hodnoty
se nikdy automaticky nemění. Nejde o záruku všech tabulkových aplikací.
Raw režim ani XLSX nejsou dostupné. [Report E1a](docs/IMAGE_CONVERTER_PHASE_E1A.md)
popisuje ochranu a [distribuční rozhodnutí](docs/IMAGE_CONVERTER_NATIVE_DISTRIBUTION_DECISION.md)
otevřené podmínky vydání.
[Report D3 a skutečné snímky](docs/IMAGE_CONVERTER_PHASE_D3.md) dokumentují
redesign při zachování enginu, pravidel souborů a verze 0.1.0.
[Korekce D3b](docs/IMAGE_CONVERTER_PHASE_D3B.md) řeší viditelnost Stavu,
kontrast deaktivovaných popisků a ověření dokončeného screenshotu.
[Integrační ověření E1](docs/IMAGE_CONVERTER_PHASE_E1.md) přebírá hotové regrese,
doplňuje smíšenou zátěž a eviduje otevřená CSV, distribuční a kvalifikační rozhodnutí.
V etapě E1 měl modul verzi 0.1.0.
Nastavení mění motiv; geometrie okna se ukládá při ukončení. O aplikaci ukazuje verze všech komponent.

Struktura: `src/RadimHub.Shell`, `src/RadimHub.Core`, `src/RadimHub.Contracts`,
`src/Shared/{Controls,VisualIdentity}`, `src/Modules/{Rozcestnik,ImageConverter,XmlFeedExplorer,Kalendar}`,
knihovny `src/RadimHub.{ImageProcessing,ImageDownloading,FileNaming,XmlProcessing,XmlFeeds}`,
izolovaný proces `src/RadimHub.XmlWorker`, testy v `tests/`, dále `docs`, `tools` a `assets`.
Viz dokumentace architektury, verzování, úložiště a roadmapy v `docs`.
