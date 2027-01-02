# RadimHub Shell

## 1.6.1 – 2027-01-02

Opravy příkazové palety (`Ctrl+P` / `Ctrl+Shift+P`). Formát nastavení ani záloh se nemění.

- **Hledání v datech modulů:** paleta nově opravdu najde mapy Mastermindu (název, skupina, štítky), záznamy Heritage (název, město a název místa, česky i německy), odkazy Pathfinderu a recepty Cookbooku (název, popis, štítky). Dříve hledala v souborech a polích, které tyto moduly nepoužívají, takže vracela jen Memoir a Calendar. Text uvnitř map se neprohledává.
- **Více slov:** mimo Memoir nemusí slova stát vedle sebe ani ve stejném pořadí. Nález z dlouhého popisu ze seznamu nezmizí a ukáže se místo, kde slovo je.
- **Archiv, koš a hesla:** archivované a smazané mapy se nenabízejí a hesla v odkazech se nezobrazí.
- **Cookbook:** hledání už nenechá otevřenou databázi, což mohlo až do restartu bránit obnově ze zálohy.

## 1.6.0 – 2027-01-01

Formát nastavení (`schemaVersion: 1`) ani starší zálohy Backup V2 se nemění; Arcade je v Backup V2 volitelná součást, takže automatické zálohy běží dál bez zásahu.

- **Nový modul Arcade 0.1.0 (minihry):** přibyla sekce **Zábava a minihry** na obrazovce Domů, vlastní vektorový artwork, přibalená historie změn v *O aplikaci* a podpora **Backup V2** (statistiky, předvolby a rozehraná partie Sudoku).

## 1.5.0 – 2027-01-01

Formát nastavení (`schemaVersion: 1`) ani záloh Backup V2 se nemění, automatické zálohy běží dál bez zásahu.

- **Příkazová paleta a globální lokální hledání (`RH-017`, `Ctrl+P` / `Ctrl+Shift+P` a ikona lupy v hlavičce):** okamžité spuštění všech modulů a akcí Shellu (přepnutí motivu, rozložení Domů, Nastavení, Zálohování a údržba, Přehled úloh, O aplikaci, zavření záložek) a read-only hledání bez ohledu na diakritiku napříč daty Memoiru (včetně přímého skoku na stránku), Calendaru, Mastermindu, Heritage, Pathfinderu a Cookbooku.
- **Hlavička a volitelné obnovení záložek:** přepínač tmavého a světlého motivu přímo v hlavičce (`ShellTheme`) a volba „Obnovit otevřené záložky při spuštění“ v *Nastavení › Obecné* (výchozí vypnuto).
- **Živé Domů a klikací InfoCenter:** přímý odkaz „Otevřít zálohy“ do *Nastavení › Zálohování a údržba* a klikací záznamy Calendaru; aktualizované popisy Scribe a `PdfProcessing`.

## 1.4.0 – 2026-12-31

- Backup V2 a stránky zálohování a obnovy podporují novou součást „Memoir – obrázky a soubory“ pro Memoir 0.4.0 (společný výběr v ruční záloze, příprava úložiště a pravidlo obnovy jen společně s Memoirem v režimu Nahradit).

## 1.3.0 – 2026-12-31

- Nový modul Harvester 0.1.0 (stahování produktových obrázků, štítků a infolistů) na obrazovce Domů, v navigaci a v přehledu O aplikaci včetně jeho historie změn. Nahrazuje dosavadní neaktivní kartu.
- Backup V2 zahrnuje seznam produktů a nastavení Harvesteru. Stažené soubory a výsledky se nezálohují.
- Dokud Harvester stahuje, zavření aplikace ani obnova dat neproběhnou.
- Popisky Scribe v Nastavení a v O aplikaci odpovídají všem třem režimům.

## 1.2.0 – 2026-12-27

