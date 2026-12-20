# Archivist – audit a návrh architektury (AR-00 až AR-02)

Stav 19. 12. 2026, větev `feature/archivist-audit`. **Jde o návrh ke schválení, ne o schválenou implementaci.** Produkční kód, Shell, verze ani `artifacts/current` se nezměnily.

Dokument je určen uživateli k rozhodnutí, nezávislému review a autorovi AR-03. Přílohy: [matice parity](../migration/archivist/PARITY.md), [datový kontrakt](../migration/archivist/DATA_CONTRACT.md), [fixtures, nástroje a reprodukce](../migration/archivist/README.md).

> **Opravy z 19. 12. 2026 po nezávislém review (AR-REVIEW).** Původní text níže zůstává jako záznam. Platí [výsledek AR-03](ARCHIVIST_AR03.md).
>
> - **Kapitola 9, opakované ID:** pravidlo „odkazy kolekcí patří prvnímu výskytu“ neplatí. Nejasná vazba se nevybírá, vznikne konflikt. Číselné a chybějící ID dostane deterministické migrační ID, ne další číslo řady.
> - **Kapitola 9, schéma obálky:** platí tvar z AR-03, kapitola 4. Položka `setAside` nese i druh, sekci a původní hodnotu.
> - **Kapitola 6, E2:** načtení všech 18 záznamů v 1.7.0 dokazuje, že se neztratil záznam, ne že se neztratila hodnota. Bezeztrátový je jen nativní formát.
> - **Kapitola 6, E3 a kapitola 9, bezpečná cesta:** textová kontrola nestačí. Platí otevření přes handle, AR-03, kapitola 8.
> - **Kapitola 10, výchozí automatika:** „denně, 10 záloh, 25 GB“ je chyba. Tento plán platí pro konfiguraci bez velkých dat. Kompletní záloha běží po 14 dnech, drží 3 zálohy a 30 GiB, sbírka 2,5 GB by tedy zabrala asi 7,5 GB. Limit 64 souborů je v obnově, ne ve formátu.
> - **Kapitola 10, zrcadlo:** prostá kopie bez mazání není rovnocenná verzované záloze. Nový podklad pro R4 je v AR-03, kapitola 11.
>
> **Doplněno 20. 12. 2026.** R4 je schváleno: výchozí je režim C (jen katalog přes Backup V2), volitelně režim B (katalog a média do samostatného verzovaného úložiště). Prosté zrcadlo se nepoužije. Limity Backup V2 jsou znovu ověřené v kódu a katalogová část je hotová, viz [AR-07a](ARCHIVIST_AR07A.md).

## 1. Závěr

- **Převod je proveditelný bez nového runtime a bez nové databáze.** Doporučuji nativní modul s katalogem v jednom JSON dokumentu a s obrázky v připojené složce uživatele.
- **Největší riziko jsou obrázky, ne katalog.** Export JSON obrázky neobsahuje. Obrázky uložené jen v prohlížeči se s ním nepřenesou a u stran součástí (například obálky dopisu) to platí vždy.
- **Import nesmí kopírovat chování verze 1.7.0.** Ta při importu za určitých okolností tiše zahodí celý záznam, číselný rok i neznámá pole.
- **Celou sbírku dnešní Backup V2 zálohovat neumí.** Katalog ano. Pro obrázky navrhuji samostatné přírůstkové zrcadlo.
- **Verdikt autora: CONDITIONAL GO.** Podmínky jsou v kapitole 12.

Skutečný katalog nebyl k dispozici. Všechna měření a testy proběhly na smyšlených datech.

## 2. AR-00 – ověření vstupů

| Vstup | Výsledek |
| --- | --- |
| Reference | `Boomhomer/Archivist`, jediná větev `main`, její konec je přímo `fd444d55fcd99ce651bce45f0a8c3390479b8642`. Žádná odchylka ani značky |
| Verze | `APP_VERSION = "1.7.0"` v `src/core/state.js` |
| Inventář | 31 559 řádků v JS, HTML a CSS, z toho 8 059 řádků CSS. Žádné testy, žádný skutečný export |
| Licence | Repozitář nemá soubor LICENSE. Jde o vlastní projekt uživatele |
| RadimHub | Větev vytvořena z `main` na `cb4ef957`, shodné se vzdálenou větví |
| RH-ID | Poslední přidělené je RH-081, podle [roadmapy](ROADMAP.md) je volné RH-082. **Nic nepřiděleno**, navrhuji přidělit se schválením AR-03 |

