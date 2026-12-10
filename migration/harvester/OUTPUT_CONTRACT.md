# HV-00C · Vstupní a výstupní kontrakt

Referenční chování na commitu uvedeném v AUDIT.md. Rozhraní odvozena z XLSXReader, FailureLogReader, DownloadManager, FileDownloader, ProductGalleriesService, EPRELDownloader a RunReport.

## Vstup

| Vstup | Chování |
| --- | --- |
| Excel | Aktivní list, `data_only=True`, první řádek přeskočen bez kontroly hlavičky. Sloupce A SORT_KOD, B EPREL, C až poslední URL. Prázdné ID přeskočí řádek. ID je `str(value).strip()`. Textové nuly se zachovají, číselný formát přidané nuly nedodá. Duplicitní ID zůstávají samostatné řádky. |
| EPREL | Prázdná buňka je povolená. Kladné celé číslo včetně celočíselného float nebo textu číslic s případným `.0…`. Odstraní úvodní nuly. Boolean, nekladné a ostatní hodnoty vyvolají upozornění a EPREL je prázdné, URL pokračují. Samostatné platné EPREL vytvoří práci. |
| URL | Přednost má externí `hyperlink.target`, jinak hodnota buňky. Formulový HYPERLINK se nevyhodnocuje. Rozdělení středníkem a dále whitespace nebo `%20` před `http(s):/`. Opraví jednotlivé lomítko za schématem. Identické řetězce na řádku odstraní ve vstupním pořadí. Prázdné buňky se ignorují. |
| Neplatná URL | Čtečka předá neprázdné řetězce, manažer před číslováním ověří schéma HTTP(S) a neprázdné netloc. Přeskočení se zapíše do průběhu, neprodukuje retry položku. Řádek bez EPREL i bez kandidátů se vyřadí. |
| Fail-log | UTF-8 s volitelným BOM, požaduje titul `IMAGE FETCHER – CHYBY STAHOVÁNÍ`. Čte FAIL, ČÁSTEČNĚ / S CHYBOU, EPREL FAIL. Obyčejné URL deduplikuje podle (ID, URL), EPREL podle (ID, EPREL) s množinou typů. Vyžaduje klíčová pole a validní HTTP(S) URL. Autoritativní jsou ID, URL a u EPREL ID/typ. Původní FILE, pokusy a chybový text se nepoužijí k provedení práce. Neplatný relevantní záznam nebo prázdná dávka vyvolá ValueError. |

## Cesty, pořadí a retry

- Výchozí `downloaded/YYYY_MM/YYYY_MM_DD/HH-MM-SS/`, při kolizi adresáře `_1`, `_2` atd. Výchozí protokoly pod `logs/YYYY_MM/YYYY_MM_DD/`, souhrn `download_log_HH-MM-SS.txt`, průběh `run_HH-MM-SS.log.txt`, chybový `fail_log_HH-MM-SS.txt` jen při problému. Historická data se běžně zapisují do nového běhu.
- První validní URL na řádku používá kořen `ID`, další `ID_1`, `ID_2`. `slugify` nahradí mezery a znaky zakázané v běžném názvu Windows podtržítkem. Čítač začíná znovu u každého řádku. Galerie připojí k základu další index `_1`, `_2` podle pozice assetu v extraktoru. První asset dostane základ bez přípony indexu.
- Přímý obraz má `.jpg`. Ostatní data se uloží s příponou URL, jinak z hlaviček, jinak bez přípony. Již existující základní JPG může přímá větev vyhodnotit jako úspěch bez požadavku. Při obsazeném cíli používá zapisovací helper další volný `_N`, se zkrácením příliš dlouhé cesty. Složkové adaptéry používají výstup pod vlastním kořenem položky, zachovávají strukturu a jména poskytovatele v rozsahu popsaném v katalogu. ZIP lze rozbalit s odstraněním společného vnějšího adresáře podle adaptéru.
- Deduplikační klíč URL je URL po ořezu a převodu schématu a netloc na malá písmena. Cesta, query a fragment se záměrně neseřazují. Úloha pro sdílený klíč ukládá `payload` do stagingu. Rozmístění používá hardlink nebo kopii. Plochá vícesouborová galerie používá indexy ze stagingu a `_dupN` pro konflikt celé skupiny. Složky se kopírují rekurzivně. Vedlejší kopie mají v záznamu 0 síťových pokusů.
- Galerie zpracuje vlastní assety v pořadí extraktoru. Částečný úspěch vrací success a error a ponechává díry v indexech. Souhrnný název je syntetický a může uvést hlavní JPG, i když se první asset nepodařil. Deduplikační staging s jediným nalezeným souborem může zacházet s tímto souborem jako s celým výsledkem a přejmenovat ho na základ.
- Více souběžných URL může sdílet stejný název kandidáta. Příklad je druhá URL a druhý snímek první galerie u stejného ID. Výsledek přímého skipu a kolize závisí na okamžiku dokončení, běžné ověření existence a zápis netvoří atomickou rezervaci. Pořadí výsledků manažeru je `as_completed`, uvnitř skupiny deduplikovaných URL je pořadí položek vstupní.
- Fail-log zahrne i částečný výsledek nebo upozornění v error. Retry galerie požádá znovu o celou zdrojovou URL v novém běhu, čísluje znovu z retry seznamu. EPREL retry obnoví jen uvedené typy. Souhrn řadí úplně neúspěšné URL před úspěchy, EPREL řadí podle úspěchu, ID a typu. Průběh zobrazuje stažené bajty, počet úloh, ETA a výsledek, na konci se otevře výstup a existující fail-log.

## Obrazy a EPREL

Produktová konverze odstraňuje textové PNG chunky pouze u paměťové varianty. Dekóduje přes Pillow, RGBA/LA nebo transparentní paletu složí na bílé, převede do RGB. Ořez je obdélník pixelů s minimem RGB < 250, rozšířený o 2 px a omezený rozměry. Celo-bílý obraz zůstane celý. Následuje zmenšení Lanczos na delší stranu nanejvýš 1000 px, rozměry zaokrouhlené Python `round` a alespoň 1 px, bez upscalingu. Kóduje JPEG Q90 s implicitními parametry Pillow. Výjimka při dekódování ponechá původní data. Vstupní limit Pillow je 250 milionů pixelů pro varování, tvrdý limit knihovny je vyšší. Kód explicitně neotáčí podle EXIF.

EPREL před URL fází vytváří `el_stitky/ID.jpg` a `infolisty/ID.pdf`. Požadavky na PNG štítek a český PDF infolist jsou nezávislé. PNG musí mít signaturu a úspěšně se dekódovat. Štítek složí průhlednost na bílé, zachová rozměry, uloží JPEG kvalita 80, `subsampling=0`, `optimize=True`, 300 × 300 DPI. PDF kontroluje signaturu `%PDF-`, neprázdnost a odmítá HTML. Oba výstupy mají limit 100 MiB vstupních dat a atomické nahrazení z `.part`. Platný existující cíl se přeskočí bez kontroly, zda patří stejnému EPREL ID. Konkurenční duplicitní SORT_KOD s různým EPREL je proto konflikt k rozhodnutí. Retry používá přechodné HTTP stavy 408, 425, 429, 500, 502, 503, 504, síťové a vybrané I/O chyby, případně prázdnou odpověď.

Pro C# posuzovat shodu formátu, rozměrů, geometrie ořezu, průhlednosti a pixelů s tolerancí pro ztrátový kodek. Závaznou toleranci a deterministické vlastnictví hlavního názvu stanoví pozdější architektura a kvalifikace.
