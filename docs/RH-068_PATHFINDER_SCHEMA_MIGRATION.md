# RH-068 – Pathfinder: převod datového souboru ze schématu 3 na schéma 4

Stav: **návrh zadání, čeká na schválení** (6. 12. 2026). Nic z tohoto dokumentu zatím není implementované.

## Výchozí situace

- Pathfinder (dříve Rozcestník) čte původní osobní soubor `%LOCALAPPDATA%\Rozcestnik\links.json`. Integrace (listopad 2026)
  přijímá jen schéma 4. Starší schémata záměrně odmítá hlášením „Starší schéma vyžaduje samostatně schválenou migraci.
  Soubor nebyl změněn.“ ([integrace](ROZCESTNIK_INTEGRATION.md), [datová úložiště](DATA_STORAGE.md)).
- Na počítači uživatele má soubor schéma 3. Pathfinder se proto v RadimNexusu neotevře.
- Kód převodu v `LinkStore` existuje: přesná záloha původních bajtů (`links.pre-migration-…json`), normalizace modelu
  a atomický zápis. Brání mu jen podmínka, která každé starší schéma odmítne před převodem.
- Rozdíl schématu 3 a 4 v souboru uživatele (zjištěno jen z názvů polí, hodnoty se nečetly): skupiny (`id`, `name`,
  `icon`) i odkazy (`id`, `name`, `path`, `groupId`, `iconType`, `colorId`) už mají tvar schématu 4. Nastavení má
  `viewMode`, `sortMode`, `tileColumnCount` a `listColumnCount`; schéma 4 doplní `condensedColumnCount` (výchozí hodnota)
  a `groupViews` (pro každou skupinu kopie dosavadního globálního zobrazení, takže se vzhled nezmění).

## Návrh zadání

1. Povolit převod **jen ze schématu 3** na schéma 4. Schémata 1–2, soubory bez verze, legacy aliasy, novější schéma
   a poškozená data zůstávají odmítnuté a bajtově nezměněné (nemáme vzorky a nejsou potřeba).
2. Převod **jen se souhlasem uživatele**. Při otevření Pathfinderu se souborem schématu 3 se zobrazí dialog s vysvětlením,
   cestou k souboru a umístěním zálohy, tlačítky „Převést“ a „Zrušit“. Zrušení ponechá soubor beze změny a modul se
   neotevře (jako dnes). Automatický převod bez dotazu nebude.
3. Postup převodu pod stávajícím zámkem jedné instance:
   1. přesná záloha původních bajtů vedle souboru (stávající `CreateBackup`); selže-li, nic se nezapíše;
   2. převod v paměti a ověření, že se nezměnil obsah: stejné skupiny a odkazy (ID, název, cesta, skupina, ikona, barva),
      stejné nastavení a neznámá pole zachovaná; přidají se jen pole schématu 4;
   3. atomický zápis stávajícím mechanismem (dočasný soubor, Flush, nahrazení, kontrola otisku);
   4. kontrolní čtení striktní čtečkou schématu 4 (`RozcestnikTransfer`), kterou používá i záloha RH-050;
   5. při jakémkoli selhání zůstane původní soubor (nebo záloha) a hlášení uvede, kde je záloha.
4. Hlášení po úspěchu: „Data Pathfinderu byla převedena na schéma 4. Původní soubor je uložen jako …“.
5. Záloha a obnova RH-050 se nemění: po převodu funguje export i náhled, protože soubor má schéma 4.
6. Mimo rozsah: změny UI Pathfinderu, nové funkce, změna umístění dat, převody jiných modulů, úpravy samostatné
   aplikace Rozcestník.

## Dopady a rizika

- Stará samostatná aplikace Rozcestník, která zná jen schéma 3, převedený soubor nemusí otevřít. Samostatná aplikace je
  podle integrace opuštěná. Návrat je možný ze zálohy.
- Převod je jednosměrný; jedinou cestou zpět je záloha `links.pre-migration-…json`.
- Ostrá data se v testech nepoužijí. Ověření na skutečném souboru proběhne až nakonec a jen se souhlasem uživatele:
  nejdřív na kopii v `artifacts/` (porovnání obsahu před a po), potom samotný převod v aplikaci potvrzený uživatelem.

## Testy

- Syntetické soubory schématu 3 (bez osobních dat): úspěšný převod, záloha bajtově shodná s originálem, výsledek prochází
  striktní čtečkou schématu 4, obsah beze změny, vzhled skupin beze změny.
- Zrušení v dialogu, selhání zálohy, selhání zápisu, externí změna souboru během dialogu a zamčený soubor: originál
  bajtově nezměněn, modul se neotevře, hlášení je srozumitelné.
- Schémata 1–2, soubor bez verze, legacy alias, novější schéma a poškozený JSON: dál odmítnuté a nezměněné
  (stávající `UpstreamStoreRegressionTests` se upraví jen pro schéma 3).
- UI test dialogu a vizuální kontrola v obou motivech.
- Regrese: sady Pathfinderu (`--settings-rozcestnik`, karty a dialogy Pathfinderu v `--ui`) a obnova Pathfinderu
  v `RadimHub.Restore.Tests`.

## Verze a dokumentace

- Pathfinder: návrh MINOR (nová schválená funkce převodu) při příštím vydání; čísla verzí se v této etapě nemění, pokud
  uživatel nerozhodne jinak.
- Aktualizovat [integraci](ROZCESTNIK_INTEGRATION.md), [datová úložiště](DATA_STORAGE.md), [testy Rozcestníku](ROZCESTNIK_REVIEW_TESTS.md)
  a roadmapu.

## Otevřené otázky pro schválení

1. Pracovní větev: samostatná větev z `feature/radimnexus` (doporučeno, protože texty Pathfinderu se v RN-01 změnily
   a uživatel testuje sestavení RadimNexusu), nebo z `main`?
2. Souhlas s průběžným commitem a pushem pracovní větve.
3. Má se verze Pathfinderu zvýšit už v této etapě, nebo až při vydání RadimNexusu (RN-04)?
