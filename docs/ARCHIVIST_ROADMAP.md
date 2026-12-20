# Heritage (dříve Archivist) – migrační plán

**Modul je vydaný jako Heritage 1.0.0 (20. 12. 2026), viz [AR-09](ARCHIVIST_AR09.md).** Text níže zachycuje průběh etap pod původním názvem.

Stav 20. 12. 2026: AR-00 až AR-02 a opravy po review dokončeny, viz [audit](ARCHIVIST_AUDIT.md). [AR-03](ARCHIVIST_AR03.md) (izolovaná migrační vrstva), [AR-04](ARCHIVIST_AR04.md) (první nativní modul), [AR-05a](ARCHIVIST_AR05A.md) (galerie, hledání a editor), [AR-05b](ARCHIVIST_AR05B.md) (kolekce, Wishlist, štítky, místa a hromadné úpravy; review opravy uzavřeny), [AR-05c](ARCHIVIST_AR05C.md) (statistiky katalogu a prokliky; review opravy RV-01 uzavřeny), [AR-06a](ARCHIVIST_AR06A.md) (obrazová vrstva, náhledy, prohlížeč, diagnostika a schválené rozhodnutí R3; uzavřena nezávislým verdiktem **GO** včetně REVIEW-FIX-02), [AR-06b](ARCHIVIST_AR06B.md) (nativní mapa katalogu, výseč směru pohledu, editor GPS polohy a směru) a [AR-06c](ARCHIVIST_AR06C.md) (tisk štítků a záznamů, stav „vytištěno“) jsou hotové na syntetických datech na větvi `feature/archivist-audit`. Skutečný export je jen analyzovaný pro čtení, převedený není, viz [stav R5](#stav-r5). AR-06b má **CONDITIONAL GO** a její poslední nález RV-03 uzavřelo nezávislé review AR-06c. AR-06c po prvním review (NO-GO) má nálezy RV-01 až RV-03 opravené; čeká na opakované review a fyzické přeměření zkušební strany. [AR-07a](ARCHIVIST_AR07A.md) (katalogy v Backup V2) je uzavřená nezávislým **GO**, [AR-07b](ARCHIVIST_AR07B.md) (verzovaná záloha originálů) má po prvním review opravené nálezy RV-01 až RV-04. [AR-08](ARCHIVIST_AR08.md) (závěrečná kvalifikace) je hotová s autorským **CONDITIONAL GO**. Závěrečné nezávislé review našlo tři nálezy v záloze a obnově médií; jsou [opravené](ARCHIVIST_AR08.md#12-ar-09-review-fix) a čekají na nezávislé ověření. AR-09 schválená není, v `main` je jen neaktivní karta. Priorita neurčena.

## Referenční aplikace

[PostcardCollector 1.7.0](https://github.com/Boomhomer/Archivist/tree/fd444d55fcd99ce651bce45f0a8c3390479b8642) je samostatná webová aplikace, referenční pracovní zdroje, nikoli původní distribuční ZIP. README uvádí Node.js lokální server, origin-dependent úložiště prohlížeče, import vlastního JSON a Leaflet z CDN. Skutečné katalogy, obrázky a zálohy nejsou v Git. [Changelog](https://github.com/Boomhomer/Archivist/blob/fd444d55fcd99ce651bce45f0a8c3390479b8642/Changelog.md) popisuje galerii, sbírky, filtry, mapy, slovník míst, statistiky, typově adaptivní detail, součásti a strany dokumentů a Wishlist včetně zdroje a poznámky. Při označení za získané se zdroj a poznámka zachovají.

## Cíl a hranice

Přenést stávající funkce do nativního modulu C#/.NET/WinForms v RadimNexusu; nejprve funkční parita, nikoli nové funkce. Původní aplikace zůstane provozní referencí. ID placeholderu Archivist; finální datové a integrační kontrakty až po auditu. Nezavádět nový runtime ani databázi bez odůvodnění. Zohlednit [Backup V2](BACKUP_FORMAT_V2.md) a [designový standard](MODULE_DESIGN_GUIDELINES.md).

## Požadavky na kompatibilitu katalogu (podklad pro audit)

- AR-DAT-01–03: import existujícího JSON 1.7.0, úplné mapování polí, zachování ID.
- AR-DAT-04–07: zachování relativních vazeb a originálů obrázků, Unicode, validace a bezpečné vyhodnocení cest.
- AR-DAT-08–12: report importu, ochrana nezměněného originálu, požadovaný zpětný export kompatibilní s 1.7.0, verzování a zachování neznámých polí. Přesné hranice zpětné kompatibility ověřit.
- AR-DAT-13–16: zachovat kořenové sekce katalogu, typy dokumentů, hierarchii součástí/stran a možnost připojit existující adresář obrázků.
- AR-DAT-17–20: regenerovatelné náhledy, GPS a směr pohledu, styly/parametry tisku a sémantický round-trip.
- Doménový model navrhovat jako obecnou katalogovou položku, nikoli pouze pohlednici. Typy z referenčního changelogu: postcard, correspondenceCard, photograph, invoice, letter. Zachovat i typově specifická skrytá metadata, Wishlist, vazby na kolekce a tagy.
- Soukromý katalog uživatele a originály obrázků neukládat do Git. Pro kvalifikaci připravit syntetické fixtures a místně ověřit reprezentativní skutečný export. Přesná struktura, normalizace, chybějící soubory a kompatibilita vyžadují audit zdrojů a dat; toto není ověřený importní kontrakt.

## Návrh etap

| Blok | Obsah | Stav 20. 12. 2026 |
| --- | --- | --- |
| AR-00 | Referenční repo připraveno; připnout ověřený commit a inventář zdrojů. | Hotovo |
| AR-01 | Audit JS, persistence, datového kontraktu, obrazových vazeb, map a tisku; baseline funkční parity. | Hotovo, nálezy review uzavřeny |
| AR-02 | Cílová architektura, reuse, storage, licence a rizika. | Hotovo. R1 (katalog v JSON) a R2 (originály ve vlastní složce) uzavřené vydáním 1.0.0 |
| AR-03 | Datový model, import/export 1.7.0, nedestruktivní migrace a round-trip fixtures. | Hotovo na syntetických datech, nálezy review uzavřeny |
| AR-04 | Nativní modul a registrace Shellu na pracovní větvi. | Hotovo na syntetických datech, nálezy review uzavřeny |
| AR-05 | Funkční port katalogu, sbírek, filtrů, detailu, Wishlistu, míst, statistik a ostatních auditovaných funkcí. | Hotovo na syntetických datech (AR-05a, AR-05b i AR-05c včetně uzavřených review oprav) |
| AR-06 | UI, obrazové náhledy, mapy a tisk podle výsledku auditu. | AR-06a uzavřena nezávislým verdiktem **GO** (včetně REVIEW-FIX-02 a schváleného R3). AR-06b (mapa, výseč, editor GPS a směru) **CONDITIONAL GO**, poslední nález RV-03 uzavřen nezávislým review. AR-06c (tisk P-43 až P-46) hotova na syntetických datech včetně REVIEW-FIX; závěrečné statické review v [AR-09](ARCHIVIST_AR09.md#5-statické-review-tisku-ar-06c), fyzické měření NOT RUN |
| AR-07 | Nastavení, Backup V2 a bezpečná obnova dat i médií. | AR-07a (katalog v Backup V2, nastavení, otisk pro párování) **uzavřena nezávislým GO** včetně nálezů [RV-01 až RV-04](ARCHIVIST_AR07A.md). [AR-07b](ARCHIVIST_AR07B.md) (verzovaná záloha a obnova originálů, režim B) **hotova na syntetických datech**, nálezy prvního i závěrečného review opravené a uzavřené (GO pro AR-09). Zkouška na skutečném NAS NOT RUN |
| AR-08 | Parita, kompatibilita, výkon, vizuální a bezpečnostní kvalifikace. | [Hotova na syntetických datech](ARCHIVIST_AR08.md), opravy AR08-RV-01 až RV-03 uzavřené (GO pro AR-09) |
| AR-09 | Integrace a vydání po samostatném schválení. | **Vydáno 20. 12. 2026** jako [Heritage 1.0.0](ARCHIVIST_AR09.md) |

Upřesněné členění AR-03 až AR-09 s akceptací, závislostmi a náročností je [návrhem v auditu](ARCHIVIST_AUDIT.md#11-upravený-plán-ar-03-až-ar-09). Platí až po schválení.

## Stav R5

Uživatel 19. 12. 2026 povolil místní analýzu skutečného exportu 1.7.0 jen pro čtení. Proběhla nástrojem `migration/archivist/cli` bez kroku `apply`, export ani obrázky se nezměnily.

| Oblast | Výsledek |
| --- | --- |
| Záznamy, kolekce, slovník míst | 500, 4, 19. Vše aktivní, nic v karanténě ani odmítnuté |
| Bezeztrátovost, konflikty, nálezy | ano, 0, 0 |
| Strany s obrázkem v katalogu | 536 |
| Nalezeno na uvedené cestě | 513 |
| Nalezeno jen podle názvu v jiné složce | 20, z toho 17 kvůli jedné přejmenované složce |
| Více shod podle názvu | 0 |
| Bez nalezeného souboru | 3, z toho 2 jen s klíčem náhledu |
| Obrázky ve složce bez vazby | 122, z toho 20 jsou shody podle názvu výše. Dalších 47 souborů nejsou obrázky |

„Nalezeno“ znamená soubor s hlavičkou obrázku, dekódování ověřeno nebylo. Úložiště prohlížeče se nezkoumalo, proto nástroj nevydává žádnou stranu za prokazatelně chybějící.

**Návrh autora:** data katalogu převod neblokují a R5 lze uzavřít. Před ostrým převodem opravit nebo vědomě přijmout 23 nevyřešených stran a analýzu zopakovat. **Uzavřeno vydáním 1.0.0 jen v analytické části;** 23 vazeb se řeší až při samostatně schválené migraci.

## Stav předání

Hotova je neaktivní karta v `main` (commit `0c0da6aa54f53890c6178f519fd42f8d13123015`, [záznam karet](RADIMNEXUS.md#rozšíření-sekce-připravujeme--11-12-2026)), audit AR-01 a návrh AR-02 na `feature/archivist-audit`. Podrobnosti, testy, omezení a otevřená rozhodnutí R1 až R5 jsou v [předání auditu](ARCHIVIST_AUDIT.md#stav-předání).

AR-03 je předaná v [samostatném reportu](ARCHIVIST_AR03.md#stav-předání), AR-04 [ve svém](ARCHIVIST_AR04.md#stav-předání), stejně [AR-05a](ARCHIVIST_AR05A.md#stav-předání), [AR-05b](ARCHIVIST_AR05B.md#stav-předání), [AR-05c](ARCHIVIST_AR05C.md#6-izolovaný-kandidát-a-stav-předání-ar-05c-06), [AR-06a](ARCHIVIST_AR06A.md#6-izolovaný-kandidát-a-stav-předání-ar-06a-10) (nezávislé **GO**), [AR-06b](ARCHIVIST_AR06B.md#7-autorský-verdikt), [AR-06c](ARCHIVIST_AR06C.md#stav-předání), [AR-07a](ARCHIVIST_AR07A.md#stav-předání) (nezávislé **GO**), [AR-07b](ARCHIVIST_AR07B.md#stav-předání) a [AR-08](ARCHIVIST_AR08.md#stav-předání).

Skutečný export je analyzovaný bez převodu, výsledky a zbývající kroky shrnuje [stav R5](#stav-r5). Podrobnosti zůstávají jen mimo repozitář. Rozhodnutí R3 je schváleno a implementováno v AR-06a. R4 je schváleno (výchozí režim C, jen katalog; volitelný režim B, katalog a média) a je implementované celé: katalogová část v AR-07a, záloha médií v AR-07b. R1, R2 a analytická část R5 jsou [uzavřené vydáním 1.0.0](ARCHIVIST_AR09.md#4-uzavření-rozsahu). Ostrá migrace se bez samostatného souhlasu nezahajuje.