- Nový modul Cookbook 0.1.0 (kuchařka) na obrazovce Domů, v navigaci a v přehledu O aplikaci včetně jeho historie změn. Nahrazuje dosavadní neaktivní kartu MyCookbook.
- Backup V2 zahrnuje recepty, suroviny, kolekce i fotografie Cookbooku. Obnova chrání rozepsaný recept a stránka záloh řekne, proč Cookbook zálohu zastavil.
- Zavření aplikace se zeptá i na rozepsaný recept.

## 1.1.0 – 2026-12-26

- Nový modul Scribe 0.1.0 (převod PDF na obrázky) na obrazovce Domů, v navigaci a v přehledu O aplikaci včetně jeho historie změn. Nahrazuje dosavadní neaktivní kartu.
- Backup V2 zahrnuje vlastní profily a výstupní složku Scribe.
- O aplikaci uvádí knihovnu `RadimHub.PdfProcessing` 0.1.0 a její historii změn.

## 1.0.1 – 2026-12-25

- **Heritage 1.5.0 (`HER-142-01`, varianta A):** odpojeno přímé spouštění Backup V2 z modulu Heritage (`archivist.ArchiveCatalogs`) tak, aby zálohování katalogů Heritage spouštěl výhradně Shell a Heritage zálohoval jen galerii médií. Do `V2Live.Heritage` přidána pouze read-only metoda `FindLatestArchiveAsync` pro diagnostiku stáří poslední katalogové zálohy v Backup V2; ochrana starších připnutých R4 `v1` archivů a formát Backup V2 zůstávají beze změny.

## 1.0.0 – 2026-12-25

Milník modernizace platformy RadimNexus (etapa 3 / RH-010 / PLAT):

- **Nedestruktivní dvoufázové ukončování (`PLAT-F01`, `SB-RV-01/02/01B`):** sjednocená kontrola běžících úloh, kritických zápisů Backup V2 / obnovy, neuložených editorů všech 8 modulů a poznámek Memoiru na Domů před nevratným ukončením; odstraněn dvousekundový short-circuit i přepisování stavových hlášek; opraveno okamžité vyřazení `ShellSettingsStore` při `RestoreOutcome.Committed` v `V2Live.ApplyAsync`.
- **Živý přehled úloh (`PLAT-F03`):** centrální dialog `Stav a úlohy RadimNexusu` (`TasksDialog`) s živým průběhem, bezpečným rušením neběžících kritických zápisů a sjednoceným vstupem z hlavičky, stavové lišty, Domů, InfoCentra i System Tray.
- **Nulové klidové překreslování (`PLAT-F05`):** revizní podpis stavové lišty snížil klidové překreslování ze 192 na 0 za 30 s a klidové CPU na ~0,16 % jednoho jádra.
- **Diagnostika Recovery a ruční uvolnění automatických záloh (`PLAT-F08`, `P-06` varianta B):** read-only karta `Stav obnovy (Recovery)` v Nastavení s bezpečným exportem diagnostiky a dialog `Uvolnit starší automatické zálohy…` s tvrdou ochranou připnutých záloh, Heritage R4 a poslední ověřené zálohy aktivního plánu.
- **Konzistence přehledů (`PLAT-F11`):** doplněny `ArchiveProcessing` a `Archivist.Data` v „O aplikaci“, vyřazena vydaná Singularity z `PlannedModules`.

## 0.15.1 – 2026-12-24

- Napojení modulu Heritage 1.3.0 na existující Backup V2 úložiště Shellu (`ICatalogBackupBridge` ve `V2Live`): automatické dohledání nebo vytvoření spárované katalogové zálohy a připnutí spárovaných spravovaných archivů proti automatické retenci bez změny formátu Backup V2 ani smluvního API.

## 0.15.0 – 2026-12-20

- Nový modul Heritage 1.0.0 (dříve připravovaný jako Archivist) na obrazovce Domů, v navigaci a v přehledu O aplikaci včetně jeho historie změn.
- Backup V2 zahrnuje katalogy Heritage. Původní obrázky v záloze nejsou, na jejich verzovanou zálohu modul naváže vlastní katalogovou zálohou. Obnova chrání rozepsaný záznam a odmítne se, dokud zůstává nedokončené přejmenování obrázků.
- Stránky záloh a obnovy pojmenují Singularity a její rozsah. Dosud ji uváděly jako neznámou komponentu.

