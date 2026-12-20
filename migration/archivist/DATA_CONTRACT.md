# Archivist – datový kontrakt PostcardCollector 1.7.0

Odvozeno ze všech čtecích a zapisovacích cest commitu `fd444d55`. Označení **[běh]** znamená ověřeno spuštěním původního kódu ([baseline.js](tools/baseline.js)), **[kód]** odvozeno čtením zdrojů. Skutečný katalog nebyl k dispozici. Sloupec Návrh v kapitole 7 popisuje stav po [AR-03](../../docs/ARCHIVIST_AR03.md), kde je i přesné mapování na nativní formát.

## 1. Soubor

- JSON v UTF-8, odsazení 2 mezery, bez BOM. Sestavuje ho `buildCollectionExport` ([export.js](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/src/features/gallery/export.js)).
- Pořadí kořene: `postcards`, `collections`, `tagStyles`, `meta`, `projectSettings`, `printSettings`, `placeDictionary`.
- **Soubor nenese verzi aplikace ani schématu.** Import 1.7.0 proto musí formát poznat podle struktury.
- Přípustný je i holý seznam záznamů: starší export a „Export výběru“ (`postcards_filtered.json`). Nemá kolekce, styly, slovník ani nastavení tisku.
- **Soubor neobsahuje obrázky**, jen klíče do databáze prohlížeče, názvy a případné relativní cesty. Výjimkou je starší vložená hodnota `data:image…`.
- Import v 1.7.0 vždy nahradí celou sbírku. Neslučuje, nemá náhled ani report. **[kód]**

## 2. Záznam (`postcards[]`)

| Pole | Typ a výchozí hodnota | Poznámka |
| --- | --- | --- |
| `id` | text `P` + 6 číslic | Uvolněná čísla se v 1.7.0 znovu použijí. Přípustný je i jiný text |
| `title`, `city`, `germanName`, `country`, `notes` | text, `""` | |
| `year` | **text**, `""` | Například „cca 1912“. Číslo 1.7.0 zahodí **[běh]** |
| `category` | `pre1945`, `communist`, `post1989`, `other`, `""` | Neznámý text se zachová **[běh]** |
| `documentType` | `postcard`, `correspondenceCard`, `letter`, `photograph`, `invoice` | Neznámý typ se změní na `postcard` **[běh]** |
| `documentDetails` | objekt, `{}` | Neznámá pole i skryté údaje jiných typů se zachovají **[běh]** |
| `components` | seznam, viz kapitola 3 | |
| `tags` | seznam textů | Ořez mezer, beze změny velikosti písmen a duplicit. Starší text se dělí čárkou **[běh]** |
| `label` | objekt nebo `null` | Stav tisku štítku `{status:"printed", printedAt}` |
| `imageFront`, `imageBack` | text, `""` | Starší vložená data |
| `image{Front,Back}Key`, `…ThumbKey` | text, `""` | Klíče IndexedDB, obvykle `P000001_front` |
| `image{Front,Back}FileName` | text, `""` | Název souboru ve složce |
| `image{Front,Back}OriginalName` | text nebo `null` | Název při prvním nahrání |
| `image{Front,Back}RelativePath` | text, `""` | Cesta od připojené složky, oddělovač `/` |
| `needsFileLink` | logická | Odvozeno: klíč bez relativní cesty |
| `wishlist` | logická, `false` | „Získané“ změní jen tento příznak |
| `wishlistNote`, `wishlistSourceUrl` | text, `""` | Po získání zůstávají |
| `location` | `label, countryCode, region, city, latitude, longitude, accuracy`, vše `null` | `countryCode` obsahuje volný text země. Neznámá pole 1.7.0 zahodí **[běh]** |
| `viewHeading` | číslo 0–360 nebo `null` | |
| `viewFov`, `viewRange` | 30–120 a 0–5000 m | `null` se při importu změní na **30 a 0**, chybějící pole se směrem na 60 a 800 **[běh]** |
| `hasStamp`, `isFilled`, `isPostmarked` | logická, `false` | Přijme i `"true"`, `1` |
| `isPosted` | `true`, `false`, `null` | `null` znamená neznámo |
| `sentDate` | text nebo `null` | Nezávislé na `documentDetails.sentDate` |
| `createdAt`, `updatedAt` | text ISO 8601 | |

Navíc se do souboru mohou dostat pomocná pole `hasFrontImage` a `hasBackImage`. Starší soubory mohou mít `uid`, `name`, `imageFrontSize` a `documentDetails.issuer` (převádí se na `issuerCompany`, původní pole zůstává **[běh]**).

### Pole podle typu (`documentDetails`)

