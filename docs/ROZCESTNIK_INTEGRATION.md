# Integrace Rozcestníku — etapa 1

Zdroj: Boomhomer/Rozcestnik, commit d37e0130deb142c388024519d04aaf1d7cd2f774,
skutečná verze projektu 1.8.0. Převzaté soubory jsou v Legacy, původní repozitář
zůstává beze změny. UPSTREAM_CHANGELOG.md zachovává historii původní aplikace.

## Rozsah a architektura
Hlavní Form1 je nyní UserControl (název zůstává pro snadné porovnání se zdrojem).
Stejný kód sestavuje původní sidebar a pracovní plochu, obsahuje správu skupin,
odkazů, drop/import, otevření cest, kopírování, klávesy, Tiles/List/Condensed,
nastavení po skupinách a metadata složek. Dialogy zůstaly samostatné.
Nevkládá se vnořený Form ani další sidebar Shellu.

Shell explicitně registruje modul. Domů pouze skryje jeho UserControl; instance,
hledání, výběr skupiny i běžící metadata zůstávají zachovány.
Volitelný IModuleActivationSource přenáší aktivaci z tray/global hotkey přes host
do Shellu bez přímé závislosti modulu na Shellu. Ctrl+Alt+Space, Escape a tray
obsluhují hostitelské okno. Ukončit v tray používá řízené zavření Shellu.
Minimalizace při aktivním Rozcestníku skryje Shell do tray; jiné moduly tím
nepřebírají tuto politiku. Paletu spravuje modul; ApplyTheme přebírá tmavý nebo
světlý motiv Shellu bez obnovy pracovní plochy. Podrobnosti a limity systémových
prvků popisuje [sladění UI](ROZCESTNIK_UI_ALIGNMENT.md).

Shutdown ruší metadata a čeká na DisposalCompletion poskytovatele. Zaseknuté OS I/O
může prodloužit skutečné dokončení; Shell pak uchová UI i data a zavření odloží.
Singleton zůstává držený až do skutečného Dispose, nikoli pouze do timeoutu.

## Data a souběh
Používá se původní %LOCALAPPDATA%\\Rozcestnik\\links.json, schéma 4.
Adresář RadimHub/Modules/Rozcestnik existuje pro budoucí modulové zdroje; links.json
se tam nekopíruje. Čtení/zápis, validace, rozšířená neznámá pole, kontrola SHA-256,
dočasný soubor, Flush a bezpečné nahrazení pocházejí ze stabilizovaného zdroje.
Před jakýmkoli čtením získá modul přesně tentýž pojmenovaný mutex jako původní EXE.
Existující držitel způsobí odmítnutí otevření, bez přístupu k JSON. Otevření
samostatného EXE během integrace narazí na existující singleton a aktivuje modul
pomocí původního pojmenovaného eventu. Zámek platí i při pobytu na domovské obrazovce.

Původní singleton má prefix Local: záruka platí v jedné Windows relaci.
Současné spuštění pod stejným profilem v dalších Windows/RDP relacích ani externí
editory nejsou tímto původním protokolem plně pokryty. Plnou záruku napříč relacemi
nelze přidat bez změny souběhového protokolu samostatné aplikace. Tato část nebyla
rozšířena zásahy do původního projektu. Kontrola otisku odmítá zjištěné externí změny,
ale neřeší absolutně závod mezi poslední kontrolou a nahrazením.

Starší schémata se ODMÍTNOU bez automatické migrace. Novější schéma se rovněž
nepřepisuje. Poškozený JSON se nepřepisuje; případná přesná corrupt záloha zůstává
dle původního mechanismu. Chyba načtení se zobrazí Shellem; po nápravě lze kartu
otevřít znovu. Modul se nevytváří s náhradními daty. Chybějící soubor lze bezpečně
poprvé vytvořit, bez přepsání souboru vzniklého mezitím.

Záloha a obnova RH-050 (SPB-07B) používá `RozcestnikTransfer` v sestavení modulu. Čtení
pro export a náhled je striktní čtečka schématu 4, která nezakládá soubor ani corrupt kopii.
Přenáší se jen povolená pole a neklasifikovaná rozšíření zůstávají v místním dokumentu.
Cíl URL se přenáší beze změny jen podle přísného povolovacího seznamu, jinak zakrytý. Takto obnovený
odkaz nese rozšiřující pole `incompleteTarget`, karta ho označí a modul ho nespustí, dokud uživatel cíl nedoplní.
`LinkStore` zapisuje pod společnou bránou obnovy. Otevřený modul musí být pro obnovu
zmrazený. Bez otevřeného modulu drží cíl obnovy během každého zápisu tentýž mutex a
obsazený mutex jiného procesu odmítne bez čekání. Samostatná původní aplikace je opuštěná:
mutex zůstává jen jako ochrana s bezpečným odmítnutím a souběh s ní se neověřuje.
Podrobnosti: [Nastavení, profily a zálohy](SETTINGS_PROFILES_BACKUP.md).

## Verze a testy
Aktuální modulová verze 1.11.0 zahrnuje integraci, hostitelský životní cyklus,
synchronizaci motivů a jednotnou vizuální identitu Hero / Background / Compact
při zachování schématu 4 a funkcí 1.8.0. Shell má verzi 0.2.0;
Image Converter zůstává 0.1.0. Původní projekt nemění verzi.

Testy nikdy neinicializují výchozí osobní cestu. Všechny instanciované moduly mají
explicitní náhodný dočasný links.json, soukromý testovací mutex a vypnuté systémové
tray/hotkey efekty. Samostatný proces ověřuje odmítnutí držitele mutexu a následné
otevření po jeho odchodu. UI testuje reálný sidebar, dialog skupin, přidání odkazu,
Condensed, Domů a přepínání, zachování hledání a bezpečné ukončení.

## Ruční ověření před používáním sdílených dat
Na záloze dat a v jedné Windows relaci ověřit oba směry pořadí spuštění původního
EXE a RadimHubu, tray, globální zkratku, minimalizaci a aktivaci ze skrytého modulu.
Ověřit také schránku, skutečné otevírání odkazů, drag-and-drop, DPI a dlouhé síťové
výpočty. Automatické testy neotevírají uživatelovy programy, nemění jeho schránku
ani neprovádějí skutečné síťové výpadky.