## 0.14.0 – 2026-12-20

- Aktivní modul Singularity 1.0.0 (`ArchiveTool`, RH-048) na obrazovce Domů, v horní navigaci a v přehledu O aplikaci (včetně přibaleného changelogu Singularity a `RadimHub.ArchiveProcessing`).
- Volitelná komponenta Backup V2 `archive-tool` pro zálohu a obnovu pracovních profilů Singularity se sanitizací strojových cest a zpětnou kompatibilitou se staršími zálohami.

## 0.13.0 – 2026-12-17

- Mastermind v katalogu modulů a v přehledu O aplikaci.
- Backup V2 zahrnuje spravované mapy Mastermind včetně vložených obrázků, knihovnu a vlastní motivy. Selektivní obnova chrání neuložené mapy před restartem.

## 0.12.1 – 2026-12-17

- Karta Calendaru na obrazovce Domů započítává i celodenní události. U probíhajících událostí z předchozích dní ukazuje konec.

## 0.12.0 – 2026-12-16

Modernizace Nastavení a Domů (SET-A až SET-F, SET-R01 až SET-R17).

- Nastavení: ploché menu s ikonami (Vzhled, Obecné, Zálohování a údržba, O aplikaci), karty sekcí, přepínače a okamžité ukládání; nový vektorový symbol Nastavení. Rychlejší otevření (stránky se rozvrhnou jednou, Zálohování a O aplikaci se sestaví až při prvním otevření).
- Zálohování a údržba: Ruční záloha ve třech krocích do datové nebo vlastní složky (i USB disk či flash disk naformátovaný NTFS), po ověření zůstane jen soubor zálohy; Automatické zálohy s intervalem 14 dní, vlastním intervalem v hodinách/dnech/týdnech a limitem v MiB/GiB; Obnova ve třech krocích s volbou Sloučit/Nahradit; Diagnostika a úložiště s metrikami a pruhy podílu interních dat.
- O aplikaci: Přehled aplikace s výraznou verzí a skutečnými verzemi součástí, Historie změn z přibalených changelogů s čitelnými odkazy.
- Centrální stránka Profily odstraněna (správa profilů je v Prismu).
- Domů: Editorial Workspace jako typografické řádky, Application Dock jako spodní spouštěč s vlastním posuvem, Dashboard s kompaktními řádky modulů, Mastermind ve skupině Katalogy a sbírky, jemnější tónované pozadí, nové vektorové artworky a identita Nastavení.
- Nezávislý posuv bočních panelů; stavový řádek na jeden řádek s výpustkou a celým textem v tooltipu.

## 0.11.0 – 2026-12-14

- Společná ikona RadimNexusu umožňuje obnovit okno, otevřít úlohy a Nastavení nebo aplikaci ukončit. V Obecných lze zapnout skrývání při minimalizaci či zavření, skrytý start a spuštění po přihlášení. Připravované karty mají stejné rozměry jako aktivní.

## 0.10.0 – 2026-12-14

- SPB-V2-CLEANUP: Backup V2 je jediný systém záloh. Nastavení › Zálohování má karty Ruční záloha, Automatické zálohy a Obnova; karty, plánovač a obnova V1 byly odstraněny. Soubory V1 se nemažou.
- Ruční záloha jedním tlačítkem „Vytvořit zálohu“: kontroly proběhnou automaticky, výběr Synapse je souhlasem se zahrnutím jeho textu, dotaz jen u rozepsané poznámky Calendaru; výsledek uvádí ověření integrity a umístění.
- Zapnutý plán V1 bez evidence V2 se oznámí a předvyplní interval; nic se nezapne. Archiv V1 Obnova srozumitelně odmítne.
- Domů, InfoCenter a Úložiště ukazují jen zálohy V2 (`Backups\V2`).

## 0.9.0 – 2026-12-14

