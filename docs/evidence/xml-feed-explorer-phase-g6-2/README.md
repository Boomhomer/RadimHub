# Evidence G6.1 Hardening a G6.2

Výchozí commit je `82b0f0395b1c1a1b6d05c398a55c8347d3b1fb8b`. Release
pro místní ověření je v `artifacts/current/RadimHub.Shell.exe`. Obsahuje
izolovaný worker `XmlWorker` s vlastním runtime. Snímky vznikly z téhož
sestavení ve stagingu, zatímco běžící Shell držel `artifacts/current`.
Po uvolnění zámku byla ověřena bajtová shoda publikovaných souborů.
[Sestavení a kontrolní součty](build.json).

| Změna | Commit |
| --- | --- |
| G6.1 Hardening | `50d19020ef5a4ceed8c48151e88b775e6b5296a7` |
| Společná konverze a SVG | `f4acaf902ec321a22e6809961868e0193b7e7939` |
| Správce, integrace a doladění rasterizace | `9356b053e3e9f205624a6cf06289a7f0706defe8` |

## Nově ověřeno

- Cílené testy G6.1 ověřují rezervovanou existující cestu i s rozdílem
  velikosti písmen. Dále testují preferovaný hlavní obrázek, selhání jeho
  publikace, volbu dalšího obrázku, síťové sdílení mezi položkami i produkty,
  shodu sériového a paralelního běhu a vyčerpání sníženého rozpočtu stagingu.
- Testy G6.2 používají fyzické soubory. JPEG, WebP a AVIF při kvalitě 20 a 90
  porovnávají i RMS chybu dekódovaných pixelů. Testují shodné pixely obou
  PNG kompresí a bezztrátového WebP, tři TIFF komprese, vícestránkový TIFF,
  rozdělení vícestránkového TIFF s názvy a hashy, ICO, průhledný SVG PNG,
  SVG JPEG s pozadím, skutečné barvy geometrie,
  nezvětšování ve Fit, ořez před změnou rozměrů a výstupní SHA-256.
  Selhání HEIF konverze zachovává informaci o originálu a nevytvoří výstup.
- Cílený kontrolní běh originálů zahrnuje všech deset formátů. Samostatně
  ověřuje blokování nebezpečného SVG, síťové hranice, kolize a práce s dočasnými
  soubory. [Strojové výsledky backendu](backend-checks.json) · [Ověření kodeků](processing.json).
- Průchod v publikovaném Windows Shellu používá skutečný XML worker,
  syntetické feedy a interní kontrolovaný HTTP transport. Ověřuje G4
  `ManualOnly`, individuální výběr, vlastní ruční výsledek G4,
  `SelectedSource`, dvě různé interní hodnoty se stejným EAN, snapshot přes
  změnu indexové generace, vyžádaný náhled, změnu role a pořadí, předvolbu,
  skutečný vektorový originál a rasterizovaný JPEG, opakování vybrané chyby,
  CSV a XLSX manifest a skutečné ukončení pracovníků se stavem zrušeno
  v `TaskService`. [Výstup uživatelského průchodu](ui-result.json).

Společná změna barevného režimu byla ověřena cílenou existující regresí
ImageProcessing B1. [Výsledek B1](image-processing-b1.log).

## Reprezentativní lokální měření

144 požadavků, dvacet různých rozměrů rastrových fixture, JPEG, PNG,
WebP a bezpečné SVG, opakované URL a část neplatných výsledků HTTP a
JSON. Konfigurace používá JPEG 90 a limit nejdelší strany 1200 px.
Zdrojové rastrové obrázky mají šířku 1100–2373 px. Souběžné fáze se měří
součtem jejich dob, celková doba měří nástěnný čas dávky. Jde o kontrolovaný
transport s modelovanou latencí a skutečný lokální zápis.

| Metrika | Hodnota |
| --- | ---: |
| Požadavky / HTTP / výstupy / chyby | 144 / 36 / 136 / 8 |
| Přijaté / výsledné bajty | 1 598 201 / 10 360 716 |
| Nástěnný čas | 11,11 s |
| Součet doby přenosů | 1,21 s |
| Součet doby validace | 1,82 s |
| Součet doby konverze a ověření výstupu | 17,66 s |
| Součet doby publikace | 5,13 s |
| Špička souběžných HTTP přenosů | 2 |
| Pozorovaný nárůst working set | 59 166 720 B |
| Vzorkované maximum dočasných souborů v dávkovém výstupu | 710 806 B |
| Doba zrušení od aktivního přenosu do reportu | 3,35 ms |

Vzorkování paměti a dočasných souborů probíhá po 15 ms. Dočasná metrika
měří dávkový staging ve výstupní složce. Nativní cache a vnitřní streamy
ImageProcessing mají vlastní limity. Toto měření nepoužívá rozdělení TIFF.
[Měření v JSON](measurement.json).

## Snímky z publikovaného Shellu, DPI 96

1. [Správce po převzetí pracovního snapshotu](screenshots/01-pracovni-snapshot.png)
2. [Vyžádaný náhled z ověřeného obsahu](screenshots/02-bezpecny-nahled.png)
3. [Vybrané položky, změna role a pořadí](screenshots/03-role-a-poradi.png)
4. [Náhled názvů podle interního kódu](screenshots/04-navrh-nazvu.png)
5. [JPEG a skutečná hodnota kvality](screenshots/05-format-a-kvalita.png)
6. [Rozměry výstupu a rasterizace SVG](screenshots/06-svg-a-rozmery.png)
7. [Výsledek konverze a chyba ke zvolenému opakování](screenshots/07-manifest-vysledku.png)
8. [Správce a náhled v tmavém motivu](screenshots/08-spravce-tmavy.png)

## Převzatá evidence a hranice

Předchozí evidence akvizice, indexace, analytických etap a exportního
enginu platí pro dříve kvalifikovaný rozsah. G6.2 ověřuje nový adaptér
exportu a konkrétní průchod G4. Kompletní regrese, Excel a plošná nová
kvalifikace UX a kodeků nebyly v rozsahu. Tři case-sensitive scénáře C4a,
produkční SMB a vyšší nativní DPI zůstávají pro H. [Evidence G6.1](../xml-feed-explorer-phase-g6-1/README.md).

HEIF zůstává na validaci kontejneru. SVG se drží omezené statické
podmnožiny. Konverze animovaného GIFu je omezená na statický vstup.
Podpora a zbývající hranice jsou v technické dokumentaci.
[G6.1 Hardening](../../XML_FEED_EXPLORER_PHASE_G6_1_HARDENING.md) · [Architektura a matice G6.2](../../XML_FEED_EXPLORER_PHASE_G6_2.md).

V uzamčeném Windows x64 sestavení se použily kopie verzovaných lock
souborů v ignorovaných `artifacts/g62/publish-locks`. Dvě původní místní
úpravy `packages.lock.json` zůstaly mimo commity. Tato etapa by u vydané
komponenty XML Feed Explorer představovala rozšíření funkčnosti.
Produktové verze se při předání k review nezvyšují.

```powershell
dotnet build tests/RadimHub.ImageDownloading.Tests/RadimHub.ImageDownloading.Tests.csproj `
  -c Release --artifacts-path artifacts/g62/backend
& artifacts/g62/backend/bin/RadimHub.ImageDownloading.Tests/release/RadimHub.ImageDownloading.Tests.exe `
  artifacts/g62/review-checks --checks-only
```

Pro místní měření použijte `--measure-g62` a nový výstupní adresář.
