# Changelog – Cookbook

## 0.2.0 – 2026-12-27

Základní suroviny, americké míry a import receptů.

- Databáze surovin se při prvním otevření doplní o 543 základních surovin s nutričními hodnotami. Vlastní surovina se stejným názvem má přednost, smazaná se nevrátí. Seznam má vlastní verzi a pozdější aktualizace nepřepíšou vaše úpravy.
- Nutriční hodnoty se počítají i z amerických hrnků (240 ml), lžic, lžiček a kusů. U suroviny jde vyplnit, kolik váží hrnek a kus.
- Množství jde psát zlomkem, například 1/2 nebo 1 1/2, a přepočítá se s porcemi.
- Editor receptu nabízí nahoře suroviny nejpodobnější názvu na řádku.
- Import receptů z CSV podle pevného vzoru s náhledem a chybami podle řádků. Uložené recepty nemění.
- Kuchařka z verze 0.1.0 se při prvním otevření převede. Zpět ve verzi 0.1.0 ji otevřít nejde, zálohy z 0.1.0 jdou obnovit.
- Zdroje hodnot: Max Rubner-Institut (2025), Bundeslebensmittelschlüssel (BLS) 4.0, DOI 10.25826/Data20251217-134202-0, CC BY 4.0; Livsmedelsverket (2026), Livsmedelsdatabasen, CC BY 4.0; USDA. Hodnoty jsou přepočtené, zdroj je v poznámce každé suroviny.

## 0.1.0 – 2026-12-27

První vydání: osobní kuchařka v RadimNexusu.

- Recepty s fotografiemi, surovinami, postupem, časy, stavem, štítky a poznámkami. Hledání nerozlišuje velikost písmen ani diakritiku.
- Přepočet surovin na zvolený počet porcí. Uložený recept se nemění.
- Kolekce s vlastní ikonou, barvou a pořadím. Nová kuchařka jich má šest výchozích, jdou přejmenovat i smazat.
- Databáze surovin s nutričními hodnotami. Recept ukazuje hodnoty celkem, na porci a na 100 g a řekne, co se nezapočítalo.
- Režim vaření: jeden krok velkým písmem, přepočtené suroviny, označení hotových kroků, ovládání tlačítky, šipkami a klávesou Esc.
- Fotografie se ukládají jako zmenšené kopie do 2048 px, původní soubory zůstávají beze změny.
- Záloha a obnova přes Backup V2 zahrnuje celou kuchařku i s fotografiemi. Obnova nahrazuje celou kuchařku.
