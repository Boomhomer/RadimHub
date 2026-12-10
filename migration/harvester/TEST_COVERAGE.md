# HV-00E · Pokrytí a důkazy parity

Původní sada `unittest discover -s tests` má 484 případů a 483 úspěchů podle převzatého výsledku HV-00I. Výchozí odchylku Samsung SK vysvětluje HV-R07. V HV-00J znovu prošlo všech 15 případů `tools/reference.py`. Kód během jednotlivých přenosných případů blokuje a eviduje pokus o Python socketové připojení nebo DNS. Transport je nahrazen lokální odpovědí nebo stubem, lokální cookies jsou vypnuté. Důkaz o živém ověření služby vyžaduje samostatný datovaný provozní test.

Nástrojové testy HV-R09 mají 13 případů. Syntetické Git repozitáře ověřují čistou referenci i commity kitu a testů nad ní, změny pracovního souboru, indexu a HEAD, neočekávané neznámé i ignorované moduly, neplatný kořen, chybějící commit a neshodu metadat. Pokrývají předem načtený modul, zastínění na importní cestě, Python cache a odmítnuté spuštění všech tří CLI před importem a zápisem výsledků.

| Oblast | Stávající regresní skupiny | Přidané referenční případy | Zbývající mezera |
| --- | --- | --- | --- |
| Směrování, region a API | test_handler_parsers*, test_catalogue*, test_november_input, test_december_input, test_samsung_regions, test_needed_domains | routing.regions | Matice pozitivních i negativních vstupů pro každý katalogový profil a prioritu překrývajících se cest. |
| Galerie, pořadí a originály | test_product_gallery_downloads, test_beko, test_hisense_api, test_dahua, test_lg, test_asus_estore, test_liebherr, test_input_retail_sites a značkové sady | gallery.shopify, gallery.shoptet, gallery.partial | Přenosné minimální vzorky pro všechny extraktory, síťové změny webů, závazná alokace jmen při selhání nebo více URL. |
| XLSX, retry a protokoly | test_core_components, test_foundation, test_december_input, test_retry_failed, test_failure_log, test_reports | input.xlsx, input.retry | Cached formulové hodnoty a odlišnost Excel Copy/Paste zůstávají samostatné cíle. Retence, redakce a recovery rozpracované dávky vyžadují nový návrh. |
| Pojmenování, staging a deduplikace | test_foundation, test_product_gallery_downloads, test_google_drive | dedup.key, dedup.batch | Deterministický souběh duplikovaných ID a kolizí mezi galerií a další URL, případ chybějícího hlavního snímku při fan-out. |
| HTTP a limity | test_imgbb_resilience, test_large_file_conversion, test_download_prompts | http.retry, http.limit | Celkový paměťový rozpočet, neúplná odpověď, rušení, browser timeout a ovládání velikosti napříč službami. |
| EPREL | test_eprel, test_energy_label_pdfs | eprel.independent | Přenosné očekávání úspěšného štítku, duplicitní SORT_KOD s různými EPREL ID, síťový provoz. |
| Obrazové operace | test_core_components, test_foundation, test_large_file_conversion | image.rgba | Referenční korpus EXIF, CMYK, ICC, více snímků, poškozených médií a prahových okrajů. Pixelová tolerance mezi kodeky k ověření. |
| Cloud, archivy a cesty | test_services, test_google_drive, test_sharepoint_urls, test_wetransfer, test_handler_parsers_second_wave | archive.zip, archive.parent_component, path.names | Kompletní matice bezpečnosti archivů pro každou službu, Windows zvláštnosti, ochrana před kompresními bombami, autentizace a interaktivní fallback. |

Původních pět souborů z tests/fixtures zůstává u Python sady. Katalogové odkazy začínající `tests/` označují dohledatelné zdrojové testy nebo fixtures, které se neexportují. Samostatná sada má šest syntetických souborů včetně XLSX, které lze znovu vytvořit z JSON. PNG a malé ZIP vznikají z deklarativního vstupu při testu. Výpis `tests` v katalogu odkazuje na soubory s odpovídajícím hostitelem. Přesná portable evidence je v expected/reference.json.

Zaznamenané rozpory se v duchu parity kontrolují jako pozorované chování. Nezavazují C# k reprodukci sporných výstupů, dokud není rozhodnuto o kompatibilitě.
