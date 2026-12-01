# Vizuální ověření H2

Snímky pocházejí ze skutečného vykreslení WinForms při 96 DPI se syntetickým
XML. Mapovací editor a jeho kolekce byly zachyceny v publikovaném Shellu.

| Zobrazení | Světlý motiv | Tmavý motiv |
| --- | --- | --- |
| Mapování se stromem Struktura | [Snímek](screenshots/03-editor-svetly.png) | [Snímek](screenshots/04-editor-tmavy.png) |
| Ukázková data konkrétního záznamu | [Snímek](screenshots/08-ukazkova-data-svetly.png) | [Snímek](screenshots/10-ukazkova-data-tmavy.png) |
| Editovatelné, readonly, vyhledávací a maskované pole | [Snímek](screenshots/TextBox-variants-Light.png) | [Snímek](screenshots/TextBox-variants-Dark.png) |

[Editor pojmenovaných parametrů](screenshots/09-kolekce-parametru.png)

Automatizace ověřila nativní geometrii textových polí po změně fontu a okna,
výběr textu, fokus, maskování, minimální velikost mapovacího editoru a obnovu
obou režimů a skrytých panelů po restartu Shellu. Přetažení bylo ověřeno obsluhou
událostí ve skutečném dialogu včetně převodu uzlu ukázky na strukturální
identitu. Automatické geometrické testy použily i měřítka 125, 150 a 200 %.
Fyzická konfigurace testovacího běhu měla 96 DPI.
