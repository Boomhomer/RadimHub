# Evidence G6.1

Základ je `8c3d7c9c99c0e82ba072f89814c19c0c11c4daed`. Release pro Windows
x64 je v `artifacts/current/RadimHub.Shell.exe`. Nové assembly jsou součástí
Shellu. Izolovaný XML worker zůstává ve složce `XmlWorker` s vlastním
runtime. [Identifikace sestavení a SHA-256](build.json).

| Změna | Commit |
| --- | --- |
| Síťová infrastruktura | `5382a2bdca74ce2a60b5ad518e37152846097f07` |
| Fronta, pojmenování, validace a publikace | `e3a4e49add3571a9be659c48383aa9872d348cb3` |

## Cílené testy

| Kontrola | Výsledek |
| --- | --- |
| G6.1 | 6 skupin prošlo. Pokrývají originály všech deseti formátů, přerušený HTTP přenos, rozpočty, omezené a nebezpečné SVG, přesměrování, DNS, opakování, pojmenování, duplicity, přepsání, zamčený cíl a bezpečný úklid. Samostatně byl ověřen limit dvou spojení pro stejný host a zrušení uvnitř čtení těla. |
| ImageProcessing B1 | 25 prošlo. Preflight a stávající obrazové varianty, včetně původního odmítnutí animovaného GIFu v konverzním toku. |
| ImageBatch C4 | 18 prošlo včetně no-replace, přepsání, ochrany zdrojů a nejistého výsledku. Tři varianty C4a se zastavily při přípravě fixture, protože místní Windows vrátil `Case flag: 5` při změně case-sensitive režimu. Tyto varianty nedošly k ověření enginu. SMB lab ověřil lokální loopback v izolovaném režimu. |

[Výsledky G6.1](checks.json) · [Regrese B1](image-processing-b1.log) · [Regrese C4](image-batch-c4.log)

Testy používají interní injektovaný HTTP transport a samostatné cílené
ověření produkční funkce kontroly DNS a autorizace socketu. Pokusy o DNS
změnu kontrolovaly, že se nepovolí připojení na nový nepovolený endpoint.
Žádný test nevyžaduje externí server. HEIF fixture o rozměru 32 × 24 je
syntetický jednobarevný snímek vytvořený jednorázově knihovnou
`pillow-heif 1.9.0` a Pillow `13.0.0`. Běžný build ani test nepotřebují
Python. Test odmítl poškozený obrazový extent tohoto snímku.

[Formáty a úrovně validace](formats.json) · [Syntetický manifest](synthetic-manifest.json) · [Adresářová struktura](directory-tree.json)

## Výkon

Jedno lokální měření zpracovalo 1 000 požadavků na různě velké syntetické
PNG, JPEG, BMP a SVG. Dávka obsahovala opakované URL, shodné binární
obsahy, syntetické chyby HTTP 404 a JSON. Čas zahrnuje lokální flush a
publikaci. Modelovaný transport používá latenci 2–11 ms. Kontrola se
sériovým zpracováním porovnala koncový stav, pořadí a název pro všechna ID.
Názvy a pořadí se shodovaly. Jde o výsledky tohoto místního stroje a práce
s kontrolovaným transportem.

| Metrika | Naměřeno |
| --- | ---: |
| Požadavky | 1 000 |
| HTTP přenosy | 115 |
| Publikované soubory | 887 |
| Chybné požadavky | 113 |
| Požadavky se sdílenou URL | 885 |
| Výsledky navázané na shodný dřívější SHA-256 | 883 |
| Přijaté bajty | 80 896 |
| Celková doba | 56,08 s |
| Propustnost | 15,8 výstupu/s |
| Nejvyšší pozorovaná souběžnost celkem / na host | 4 / 1 |
| Pozorovaný nárůst working set | 14 659 584 B |
| Nejvyšší vzorkovaná velikost dočasných souborů | 5 649 B |
| Od zrušení aktivní dávky do koncového reportu | 2,85 ms |

Paměť a dočasné soubory se vzorkovaly po 10 ms. Vrcholy mezi vzorky se
mohou lišit. Samostatná kontrola jednoho hostu dosáhla právě 2 souběžných
přenosů. Po měření se doplnila kontrola HEVC extentů a diagnostika
selhání otevření HTTP těla a úklidu. Měřená trasa tyto větve nepoužila.
[Strojová data měření](measure.json).

## Rozsah a reprodukce

Nově byla ověřena knihovna stahování, pojmenování a sdílený preflight a
publikace, které se změnily. Kompletní regrese RadimHubu, XML akvizice a
indexace, konverzní matice a UI scénáře nebyly součástí této backendové
etapy. Produkční SMB vyžaduje samostatnou kvalifikaci. HEIF validuje
kontejner a rámování, bezpečnost a skutečná úroveň ostatních formátů jsou
v [technické dokumentaci](../../XML_FEED_EXPLORER_PHASE_G6_1.md).

```powershell
dotnet build tests/RadimHub.ImageDownloading.Tests/RadimHub.ImageDownloading.Tests.csproj `
  -c Release --artifacts-path artifacts/g61/build
& artifacts/g61/build/bin/RadimHub.ImageDownloading.Tests/release/RadimHub.ImageDownloading.Tests.exe `
  artifacts/g61/new-run
```

Testovací kořen má být nový. Přepínač `--checks-only` spustí šest skupin
bez měření. Pro sestavení Release v uzamčeném režimu byly využity
kopie verzovaných lock souborů v `artifacts/g61/publish-locks` a lokální
`DirectoryBuildTargetsPath` podle [doloženého postupu G4.1 a G5.1](../xml-feed-explorer-phase-g4-1-g5-1/README.md#reprodukovatelnost-sestavení).
Původní místní změny lock souborů XmlFeeds a XmlFeeds.Tests zůstaly mimo
commity. Produktové verze se pro předání backendu k review nezvyšují.
