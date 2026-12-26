# RadimHub.Controls

## 0.7.0 – 2026-12-26

- Nový společný katalog `IconCatalog` se 151 vektorovými ikonami (mapy a značky, nástrojové lišty, vaření) a renderer `CatalogIconRenderer` pro světlý a tmavý motiv i vysoký kontrast. Moduly ho zatím nepoužívají; stávající ovládací prvky beze změny.

## 0.6.0 – 2026-12-16

- Nový sdílený přepínač `FluentToggle` (je to `CheckBox`) s plynulým přechodem asi 160 ms; při vypnutých animacích Windows a ve vysokém kontrastu bez animace.
- Nový `PanelScroll` pro nezávislý svislý posuv panelů (kolečko nad nezaměřeným rozbalovacím seznamem nebo posuvníkem posune panel, pozice se pamatuje); `ModuleSidebar` ho používá.
- Nové vektorové artworky modulů (SET-R17) ve sdíleném rendereru.

## 0.5.0 – 2026-12-15

- Nový veřejný katalog a renderer `FileTypeIcons` s ikonami 28 souborových formátů podle přípony (RH-053); stávající ovládací prvky beze změny.

## 0.4.0 – 2026-12-11

- Nový veřejný `RatioSplitContainer` pro rozdělenou plochu Calendaru; stávající ovládací prvky beze změny.

## 0.3.0 – 2026-12-09

- Nová komponenta `ShellLocations`: zobrazit soubor v Průzkumníku s označením, otevřít soubor výchozím programem a otevřít složku, vše bez příkazové řádky; u souboru, který už neexistuje, otevře jeho složku, pokud existuje; cesta se nikdy nevykládá jako přepínač (Prism IC-E7).

## 0.2.0 – 2026-12-07

- Nová komponenta `WorkspaceBackdrop`: tlumený motiv modulu ve volném pravém dolním rohu pracovní plochy (RN-05). Nikdy neleží pod obsazenými místy, v úzké ploše, při posuvníku a ve vysokém kontrastu se nezobrazí a vykreslení je v mezipaměti podle velikosti a motivu.

## 0.1.1 – 2026-12-05

- `FluentComboBox` zobrazuje značku výběru u skutečně vybrané položky.

Starší verze nemají záznam změn.