Referenční repozitář se nezměnil. Zdroje byly čteny z kopie mimo RadimHub. Kód datových cest, obrázků, filtrů, detailu a kolekcí byl přečten celý nebo z velké části. Jen zběžně byly projity styly, parser písem, generátor PDF, který není dostupný z UI, a vykreslování přehledu statistik.

## 3. AR-01 – co aplikace umí

[Matice](../migration/archivist/PARITY.md) má 49 položek: 47 existujících, 1 částečnou a 1, která se nemá přenášet. Pokrývá galerii, filtry, detail, součásti, hromadné úpravy, kolekce, Wishlist, štítky, slovník míst, statistiky, mapu, obrázky, tisk a výměnu dat. Matice také odděluje kód, ke kterému se z UI nelze dostat.

Zjištění, která mění dosavadní představu:

- **Součásti dokumentů jsou funkce částečná.** Přidat je lze, odebrat, přejmenovat ani přeřadit ne.
- **Hledání neprochází odesílatele, příjemce ani text dopisu.**
- **Aplikace sama přejmenovává originály** v připojené složce po uložení záznamu.
- **PDF štítků, založení prázdné sbírky a vrstva všech výsečí** jsou jen nedosažitelný kód.

## 4. AR-01 – provoz, závislosti a bezpečnost

**Architektura.** Přibližně 50 skriptů bez sestavení sdílí jeden globální prostor. Node server používá jen standardní knihovnu a pouze vydává soubory na `127.0.0.1:8000`. Veškerá data drží prohlížeč.

| Uložení | Obsah | Riziko |
| --- | --- | --- |
| `localStorage` | Celý katalog, nastavení | Kvóta kolem 5 milionů znaků. Syntetický záznam má zhruba 1 700 znaků, strop je tedy **orientačně 3 000 záznamů**. Po překročení zápis selže, chyba je jen v konzoli a aplikace ukáže uloženo |
| IndexedDB `postcard-images` | Originály a náhledy | Smazání dat prohlížeče je zničí |
| IndexedDB `postcard-settings` | Přístup ke složce, automatické ukládání | Snímek sbírky se zapisuje, ale nikdy nečte |
| Soubor JSON | Volitelné automatické ukládání | Jediná záloha katalogu. Přepisuje se přímo |

Data patří k adrese `http://localhost:8000`. Jiný port, jiný prohlížeč nebo otevření souboru napřímo ukáže prázdnou sbírku. Přístup ke složce funguje jen v prohlížečích Chrome a Edge.

**Vnější služby.** Leaflet 1.9.4 z `unpkg.com` (BSD-2) a dlaždice OpenStreetMap (data ODbL). Geokódování, telemetrie ani jiné volání sítě v kódu není. Bez internetu funguje vše kromě map.

**Bezpečnost.** Pro místní použití jedním uživatelem není důvod k poplachu:

- Leaflet se načítá bez kontroly otisku. Podvržený skript by měl přístup k celé sbírce.
- Server vydá cokoli ze své složky, tedy i katalog, pokud ho tam uživatel uloží. Dosažitelný je jen z tohoto počítače, únik přes cestu je ošetřen.
- Dlaždice map prozradí provozovateli zobrazenou oblast.
- Vypisované texty se ošetřují a odkazy Wishlistu povolují jen `http` a `https`.

**Původ podkladů.** Ikony známky, razítka a adresy nemají uvedený původ. Nativní modul je nepřevezme, nakreslí vlastní.

## 5. AR-01 – data a obrázky

Úplný popis je v [datovém kontraktu](../migration/archivist/DATA_CONTRACT.md) včetně rozpisu AR-DAT-01 až 20. Pět typů z changelogu (`postcard`, `correspondenceCard`, `photograph`, `invoice`, `letter`) odpovídá kódu.

Pro migraci je podstatné:

1. **Soubor nenese verzi.** Formát se pozná jen podle struktury.
2. **Originály jsou ve dvou místech.** Část ve složce s relativní cestou, část jen v prohlížeči. Poměr u skutečné sbírky neznáme.
3. **Klíč obrázku není důkaz vazby.** Nový záznam před prvním uložením používá společný klíč, takže dva záznamy mohou odkazovat na stejný obrázek v databázi.
4. **Uvolněná ID se znovu používají.** Osiřelý obrázek tak může připadnout jinému záznamu.

