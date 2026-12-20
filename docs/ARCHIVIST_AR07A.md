# Archivist – AR-07A: Nastavení a záloha katalogu přes Backup V2

Stav: **20. 12. 2026** · Větev: `feature/archivist-audit` · Výchozí commit: `c2a1377`.

Autorský verdikt: **GO k nezávislému review**. Čeká se na nezávislé review. **AR-07B není zahájena** a vyžaduje samostatné schválení.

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

**Záloha** drží po dobu čtení všechny soubory katalogů otevřené a ukládání počká, nejvýš 30 sekund. Každý katalog se celý ověří. Záloha se odmítne s důvodem, když

- je katalog, jeho původ nebo seznam poškozený či neúplný,
- chybí soubor uvedený v seznamu,
- není dokončené přejmenování obrázků (čeká se 5 sekund).

V takovém případě nevznikne žádný archiv. Uživatel může Archivist z výběru odebrat a zálohovat zbytek.

**Obnova** umí jen **nahrazení** celé kolekce. Sloučení není nabízené, důvod je napsaný na stránce. Platí:

- Náhled říká, které katalogy přibudou, změní se, zůstanou a které se odstraní.
- Výměna je atomická přes společný deník obnovy. Chyba uprostřed vrátí původní stav.
- Poškozené místní úložiště obnově nebrání, naopak ho opraví.
- Ostatní moduly, `workspace.json`, mezipaměť, deník přejmenování a originály zůstávají beze změny. Obnova nespouští kopírování médií ani nepřipojuje původní NAS.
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

## 9. Testy (Release win-x64, 20. 12. 2026)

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

## 10. Výkon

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

- **Originály obrázků nejsou nijak zálohované.** Řeší až AR-07B.
- Poškozený katalog zastaví celou zálohu, ve které je Archivist vybraný. Jde o záměr: částečná záloha by vypadala jako úplná.
- Automatické plány je potřeba ručně doplnit o Archivist.
- Po každém nahrazení zmizí katalogy, které v záloze nejsou. Náhled je počítá jako „odstranit“ a společný mechanismus před obnovou vytvoří bod návratu.
- Ověřeno jen na syntetických datech. Se skutečným katalogem se nepracovalo.
- **Fyzický tisk a měření pravítkem (AR-06c): NOT RUN.** AR-07A tiskový kód nemění.

## Stav předání

- **Hotovo:** A-01 až A-06 včetně kandidáta a dokumentace.
- **Rozpracováno:** nic.
- **Zbývá mimo AR-07A:** nezávislé review, potom samostatné schválení AR-07B.
- **Další krok:** review této etapy. AR-07B ani AR-08 se bez výslovného souhlasu nezahajují.
