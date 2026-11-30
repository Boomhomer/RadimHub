# G6.1 Hardening

## Rezervace výsledku

`DownloadPublication` rezervuje kanonickou cílovou cestu i důkaz velikosti
a SHA-256 po potvrzení identického existujícího souboru. Klíče cest používají
porovnání bez rozlišení velikosti písmen. Další požadavek s rozdílným
obsahem nemůže rezervovaný soubor přepsat. Politika unikátního názvu zvolí
další volnou cestu. Při politice Skip nebo Overwrite lze potvrdit shodný
obsah pro více položek, pokud se SHA-256 znovu ověří nad připnutým souborem.

## Přednost v galerii

Politika SkipIdentical plánuje každou skupinu podle role, galerijního
pořadí a vstupního pořadí při shodě. Hlavní obrázek má přednost, pokud má
ověřený a použitelný výstup. Při chybě dostane možnost další kandidát.
Výsledky zůstávají v původním pořadí, čísla vynechaných položek se znovu
nepřidělují. Stejné URL stále sdílí jeden síťový přenos, včetně odkazů
mezi produkty. Pořadí dokončení sítě neovlivní rozhodnutí.

Sdílené dočasné originály mezi pracovními okny mají strop 256 MiB.
Při dosažení limitu se použitelné už publikované položky zachovají a
zbývající závislé požadavky dostanou `SharedStageBudget`. Aktivní okno
navíc používá původní limit velikosti obrázku krát počet pracovníků.

Test `--hardening` ověřuje rezervaci při změně velikosti písmen, totožné
požadavky, zachování hashe, prioritní hlavní obrázek, společnou URL u
různých produktů, náhradní galerijní položku po konfliktu hlavního obrázku
a shodné výsledky s jedním a čtyřmi pracovníky.
