# Ovládací prvky RadimHubu před a po úpravě

Snímky zachycují živé formuláře s izolovanými ukázkovými daty. Sloupec „Před“ pochází z větve sdílených prvků na commitu `0119f51`. Každý snímek lze otevřít v původní velikosti.

| Obrazovka | Před | Po |
|---|---|---|
| Shell · Dark | ![Původní Shell](../fluent-controls/Shell-Dark.png) | ![Aktuální Shell](Shell-Dark.png) |
| Rozcestník · Light | ![Původní Rozcestník](../fluent-controls/Rozcestnik-Light.png) | ![Aktuální Rozcestník](Rozcestnik-Light.png) |
| Image Converter · Dark | ![Původní Image Converter](../fluent-controls/ImageConverter-Dark.png) | ![Aktuální Image Converter](ImageConverter-Dark.png) |
| Rozšířená nastavení · Light | ![Původní dialog](../fluent-controls/Output-Light.png) | ![Aktuální dialog](Output-Light.png) |

| Detail | Dark | Light |
|---|---|---|
| Slider při ovládání klávesnicí | ![Slider Dark](Slider-Dark.png) | ![Slider Light](Slider-Light.png) |
| Deaktivovaný slider | ![Disabled Dark](Slider-disabled-Dark.png) | ![Disabled Light](Slider-disabled-Light.png) |
| Zavřený ComboBox | ![Výběr Dark](Combo-Dark.png) | ![Výběr Light](Combo-Light.png) |
| Otevřený seznam formátů | ![Seznam Dark](Combo-menu-Dark.png) | ![Seznam Light](Combo-menu-Light.png) |
| Zaměřené textové pole | ![Vstup Dark](Input-Dark.png) | ![Vstup Light](Input-Light.png) |
| Tlačítko pod ukazatelem | ![Hover Dark](Button-hover-Dark.png) | ![Hover Light](Button-hover-Light.png) |
| Ukázkový formulář se stisknutou primární akcí, sekundární akcí, deaktivovaným tlačítkem a oběma druhy volby | ![Stavy Dark](Buttons-selection-pressed-Dark.png) | ![Stavy Light](Buttons-selection-pressed-Light.png) |

Knihovna `RadimHub.Controls` vykresluje dráhu a thumb na jedné ose. Kontrola porovnává jejich střed přímo v zachycených pixelech, zkouší oba konce rozsahu, tažení za okraj thumbu a krok klávesou. Další kontroly ověřují otevření nabídky, přepnutí checkboxu mezerníkem, pořadí Tab, návrat focusu z dialogu a rozložení při simulovaném škálování 100–200 %.
