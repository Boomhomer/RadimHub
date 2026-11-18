# E2 – lokální kandidát Image Converteru pro 0.2.0

**NO-GO pro veřejné vydání.** Publikovaný Windows x64 kandidát funguje s původní vendor DLL. Otevřené jsou podmínky předání odpovídajícího kitu příjemcům a potvrzení práv ke konkrétní kombinaci komponent a nástrojů. Vlastník distribuce musí tyto položky uzavřít a rozhodnutí zaznamenat. Produktová verze Image Converteru proto zůstává **0.1.0**. [Distribuční checklist a odpovědnosti](IMAGE_CONVERTER_RC_DISTRIBUTION.md)

## Výchozí stav a konkrétní balík

Před změnami: čistý strom, aktivní `feature/image-converter-0.2.0`, lokální HEAD i vzdálená větev na `108990c306fd54fd040a43a59a450bb8456552e3`. Práce proběhla ve stávajícím repozitáři. Kandidát je v `artifacts\release-candidate\app`. Obsahuje návod NAVOD.md a distribuční informace v ThirdPartyNotices. Každý skutečně dodaný soubor, jeho délka a SHA-256 jsou v [manifestu](evidence/image-converter-e2/manifest.json).

| Součást | Verze |
| --- | --- |
| Shell | 0.2.0 |
| Rozcestník / jeho datové schéma | 1.11.0 / 4 |
| Image Converter / ImageProcessing | 0.1.0 / 0.1.0 |
| Core / Contracts / modulové API | 0.1.0 / 0.1.0 / 1 |
| Magick.NET-Q8-x64 / Magick.NET.Core | 15.1.0 / 15.1.0 |
| Magick.Native release / ImageMagick | 2026.1101.825 / 7.1.2-35 Q8 x64 |
| Runtime | framework-dependent, .NET 10 Windows Desktop x64; na zkušebním hostu 10.0.11 |

Závěrečná kontrola ověřila všech 167 souborů na disku. SHA-256 manifestu je `43C7F1E480E69C970D2BD8B4268D8ED87F9DE5F1EDD236F4F16C5E8BADC9C9DF`. Nativní DLL a obě spravované sestavy Magick.NET byly porovnány přímo s položkami originálních NuGet balíčků. [Výsledek kontroly včetně verzí runtime a hashů](evidence/image-converter-e2/verification.json)

Volba framework-dependent drží nativní a spravované závislosti aplikace v jedné složce; sdílené runtime se obsluhuje samostatně. Distribuuje se celý adresář včetně notices. Publish filtr kontroluje přesný seznam EXE/DLL vůči souboru deps.json a odmítá PDB a testovací artefakty.

## Nová měření E2

- Spuštění stejného publikovaného EXE ve dvou různých procesech. V obou se objevilo okno RadimHub. Záznam Process.Modules potvrzuje přímo v obou procesech očekávanou cestu a SHA-256 `D0A95D90AED4B7A0012C15363012639DB7F5F3099412027890E2C4305FAF63AA`. Experimentální DLL E1b má jiný hash. [První běh](evidence/image-converter-e2/integration.json) · [Opakované spuštění](evidence/image-converter-e2/restart.json)
- Přes veřejný ImageProcessor se v každém běhu skutečně zakódovaly JPG, PNG, WebP i AVIF a výsledek se znovu dekódoval se správným formátem a rozměry. Jde o čtyři výstupní cesty z PNG; všech 16 kombinací vstup/výstup již ověřila fáze B.
- V prvním procesu externí testovací hook zavolal devět vybraných původních kontrol nad **assemblies z kandidáta**. Skutečné formuláře s vlastními testovacími daty otevřely oba moduly, přepnuly oba motivy, provedly dávku, kontrolovaly existující cíle a zdrojové soubory, cancel, dokončení sledované práce, výsledky, vybraný retry, vytvoření CSV i bezpečnostní odmítnutí a zavření během práce. Záznam obsahuje jména původních kontrol a cesty sestav. Harness a testovací DLL zůstaly mimo publish. Zkoušku řízeného zavření provedl původní scénář Close ve vlastní instanci formuláře. Vnější instrumentovaný proces se ukončil po odebrání důkazů.
- Čistá instalace Windows: **neověřeno**. Na tomto vývojovém hostu nejsou v PATH Windows Sandbox, VBoxManage ani vmrun; služba Hyper-V VMMS není nainstalovaná. Samostatný čistý Windows host nebyl poskytnut. Smoke zde neprokazuje instalaci runtime na novém systému.

## Historická evidence a rozsah produktu

D3b zaznamenala **381 úspěchů z 383 provedení**; dvě chyby 1314 nastaly při přípravě symlink fixture. E1 tyto výsledky převzala, nově spustila jeden soak a jeden scénář se snímky. E1a spustila 53 kontrol včetně Excelu. E1b provedla **238/238** na upravené DLL. Ze sady 383 v E1b nebyly opakovány Services (61), Shell/Rozcestník UI (47), C4 (21), D1 (29) ani dodatečná D3 screenshotová kontrola (1). E1b navíc spustila CSV (12) a znovu samostatně oba symlink scénáře (2), obsažené také v C37. Počty jsou počty provedení s překryvem. E2 tyto počty nevykazuje jako nové testy. [D3b](evidence/image-converter-d3b/regression-results.json) · [E1](evidence/image-converter-e1/coverage.json) · [E1a](evidence/image-converter-e1a/regression-results.json) · [E1b](evidence/image-converter-e1b/suites.json)