## 6. Experimenty

| ID | Otázka | Výsledek |
| --- | --- | --- |
| E1 | Jak se 1.7.0 skutečně chová? | Původní kód spuštěn v Node. Typický katalog vrátí **bajtově shodný**. Z 18 platných záznamů problémového souboru zůstane 15: tři zahodí, dva z nich kvůli vlastnímu číslování. Dvě neplatné položky změní na prázdné záznamy. Kolekce pak odkazuje na jiný záznam |
| E2 | Lze katalog v C# načíst a uložit beze ztráty? | Ano. Nezměněný dokument je sémanticky shodný včetně neznámých polí. Po importu s opravou ID a jedné úpravě se liší jen úprava a ohlášená ID. Verze 1.7.0 výsledek přečte se všemi 18 platnými záznamy. Striktně typovaný model problémový soubor odmítl |
| E3 | Jsou cesty bezpečné? | Všech 33 vzorků vyhodnoceno správně. Spojení složek (junction) mimo kořen odhaleno. Soubor s rozloženou diakritikou (NFD) se podle složeného názvu nenajde, podle normalizovaného ano |
| E4 | JSON, nebo SQLite? | Tabulka níže |
| E5 | Kolik stojí kontrola médií? | 1 000 souborů, 488 MiB: seznam s velikostí a časem 2,6 ms, SHA-256 všeho 0,86 s |

| E4, medián z 5 běhů | 3 000 záznamů (8,0 MiB) | 10 000 záznamů (26,8 MiB) |
| --- | ---: | ---: |
| JSON: načtení | 171 ms | 341 ms |
| JSON: úprava a bezpečný zápis celku | 127 ms | 206 ms (nejhůř 488) |
| JSON: paměť otevřeného katalogu | 32 MiB | 108 MiB |
| Hledání ve všech záznamech v paměti | 0,1 ms | 0,2 ms |
| SQLite: úprava jednoho záznamu | 0,8 ms | 0,8 ms |
| SQLite: načtení všeho | 72 ms | 231 ms |

**Meze.** Měřeno na jednom počítači, soubory byly v mezipaměti disku, jde tedy o řádové hodnoty. E1 nahrazuje prohlížeč zástupnými funkcemi a neověřuje UI ani práci s obrázky. Výkon náhledů a map změřen není. Nic z toho nedokazuje bezeztrátovost skutečného katalogu.

## 7. AR-02 – cílová architektura

```text
Modules\Archivist\
  managed\catalog\          zálohováno, obnova výměnou celé složky
    catalog.json            katalog v obálce schématu 1
    imported.json           bajtová kopie posledního importovaného souboru
    media-index.json        relativní cesta, velikost, čas, SHA-256
  settings.json             místní: kořen médií, zobrazení, zrcadlo
  thumbs\                   místní mezipaměť náhledů, kdykoli smazatelná
<složka uživatele>\...      originály, Archivist je bez pokynu nemění
```

Projekt `src/Modules/Archivist`, třída `ArchivistModule : IModule, IModuleWorkspaceClose`, ID `Archivist`. Uvnitř tři části: data (katalog, import, export), média (cesty, index, náhledy) a UI. Žádná nová sdílená knihovna.

### Technologie

| Varianta | Pro | Proti | Závěr |
| --- | --- | --- | --- |
| **Nativní C#/WinForms** | Standard modulů, zálohy, žádný prohlížeč | Nutno znovu napsat UI | **Doporučeno** |
| WebView2 s původním JS | Rychlé zobrazení původního UI | Nový runtime, data dál vázaná na prohlížeč, cizí vzhled, obcházení Backup V2 | Zamítnout |
| Nativní modul, WebView2 jen pro mapu | Hotový Leaflet | Nový runtime kvůli jedné obrazovce | Záloha, pokud vlastní mapa neuspěje |

### Úložiště katalogu

| Varianta | Integrita | Změna | Hledání | Záloha | Složitost |
| --- | --- | --- | --- | --- | --- |
| **Jeden JSON dokument** | Bezpečná výměna souboru, kontrola revize | Celý soubor, 0,1–0,5 s na pozadí | V paměti, okamžité | Hotový vzor Mastermindu | Nízká |
| SQLite | Transakce | Pod 1 ms | Index, zde zbytečný | Dosud žádný adaptér pro celou DB, nutná nová kvalifikace | Střední |
| Soubor na záznam | Nutná vlastní transakce přes více souborů | Malá | V paměti | Nejvýš 64 souborů ve spravované složce | Vysoká |

