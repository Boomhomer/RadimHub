# F1.1 – vizuální a integrační ověření

## Publikace a snímky

Release Windows x64 je v `artifacts/current/RadimHub.Shell.exe`. Publish
používá stejný režim jako F1, včetně izolovaného workeru a jeho runtime v
`artifacts/current/XmlWorker/`. [Publikační příkaz F1](../xml-feed-explorer-phase-f1/README.md)

Šest snímků bylo pořízeno přes Win32 PrintWindow z publikovaného Shellu
s izolovanými daty. Klientská plocha všech oken je 1280 × 800 px při 96 DPI.
Pro review jsou snímky uložené v adresáři [screenshots](screenshots/).
Rozcestník je zachycen z commitu `aee00a2` po opravě rozestupu v sekci Skupiny.
Image Converter a XML Feed Explorer jsou zachyceny ze sestavení F1.1
v commitu `85acd72`.

| Modul | Světlý motiv | Tmavý motiv |
| --- | --- | --- |
| Rozcestník | [Snímek](screenshots/rozcestnik-light.png) | [Snímek](screenshots/rozcestnik-dark.png) |
| Image Converter | [Snímek](screenshots/imageconverter-light.png) | [Snímek](screenshots/imageconverter-dark.png) |
| XML Feed Explorer | [Snímek](screenshots/xmlfeedexplorer-light.png) | [Snímek](screenshots/xmlfeedexplorer-dark.png) |

Lokální záznamy `capture.json` s revizí, cestou k EXE a rozměry jsou
v `artifacts/xml-feed-explorer-f1-1/` a `artifacts/rozcestnik-group-spacing/`.

## Nově naměřené výsledky

| Cílená kontrola | Výsledek |
| --- | --- |
| `--module-layout-f11` | 3/3. Otevření a přepínání tří modulů, obsah a stav sidebarů, motivy, oddělené zóny brandingu, minimální a maximalizované okno, čtyři měřítka rozložení a stavy navigačních položek včetně klávesy Space a delšího textu. |
| Vizuální kontrola | Šest snímků s potvrzenou šířkou sidebaru 232 px a výškou oblasti artworku 112 px. Společné hlavičky mají oddělené oblasti ilustrace a textu. |
| Balení | Kontrola obsahu Release x64, přítomnosti workeru, SQLite a shody sestavení XmlProcessing u hostitele i workeru. |

Logy `ui-f11.log`, `test-build.log`, `publish.log` a
`current-manifest.json` jsou v `artifacts/xml-feed-explorer-f1-1/`. Rozsah pokrývá
nové komponenty Controls a jejich přímé použití v modulech. Škálování
100 %, 125 %, 150 % a 200 % je ověřeno přepočtem rozložení na jednom
monitoru. Ruční přesun mezi monitory s různým DPI zůstává k ověření.

## Převzatá evidence

F1 předala provoz plánovače, obnovu katalogu a zavření při retenci. E1 ověřila
provozní rozpočty a rušení retenční údržby. Tato etapa ověřuje vizuální integraci.
Testy konverze, XML backendu, kompletní modulové regrese a benchmarky patří
mimo její rozsah.
[Výsledky F1](../xml-feed-explorer-phase-f1/README.md) · [Výsledky E1](../xml-feed-explorer-phase-e1/README.md)

Přebírá se i evidence dvou dřívějších odchylek. Kontrast akce domovské karty
Rozcestníku při hoveru ve světlém motivu pochází z kresby karty v Shellu.
Pixelová reference Image Converteru porovnává sdílený renderer. Změna F1.1
nahrazuje složení sidebaru a používá stávající geometrii artworku. Obě odchylky
byly reprodukovány už při srovnání F1 s E1. [Srovnání F1 a E1](../xml-feed-explorer-phase-f1/README.md#nová-ověření)
