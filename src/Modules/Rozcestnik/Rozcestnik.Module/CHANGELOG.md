# Rozcestník modul

## 1.17.1 – 2026-12-16

- Nový vektorový artwork kompasu a z něj přegenerovaná ikona Pathfinderu (SET-R17); funkce beze změny.

## 1.17.0 – Modernizace Pathfinderu (2026-12-15)

- Místo Vše jsou Oblíbené (hvězdička, trvalé uložení i přenos), Naposledy otevřené (20 položek bez duplicit, vymazání historie) a otevření umístění souboru či složky (RH-001, RH-002, RH-020).
- Ruční pořadí položek a skupin přetažením, výběr Ctrl/Shift a hromadný přesun, označení oblíbených a odstranění s potvrzením (RH-019, RH-022).
- Nenápadné stavy Chybí a Nedostupné ověřené mimo UI vlákno s ruční obnovou F5 a ikony 28 souborových formátů; ruční volba ikony má přednost (RH-021, RH-053).
- Otevírání síťových cílů nezamrazí okno: dostupnost se ověřuje mimo UI vlákno, opakované kliknutí se ignoruje a zastaralé výsledky se zahodí.
- `links.json` zůstává ve schématu 4. Starší verze nepřijme řazení Ruční pořadí, před návratem ke starší verzi zvolte jiné řazení.

## 1.16.1 – 2026-12-14

- V RadimNexusu přebírá ikonu a minimalizaci Shell. Pathfinder zachovává aktivaci přes Ctrl+Alt+mezerník a samostatný režim.

## 1.16.0 – Zálohy V2 (2026-12-13)

- Cíl obnovy se skutečnou cestou `links.json` a zámkem instance pro obnovu záloh V2; bez existujícího dokumentu zůstává původní cíl V1.

## 1.15.0 – RadimNexus (2026-12-06)

- Modul se zobrazuje jako Pathfinder s popisem „Pracovní odkazy a cesty.“ (RH-066); ID, schéma 4 `links.json` a kompatibilita se samostatným Rozcestníkem se nemění.
- Zavření záložky v RadimNexusu vrátí výchozí pohled (vyhledávání, skupina, výběr, posun); obrazovka zůstává kvůli tray ikoně, klávesové zkratce, aktivaci ze spouštěče a zámku jedné instance.
- Nový motiv kompasu s cestami plošného spoje v kartě, postranním panelu, záložce i ikoně okna a tray (RN-05). Ikona se generuje ze stejného modelu jako kresba v aplikaci.
- Pod kartami se ve volném místě zobrazuje tlumený motiv pracovní plochy. V úzkém okně, při posuvníku a ve vysokém kontrastu se nezobrazuje.

## 1.14.0 – Záloha a obnova (2026-12-05)

- Odkazy, skupiny, oblíbené a nastavení jsou součástí globální zálohy a obnovy RadimHubu. Schéma 4 a kompatibilita se samostatným Rozcestníkem zůstávají.
- Záloha nepřenáší citlivé části adres (přihlašovací údaje, tokeny, podpisy). Takový odkaz se po obnově označí jako neúplný, nespustí se a nabídne doplnění cíle.
- Zápis dat chrání společná brána zápisů RadimHubu a zámek proti souběžnému samostatnému Rozcestníku.

## 1.13.0 – Rychlé vykreslování položek

- Každou položku ve všech třech pohledech vykresluje jediný vlastní prvek místo 7–11 vnořených. Vzhled zůstává stejný v obou motivech i ve všech stavech.
- 85 položek se vykreslí za 0,13–0,29 s místo 1–4 s a okno se při dokreslování nezablokuje na déle než 70 ms. Přepnutí pohledu trvá asi 0,1 s místo 1,3–2,8 s, smazání hledání pod 0,1 s místo 0,8–1,4 s.
- Hromadné změny položek (hledání, skupina, pohled, šířka okna) proběhnou bez průběžného překreslování.
- Klávesa Nabídka nebo Shift+F10 otevře nabídku položky vybrané šipkami. Tlačítka Kopírovat a Nabídka už nejsou v pořadí klávesy Tab, čtečka obrazovky je vidí jako části položky.
- Data, nastavení pohledů ani načítání údajů o složkách se nemění.

## 1.12.1

- Při otevření dlouhého seznamu se nejprve vykreslí všechny viditelné položky a jeden řádek navíc pro posun. Zbývající položky se doplní po dávkách.
- Po zvětšení okna se nově viditelné řádky vykreslí hned, také ve vícesloupcovém zhuštěném náhledu.
- Filtr vyhledává v zobrazených názvech položek bez ohledu na velikost písmen.

## 1.12.0

- Rozcestník používá společné vizuální komponenty a barevné tokeny RadimHubu se svým tyrkysovým akcentem.

## 1.11.0 – Vizuální identita modulu

- Původní bitmapovou ikonku v hlavičce sidebaru nahrazuje vlastní vektorová modulová značka propojených uzlů.
- Přepracovaná velká ilustrace používá dominantní centrální hub, čtyři okolní uzly a účelné geometrické spojnice.
- Stejný artwork tvoří skutečné dekorativní pozadí horního brand panelu sidebaru, s chráněnými texty, clippingem a prolnutím do navigace.
- Sjednocené režimy Hero (domovská karta), Background (pracovní prostředí) a Compact (malá značka) vycházejí z jediného autoritativního geometrického modelu.
- Zachovaná tyrkysová identita, podpora tmavého a světlého motivu a vektorové škálování pro DPI.
- Původní tray ikona, data, schéma 4, datová cesta, ukládání, navigace, skupiny, vyhledávání, klávesové zkratky, metadata a bezpečné ukončování zůstávají zachované.
- Verze platí pouze pro integrovaný modul RadimHubu; samostatný Rozcestník ani jeho historie se nemění.

## 1.10.0

- Synchronizace tmavého a světlého motivu s RadimHub Shell 0.2.0, včetně správného motivu při prvním otevření modulu.
- Paleta vlastněná instancí modulu a explicitní vazby barev pro sidebar, pracovní plochu, vlastní komponenty, dialogy a kontextové nabídky.
- Změna motivu bez obnovy ovládacích prvků, resetu hledání, skupiny, řazení, scrollu nebo restartu metadat.
- Jednotné tyrkysové akcenty, čitelné stavy hover, pressed, selected a focus při zachování významových barev ikon a položek.
- Duplicitní verzi v patičce nahrazuje odkaz „Přehled změn“; informace o verzi zůstávají v headeru a v O aplikaci Shellu.
- Zachované schéma 4, datové cesty, ukládání, souběhová ochrana, tray, globální zkratka a bezpečné ukončování.

## 1.9.0

- Integrace pracovní plochy samostatného Rozcestníku 1.8.0 jako UserControl.
- Zachování schématu 4, původní cesty a ochrana singleton mutexem.
- Starší schémata bez schválení nemigrují; data se při chybě nepřepisují.
- Životní cyklus metadat a aktivace přizpůsobeny RadimHubu.

## 0.1.0

- Samostatná zástupná obrazovka, poznámka v paměti a demonstrační úloha.