**Doporučuji jeden JSON.** Sbírka se celá vejde do paměti a formát zůstává čitelný. K SQLite přejít, až katalog překročí 10 000 záznamů nebo uložení reálně přesáhne 1 sekundu. Rozhraní úložiště proto nechat úzké: načíst, uložit, revize.

### Reuse

| Potřeba | Existující kód |
| --- | --- |
| Bezpečný zápis, zámek, kontrola revize | `DocumentFile` |
| Automatické ukládání a blokace zápisu při chybě | Vzor `MemoirStore` |
| Záloha a obnova spravované složky | Vzor `MastermindTransfer`, `BinaryBackupSnapshot`, `ICollectionTransactionTarget` |
| Náhledy a orientace | `RadimHub.ImageProcessing` (JPEG, PNG, WebP, AVIF, TIFF, BMP, GIF) |
| Ovládací prvky, motivy, dělič | `RadimHub.Controls`, `VisualIdentity` |
| Profily | **Nepoužít.** Parametry tisku jsou součást katalogu 1.7.0 a uživatelských sad je zatím jediná |

Nově vznikne galerie s virtuálním vykreslováním, mapa, tisk štítků a doménová logika. Nový balíček NuGet potřeba není.

## 8. AR-02 – katalogový model

`CatalogItem` je obecný záznam s typem, údaji podle typu, součástmi, štítky, polohou a obrázky. Drží **původní JSON objekt** a nad ním typované vlastnosti. Zapisuje se jen to, co uživatel změnil. Neznámý typ se zobrazí obecně a zachová se.

Důvod je E2: striktně typovaný model skončí na prvním číselném ID. Převod hodnot při načtení by naopak ztratil původní data stejně jako 1.7.0.

Dvě záměrné odchylky od 1.7.0: uvolněné ID se znovu nepřidělí a import nic tiše nezahodí.

### Motiv – Edice – Exemplář

| Hledisko | Zjištění |
| --- | --- |
| Data | 1.7.0 zná jen ploché záznamy. Žádné pole neurčuje stejný motiv ani vydání |
| Odvození | Z názvu, místa a roku nelze spolehlivě určit. Vznikly by smyšlené vazby |
| Přínos | Skutečný jen u více exemplářů téže pohlednice. Pro faktury a dopisy nemá smysl |
| Zpětný export | 1.7.0 by vazbu na záznamu zahodila |

**Doporučuji nezavádět.** Pokud později vznikne potřeba, stačí nepovinná ruční vazba mezi záznamy uložená v obálce mimo část `catalog`. Nevyžaduje převod dat.

## 9. AR-02 – import, export a round-trip

**Obálka katalogu, schéma 1:**

```json
{
  "schemaVersion": 1,
  "source": { "application": "PostcardCollector", "sha256": "…", "importedAt": "…" },
  "catalog": { "postcards": [], "collections": [], "…": "všechny sekce 1.7.0 včetně neznámých" },
  "setAside": [{ "path": "postcards[18]", "reason": "notARecord", "value": null }]
}
```

Novější schéma než známé se jen odmítne a soubor se nepřepíše, stejně jako u Memoiru.

**Import probíhá ve čtyřech krocích a do potvrzení nic nezapíše:**

1. **Čtení.** Soubor se otevře jen pro čtení a spočítá se jeho SHA-256. Opakovaný klíč v JSON import odmítne.
2. **Kontrola.** ID, odkazy kolekcí, cesty, sdílené klíče, neznámá pole.
3. **Obrázky.** Složka se projde a ke každé straně se určí stav: nalezeno, nalezeno jen podle názvu, více shod, chybí, jen v prohlížeči. Shodu podle názvu potvrzuje uživatel.
4. **Report a potvrzení.** Po potvrzení se zapíše nový katalog, kopie zdroje a report. Neprázdný katalog se nahradí až po výslovném souhlasu.

