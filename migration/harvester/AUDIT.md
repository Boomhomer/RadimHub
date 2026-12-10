# HV-00A · Technický audit FileDownloadu

Referenční produkční commit `f23e2f1e6ee7dd28963e20384fda2a238d32b7ce`, Boomhomer/FileDownload. Lokální `main` odpovídal vzdálenému `main` a Git nehlásil pracovní změny. Roadmapa RH-078 uvádí dřívější snapshot `b1a42e611b8836b891950b9bf3695cc764b9ef78`. Rozdíl tvoří jeden commit, který přidal zdroje, upravil směrování galerií, čtení slepených hyperlinků a přidal regresní testy. Audit vychází z novějšího skutečného výchozího stavu. Roadmapa včetně § 4.1 byla přečtena z [HARVESTER_ROADMAP.md](https://github.com/Boomhomer/RadimHub/blob/main/docs/HARVESTER_ROADMAP.md).

## Průchod dávky

| Oblast | Implementace a hranice |
| --- | --- |
| Spuštění | `run_fetcher.bat`, `retry_failed.bat` a `image_fetcher_xlsx.main`. CLI zpracuje XLSX nebo fail-logy. `DownloadManager.run` zakládá výstup a protokoly, nejprve zpracuje EPREL a pak URL. |
| Modely | Vstupní trojice ID, EPREL, seznam URL. `DownloadResult` reprezentuje soubor nebo celou skupinu a může současně obsahovat úspěch a chybu. `EPRELDownloadResult` sleduje typ dokumentu a přeskočení existujícího cíle. `GoogleDriveEntry` nese ID, jméno, MIME, URL a příznak složky. |
| Směrování | `FileDownloader.download_with_retry` zkouší specializované predikáty v pevném pořadí. `ProductGalleriesService` odděluje získání stránky/API a sekvenční stažení obrázků. `catalogue.PROFILES` spojuje hostitele, regulární výraz a extraktor. `input_galleries`, `retail_galleries`, `additional_galleries`, `gallery_data` sdílejí parsery a pomocná pravidla. |
| Služby | Drive, SharePoint, Nextcloud, Dropbox, Bynder, Úschovna, SendGB, TransferNow, WeTransfer, Úložiště návodů, directory listing, EStoreContent, specializovaní image hosts a produktové galerie. `DownloadServiceHost` je interní protokol pro transport, cesty a ukládání. EPREL má vlastní službu mimo tento adresář. |
| Souběh a deduplikace | Jeden sdílený downloader/session pro fond URL, výchozích pět vláken. URL se před odesláním seskupí. Sdílený výsledek vzniká ve stagingu a promítá se do všech položek hardlinkem nebo kopií. Galerie běží uvnitř jedné úlohy a jednotlivé snímky zpracuje sekvenčně. Drive a EPREL mají další vlastní souběh. |
| Transport | Requests, běžný timeout 30 s. Přímý downloader obvykle provede nejvýše tři pokusy, prodleva je lineární 1,2 s krát číslo pokusu. 403 mění hlavičky, Chrome klient, systémové curl a Playwright mají samostatné cesty. Služby mají vlastní retry, vypršení relací a limity. |
| Velké soubory | Přímý HTTP buffer omezen na 100 MiB. Některé služby stahují na disk, Drive může žádat potvrzení obrázku nad 50 MiB, ImgBB má vlastní read timeout a dva současné přenosy. Diskový vstup i tak dekóduje pixely do paměti. |
| Výstup | `ImageProcessor` používá Pillow, průhlednost na bílé, ořez a Lanczos. EPREL má vlastní validaci a kódování. Přesná pravidla a kolize jsou v OUTPUT_CONTRACT.md. |
| Protokoly a UI | `DownloadProgressReporter` slučuje průběh přenosu, manažer počítá počty a ETA, `RunReport` sestavuje souhrn a fail-log. Tk dialog nebo konzole pro velké soubory, interaktivní ověření SharePoint v okně prohlížeče, operační systém otevírá cíle po běhu. |
| Závislosti | Requests, openpyxl, Pillow. Podle adaptéru gdown, curl_cffi, Playwright a Chromium, systémové curl nebo Tk. Batch skripty a otevírání složek mají vazbu na Windows. |

## Ochrany a rozhodnutí k migraci

- Názvy ID procházejí `slugify`, Drive používá zvláštní normalizaci, omezení délky a deduplikaci. Archivní větve mají různé kontroly. Společný rozbalovač filtruje některé segmenty a načítá člena ZIP celý do paměti. Je třeba sjednotit ověřování hranic cesty včetně Windows syntaxe, kolizí a rozpočtu rozbalení.
- URL a přesměrování u obecného HTTP nemají jednotnou síťovou politiku. Navrhnout pravidla pro interní cíle, přesměrování a izolaci autentizovaných relací, včetně explicitního zachování schválených interních zdrojů.
- Cookies se načítají z lokálních Netscape souborů, SharePoint může ukládat stav prohlížeče na disk. Běžné logy a fail-logy pracují s původními URL a chybami. Návrh pro HV-01 má pokrýt úložiště relací, redakci, retenci a bezpečný retry odkaz mimo veřejnou diagnostiku.
- Referenční konfigurace obsahuje vložené hodnoty pro SharePoint pozvánky a přístup ke sdílení. Před portem prověřit jejich platnost a vyjmout provozní mapování z kódu ve schválené samostatné změně.
- Limity přímého bufferu, Pillow a některých specializovaných přenosů nepokrývají souhrnnou paměť ani všechny služby. EPREL používá `.part` a atomické nahrazení, u ostatních výstupů se postup liší.
- Kolize mezi různými URL stejné položky a názvy snímků v galerii mohou záviset na dokončení. Výběr hlavního snímku, mezery po chybách a pravidla opakování vyžadují rozhodnutí. Drive, SharePoint, Bynder, dynamické galerie a přesné obrazové chování mají nejvyšší migrační riziko.

## Stav důkazů

Implementace je doložena uvedeným commitem. Výsledek původní sady 483/484 se přebírá z ověření před HV-00J. Její jediný neúspěch vysvětluje HV-R07 v REVIEW_FINDINGS.md. Starší test Samsung SK zachycuje dřívější rozsah pouze pro CZ a předchází záměrnému rozšíření na AT/SK. Původní test i směrování jsou zachovány. Živá dostupnost webů, interaktivní autentizace a chování reálných prohlížečů nebyly v HV-00 ověřeny.

Při kvalifikaci HV-00I offline běh původní sady v dočasném adresáři zaznamenal 483/484 a žádný pokus o Python socketové spojení ani DNS. HV-00J ověřil shodu produkčních souborů a původních testů s referencí a obnovil běh 15 přenosných případů. Nová vrstva HV-R09 ověřuje původ importů a dovoluje opakovat funkční důkazy proti známému kódu. Otevřená bezpečnostní a provozní rizika HV-R01 až HV-R06 a mezery pokrytí HV-R08 jsou v REVIEW_FINDINGS.md.
