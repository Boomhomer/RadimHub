# Harvester 0.4.0 – výběr fotek před uložením

**Stav:** vydáno 2. 1. 2027 a sloučeno do `main`, viz oddíl 8. Navazuje na vydanou [0.3.0](HARVESTER_0_3_0_PLAN.md).

## 1. Jde to?

Ano, i bez změny pravidel pro weby. Harvester už dnes nejdřív najde všechny obrázky produktu a teprve potom je ukládá. Mezi tyto dva kroky se vloží výběr.

**Odkud vzít náhledy:** obrázky se stáhnou rovnou v plné velikosti do pracovní složky a náhled se z nich udělá v počítači. Uložení pak vybrané soubory jen přejmenuje a přesune, podruhé se nic nestahuje.

| Možnost | Výhoda | Nevýhoda |
| --- | --- | --- |
| **Plné obrázky předem (doporučuji)** | funguje na všech webech stejně, uložení je skoro hned, jsou vidět skutečné rozměry a stejné fotky se spojí už před výběrem | stáhnou se i fotky, které nevybereš, tedy tolik dat jako dnes |
| Jen malé náhledy z webu | méně dat na začátku | malou verzi nabízí jen některé weby a každý jinak, vybrané fotky se stahují podruhé a web je mezitím může odmítnout |

## 2. Jak se s tím pracuje

1. **Vložit** a **Zkontrolovat** zůstávají jako dnes.
2. V kontrole jsou dvě tlačítka: hlavní **Načíst fotky** a vedlejší **Stáhnout bez výběru**, které funguje jako dnešní stažení.
3. **Vybrat:** vlevo je seznam, vpravo galerie označeného produktu. Hotové produkty jde prohlížet, i když se další ještě načítají.
4. Na začátku je vybrané všechno. Odškrtneš jen to, co nechceš. Produkty, které neotevřeš, se uloží celé.
5. **Uložit** přesune vybrané fotky do výstupní složky s dnešním členěním podle data a času. Tlačítko je dostupné po dokončení nebo zrušení načítání.

**Galerie:**

- Kliknutí na fotku ji vybere nebo vyřadí, dvojklik ji otevře velkou. Hlavní fotku změníš přes pravé tlačítko nebo ve velkém náhledu.
- Klávesy: šipky mezi fotkami, mezerník výběr, Enter velký náhled, Ctrl+šipka dolů další produkt.
- Pod fotkou je její číslo v názvu souboru a rozměry, takže poznáš malý obrázek.
- Filtry vlevo: K prohlédnutí, Prohlédnuto, Chyby. Produkt nalezený automaticky má značku „Zkontroluj“.

**Pojmenování:** hlavní fotka je `SORT_KOD`, další `SORT_KOD_1`, `SORT_KOD_2` a tak dál bez mezer v číslech. Když hlavní fotku vyřadíš, stane se hlavní první vybraná. Když se hlavní odkaz nepodaří načíst, její místo zůstane prázdné jako dnes, dokud hlavní fotku neurčíš.

**Produkt bez jediné vybrané fotky** uloží jen štítek a infolist EPREL, pokud je má.

## 3. Pracovní složka

- Je v místních datech aplikace, mimo výstupní složku a mimo zálohy.
- Fotky i výběr v ní zůstanou po zavření aplikace, rozdělaný výběr se tedy neztratí.
- Po uložení, vyprázdnění seznamu nebo novém načtení se vyčistí. Když při ukládání nastane chyba, neuložené fotky v ní zůstanou.
- „Zkusit znovu“ načte nepovedené produkty do stejného výběru. Dnes se ukládají celé do nové složky.

## 4. Rozsah

**Patří sem:** krok Vybrat, galerie, velký náhled, hlavní fotka, pracovní složka.
**Nepatří sem (nápady na později):** vlastní pořadí přetažením, vyřazení malých obrázků a piktogramů jedním tlačítkem, přidání vlastní fotky z disku, ořez.
**Společné části:** změna se nečeká. Kdyby byla nutná, vyžádá si souhlas.

## 5. Ověření