- Modul Memoir (RH-079). Volitelná nástěnka Připnuté poznámky na Domů ve všech čtyřech rozloženích (Nastavení › Vzhled), s přímou editací, odepnutím a otevřením v Memoiru.
- Nastavení se otevírá jako plnohodnotná záložka. Classic Grid skládá kategorie v řádcích se společným horním okrajem.
- Memoir je součástí záloh a obnovy V2 (a V1); ruční záloha V2 a obnova nejprve uloží rozpracované změny.

## 0.8.0 – 2026-12-13

- Domů s tematickými kategoriemi, nastavitelnými kartami a hodinami, živým Calendarem a volitelným InfoCenter. Okamžitá volba rozložení a vzhledu karet. Nastavení se otevírá na Vzhledu, přehled modulů je v O aplikaci.

## 0.7.0 – 2026-12-13

- **Zálohy V2 v Nastavení › Zálohování (SPB-V2).** Nové karty Ruční záloha V2, Automatické zálohy V2 a Obnova V2 za nezměněnými kartami V1: ruční záloha do soukromé složky `Backups\V2`, načtení zálohy z pevného místního disku, náhled a potvrzená obnova s řízeným restartem.
- Automatické zálohy V2 jsou vypnuté, dokud je uživatel nezapne; běží po kontrole V1 s oddělenou evidencí. Automatické odstraňování starších záloh V2 neprobíhá. Zálohy V1 a jejich evidence zůstávají beze změny, nic se nemigruje.

## 0.6.1 – 2026-12-11

- Domovská karta Calendaru rozlišuje poznámky a časované události a zobrazuje jejich čas.
- Existující obnova umí cíl preferencí rozložení Calendaru; při nedostupném cíli bezpečně odmítne zápis.

## 0.6.0 – 2026-12-06

- **RadimNexus (RH-066).** Zobrazovaný název aplikace je RadimNexus s novým logem, ikonou a dialogem O aplikaci; moduly se zobrazují jako Pathfinder, Prism, Synapse a Calendar. Spustitelný soubor `RadimHub.Shell.exe`, datová složka `%LOCALAPPDATA%\RadimHub`, ID modulů a assembly se nemění.
- Nový header s návratem Domů, dynamickými záložkami otevřených modulů (jedna záložka na modul, přetažení, kontextová nabídka, přetečení, klávesové zkratky) a bezpečným zavíráním: rozpracovaná práce se uloží nebo zavření odmítne, běžící úlohy záložku drží otevřenou. Modul, jehož uvolnění selže, je do restartu nedostupný a obnova dat se do restartu odmítne.
- Domovská obrazovka Command Center se čtyřmi rozloženími (Classic Grid, Dashboard Workspace, Application Dock, Editorial Workspace) volitelnými v Nastavení › Vzhled › Domovská obrazovka. Volba se projeví bez restartu a zachová záložky.
- Velké hodiny vpravo dole s českým datem, ISO týdnem, jmeninami a státními svátky. Adaptivní rozložení využívá plochu okna od minima po ultrawide a 4K.
- Přehled se skutečnými daty: stav aplikace a úlohy, poznámky Calendaru na 14 dní (jen čtení) a stav automatických záloh. Čte se mimo UI vlákno jen na viditelném Domů; souhrn Synapse a oblíbené odkazy Pathfinderu v přehledu zatím nejsou.
- `settings.json` zůstává ve schématu 1 s volitelným `homeLayout`; zapisuje se jen pro jiné než výchozí rozložení. Starší verze soubor s jiným rozložením odmítnou (zápis zablokují, data nemění); před návratem ke starší verzi přepněte na Classic Grid.
- Pathfinder má na domovské kartě a v záložce nový motiv kompasu (RN-05).
- Název a verze aktivního modulu jsou ve stavové liště vpravo místo samostatné verze v horní liště (RN-06). Na Domů a v Nastavení se verze modulu nezobrazuje, verzi RadimNexusu ukazuje O aplikaci.
  [Zadání a stav](../../docs/RADIMNEXUS.md)