| Typ | Pole | Poštovní část / směr / místo |
| --- | --- | --- |
| postcard | žádná | ano / ano / ano |
| correspondenceCard | `sender, recipient, sentFrom, sentDate, messageText` | ano / ne / ne |
| letter | předchozí a `pageCount, envelopeIncluded, backNote` | ano / ne / ne |
| photograph | `photographerOrStudio, photoPlace, technique, originality, sceneDescription, depictedPeople, backNote` | ne / ne / ano |
| invoice | `issuerCompany, recipient, invoiceNumber, issueDate, dueDate, currency, amountText, subject, paymentStatus, companyStamp, companySignature` | ne / ne / ne |

`originality`: `unknown`, `original`, `reproduction`. `paymentStatus`: `unknown`, `paid`, `unpaid`.

## 3. Součásti a strany

`components[]` = `{id, componentType, label, order, pages[]}`, `pages[]` = `{id, pageLabel, pageOrder, imageSlot, image, imageKey, imageThumbKey, fileName}`.

- První je vždy `mainDocument`. Jeho název, pořadí a u výchozích stran také název, pořadí a `imageSlot` přepíše schéma typu **[běh]**. Strana, která odkazovala na druhý obrázek, tak může začít ukazovat na první. Ostatní součásti se řadí podle `order`.
- Další typy: `envelope`, `postalReceipt`, `attachment`, `insert`, `detailScan`. Neznámý typ se změní na `attachment` **[běh]**.
- `imageSlot` `imageFront` nebo `imageBack` odkazuje na obrázky záznamu. Prázdný znamená vlastní obrázek strany.
- **Vlastní obrázek strany nemá relativní cestu.** Originál je jen v IndexedDB, známe pouze jeho název.
- Neznámá pole součástí i stran 1.7.0 zachová **[běh]**. Nové `relativePath` na straně proto přežije i cestu zpět do 1.7.0.

## 4. Ostatní sekce

| Sekce | Kontrakt |
| --- | --- |
| `collections[]` | `{id:"col_…", code:"S0001", name, description, createdAt, updatedAt, coverPostcardId, postcardIds[]}`. Časy jsou **milisekundy**, nikoli ISO. Pořadí `postcardIds` je ruční pořadí, záznam může být ve více kolekcích. Neznámá pole, duplicity a neplatné odkazy 1.7.0 zahodí **[běh]** |
| `tagStyles` | `{štítek: {color, textColor, borderColor, textShadowColor, icon}}`. Může popisovat i nepoužitý štítek |
| `meta` | `{postalStatusMigrated, nextCollectionCodeNumber, …}`, neznámá pole se zachovají **[běh]** |
| `projectSettings` | `{version:1, …}`, neznámá pole se zachovají **[běh]** |
| `printSettings` | `{version:1, labels{…mm}, typography{id,city,de}}`. Neznámá pole se zahodí, hodnoty mimo rozsah upraví **[běh]** |
| `placeDictionary` | `{version:1, items[{id,cz,de,aliases[]}], ignoredWarnings[]}`. Položka bez češtiny nebo němčiny se zahodí **[běh]** |
| neznámá kořenová sekce | Zahodí se **[běh]** |

Mimo export zůstávají nastavení prohlížeče: motiv, velikost karet, řazení, šířka panelu, přepínač relativních cest a přístup ke složce.

## 5. Kde data ztrácí sama verze 1.7.0

Ověřeno během na `edge-cases.json`, výstup v [expected](expected/edge-cases.1.7.0.json):

1. Druhý záznam se stejným ID zmizí, uživatel dostane jen zprávu v konzoli.
2. Záznam bez ID nebo s číselným ID dostane nové ID podle **dosud otevřené** sbírky. Pokud ho v souboru už má jiný záznam, vyřadí se ten pravý. Ve fixture tak zmizely „Číselné ID“ a „Kolize s generovaným ID“. Kolekce, která na druhý z nich odkazovala, od té chvíle ukazuje na jiný záznam.
3. Číselný rok nebo číselná poznámka se změní na prázdný text.
4. Položka, která není objektem, se změní na prázdný záznam.
5. Neznámá pole záznamu, místa, kolekce, tisku a slovníku zmizí.

Nový import proto **nesmí kopírovat normalizaci 1.7.0**. Musí číst původní soubor a problémy hlásit.

## 6. Obrázky a životní cyklus

| Věc | Uložení | Nahraditelnost |
| --- | --- | --- |
| Originál ve složce | Připojená složka, relativní cesta | **Nenahraditelný** |
| Originál jen v prohlížeči | IndexedDB `postcard-images` pod klíčem | **Nenahraditelný**, pokud uživatel nemá zdrojový soubor. Smazání dat prohlížeče ho zničí |
| Obrázek strany součásti | Jen IndexedDB `P…_<součást>_<strana>` | **Nenahraditelný**, stejně |
| Náhled | IndexedDB `…-thumb`, JPEG do 480 px | Regenerovatelný |
| `needsFileLink`, `hasFrontImage`, klíče | Katalog | Odvozené |