| Kontrola | Obsah |
| --- | --- |
| Nové testy bez internetu | číslování po vyřazení fotek, změna hlavní fotky, chybějící hlavní odkaz, obnovení výběru po zavření, chyba při ukládání, vyčištění složky, produkt bez fotek |
| Okno | galerie v tmavém, světlém a kontrastním motivu, malé okno, ovládání klávesnicí |
| Dotčené sady | testy Harvesteru a jeho okna |
| Praxe na Windows | jedna běžná tabulka, mimo jiné rychlost přepínání produktů, spotřeba paměti a místo na disku |

**Neověřené:** rychlost a velikost pracovní složky u stovek produktů. Změří se v praxi na Windows.

## 6. Pořadí verzí

Výběr fotek jde před černou techniku, která se posouvá na 0.5.0 a potřebuje vlastní souhlas. Cizí fotky a výkresy díky němu půjde vyřadit na kterémkoli webu bez čekání na opravu pravidla.

## 7. Stav předání

**2. 1. 2027, naprogramováno v cloudu.** Jádro výběru je v `Harvester.Core/Picking.cs`, galerie a velký náhled v `Harvester.Module/UI/PickControls.cs`. Společné části se nezměnily.

- **Pracovní složka** je `Modules/Harvester/Vyber` v datech aplikace. Záloha ji neobsahuje.
- **Rozměry** pod fotkou jsou rozměry ukládaného souboru, tedy po oříznutí a zmenšení na nejvýš 1000 px.
- **Tlačítka:** ve velkém náhledu je „Nebrat“ nebo „Vybrat“ podle stavu fotky.
- **Změněný produkt:** když se produktu přidá odkaz nebo se změní číslo EPREL, jeho výběr zanikne a fotky se načtou znovu.
- **Opakované načtení** pozná stejné fotky podle obsahu a výběr u nich zachová.

| Kontrola | Výsledek |
| --- | --- |
| Harvester.Tests bez internetu | 69 z 69, z toho 8 nových (test stejných záběrů se mimo Windows přeskakuje) |
| `--harvester` pod Wine | 12 z 12, z toho 2 nové; přístupová práva zálohy jsou tam pro test vypnutá |
| Vzhled | tmavý a světlý motiv, běžné a nejmenší okno, 150 % |

**2. 1. 2027, kontrola na Windows prošla.** Harvester.Tests 69 z 69, `--harvester` 12 z 12, po opravách znovu. Skutečné weby: 13 produktů od 12 značek, 12 načtených za 48 s, neexistující adresa skončila chybou 404.

- **Uložení:** 106 souborů přesně podle výběru, bez výběru všech 114. Pracovní složka se po uložení vyčistí.
- **Opravy (58967cf):** po znovuotevření se otevře první produkt. Text po uložení správně říká, že se nedokončené produkty vracejí do výběru.
- **Měření:** galerie se ukáže za 0,04 až 0,37 s, paměť vzrostla o 11 MB, pracovní složka zabere asi 1 MB na produkt.
- **Černý kontrastní motiv** je čitelný.

**Neověřeno:** opakované načtení, které napodruhé uspěje, na živém webu, tabulka se stovkami produktů a světlé kontrastní motivy.
**Na později:** nabídka pravého tlačítka a nabídka Nastavení jsou v tmavém motivu bílé.

## 8. Vydání 0.4.0 (2. 1. 2027)

Sloučení (PR 25, `565afacf`) i vydání schválil Radim 2. 1. 2027. Vydává se jen **Harvester 0.4.0**, Shell zůstává 1.6.0 a knihovny se nemění.

| Kontrola | Výsledek |
| --- | --- |
| Sestavení celého řešení v Release | 0 upozornění, 0 chyb |
| `RadimHub.Harvester.Tests` | 69 z 69, převzato z kontroly `58967cf` |
| `RadimHub.Tests --harvester` | 12 z 12, převzato z kontroly `58967cf` |
| `RadimHub.Tests --settings-modernization` | 9 z 9 |

Převzetí je možné, protože se `main` od `58967cf` liší jen tímto plánem. Plná regrese ani živé weby se při vydání nespouštěly, neověřené oblasti uvádí oddíl 7.

**Sestavení k vydání:** `artifacts/current` nahrazeno 2. 1. 2027 sestavením z `main` (`d4948f8`), všech 322 souborů je podle SHA-256 shodných s publikovaným výstupem. Izolované sestavení stejného kódu se spustilo nad prázdnými daty a hlásí `Aktivní modul Harvester, verze 0.4.0`. Samotné `artifacts/current` agent nespouštěl, protože používá ostrý profil.
