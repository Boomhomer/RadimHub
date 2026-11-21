# Rozcestník modul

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
