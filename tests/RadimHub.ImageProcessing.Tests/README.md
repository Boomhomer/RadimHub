# Funkční kontroly společné knihovny — fáze B

Windows x64, .NET 10 SDK. Samostatný net10.0 konzolový runner bez WinForms
a bez test framework NuGet balíčků, součást RadimHub.slnx. Fixtures jsou pouze
syntetické a vznikají v novém privátním TEMP adresáři. Žádná uživatelská data.

```cmd
tests\RadimHub.ImageProcessing.Tests\run-phase-b.cmd
```

Skript provede locked restore, Release build, 119 scénářů knihovny a 61
základních regresí. Publikuje self-contained win-x64 testy a spustí je s
PATH omezeným na systém Windows. Další běh v nové privátní kopii publish
ověří změněný hash nativní DLL. Každý z těchto běhů provede všech 119 scénářů.
Nenahrazuje tím native rebuild. Nové publish/replacement adresáře a JSONy
mají unikátní názvy v TestResults/image-processing, existující důkazy nemaže.

Samostatné podfáze / UI regrese:

```cmd
dotnet run --project tests/RadimHub.ImageProcessing.Tests --configuration Release -- --b1
dotnet run --project tests/RadimHub.ImageProcessing.Tests --configuration Release
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --ui
dotnet list src/RadimHub.ImageProcessing package --vulnerable --include-transitive
```

B1 má 14 scénářů, plná B má 119. Header mutační/trunkační scénář navíc
prochází 1024 deterministických variant (samostatně bez native decode).
Plná sada ověřuje skutečné formáty/pixely, orientaci, ICC/CMYK, alfu, všech sedm
režimů, kvalitu/kompresi, bílý ořez, metadata/GPS, presety, stream lifetime,
file bezpečnost, hardlink, souběžnou kolizi, limity a kooperativní cancel.
24MP případ je skutečná produkční konverze komprimované syntetické fixture,
nikoli benchmark obecné fotografické kolekce nebo tvrdého procesového RAM limitu.

Runner vrací exit 1 při kterékoli chybě, 0 při úspěchu. Každý JSON obsahuje
skutečné trvání, error a runtime/PATH kontext. Replacement helper kopíruje jen
do nového adresáře, nespouští Shell ani uživatelské programy. Native test
callback synchronizuje cancel a musí skutečně vrátit před uvolněním prostředků.

User streamy testů jsou vlastněny runnerem; kontroluje se, že je knihovna
neuzavírá. Souborové fixtures/temp spools se po dokončení uklízejí. Process-wide
config/cache knihovny se uklidí při ukončení testovacího procesu.

[Technický report](../../docs/IMAGE_ENGINE_PHASE_B.md),
[API](../../src/RadimHub.ImageProcessing/README.md),
[LGPL / zdrojový doprovod](../../docs/IMAGE_PROCESSING_DISTRIBUTION.md).