- **Sdílené klíče.** Obrázek nahraný do ještě neuloženého záznamu dostane klíč `-imageFront` nebo `-imageBack`, strana součásti klíč začínající `__draft__`. Další takový záznam obrázek v databázi přepíše a oba záznamy pak ukazují na stejný klíč. Klíč tedy nedokazuje, že obrázek patří k záznamu. **[kód]**
- **Přejmenování originálů.** Po uložení 1.7.0 bez dotazu přejmenuje soubory v připojené složce podle vzoru `id_město_země_kategorie_strana`. Vytvoří kopii a původní soubor smaže, operace není atomická. **[kód]**
- **Smazání záznamu** odstraní klíče přední a zadní strany. Obrázky součástí v databázi a soubory ve složce zůstanou. Protože se ID znovu používají, může osiřelý klíč připadnout novému záznamu. **[kód]**
- **Cesty.** 1.7.0 jen sjednotí lomítka, před únikem ze složky ji chrání prohlížeč. Nativní aplikace tuto ochranu nemá a musí cesty kontrolovat sama.
- **Párování** hledá soubor podle názvu. Při stejném názvu ve dvou podsložkách „Obnovit obrázky“ vezme první nález. **[kód]**

## 7. Pokrytí požadavků AR-DAT

Roadmapa uvádí požadavky po skupinách, zde jsou rozepsané v pořadí textu.

| ID | Požadavek | Zjištění | Návrh | Důkaz |
| --- | --- | --- | --- | --- |
| 01 | Import JSON 1.7.0 | Objekt i holý seznam, bez verze | Rozpoznání podle struktury | `typical`, `legacy-array` |
| 02 | Úplné mapování polí | Kapitoly 2 až 4 | Původní hodnoty beze změny, typovaný pohled nad nimi | E2 |
| 03 | Zachování ID | 1.7.0 ID přiděluje chybně | Platné a jedinečné přesně zachovat. Ostatním deterministické migrační ID, původní hodnota i typ zůstává | `DocumentTests` |
| 04 | Relativní vazby | Jen přední a zadní strana | Zachovat beze změny, nejasné vazby jako konflikt. Doplnění cesty stranám součástí patří do AR-05 | `DocumentTests` |
| 05 | Originály | Část může být jen v prohlížeči | Inventura složky, export z prohlížeče, konkordance podle otisků | `MediaTests`, `browser.test.js` |
| 06 | Unicode | Bez úprav, NFC a NFD jsou pro Windows různé soubory | Text neměnit, hledat i podle normalizovaného názvu | E3 |
| 07 | Bezpečné cesty | 1.7.0 nekontroluje | Textová kontrola a otevření přes handle bez následování odkazů | `PathTests`, `paths.json` |
| 08 | Report importu | Neexistuje | Analýza bez zápisu, číslo plánu, uložený report | `ImportTests` |
| 09 | Neměnný originál | Autosave soubor přepisuje | Zdroj otevřít jen pro čtení, ověřit SHA-256 před a po, uložit kopii | `ImportTests` |
| 10 | Zpětný export | 1.7.0 výsledek přečte | Samostatná akce do nového souboru, předem výpis ztrát a souhlas | `LegacyTests` |
| 11 | Verzování | Neexistuje | Vlastní obálka se `schemaVersion`, novější verze odmítnuta | `DocumentTests` |
| 12 | Neznámá pole | 1.7.0 zčásti zahazuje | Zachovat vše | `DocumentTests` |
| 13 | Kořenové sekce | Sedm sekcí | Zachovat včetně neznámých | `edge-cases` |
| 14 | Typy dokumentů | Všech pět ověřeno v kódu | Neznámý typ zachovat a zobrazit obecně | `typical`, E1 |
| 15 | Součásti a strany | Kapitola 3 | Zachovat včetně pořadí | `typical` |
| 16 | Připojení složky | Přes prohlížeč | Kořen složky jako místní nastavení počítače, mimo zálohu. V AR-03 parametr příkazu | `MediaTests`, `BackupTests` |
| 17 | Náhledy | Regenerovatelné | Místní mezipaměť mimo zálohu | AR-06 |
| 18 | GPS a směr | `null` se mění na 30 a 0 | Zachovat, dosah 0 bez směru chápat jako nenastavený | E1 |
| 19 | Tisk | `printSettings`, `label` | Zachovat | `typical` |
| 20 | Sémantický round-trip | Není zaručen ani v 1.7.0 | Nativní formát: přesné složení zdroje. Export pro 1.7.0: vypsané ztráty | `DocumentTests`, `LegacyTests` |
| 21 | Uložení a záloha | Soubor JSON uživatele | Plochá složka `managed/catalogs` se seznamem katalogů, v záloze Backup V2 bajt po bajtu i s původním exportem. [AR-07a](../../docs/ARCHIVIST_AR07A.md#4-uspořádání-dat) | `BackupTests` |

Na syntetických datech jsou požadavky prověřené. **Bezeztrátovost skutečného katalogu ověřena není.**
