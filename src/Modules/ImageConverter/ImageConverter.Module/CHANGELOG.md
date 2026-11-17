# Image Converter

## 0.1.0

- D2a–D2c: skutečné Spustit / Zrušit přes TaskService, immutable snímek pouze
  připravených souborů s kořeny importu a ochrana všech zbývajících originálů
  také při retry. Nová kontrola zdrojů i cílového úložiště před prvním zápisem.
- Kompaktní a neblokující detailní průběh, skutečné výstupní cesty, chyby,
  výsledkové filtry, opakování vybraných chyb a otevření skutečné cílové složky.
  Neurčitá publikace blokuje nové spuštění do ručního ověření / odstranění řádku.
- UTF-8 CSV se středníkem, úplným quotingem a pouze novým atomicky publikovaným
  souborem; žádné přepsání originálu nebo existujícího reportu.
- Opraven výběr dočasně skrytý filtrem, úplný přístupný detail chyb a minimum
  okna. Uživatel může měnit poměr seznamu / náhledu. Verze zůstává 0.1.0.

- D1 nahrazuje placeholder pracovní plochou: soubory / složky / rekurze /
  drag-drop, fyzická deduplikace knihovnou, virtuální seznam, hledání, filtry,
  řazení a multivýběr. Nastavení používá modely knihovny; sedm režimů rozměrů,
  metadata / GPS, komprese, ořez, struktura a bezpečná výchozí politika Skip.
- Jeden asynchronní náhled přes existující engine, ochrana proti starému
  výsledku, skutečně evidovaný import / náhled a bezpečné ukončení.
- Sdílená původní identita, oba motivy, zachování stavu po navigaci. Verze
  zůstává 0.1.0; skutečné spuštění a výsledky nyní doplňuje D2.
- Adaptér fáze C zůstává zachován; produkční SMB čeká na C4d a LGPL
  distribuční podmínky zůstávají otevřené. D1 je nepovažuje za vyřešené.