## 0.5.0 – 2026-12-05

- **Důležité: jednosměrná migrace katalogu XML v14 → v15.** Při prvním otevření XML Feed Exploreru 0.6.0 se katalog `feed.db` převede na schéma v15. Před převodem RadimHub uloží ověřenou ochrannou kopii stavu v14 do `%LOCALAPPDATA%\RadimHub\Recovery\catalog-migration`. Starší verze RadimHubu převedený katalog neotevřou. Před aktualizací doporučujeme vytvořit ruční zálohu RadimHubu. Postup a návrat jsou popsané v [provozních postupech](../../docs/RECOVERY_OPERATIONS.md).
- Centrální Nastavení se sekcemi Obecné, Vzhled, Moduly, Profily, Zálohování, Úložiště, Diagnostika a O aplikaci.
- Globální záloha Shellu a všech čtyř modulů do jednoho verzovaného souboru: ruční i plánované automatické zálohy s nastavitelným počtem uchovávaných záloh a volitelnou ověřenou kopií do externí složky, mapované jednotky nebo síťové cesty. Volný text konfigurace XML vyžaduje místní schválení.
- Selektivní obnova po komponentách v režimu Sloučit nebo Nahradit s náhledem změn, konflikty, bodem návratu a řízeným restartem.
- Startovní zotavení přerušené obnovy proběhne před otevřením editorů. Nejasný stav zablokuje zápisy (Blocked), dočasně nedostupné úložiště zotavení odloží (Deferred).
- Nečitelná evidence automatických záloh se nepřepisuje a Shell na ni konkrétně upozorní. Hlášení při nesprávných oprávněních složky Recovery odliší zkopírovanou datovou složku od nedokončené obnovy.
- Stránka Úložiště ukazuje orientační velikost bodů návratu, migračních kopií katalogu a automatických záloh a postup bezpečného ručního úklidu.
- Distribuce obsahuje licenční upozornění knihoven katalogu XML (Microsoft.Data.Sqlite, SQLitePCLRaw, SQLite, SharpZipLib).
  [Zadání a stav](../../docs/SETTINGS_PROFILES_BACKUP.md) · [Kvalifikace RH-050](../../docs/RH-050_QUALIFICATION.md)

## 0.4.0

- Domovská obrazovka nabízí nový modul Kalendář 0.1.0 (týdenní poznámky). Karta používá jeho motiv stolního kalendáře se spirálou a růžový akcent.
- Sestavení Release spolehlivě přibalí izolovaný XmlWorker i na SDK, které cesty jeho souborů dříve vyhodnocovalo vůči složce Shellu.
- Pro společné ověřovací sestavení jsou k 3. 12. 2026 schválené Kalendář 0.2.0, Image Converter 0.4.1, XML Feed Explorer 0.5.0 a izolovaný XmlWorker 0.4.0.

## 0.3.0

- Shell používá sdílené ovládací prvky RadimHubu a jednotné povrchy, rámečky a indikátory zaměření ve světlém i tmavém motivu.

## 0.2.0

- Redesign domovské obrazovky: kompaktní header, responzivní modulové karty a přehlednější stavová lišta s úplnými podrobnostmi chyb.
- Nové opakovaně použitelné UI komponenty, jednotná typografie a samostatná tmavá i světlá paleta Shellu.
- Vizuální identity modulů: tyrkysové propojené uzly Rozcestníku, modrofialové obrazové vrstvy Image Converteru a náhradní profil neznámých modulů.
- Přístupnost: ovládání klávesnicí, popisy ovládacích prvků, vždy viditelný focus ring karet a lepší kontrast primárních tlačítek.
- Rozložení pro dvě i více karet, přepočet při změně šířky a DPI a odstranění přetrvávajícího vodorovného scrollbaru při zúžení okna.
- Zachované funkční jádro, API, datové formáty, nezávislé motivy a verze modulů.

## 0.1.0

- Domovská nabídka, navigace, motivy, nastavení a správa modulů a úloh.
