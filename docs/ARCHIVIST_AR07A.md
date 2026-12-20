# Archivist – AR-07A: Nastavení a záloha katalogu přes Backup V2

Stav: **20. 12. 2026** · Větev: `feature/archivist-audit` · Výchozí commit: `c2a1377`.

Nezávislé review commitu `e04d463` skončilo **NO-GO** se třemi nálezy. Oprava AR-07A-REVIEW-FIX je popsaná v [kapitole 13](#13-ar-07a-review-fix).

Opakované review commitu `ba277f8` uzavřelo RV-01 a RV-03 a našlo poslední nález RV-04. Jeho oprava AR-07A-REVIEW-FIX-02 je v [kapitole 14](#14-ar-07a-review-fix-02).

**AR-07A je uzavřená.** Závěrečné cílené nezávislé review commitu `520e9ca` skončilo **GO**, nálezy RV-01 až RV-04 jsou uzavřené. Navazuje [AR-07B](ARCHIVIST_AR07B.md), schválená samostatně.

Dokument je pro uživatele (kapitoly 1, 2 a 8), nezávislé review a autora AR-07B.

## 1. Schválený rozsah a rozhodnutí R4

Zadání „AR-07 v2“ nahradilo dřívější text AR-07 a schválilo rozhodnutí R4:

| Režim | Katalog | Původní obrázky |
| --- | --- | --- |
| **C – jen katalog** (výchozí) | Backup V2 | Zůstávají ve složce uživatele, Archivist je nezálohuje |
| **B – katalog a média** | Backup V2 | Samostatné verzované úložiště, až v AR-07B |

Přepnutí mezi B a C nic nemaže ani nekopíruje.

Součástí AR-07A jsou bloky A-01 audit, A-02 nastavení, A-03 záchyt dat, A-04 otisk pro párování, A-05 obnova a A-06 testy s kandidátem.

Součástí **není** kopírování obrázků, změna formátu ani limitů Backup V2, vlastní profily Archivistu, ostrá migrace a AR-08. Platí schválené R3. R1, R2 a R5 zůstávají otevřené. Verze modulu zůstává `0.0.0`, protože etapa není vydání.

## 2. Co se změnilo pro uživatele

- Archivist je osmá položka v **Nastavení → Zálohování a údržba**, v ruční záloze i v obnově. U výběru stojí, že záloha neobsahuje obrázky.
- Archivist má vlastní stránku **Nastavení** v levém panelu. Ukazuje složku katalogů, složku médií, režim zálohy a mezipaměť. U každé je vidět, zda je dostupná.
- Když zálohu nejde vytvořit kvůli poškozenému katalogu, aplikace ho jmenuje a nabídne zálohovat ostatní moduly bez Archivistu.
- Po obnově se jediný obnovený katalog otevře sám. Je-li jich víc, Archivist nabídne výběr.

## 3. Audit (A-01)

Hodnoty jsou ověřené v kódu této větve, nejsou převzaté z AR-03.

| Oblast | Zjištění |
| --- | --- |
| Limity V2 | 10 000 datových položek, manifest 4 MiB, JSON komponenty 1 MiB, 10 GiB rozbaleno i v archivu, nejvýš 64 komponent |
| Obnova kolekce | Jedna plochá složka, **nejvýš 64 souborů**, bez podsložek, názvy ASCII do 96 znaků. Jeden cíl na binární komponentu |
| Registrace | Pevný seznam v `HubComponents`, pořadí komponent určuje i pořadí ve stránkách |
| Automatické plány | Plán nese výslovný seznam komponent. **Dříve uložený plán Archivist neobsahuje**, dokud ho uživatel nepřidá |
| Globální profil | Je to datová složka RadimNexusu. „Nový profil“ znamená jinou izolovanou složku |
| Ukládání katalogu | Atomické, pod zámkem zápisu a s kontrolou změny zvenčí |
| Deník R3 | Nedokončené přejmenování obrázků znamená, že katalog a názvy souborů nemusí souhlasit |

**Stop podmínka nenastala.** Integrace nemění formát, verzi manifestu, limity, veřejné kontrakty obnovy ani čtení starých archivů. Ve sdílených knihovnách přibyl jen řádek `InternalsVisibleTo` v projektech Backup a Restore.

Cenou je nové uspořádání dat modulu, protože dřívější podsložky (`catalogs/<Název>/`) obnova neumí.

## 4. Uspořádání dat

Vše leží ve složce modulu `Modules/Archivist`.

| Umístění | Obsah | V záloze |
| --- | --- | --- |
| `managed/catalogs/index.json` | Seznam katalogů (ID a název). Zapisuje se poslední, je to okamžik potvrzení | Ano |
| `managed/catalogs/preferences.json` | Vzhled galerie | Ano |
| `managed/catalogs/c-<id>.catalog.json` | Katalog | Ano |
| `managed/catalogs/c-<id>.source.json`, `….import-report.json` | Původní export a zpráva o importu, jen u importovaných | Ano |
| `managed/` mimo `catalogs/` | Zámky, rozepsané soubory, deník přejmenování | Ne |
| `workspace.json` | **Nastavení počítače**: naposledy otevřený katalog, složky médií, režim zálohy médií a její cíl | Ne |
| `cache/thumbs`, `cache/tiles` | Náhledy a mapové podklady, kdykoli se vytvoří znovu | Ne |

- Složka `managed` má soukromá práva stejně jako spravované mapy Mastermindu.
- **Počet katalogů je omezený na 64 souborů**, tedy nejvýš 20 importovaných nebo asi 62 prázdně založených. Další katalog Archivist odmítne předem a vysvětlí proč. Nic se tiše nevynechá.
- Staré vývojové uspořádání se nepřevádí. Modul nebyl vydaný a obsahoval jen syntetická data.

## 5. Záloha a obnova (A-03, A-05)

**Záloha** drží po dobu čtení všechny soubory katalogů otevřené. Ukládání i přejmenování obrázků mezitím počká, nejvýš 30 sekund, a stejně tak záloha počká na ně. Každý katalog se celý ověří. Záloha se odmítne s důvodem, když

- je katalog, jeho původ nebo seznam poškozený či neúplný,
- chybí soubor uvedený v seznamu,
- zůstalo nedokončené přejmenování obrázků,
- jiná operace s katalogy neskončí do 30 sekund.

V takovém případě nevznikne žádný archiv. Uživatel může Archivist z výběru odebrat a zálohovat zbytek.

**Obnova** umí jen **nahrazení** celé kolekce. Sloučení není nabízené, důvod je napsaný na stránce. Platí:

- Náhled říká, které katalogy přibudou, změní se, zůstanou a které se odstraní.
- Výměna je atomická přes společný deník obnovy. Chyba uprostřed vrátí původní stav.
- Poškozené místní úložiště obnově nebrání, naopak ho opraví.
- **Probíhající nebo nedokončené přejmenování obrázků obnovu odmítne**, viz [kapitola 13.2](#132-ar07a-rv-02-obnova-při-existujícím-deníku-r3).
- Ostatní moduly, `workspace.json`, mezipaměť a originály zůstávají beze změny. Obnova nespouští kopírování médií ani nepřipojuje původní NAS.
- Po obnově na jiném počítači je potřeba **znovu zvolit složku médií**.

## 6. Kontrakt otisku (A-04)

Otisk váže zálohu médií z AR-07B na konkrétní obsah katalogu. Kontrakt `radimnexus.archivist.snapshot/1` je SHA-256 z textu v UTF-8 s konci řádků LF:

```text
radimnexus.archivist.snapshot/1
payload 1
<id> <cesta> <délka> <sha256>
```

Řádky souborů jsou seřazené podle ID bajtově, bez ohledu na jazyk systému. Uvnitř je vše, co jde do zálohy, a nic dalšího. Vlastnosti:

- Stejný obsah má stejný otisk v živém profilu, v záloze i po obnově.
- Změna jediného bajtu katalogu, původu nebo vzhledu galerie otisk změní. Místní cesty a mezipaměť ne.
- `ArchivedCatalogs.ReadAsync(archiv)` vrátí z ověřeného archivu `BackupId`, čas, komponentu a otisk. Nezávisí na názvu ani umístění souboru.
- Archiv bez Archivistu vrátí „nic“, což není totéž co prázdný Archivist. Poškozený archiv se odmítne.

AR-07B má párovat podle dvojice `BackupId` a otisk.

## 7. Nastavení (A-02)

`workspace.json` nese `mediaBackup` s režimem (`catalogOnly` nebo `catalogAndMedia`) a cílovou složkou. Chybějící nebo poškozený údaj znamená režim C, nikdy B. Na stránce je režim jen napsaný, bez tlačítka, protože kopírování médií ještě neexistuje. Kdyby v souboru byl režim B z pozdější verze, stránka řekne, že se žádná záloha médií nevytváří.

## 8. Návod k použití

1. **Ruční záloha.** Nastavení → Zálohování a údržba → Ruční záloha. Nechte zaškrtnutý Archivist, zvolte umístění na jiném disku a stiskněte Vytvořit zálohu.
2. **Automatická záloha.** Máte-li už uložený plán, otevřete Automatické zálohy, přidejte Archivist a plán uložte. Sám se nepřidá.
3. **Obrázky zálohujte sami.** Složku s originály najdete v Archivist → Nastavení. Zkopírujte ji běžným způsobem na jiný disk.
4. **Obnova.** Nastavení → Zálohování a údržba → Obnova. Vyberte zálohu, zaškrtněte Archivist, zvolte **Nahradit místní data**, připravte náhled a přečtěte si, co se odstraní. Pak potvrďte. RadimNexus se sám restartuje.
5. **Po obnově na novém počítači** nastavte v Archivistu složku médií.
6. **Záloha odmítnutá kvůli katalogu.** Zpráva uvádí jeho název. Obnovte ho ze starší zálohy, nebo zálohujte ostatní moduly bez Archivistu.
7. **Záloha nebo obnova odmítnutá kvůli přejmenování obrázků.** Otevřete Archivist → Nastavení a u části Nedokončené přejmenování obrázků stiskněte **Vyřešit…**. Archivist ho zkusí bezpečně dokončit. Když to nejde, řekne proč a nabídne záznam odložit. Potom zálohu nebo náhled obnovy připravte znovu.

## 9. Testy původní etapy (Release win-x64, 20. 12. 2026)

Výsledky commitu `e04d463`. Výsledky po opravě jsou v [kapitole 13.5](#135-testy-po-opravě).

Autorské testy, **nenahrazují nezávislé review**. Vše je nově naměřené.

| Sada | Výsledek |
| --- | --- |
| `RadimHub.Archivist.Tests`, celá sada včetně 8 nových testů `AR-07A` | **PASS 165 / 165** |
| `RadimHub.Tests --archivist`, celé UI Archivistu včetně 3 nových testů `AR-07A` | **PASS 68 / 68** |
| `--archivist-backup`: záloha, otisk, odmítnutí, souběh s ukládáním, 8 poškozených archivů, obnova do jiného profilu, restart, návrat po chybě, oprava poškozeného úložiště, starší záloha bez Archivistu | **PASS** |
| `--archivist-published`: skutečné EXE, viz kapitola 11 | **PASS** |
| `--settings-composition` (Shell) | **PASS 15 / 15** |
| `--mastermind-backup` | **PASS** |
| `RadimHub.Backup.Tests` | **PASS 34 / 34** |
| `RadimHub.Restore.Tests` | **PASS 51 / 51**, z toho 4 až po opakování, viz níže |
| `RadimHub.Backup.Compatibility.Tests`, starší zálohy | **PASS** |
| `--backup-v2-lab`: live, set-c, set-r, manual, draft, preview, apply, managed, managed-ui, managed-ui-close, recovery, read, commands, coverage, lifecycle, ui-plain | **PASS 16 / 16** |
| `--backup-v2-lab boundary` | **FAIL**, starší a nesouvisející, viz níže |
| Vizuální kontrola nastavení: oba motivy, 1280 × 860 a 840 × 600, a snímky kandidáta | **PASS** |
| Fyzický tisk a měření | **NOT RUN** |

Vysvětlení:

- **Restore, 4 testy.** První běh selhal na právech složky. Testy zakládají složku s výhradními právy a v běžné složce pod `artifacts/` na to nestačí dědičné oprávnění. Ve složce s chráněnými právy podle postupu 07A prošly beze změny kódu.
- **`boundary`.** Kontrola hlásí volání `ShellComposition.CreateShell → V2Live.Attach`. To je ve výchozím commitu `c2a1377` beze změny, vzniklo aktivací Backup V2.
- **`ui-plain`.** Selhával už kvůli Mastermindu: jeho syntetický hostitel nepřipravuje cílovou složku, což dělá jen produkční cesta. Prověřeno vynecháním jednotlivých komponent. Test teď Mastermind i Archivist vynechává, produkční cestu ověřují `live` a `--archivist-backup`.
- **Vady nalezené při kontrole kandidáta, opravené:** po obnově se místo katalogu zobrazila chyba „Katalog na disku není“ a stránka nastavení kreslila zbytečný vodorovný posuvník. Obě mají test. Posuvník se opravil až po celém běhu UI, potom znovu prošly testy `AR-07A` a kandidát.

Rozsah odpovídá tomu, že se změnil seznam komponent a společné stránky zálohy. Úplná regrese RadimHubu nebyla spuštěna, ostatní moduly nemají změněný kód.

## 10. Výkon původní etapy

Měřeno integračním testem na vývojovém PC, jedno měření na velikost, katalog včetně původního exportu a zprávy.

| Záznamů | Katalog na disku | Archiv | Otisk | Záloha | Přečtení identity | Náhled | Obnova |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 3 000 | 15,1 MB | 1,1 MB | 0,7 s | 1,1 s | 0,1 s | 0,5 s | 1,6 s |
| 10 000 | 50,2 MB | 3,6 MB | 1,6 s | 1,7 s | 0,2 s | 1,0 s | 2,5 s |

## 11. Izolovaný kandidát

| Položka | Hodnota |
| --- | --- |
| Program | `artifacts/ar07a/candidate` (Release win-x64, samostatný) |
| Spuštění | `artifacts/ar07a/run-candidate.cmd`, data v `artifacts/ar07a/data` |
| Druhý profil pro zkoušku obnovy | `artifacts/ar07a/run-candidate-obnova.cmd`, data v `artifacts/ar07a/data-obnova` |
| Ochrana | Bez `RADIMHUB_AR07A_ROOT` s přesnou cestou jednoho z obou profilů program skončí kódem 64 a nic nezapíše |

Oba profily neběží zároveň, první je nejprve potřeba zavřít. Test s kandidátem prošel celou cestu na skutečném EXE a na skutečných stránkách Nastavení: import → záloha → obnova do druhého profilu s jiným katalogem → vlastní restart programu → další start obou profilů → čisté ukončení. Otisk byl ve všech krocích i při čtení zvenčí shodný, SHA-256 syntetických originálů se nezměnil.

Profily a syntetická data v kandidátovi zůstaly pro review. Git je nepřenáší, na jiném počítači je potřeba nové sestavení.

## 12. Omezení a rizika

- **Originály obrázků AR-07A nezálohuje.** Řeší je [AR-07B](ARCHIVIST_AR07B.md).
- Poškozený katalog zastaví celou zálohu, ve které je Archivist vybraný. Jde o záměr: částečná záloha by vypadala jako úplná.
- Automatické plány je potřeba ručně doplnit o Archivist.
- Po každém nahrazení zmizí katalogy, které v záloze nejsou. Náhled je počítá jako „odstranit“ a společný mechanismus před obnovou vytvoří bod návratu.
- Ověřeno jen na syntetických datech. Se skutečným katalogem se nepracovalo.
- **Fyzický tisk a měření pravítkem (AR-06c): NOT RUN.** AR-07A tiskový kód nemění.

## 13. AR-07A-REVIEW-FIX

Schválené zadání: opravit u skutečné příčiny tři nálezy nezávislého review commitu `e04d463` a zachovat architekturu AR-07. Nemění se formát ani manifest Backup V2, sdílené limity, veřejné kontrakty obnovy ani čtení starších archivů. R3 a R4 platí, R1, R2 a R5 zůstávají otevřené. Součástí nejsou zálohy médií ani nic jiného z AR-07B.

| Nález | Závažnost | Stav |
| --- | --- | --- |
| AR07A-RV-01 Souběh zálohy a přejmenování médií | Vysoká | **Opraveno** |
| AR07A-RV-02 Obnova při existujícím deníku R3 | Vysoká | **Opraveno** |
| AR07A-RV-03 Nekonečné hledání názvu katalogu | Střední | **Opraveno** |

### 13.1 AR07A-RV-01: souběh zálohy a přejmenování

**Příčina.** Zámek chránil jen zápis katalogu. Deník a přesuny souborů proběhly mimo něj, takže záloha mohla mezi kontrolou deníku a uložením katalogu zachytit stav, který neodpovídal názvům na disku. Totéž platilo pro zotavení.

**Oprava.** Celá operace R3 od ověření katalogu přes deník, přesuny, uložení nebo návrat až po úklid deníku běží pod jedním zámkem `StoreLease`. Pod stejným zámkem běží zotavení i každé samostatné uložení.

**Synchronizační kontrakt.** Pořadí zámků je vždy stejné:

1. brána zápisů hostitele (`RestoreGate`, sdílený zápis),
2. tah katalogů (`StoreTurn`, jeden na složku v procesu),
3. zámky souborů katalogu.

| Operace | Brána hostitele | Tah katalogů |
| --- | --- | --- |
| Uložení, založení, import | sdílená | ano |
| R3 a jeho zotavení | sdílená, po celou dobu | ano, po celou dobu |
| Záchyt a záloha (`CatalogSnapshot.Hold`) | ne, jen čte | ano, do uvolnění |
| Obnova hostitele | **výhradní** | nikdy |
| Vzhled galerie | sdílená | jen když je hned volný, jinak se zapíše později |

Proč nehrozí uváznutí:

- Každý bere zámky ve stejném pořadí a nikdo nečeká na bránu s tahem v ruce. Obnova tah nebere. Hostitel totiž volá koordinaci cíle ještě před výhradní branou, takže by se pořadí otočilo.
- Zámek se bere jednou. Uložení uvnitř R3 ho dostane jako parametr (`Commit(held, …)`) a samo do brány ani tahu nevstupuje. Neplatný nebo cizí `StoreLease` se odmítne.
- Každé čekání má mez (brána 5 s, tah 30 s, výhradní brána 30 s) a čekání na tah jde zrušit. Po vypršení se operace odmítne **před první změnou souboru**.
- Výjimka v kterémkoli kroku oba zámky uvolní.

Otisky zdrojů počítá R3 před zámkem, protože jen čte. Po získání zámku znovu ověří, že se katalog nezměnil a deník nevznikl.

**Pro AR-07B.** `CatalogSnapshot.Hold` drží tah, dokud se neuvolní. Po tu dobu neproběhne uložení, přejmenování ani zotavení a po 30 sekundách se odmítnou. Záloha médií tak může spoléhat na to, že vazby v katalogu odpovídají názvům souborů, ale nemá tah držet po celé dlouhé kopírování bez rozhodnutí, jak se má chovat rozepsaná práce uživatele. Soubory změněné mimo RadimNexus tah nehlídá.

**Související vada, opravená.** Když se katalog uložil, ale selhala jen jeho zpětná kontrola, R3 vrátilo soubory na staré názvy a deník smazalo. Katalog pak jmenoval neexistující soubory. Nyní soubory i deník zůstanou a stav srovná zotavení.

### 13.2 AR07A-RV-02: obnova při existujícím deníku R3

**Příčina.** Obnova nahradí kolekci, ale deník leží mimo ni. Po obnově starší zálohy téhož katalogu mohl starý deník dál odpovídat jeho ID a vazbám a pozdější zotavení by změnilo obnovený katalog nebo názvy originálů.

**Oprava.** Cíl obnovy odmítne náhradu, dokud je ve složce `managed` jakýkoli deník, i neznámého nebo nečitelného katalogu. Kontrola je v datové vrstvě, ve stávajících metodách kontraktu:

| Okamžik | Kde |
| --- | --- |
| Příprava náhledu | `PlanDiskAsync` |
| Potvrzení, i když deník vznikl po náhledu | `ValidateSelection` před vstupem do výhradní brány |
| Těsně před přípravou výměny | `ValidateSelection` pod výhradní branou. R3 potřebuje tutéž bránu, takže už nemůže začít |

Zotavení hostitele po pádu tuto kontrolu nevolá, aby deník R3 nemohl zablokovat návrat rozdělané obnovy.

**Postup uživatele** (Archivist → Nastavení → Vyřešit…), dostupný i bez otevřeného katalogu:

1. Archivist zkusí zotavení R3 se všemi dosavadními kontrolami včetně povinného SHA-256.
2. Když to nejde, uvede překážku: poškozený katalog, seznam nebo deník, nedostupná či nenastavená složka médií, konflikt souborů.
3. Teprve potom nabídne **odložení záznamu**. Výchozí tlačítko je Zrušit.

**Odložení** přesune deník beze změny jediného bajtu do `managed/set-aside`, pod jedinečný název. Tam ho žádné zotavení nehledá. Nepřejmenuje originály, nezmění katalog a nic nemaže. Datová vrstva ho odmítne, když jde přejmenování bezpečně dokončit nebo když se deník od potvrzení změnil.

Odložený deník nese původní a nové názvy souborů a jejich SHA-256, slouží tedy jako podklad pro ruční srovnání přes Diagnostiku a párování obrázků. Do zálohy nepatří. Archivist ho sám nikdy nevrátí ani nesmaže.

Postup nevyžadoval změnu veřejných kontraktů obnovy, stop podmínka nenastala.

### 13.3 AR07A-RV-03: hledání názvu katalogu

**Příčina.** `NameProblem` vracel i chybu úložiště. U poškozeného úložiště proto neprošel žádný název a `SuggestName` hledal donekonečna ve vlákně okna.

**Oprava.** Otázky jsou oddělené. `CreationProblem` říká, zda úložiště nový katalog unese (stav, dostupnost, kapacita), `NameProblem` posuzuje jen název. `SuggestName` zkusí nejvýš o jeden název víc, než kolik je katalogů. Založení i import se úložiště ptají předem, důvod ukážou v oznámení a dialog neotevřou. Obnova zůstává dostupná. Limit 64 souborů se nezměnil.

### 13.4 Doplňková kontrola

| Oblast | Výsledek |
| --- | --- |
| Kontrakt otisku `…snapshot/1`, celistvost souborů, stabilita ID | Beze změny, pokryto testy |
| Místní nastavení, režim C, neznámé vlastnosti JSON, starší archivy | Beze změny, pokryto testy |
| Souběh se zápisem vzhledu galerie | **Opraveno:** zápis z okna mohl čekat na zálohu až 30 sekund |
| Zotavení R3 z nabídky | **Opraveno:** běželo ve vlákně okna a chyba nedostupné složky médií se neukázala |
| Otevření profilu po obnově prázdné kolekce | **Opraveno:** místo oznámení se ukázala chyba „Katalog na disku není“ |

### 13.5 Testy po opravě

Autorské testy, **nenahrazují nezávislé review**. Vše je nově naměřené na opraveném kódu.

| Sada | Výsledek |
| --- | --- |
| Sestavení Release win-x64 (aplikace i testy) | PASS, bez varování |
| `RadimHub.Archivist.Tests` celé (migrace, katalog, R3, zálohy AR-07A) | **176/176 PASS**, z toho 11 nových `AR07A-RV-01` až `RV-03` |
| `--archivist-backup`: skutečná záloha a obnova, nově odmítnutí v náhledu, při potvrzení a pod výhradní branou, poškozený katalog, odložení deníku, souběžné R3 | PASS |
| `--archivist`: testy UI včetně 2 nových | **70/70 PASS** |
| `--archivist-published`: skutečný kandidát, viz 13.7 | PASS |
| `--settings-composition` | 15/15 PASS |
| `--mastermind-backup` | PASS |
| `RadimHub.Backup.Tests` | 34/34 PASS |
| `RadimHub.Backup.Compatibility.Tests` | PASS |
| `RadimHub.Restore.Tests` včetně ukončení procesu v jednotlivých krocích obnovy | 51/51 PASS |
| `--backup-v2-lab`: live, manual, preview, apply, recovery, lifecycle, managed, managed-ui, managed-ui-close, ui-plain, set-c, set-r, draft, read, commands, coverage | 16/16 PASS |
| `--backup-v2-lab boundary` | **FAIL**, starší a nesouvisející (stejné hlášení jako v kapitole 9), neopraveno |
| Vizuální kontrola nových obrazovek, oba motivy, 1280 × 860 a 840 × 600 | PASS, opraven překryv tlačítka Vyřešit… popiskem stavu |
| Fyzický tisk a měření (AR-06C) | **NOT RUN** |
| Úplná regrese RadimHubu | **NOT RUN**, ostatní moduly nemají změněný kód |

Přeskočený test: žádný.

Testy souběhu řídí kroky operací, ne čas. Ověřeno i obráceně: po dočasném vyřazení tahu ze `StoreLease` testy RV-01 selhaly. Dřívější integrační test mazal deník ručně, nyní prochází postupem uživatele.

### 13.6 Výkon po opravě

Výchozí commit `e04d463` a opravený kód měřeny střídavě na stejném počítači, 8 běhů každé verze. Uveden medián, v závorce rozsah.

| Záznamů | Verze | Otisk | Záloha | Přečtení identity | Náhled | Obnova |
| ---: | --- | ---: | ---: | ---: | ---: | ---: |
| 3 000 | před opravou | 0,2 s | 1,4 s (1,1–1,8) | 0,1 s | 0,5 s | 2,1 s (1,8–2,4) |
| 3 000 | po opravě | 0,2 s | 1,6 s (1,0–2,3) | 0,1 s | 0,5 s | 2,0 s (1,5–2,5) |
| 10 000 | před opravou | 0,5 s | 2,3 s (1,7–4,1) | 0,1 s | 1,1 s | 3,3 s (3,0–5,3) |
| 10 000 | po opravě | 0,5 s | 2,3 s (1,7–3,3) | 0,1 s | 1,1 s | 3,1 s (2,5–3,8) |

Rozdíly jsou menší než rozptyl mezi běhy, zhoršení se neprokázalo. Čísla v kapitole 10 jsou jediné měření a u 10 000 záznamů leží na rychlém konci rozptylu. Velikosti katalogů a archivů se nezměnily.

### 13.7 Kandidát po opravě

> Platí pro commit `ba277f8`. Aktuální kandidát je v [kapitole 14.5](#145-kandidát).

Kandidát `artifacts/ar07a/candidate` je znovu publikovaný z opraveného kódu, spouštěcí soubory i ochrana `RADIMHUB_AR07A_ROOT` zůstaly. SHA-256 `RadimHub.Shell.exe`: `8e4d6565c6939c79cc0cff9675372a5a517f0e2f03fa366e926baf9860a84ee1`.

Na skutečném EXE a skutečných stránkách prošlo, jen se syntetickými daty:

1. start a import katalogu, záloha katalogu,
2. druhý profil s jiným katalogem a přerušeným přejmenováním: **náhled obnovy odmítnut**, katalog, deník i originály beze změny,
3. Archivist → Nastavení → Vyřešit…: přejmenování bezpečně dokončeno,
4. nový náhled, obnova a vlastní restart programu,
5. další start obou profilů: otisk shodný, místní nastavení druhého profilu zachováno,
6. program se po zavření sám ukončil (návratový kód test nekontroluje).

Snímky jsou v `artifacts/ar07a/evidence`. Git je ani kandidáta nepřenáší.

### 13.8 Zbývající rizika

- Dlouhé přejmenování tisíců souborů drží bránu zápisů. Záloha, obnova nebo diagnostika zotavení spuštěná mezitím se po 30 sekundách odmítne. Data to neohrozí, stačí ji zopakovat.
- Obnova starší zálohy po **dokončeném** přejmenování vrátí do katalogu staré názvy, originály zůstanou pod novými. Je to vlastnost režimu C bez zálohy médií. Vazby se srovnají párováním nebo obnovou novější zálohy.
- Programy mimo RadimNexus tah nerespektují. Katalog před nimi chrání zámky souborů a kontrola změny, originály jen kontroly R3.
- **Fyzický tisk a měření (AR-06C): NOT RUN.**

## 14. AR-07A-REVIEW-FIX-02

Schválené zadání: uzavřít nález **AR07A-RV-04 (vysoká závažnost)**, nedostatečnou validaci zotavovacího žurnálu R3. Formát a manifest Backup V2, sdílené limity, veřejné kontrakty obnovy, R3 a R4 se nemění, R1, R2 a R5 zůstávají otevřené.

### 14.1 Příčina

1. Zotavení četlo žurnál shovívavě. Chybějící nebo neplatný seznam `entries` se bral jako prázdný, neplatné položky se přeskočily a chybějící stav se doplnil. Poškozený žurnál tak mohl vyjít jako „nic k řešení“.
2. Žurnál se potom smazal a s ním jediný doklad o nedokončeném přejmenování. Obnova a záloha se tím odblokovaly.
3. Selhání mazání se potlačilo, takže zotavení ohlásilo úspěch, i když žurnál zůstal na disku.

### 14.2 Oprava

**Žurnál se čte celý, nebo vůbec** (`RenameJournal.Read`). Kontrola proběhne před otevřením složky médií a před jakoukoli změnou:

| Oblast | Požadavek |
| --- | --- |
| Soubor | Platný JSON bez opakovaných názvů, jen známé údaje |
| Verze | Přesně 1 nebo 2 |
| Identita | Název katalogu a složka médií, obojí musí souhlasit s otevřeným katalogem |
| Seznam | Přítomný, správného typu, ve verzi 2 neprázdný, bez opakovaných položek |
| Položka | Záznam, strana obrázku, cesty ve stejné složce, nový název odpovídá cestě, známý stav, který odpovídá druhu přesunu, dočasný název u změny velikosti písmen, označení součásti a strany |
| SHA-256 | Platný u **každé** položky, jinak se neprovede nic |

Při jakékoli vadě se zotavení odmítne s konkrétní příčinou. Žurnál, katalog, originály i blokace zálohy a obnovy zůstanou beze změny. Uživatel pak může v Archivist → Nastavení → Vyřešit… žurnál po potvrzení odložit do `managed/set-aside`. Je to dosavadní mechanismus z kapitoly 13.2, nový nevznikl.

**Pravdivý výsledek.** `Resolved` platí jen tehdy, když spolu soubory a katalog souhlasí **a** žurnál je pryč. Když ho nejde smazat:

- sladěná data zůstanou, nic se nevrací,
- hlášení řekne, že obrázky a katalog souhlasí, zotavení ale není dokončené, a který soubor uvolnit,
- odložení se nenabízí, protože není co rozhodovat. Stejné tlačítko zotavení zopakuje a jen dokončí smazání.

Totéž platí pro konec samotného přejmenování, které mělo stejnou vadu: výsledek teď nese `RecoveryPending`. Nečitelný (držený) žurnál se už neoznačuje za poškozený.

Pořadí zámků z kapitoly 13.1 se nezměnilo.

### 14.3 Historické žurnály

| Žurnál | Kdo ho zapsal | Chování |
| --- | --- | --- |
| Verze 2 | AR-06A od `429b007` dosud | Zotaví se jako dřív |
| Verze 1 s položkami | první AR-06A `5292e1e`, bez SHA-256 | Automaticky se nezotaví, stejně jako dřív. Nově zůstane i bajtově beze změny, dříve se přepsal do verze 2 |
| Verze 1 s prázdným seznamem | zapisoval se před prvním přesunem | Uzavře se jako dřív, není to poškození. Hlášení nově upozorní na Diagnostiku, viz riziko v 14.6 |

Verze 2 prázdný seznam nikdy nezapisuje, takže ho zotavení odmítne.

### 14.4 Testy

Autorské testy v Release win-x64, **nenahrazují nezávislé review**. Nově naměřeno na opraveném kódu, pokud není uvedeno jinak.

| Sada | Výsledek |
| --- | --- |
| `RadimHub.Archivist.Tests` celé (R3, zotavení AR-06A, AR-07A, RV-01 až RV-04) | **181/181 PASS**, z toho 5 nových `AR07A-RV-04` |
| `--archivist-backup`, nově poškozený žurnál v náhledu i při potvrzení obnovy, odložení a obnova | PASS |
| `--archivist`: UI včetně řešení a odložení poškozeného žurnálu a drženého žurnálu | **70/70 PASS** |
| `--archivist-published`: skutečný kandidát, viz 14.5 | PASS |
| `RadimHub.Restore.Tests` | 51/51 PASS. První běh skončil 47/51: pracovní složka neměla soukromá přístupová práva, která testy vyžadují ([postup](BACKUP_FORMAT_V2_07A.md)). Po jejich nastavení prošla celá sada |
| `RadimHub.Backup.Tests` | 34/34 PASS |
| `RadimHub.Backup.Compatibility.Tests` | PASS |
| `--backup-v2-lab boundary` | **FAIL**, starší a nesouvisející. Převzato z kapitoly 13.5, znovu nespuštěno, dotčený kód se nezměnil |
| Ostatní scénáře `--backup-v2-lab`, Mastermind, sdílené nastavení, výkon 3 000 a 10 000 záznamů | **NOT RUN**, oprava mění jen čtení žurnálu R3 a hlášení Archivistu |
| Fyzický tisk a měření (AR-06C) | **NOT RUN** |
| Úplná regrese RadimHubu | **NOT RUN**, ostatní moduly nemají změněný kód |

Přeskočený test: žádný.

**Důkaz zachování dat.** Test poškodí žurnál přerušeného přejmenování 53 způsoby. Dva originály přitom mají nové názvy, třetí dočasný a katalog ještě staré, takže ztráta žurnálu by byla skutečnou škodou. Po každém odmítnutí se porovná celý profil i složka médií: názvy, časy a SHA-256. Nakonec se vrátí původní žurnál a přejmenování se dokončí beze ztráty.

**Selhání mazání** nevyvolává simulace, ale skutečně držený soubor a soubor jen pro čtení. Zotavení se opakuje s drženým i uvolněným žurnálem.

Ověřeno i obráceně: s původním shovívavým čtením i s potlačeným selháním mazání nové testy selžou.

### 14.5 Kandidát

Kandidát v `artifacts/ar07a/candidate` je znovu publikovaný, spouštěcí soubory i ochrana `RADIMHUB_AR07A_ROOT` zůstaly. SHA-256 `RadimHub.Shell.exe`: `fdb43d2d60813c332f1013ac498c63fc6d17df552c2014c0915e6c8cd160c9f4`.

Na skutečném EXE a skutečných stránkách prošlo, jen se syntetickými daty:

1. start, import katalogu a jeho záloha,
2. druhý profil s přerušeným přejmenováním a žurnálem bez seznamu položek: **obnova odmítnuta**, nic se nezměnilo,
3. Nastavení → Vyřešit…: dialog uvedl příčinu, **Zrušit** nechalo vše na místě, **Odložit záznam** přesunulo žurnál se shodným SHA-256,
4. nový náhled, obnova a vlastní restart programu. Odložený žurnál, místní nastavení i originály zůstaly,
5. další start obou profilů se shodným otiskem katalogu,
6. čisté ukončení: **návratový kód 0** u všech čtyř startů i u procesu, který se při obnově restartoval.

Snímky jsou v `artifacts/ar07a/evidence`. Git je ani kandidáta nepřenáší.

### 14.6 Zbývající rizika

- Platí rizika z kapitoly 13.8.
- Prázdný žurnál verze 1 nemusí zachytit soubor přesunutý těsně před pádem. Žádný údaj o něm nenese, takže jeho ponechání by nepomohlo. Chybějící obrázek ukáže Diagnostika. Verzi 1 zapisovala jen jediná vývojová verze.
- Po odložení poškozeného žurnálu zůstanou originály pod názvy, které měly, i pod dočasným `.ar06a-case-*.tmp`. Vazby je potřeba srovnat ručně v Diagnostice a párování obrázků.

## Stav předání

- **Hotovo:** A-01 až A-06 a opravy AR07A-RV-01 až RV-04 včetně kandidáta a dokumentace.
- **Rozpracováno:** nic.
- **Známé selhání:** `--backup-v2-lab boundary`, starší a nesouvisející, viz kapitola 13.5.
- **Uzavřeno:** závěrečné nezávislé review commitu `520e9ca` skončilo GO, RV-01 až RV-04 jsou uzavřené.
- **Navazuje:** [AR-07B](ARCHIVIST_AR07B.md). AR-08 se bez výslovného souhlasu nezahajuje.