| Přezkoumaná oblast | Implementace a důkaz |
| --- | --- |
| Formáty, sedm režimů rozměrů, kvalita, komprese, trim, metadata, ICC a GPS | Models, ImageProcessor, ConverterSettingsPanel; původní B119 pokrývá pixely, geometrii, průhlednost, orientaci a limity. E2 ověřila čtyři formáty. |
| Dávky, ochrana a cancel | ImageBatchEngine, BatchPlan, DirectoryPins, BatchPublication, PublicationTransaction. Produkční cesta nemá RemoteLabScope. Existující místní NTFS cíl vyžaduje TxF; neúspěch transakce vede k odmítnutí. Scénáře Collisions, SourceConflict, Cancel a Close byly spuštěny znovu. |
| D3b seznam a náhledy, progress, výsledky, retry, CSV, Dark/Light | ConverterWorkspace, ImageBatchTaskService a ImageBatchCsvExporter. Původní evidence D1–D3b; v E2 cíleně znovu otevřeny moduly a ověřeny navigace, výsledky, retry a CSV nad balíkem. [Uživatelský postup a omezení](IMAGE_CONVERTER_USER_GUIDE.md) |

## Release checklist a code review

- [x] Kontrola proti E1b: žádná změna produkčního C#, balíčků, schématu, projektu enginu ani existujících testovacích assertions. Přibyly pouze podklady kandidáta, dokumentace a externí kvalifikace. Žádný nový formát, fallback, backend ani změna UI.
- [x] Windows x64 Release. Obě spuštění skutečně načetla vendor DLL; modulové assemblies pocházejí z kontrolované složky. Uživatel nepotřebuje SDK pro běžné spuštění. Při lokální náhradě vypne aplikaci a může se vrátit k původní kopii.
- [x] Nově zkontrolován SHA-256 celého [kitu a jeho položek](evidence/image-converter-e2/kit.json), všech 34 979 vnitřních hashů, 42 archivů proti manifestu B, 43 samostatných statických knihoven proti E1b a pokrytí všech 41 projektů z mapy. Oba další JPEG projekty mají konfiguraci v kitu. Mapa pochází z odpovídajícího sestavení, ne přímo od vendora.
- [x] Z kitu byly samostatně přečteny archivní členy 11 LGPL / duálně licencovaných knihoven a jejich názvy byly porovnány s vygenerovanými projekty včetně explicitních jmen objektů. [Soupis členů](evidence/image-converter-e2/lgpl-libraries.json). Skutečnou funkční náhradu prokázala E1b pouze pro libheif.
- [ ] Uzavřít volby a podmínky konkrétní distribuce, ověřit dostupnost kitu pro skutečné příjemce a získat rozhodnutí vlastníka podle distribučního checklistu. Do té doby zůstává NO-GO.
- [ ] Po schválení změnit jedinou produktovou hodnotu Version v `src/Modules/ImageConverter/ImageConverter.Module/ImageConverter.Module.csproj` na 0.2.0. Karta a O aplikaci čtou metadata přes ComponentVersion.Of. Aktualizovat pouze očekávání verze Image Converteru v `tests/RadimHub.Tests/Program.cs`, `BrandingTests.cs` a `ImageWorkspaceTests.cs`, changelog a stavové dokumenty. Pro takto změněný build vytvořit nový manifest a zopakovat smoke. Jiné verze ani schéma nezvyšovat.

Vzdálená kvalifikace SMB C4d, fyzické přepínání DPI a vícemonitorová zkouška, ruční picker/Explorer a několikahodinová endurance zůstávají původními omezeními. Produkční SMB profil je vypnutý.

## Opakování v CMD

Použít čistý cílový adresář, Windows x64 s .NET 10 SDK/Desktop Runtime, Python 3.11+ a pro inventuru COFF knihoven nainstalované MSVC. Z kořene repozitáře:

~~~cmd
chcp 65001
set "RC=%CD%\artifacts\e2-run"
set "KIT=%CD%\artifacts\native-kit\source-relink.zip"
set "NUGET_PACKAGES=%CD%\artifacts\nuget"
dotnet restore src\RadimHub.Shell --artifacts-path "%CD%\artifacts\runtime-restore" -r win-x64 -p:SelfContained=true -p:RuntimeFrameworkVersion=10.0.11
tests\e2\publish.cmd "%RC%"
python -X utf8 tests\e2\package.py "%RC%" "%KIT%" "%NUGET_PACKAGES%\microsoft.netcore.app.runtime.win-x64\10.0.11"
tests\e2\libraries.cmd "%KIT%" "%RC%"
python -X utf8 tests\e2\smoke.py "%RC%"
python -X utf8 tests\e2\verify.py "%RC%" "%NUGET_PACKAGES%"
~~~

Každý krok musí uspět. E2 používá licence balíku .NET 10.0.11 odpovídajícího lokálnímu apphostu; při jiné verzi SDK ověřit znovu původ apphostu a jeho notices. Manifest a JSON evidence se při opakování zapíší do podsložky evidence v novém adresáři %RC%. Zdrojový kit i adresář aplikace zůstávají mimo Git.