| Situace | Pravidlo |
| --- | --- |
| Platné ID | Zachovat přesně, i když není ve tvaru `P000001` |
| Číselné ID | Převést na text a ohlásit |
| Chybějící nebo opakované ID | Přidělit číslo vyšší než nejvyšší v souboru a ohlásit. Odkazy kolekcí patří prvnímu výskytu |
| Položka, která není záznam | Odložit do `setAside` a ohlásit |
| Nebezpečná cesta | Hodnotu zachovat, nikdy nepoužít, ohlásit |
| Sdílený nebo konceptový klíč | Vazbu nepovažovat za důkaz, ohlásit |
| Vložená data `data:image` | Nabídnout uložení do složky, hodnotu ponechat do potvrzení |

**Bezpečná cesta** vznikne jen spojením kořene a relativní cesty, která projde kontrolou. Odmítá se `..`, absolutní cesta, písmeno disku, UNC, dvojtečka, rezervovaný název, tečka nebo mezera na konci a spojení vedoucí mimo kořen.

**Sémantický round-trip.** Katalog po importu a exportu bez úprav se rovná zdroji, když:

- objekty mají stejné klíče bez ohledu na pořadí a seznamy stejné položky ve stejném pořadí,
- texty se shodují znak po znaku bez normalizace Unicode a čísla hodnotou,
- chybějící pole se liší od `null`,
- jediné rozdíly jsou ohlášené opravy ID a odložené položky.

Bajtová shoda se neslibuje.

**Zpětný export** je samostatná akce do nového souboru a zapisuje část `catalog`. Před exportem modul vypíše, co 1.7.0 při načtení zahodí: neznámá pole záznamů, kolekcí, míst a tisku, číselné roky a kořenové sekce. Cesta obrázku na straně součásti přežije. Obrázky export neobsahuje, původní aplikace je načte z připojené složky.

