# HV-00H · Migrační plán RH-078

Rozdělení je podklad pro HV-01. Před HV-03/HV-04 vyřešit kontrakty a transport HV-02. Implementační bloky smí mít samostatné technické výsledky, produkční integrace vyžaduje kvalifikaci HV-11 a uživatelské schválení.

Review ukládá do HV-01 rozhodnutí o názvech a hlavním obrázku (HV-R01/R02), EPREL konfliktech (HV-R03), bezpečnosti archivů (HV-R04), souhrnném rozpočtu (HV-R05) a autentizaci (HV-R06). V HV-03/HV-04 přidávat důkaz ke každému portu podle HV-R08. HV-R07 vysvětluje referenční výsledek Samsung SK. HV-R09 je uzavřen ve společné ověřovací vrstvě a používá se při synchronizaci každé nové reference. Podrobné přiřazení etap je v REVIEW_FINDINGS.md.

| Blok | Rozsah a závislosti | Kritérium dokončení a testy parity |
| --- | --- | --- |
| HV-03.1 | Shopify, JSON-LD, WooCommerce, Upgates, Magento, PrestaShop, Shopware, Fancybox a Shoptet. Používají parser HTML/JSON a základní mapování URL z HV-02. | Každá deklarovaná platforma má pozitivní, negativní a duplicitní vzorek. Oddělit prodejní URL od médií, ověřit originál a pořadí. Případy gallery.shopify a gallery.shoptet rozšířit na pokrytí všech variant a aliasů. |
| HV-03.2 | Jednoduché vlastnické HTML galerie, regionální pravidla, pořadí, CDN a normalizace. Zahrnout LG, Teka, iiyama, BREL, Mora, Sony/Philips Scene7 v offline části. | Každý zdroj má alespoň rozpoznání a syntetickou galerii včetně chyby. Pořadí výsledku a odstranění duplicit doložit napříč originály a náhledy. |
| HV-03.3 | Strukturované API a prioritní fallbacky, ASUS a eStore, Gorenje, Hisense, Beko, Samsung, Panasonic, dm, Xiaomi, Versuni, Makro, Mironet, XEVOS a Conrad. | Samostatně zkoušet URL požadavku, modelovou shodu a pořadí, syntetický výpadek API, fallback a částečný přenos. Vypořádat konfliktní očekávání Samsung SK. |
| HV-03.4 | Dynamické nebo blokované zdroje, zejména LAMAX, Delock, Dahua, Sony, Philips, Haier, Remax, bol.com, Lenovo a vybrané storefronty. Závisí na rozhodnutí o browser runtime a relacích. | Syntetické scénáře pro fallback, timeout, nulový výsledek, 403/429 a warning při částečném úspěchu. Datovaný živý ověřovací protokol pro každou přístupnou regionální variantu. |
| HV-04.1 | Přímé HTTP, generické a známé listingy, ImgBB, Nedis a Úložiště návodů. Závisí na síťové politice, řízení velikosti a bezpečných cestách HV-02. | Ověřit přímá a přesměrovaná data, průběh, retry a raw výstupy, oddělené oprávnění interních cílů. |
| HV-04.2 | Veřejné Drive/Dropbox/Nextcloud a Úschovna, SendGB, WeTransfer, TransferNow. | Jeden referenční vzorek souboru, složky/archivu, částečné chyby a selhání nebo expirace podle poskytovatele. Testy limitů archivů a ochrany výstupů, Drive stream a potvrzení velikosti. |
| HV-04.3 | SharePoint, Bynder a EStoreContent, včetně relace, pozvánek, signed URL a browser fallbacku. | Offline změřit s fixtures REST, stav relace, expiraci a fallback. Živé ověření pouze se schváleným testovacím sdílením a datovaným důkazem. Stav úložiště relace, logování a redakce musí projít kvalifikací. |
| Návaznost HV-05 až HV-11 | EPREL samostatně, obraz a názvy, vstup, orchestrace, retry, integrace Shellu, konečná kvalifikace. | Kontrakty OUTPUT_CONTRACT.md a expected/reference.json rozšířit o schválená rozhodnutí. Katalog má doložit port, Python commit, C# commit a důkaz parity každého zdroje i sdílených pravidel. |

## Synchronizace referenčního kódu

1. Před každou vlnou přečíst aktuální referenční větev FileDownloadu. Zaznamenat `git rev-parse`, proti poslednímu zpracovanému commitu projít `git log --oneline OLD..NEW` a `git diff --name-status OLD NEW -- filedownload image_fetcher_xlsx.py tests`.
2. Každou změnu přiřadit ke stabilnímu katalogovému ID nebo pravidlu. Nový zdroj dostane nové ID, přejmenovaný si ponechá ID, vyřazený zůstane evidovaný s důvodem. Zapsat změnu chování, Python commit a dotčené fixture/testy.
3. Přegenerovat návrh katalogu a očekávaných výstupů, projít diff a ručně potvrdit výsledky. Rozdíl od schváleného chování připojit jako nález s rozhodnutím a odkazem na původní pozorování.
4. U každého portu doplnit odpovídající C# commit a důkaz parity, případně datované omezení nebo výjimku. Důkaz z minulého snapshotu se při dotčení zdroje znovu kvalifikuje. Stejně se postupuje u verzovaného defaultního transportu, názvů, obrazu, EPREL, vstupu a retry.
5. Před HV-11 schválit a zdokumentovat konečný Python commit, vyřídit rozdíly a provést regresi a portable kvalifikaci. Podmínky produkčního začlenění určuje § 4.1 roadmapy.
