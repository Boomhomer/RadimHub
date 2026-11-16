# RadimHub 0.1.0

Osobní pracovní centrum pro Windows 11, C# / .NET 10 / WinForms.
Etapa 0 obsahuje funkční Shell a dva samostatné placeholder moduly.
Původní Rozcestník 1.8.0 není integrován a jeho soubory ani data se nepoužívají.

## Spuštění
Vyžaduje Windows a .NET 10 SDK:
```cmd
dotnet build RadimHub.slnx --configuration Release
dotnet run --project src/RadimHub.Shell --configuration Release
```
Spustit lze také `src/RadimHub.Shell/bin/Release/net10.0-windows/RadimHub.Shell.exe`.
Pro přenos na jiný počítač použijte celý výstup, nikoli pouze EXE.

## Testy
Bez externích testovacích balíčků, nenulový návratový kód při selhání:
```cmd
dotnet run --project tests/RadimHub.Tests --configuration Release
dotnet run --project tests/RadimHub.Tests --configuration Release -- --ui
```
Druhý běh vyžaduje interaktivní Windows relaci a krátce otevírá skutečné formuláře.
Každý test má vlastní dočasný kořen dat. Uživatelská data RadimHubu ani Rozcestníku nemění.
Moduly mají vlastní pojmenované testy v testovacím projektu: placeholder verze,
poznámka, vnitřní navigace a demonstrační úloha. Testy cache a skutečné funkčnosti
původního Rozcestníku sem nepatří.

## Ovládání
Aplikace vždy začíná kartami modulů. Kliknutí otevře modul v celé pracovní ploše.
RH / Domů vrací nabídku bez zahození stavu. Poznámka v modulu trvá do ukončení aplikace.
Ukázková úloha trvá osm sekund a pokračuje při přepnutí. Neprovádí konverze ani práci s odkazy.
Nastavení mění motiv; geometrie okna se ukládá při ukončení. O aplikaci ukazuje verze všech komponent.

Struktura: `src/RadimHub.Shell`, `src/RadimHub.Core`, `src/RadimHub.Contracts`,
`src/Modules/{Rozcestnik,ImageConverter}`, `tests/RadimHub.Tests`, `docs`, `assets`.
Viz dokumentace architektury, verzování, úložiště a roadmapy v `docs`.