**Obrázky jen v prohlížeči** z JSON získat nelze. Návrh pro AR-03 je jednorázová stránka spuštěná na stejné adrese `localhost:8000`, která databázi jen přečte a obrázky uloží do zvolené prázdné složky se seznamem klíčů. Ještě předtím stačí spustit [anonymní souhrn](../migration/archivist/README.md#souhrn-skutečného-exportu). Ukáže, kolik takových obrázků je, a pokud žádné, nástroj nevznikne.

## 10. AR-02 – média, zálohy a obnova

### Proč Backup V2 neunese obrázky

| Limit dnešního V2 | Hodnota | Sbírka (podle dokumentace asi 2,5 GB) |
| --- | --- | --- |
| Souborů ve spravované složce při obnově | 64 | Tisíce |
| Názvy souborů | ASCII, bez podsložek | Diakritika, podsložky |
| Celá záloha a staging obnovy | 10 GiB společně pro všechny moduly | 2,5 GB a poroste |
| Výchozí automatika | Denně, 10 záloh | 2,5 GB zápisu denně a **25 GB** trvale kvůli datům, která se téměř nemění |
| JSON obsah komponenty | 1 MiB | Katalog musí být soubor, ne obsah manifestu |

### Varianty

| Varianta | Hodnocení |
| --- | --- |
| **A. Katalog ve V2, média v přírůstkovém zrcadle** | **Doporučeno.** Sdílené služby se téměř nemění, kopírují se jen nové soubory |
| B. Rozšířit V2 o velké kolekce | Zásah do obnovy a žurnálu všech modulů, náročnost 8/10, problém s denním objemem zůstane |
| C. Jen katalog, média řeší uživatel sám | Nejjednodušší, ale snadno se zapomene |

**Zrcadlo (A).** Uživatel zvolí druhou složku, ideálně na jiném disku. Modul tam na pokyn přes `TaskService` kopíruje nové a změněné soubory po částech, ověří SHA-256 a teprve pak soubor přejmenuje na konečný název. **Nikdy nic nemaže.** Změněný soubor starší kopii nepřepíše, uloží se vedle. Přerušené kopírování stačí spustit znovu. Přehled zálohy V2 musí viditelně uvést, že obrázky neobsahuje, a kdy proběhlo poslední zrcadlení.

### Konzistence a výpadky

- **Snapshot.** Pod zámkem zápisu vznikne dvojice `catalog.json` a `media-index.json`. Index nese otisk katalogu, ke kterému patří. Neshoda se ohlásí jako zastaralý index, ne jako poškození. Originály se nemění, proto stačí seznam a není třeba zamykat gigabajty.
- **Index.** Otisk se počítá jen u nových souborů a u souborů se změněnou velikostí nebo časem. Úplná kontrola je samostatná akce.
- **Zápis katalogu.** Dočasný soubor, zápis na disk, kontrola revize, výměna. Při výpadku zůstane poslední platný stav. Poškozený nebo cizí programem změněný soubor zablokuje zápis.
- **Obnova.** Komponenta `Archivist` s jedním cílem a režimem Nahradit, stejně jako Mastermind. Žurnál, ochranná kopie a rollback už existují. Obnova se **nikdy nedotkne obrázků**. Na jiném počítači uživatel vybere složku a modul ji porovná s indexem. Sloučení po záznamech je volitelné rozšíření.
- **Chybějící složka.** Katalog funguje dál, místo obrázků se ukáže značka. Odpojený disk nesmí nic označit za smazané.
- **Náhledy.** Místní mezipaměť podle cesty, velikosti a času. Vytvářejí se podle potřeby na pozadí, do zálohy nepatří.

### Zásahy do Shellu

Registrace modulu a komponenty v `HubComponents` a `ShellComposition`, odstranění karty z `PlannedModules`, profil ve `VisualIdentity`, názvy ve stránkách zálohy a povolení interního API pro nový projekt v Backup a Restore. Dnešní podmínka „jen Nahradit“ je v Shellu zapsaná přímo pro Mastermind a bude potřeba ji rozšířit. Kontrakty modulů se nemění.

### Mapa

Doporučuji vlastní malý ovládací prvek: dlaždice, posun, přiblížení, značky, výseč. Podmínky serveru [OpenStreetMap](https://operations.osmfoundation.org/policies/tiles/), ověřené 19. 12. 2026: vlastní stálý User-Agent s názvem aplikace, neposílat Referer, viditelné uvedení zdroje, respektovat hlavičky mezipaměti. **Hromadné stahování a offline mapy jsou zakázané.** Mapa tedy bude vyžadovat internet jako dosud. Hotové knihovny GMap.NET a Mapsui jsou možnou náhradou, jejich licence a kvalita ověřeny nebyly.

## 11. Upravený plán AR-03 až AR-09

Náročnost je orientační na škále projektu do 10, nejde o čas. Číslování zůstává, velké etapy mají dílčí bloky.

| Etapa | Obsah | Akceptace | Závisí na | Hlavní riziko | Náročnost |
| --- | --- | --- | --- | --- | ---: |
| **AR-03** | Katalog se schématem 1, import s reportem, export, kontrola cest, párování složky. Případně vyvedení obrázků z prohlížeče. Knihovna s testy, bez Shellu | Fixtures projdou definicí round-tripu. 1.7.0 načte export. Skutečný export ověřen místně jen pro čtení a každý rozdíl vysvětlen. Zdroj má shodný SHA-256 | R1, R2, R5 | Obrázky jen v prohlížeči | 5 |
| **AR-04** | Modul, vlastní identita, registrace na pracovní větvi, první spuštění s importem, bezpečné ukládání | Izolovaný profil: import, restart, shodný katalog. Oba motivy a DPI podle standardu | AR-03 | Malé | 3 |
| **AR-05a** | Galerie, filtry, hledání, detail všech typů | P-01 až P-19 v rozsahu bloku, 3 000 záznamů plynule | AR-04 | Rozsah detailu | 6 |
| **AR-05b** | Součásti, hromadné úpravy, kolekce, Wishlist, štítky, slovník | Scénáře bloku | AR-05a | Hromadná změna bez náhledu | 5 |
| **AR-05c** | Statistiky s proklikem | Počty odpovídají galerii | AR-05a | Malé | 3 |
| **AR-06a** | Náhledy, velké zobrazení, párování, diagnostika, přejmenování podle R3 | Sbírka v řádu GB bez zásahu do originálů, paměť pod stanovenou mezí | AR-05a, R3 | Výkon dekódování | 5 |
| **AR-06b** | Mapa, výběr polohy, editor směru | P-33 až P-36, podmínky OSM | AR-05a | Vlastní ovládací prvek | 5 |
| **AR-06c** | Tisk štítků a záznamu | Zkušební strana na skutečné tiskárně do 1 mm | AR-05a | Okraje tiskárny | 4 |
| **AR-07** | AR-07a: Backup V2 pro katalog a obnova ([hotovo](ARCHIVIST_AR07A.md)). AR-07b: verzovaná záloha médií ([hotovo na syntetických datech](ARCHIVIST_AR07B.md)) | Obnova na čistém profilu, výpadek při zrcadlení, originály beze změny | AR-04, AR-06a, R4 | Úpravy sdílených stránek zálohy | 5 |
| **AR-08** | Kvalifikace podle matice ([hotovo na syntetických datech](ARCHIVIST_AR08.md)), místní ověření skutečné sbírky (neschváleno, NOT RUN) | 47 existujících a 1 částečná položka prošly nebo mají schválenou výjimku | vše | Rozdíly skutečných dat | 4 |
| **AR-09** | Regrese, verze, vydání | Samostatné schválení | AR-08 | Malé | 2 |

Po AR-05a lze katalog prakticky používat pro prohlížení. Do konce AR-08 zůstává hlavní aplikací 1.7.0. **Souběžné úpravy v obou aplikacích se neslučují.**

**Volitelné novinky mimo paritu**, neschválené: odebrání a řazení součástí, hledání v údajích podle typu, vazba mezi exempláři, shlukování značek, čtení GPS z EXIF, uložené sady tisku, sloučení při obnově. První dvě jsem doporučil zvážit v AR-05b, schválené nebyly a [AR-05b](ARCHIVIST_AR05B.md#11-otevřené-podmínky) je neobsahuje.

## 12. Rozhodnutí pro uživatele

| ID | Otázka | Doporučení | Potřeba před |
| --- | --- | --- | --- |
| **R1** | Katalog v jednom JSON, nebo v SQLite? | JSON | AR-03 |
| **R2** | Originály ponechat ve vlastní složce, nebo je kopírovat do dat aplikace? | Ponechat ve složce | AR-03 |
| **R3** | Automatické přejmenování originálů po uložení? | Vypnout. Nabídnout ruční akci s náhledem. Jde o záměrnou odchylku od 1.7.0 | AR-06a |
| **R4** | Zálohování obrázků? | **Schváleno:** katalog v Backup V2; obrázky ve výchozím režimu C nezálohovat, v režimu B do samostatného verzovaného úložiště (AR-07b) | AR-07 |
| **R5** | Lze místně a jen pro čtení použít skutečný export? | Ano, nejprve spustit anonymní souhrn a sdělit počty | AR-03 |

**Podmínky verdiktu CONDITIONAL GO:**

1. Nezávislé review tohoto návrhu.
2. Rozhodnutí R1, R2 a R5.
3. Znalost počtu obrázků uložených jen v prohlížeči. Do té doby **nemazat data prohlížeče** pro `localhost:8000` ani složku původní aplikace.

Bez R5 lze AR-03 vyvinout na syntetických datech, ale nelze ji uzavřít.

## 13. Rizika

| Riziko | Dopad | Opatření |
| --- | --- | --- |
| Obrázky jen v prohlížeči | Trvalá ztráta | Souhrn, jednorázové vyvedení, zákaz mazání dat prohlížeče |
| Skutečný katalog se liší od kontraktu | Chybný import | Zachování původního JSON, report, místní ověření |
| Chybné spárování podle názvu | Cizí obrázek u záznamu | Potvrzení uživatelem, žádná automatická volba při více shodách |
| Rozsah UI | Dlouhý vývoj | Dílčí bloky, každý použitelný |
| Uživatel považuje zálohu V2 za úplnou | Ztráta obrázků | Viditelný text v přehledu zálohy |

## Stav předání

**Hotovo:** AR-00, AR-01 a návrh AR-02. Fixtures, nástroje a experimenty E1 až E5.

**Nezahájeno:** AR-03 až AR-09. Čeká na review a rozhodnutí z kapitoly 12.

**Testy:** E1 až E5 provedeny 19. 12. 2026, výsledky v kapitole 6. Regrese RadimHubu nespuštěna, produkční kód se nezměnil. Nové sestavení na jiném počítači není potřeba.

**Neověřeno:** skutečný katalog a jeho obrázky, UI původní aplikace za běhu, výkon náhledů, mapa, tisk, obnova v Backup V2. Sdílení klíčů konceptů a přejmenování souborů je doloženo čtením kódu, ne během v prohlížeči.

**Další krok:** nezávislé review, anonymní souhrn skutečného exportu a schválení AR-03 včetně případného RH-082.

**Doplněno 19. 12. 2026:** review proběhlo, nálezy AR-RV-01 až 08 a AR-03 jsou zpracované na syntetických datech, viz [AR-03](ARCHIVIST_AR03.md#stav-předání).
