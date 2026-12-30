# Heritage (Archivist)

Modul vznikal pod názvem Archivist. Identifikátor modulu, složka dat a formáty souborů ho používají dál, proto zůstávají platné dřívější profily i zálohy.

## 1.8.0 – 2026-12-30

Nový vzhled katalogu. Údaje v záznamech, formát katalogu ani zálohy se nemění.

- **Karty:** velký obrázek celé strany a pod ním název, období, místo, štítky a značky pro rub, odeslání a polohu na mapě.
- **Lístky:** druhý vzhled dlaždic, obrázek vedle vypsaných údajů. Pomlčka ukáže, co ještě chybí vyplnit. Vzhled se volí v Nastavení, Vzhled katalogu, a platí i pro kolekce a Hledám.
- **Seznam jako tabulka:** sloupce s pevným záhlavím. Klepnutí na Název, Město, Období nebo Číslo seřadí, druhé klepnutí obrátí pořadí. V kolekci zůstává ruční pořadí.
- **Přepínač dlaždic a seznamu** je v liště katalogu. Zvolené zobrazení i řazení vydrží po restartu.
- **Hledám:** zdroj, poznámka a Označit jako získané v Kartách i Lístcích.
- **Nápovědy** u značek a u zkrácených názvů. Když se první štítek nevejde celý, zobrazí se zkrácený.
- **Oprava:** velikost karet jde měnit i klávesami.
- **Datová knihovna (`RadimHub.Archivist.Data` 1.7.0):** řazení podle názvu, města a období oběma směry a uložená volba vzhledu.

## 1.7.0 – 2026-12-30

Import a úprava vícestránkových dokumentů. Formát katalogu ani záloh se nemění, starší záznamy zůstávají beze změny.

- **Dotaz po přetažení:** po přetažení nebo výběru obrázků se Heritage zeptá, co přidáváte: samostatné dokumenty s druhem u každého obrázku, jeden vícestránkový dokument, nebo několik obrázků spojených do dokumentu. Do potvrzení se nic nekopíruje ani neukládá.
- **Nový vícestránkový dokument:** leporelo, brožura, kniha nebo jiný dokument najednou ze všech skenů. Líce a ruby se mohou střídat, následovat po sobě, nebo mohou být jen líce. Pořadí jde změnit myší nebo klávesami Ctrl + šipky.
- **Strany přímo v editoru:** pruh stran pod velkým obrázkem, přidání, přesun, nahrazení, odebrání a vrácení stran bez dalšího okna. Všechno zapíše až tlačítko Uložit. Samostatné okno Strany a panely je zrušené.
- **Typ a druh:** vícestránkový dokument má vlastní volbu druhu a při změně typu zůstává první obrázek první stranou.
- **Detail leporela** počítá panely a u leporela jen s líci nenabízí doplnění rubu ani stranu B.
- **Oprava:** ve vysokém kontrastu Windows je v oknech Heritage znovu vidět hlavní tlačítko.
- **Datová knihovna (`RadimHub.Archivist.Data` 1.6.0):** `PageDraft`, koncept stran vícestránkového dokumentu, který se ukládá spolu se záznamem.

## 1.6.0 – 2026-12-28

Editace záznamu s velkým obrázkem a podrobnější údaje o místě. Formát katalogu ani záloh se nemění, starší záznamy zůstávají beze změny.

- **Nové rozložení editoru:** vlevo velký ostrý obrázek vybrané strany s náhledy líce a rubu, vpravo formulář s poli širokými podle obsahu. Při posouvání formuláře zůstává obrázek na místě, v úzkém okně je nad formulářem.
- **Práce s obrázky:** soubor jde přetáhnout na malý líc, malý rub i na velký obrázek. Strany se přepínají kliknutím nebo klávesou Enter.
- **Město a místo zvlášť:** oddíl Místo má název, německý název a popis. Nová pole najde hledání a ukáže je detail záznamu; německý název místa jde měnit i hromadně.
- **Navrhnout název** a tisk záznamu použijí německý název místa, když český chybí.
- **Hledám:** poznámka a zdroj se ukážou až po zaškrtnutí, nebo když už jsou vyplněné.
- Filtr a statistika „Bez popisu lokality“ se jmenují „Bez názvu místa“ a počítají i s německým názvem.
- **Datová knihovna (`RadimHub.Archivist.Data` 1.5.0):** pole `location.germanLabel` a `location.description` v záznamu, hledání, návrhu názvu, hromadných úpravách a statistikách.

## 1.5.0 – 2026-12-25

Nezávislá záloha galerie (`HER-142-01`) a plynulá navigace mezi záznamy v otevřeném prohlížeči (`Continuous Gallery Viewer`). Formát Backup V2 i starší R4 zálohy (`version: 1`) zůstávají plně zachované a obnovitelné.

- **Nezávislá záloha galerie (`HER-142-01`):** Oddělení uživatelského rozhraní i skutečných zálohovacích procesů. Katalogy Heritage zálohuje a obnovuje výhradně RadimNexus (Backup V2); Heritage samostatně zálohuje, ověřuje a obnovuje pouze originální obrazová média bez generovaných náhledů a mezipaměti.
- **Zjednodušené nastavení a dialogy záloh:** Odstraněn přepínač režimu („Jen katalog“ / „Katalog a média“), ruční výběr/vytváření katalogového archivu v Heritage i automatické vyvolávání Backup V2 z Heritage. Doplněna pouze read-only diagnostika rozdílu stáří záloh (katalog vs. galerie) a bezpečná migrace/ignorování starého pole `mediaBackup.mode` v `workspace.json`.
- **Bezpečné samostatné připojení a plná kompatibilita R4 v1:** Nové nezávislé zálohy galerie používají manifest R4 `version: 2` (`catalogBackup: null`) se SHA-256 integritou. Připojení obnovené složky médií ke katalogu ověří obsah a vazby a při jakémkoliv nesouladu operaci odmítne beze změny katalogu. Starší spárované R4 `v1` manifesty se nikdy nepřepisují, zůstávají čitelné i obnovitelné a jejich připnuté `.rhbackup` archivy v Backup V2 zůstávají chráněné.
- **Continuous Gallery Viewer:** V otevřeném prohlížeči (`ImageViewerForm` i `MultiPageViewerDialog`) přidána navigace předchozí/další záznam tlačítky a klávesami `Ctrl+Left` / `Ctrl+Right`, zobrazení názvu záznamu a pozice (`12 / 148`) v aktuálním filtrovaném a seřazeném výsledku (katalog, kolekce, Hledám), neaktivní hranice bez zacyklení, samostatná navigace líc/rub a stran/panelů (`Left`/`Right`), asynchronní přednačítání sousedních náhledů mimo UI vlákno a bezpečné zobrazení záznamů bez médií či s chybějícím souborem.
- **Datová knihovna (`RadimHub.Archivist.Data` 1.4.0):** R4 manifest `version: 2` (`catalogBackup: null`) se striktním oddělením v1/v2, `MediaBackup.PrepareIndependent`, `MediaConnection.CheckStandalone` / `ConnectStandalone`, `ICatalogBackupBridge.FindLatestArchiveAsync`, `CatalogStore.MediaBackupFolder` / `SetMediaBackupFolder`.

## 1.4.1 – 2026-12-25

- Napojení datové a obrazové vrstvy (`Archivist.Data` 1.3.1) na sdílenou bezpečnou inicializaci ImageMagicku (`ImageRuntime.EnsureInitialized()` + PNG IHDR preflight, `PLAT-F02`) – odstraněn konflikt pořadí otevření Prism ↔ Heritage u velkých snímků do `40 000 px`.
- Integrace editoru a tisku Heritage do nedestruktivního dvoufázového ukončování Shellu (`HasUnsavedChanges`, `SaveForAppCloseAsync`, `DiscardForAppClose`, `PLAT-F01`).

## 1.4.0 – 2026-12-25

Vícestránkové sbírkové předměty (brožury, leporela, knihy a vícestránkové dokumenty) nad jednotným datovým modelem bez narušení rychlého workflow pro pohlednice.

- **Nové typy a metadata:** Přidány typy `Brožura` (`booklet`), `Leporelo` (`accordionFold`), `Kniha` (`book`) a `Vícestránkový dokument` (`multipageDocument`) včetně podmíněných polí (autor, vydavatel, místo vydání, jazyk, edice, náklad, rozměry, očekávaný počet stran/panelů, vazba, způsob skládání, pořadí rubu a stav exempláře).
- **Univerzální model a stabilní identity:** Strany a panely se adresují stabilní dvojicí `(componentId, pageId)` nezávisle na pořadí; oddělená evidence fyzické existence (`Přítomný` / `Chybí fyzicky` / `Neznámý`), stavu, poznámky a titulního snímku s bezpečnou synchronizací pro galerii a zpětnou kompatibilitu se 1.3.0.
- **Editor stran a panelů:** Virtualizovaný filmový pás (`PageFilmstripView`), hromadný import s přirozeným řazením, přidávání oboustranných panelů leporela, přesuny beze změny ID a názvů souborů, nastavení titulního snímku a nedestruktivní odebrání vazby.
- **Specializovaný prohlížeč dokumentu:** Režimy `Jedna stránka`, `Dvoustrana` (pro brožury a knihy s respektem k chybějícím stranám), `Leporelo – rozvinutý pás` (přepínač Strana A/B podle pořadí rubu) a `Přílohy`.
- **Galerie, vyhledávání, statistiky a diagnostika:** Stručný údaj počtu stran/panelů na kartě, vyhledávání v nových metadatech, oddělené počty fyzických předmětů / stran / panelů / skenů ve statistikách a ochrana záměrně nenaskenovaných či chybějících stran v Diagnostice.
- **Datová knihovna (`RadimHub.Archivist.Data` 1.3.0):** `DocumentStructure`, `PageRef`, autoritativní mutace struktury dokumentu, rozšíření `RecordSchema`, `CatalogSearch` a `CatalogStats`.

## 1.3.0 – 2026-12-24

Revize zálohování médií (R4), vizuální odlišení karet WANTED a vyčištění prázdných obrazových vazeb. Formát katalogu, mediálního úložiště i kontejneru Backup V2 zůstávají plně zpětně kompatibilní.

- **Wishlist (`WANTED` karty):** Jemné sběratelské červené tónování pozadí celé karty `WANTED` v katalogu i v pohledu *Hledám* pro světlý i tmavý motiv při zachování banneru `WANTED`, štítků, výběru, hover a režimu vysokého kontrastu.
- **Odebrání obrázku a vyčištění prázdných vazeb:** V editoru záznamu přidáno tlačítko `Odebrat` u Líce i Rubu (s možností `Vrátit`; soubory na disku nikdy nemaže). V `Diagnostika a párování obrázků…` přibyla detekce nepropojených prázdných vazeb bez souboru a akce `Vyčistit prázdné vazby` s potvrzením.
- **Revize zálohování R4:** Odstraněna nutnost ručně vytvářet či hledat katalogový archiv `.rhbackup` při zálohování médií. Heritage automaticky vyhledá kompatibilní katalogovou zálohu RadimNexusu (Backup V2) nebo si ji před zálohou médií nechá vytvořit službou Shellu, a spárované spravované archivy automaticky chrání před retencí připnutím.
- **Přehlednější nastavení záloh:** Jasné rozdělení odpovědností (katalogy zálohuje a obnovuje RadimNexus, Heritage spravuje pouze originální média), automatické dohledání spárovaného katalogového archivu při kontrole i obnově.
- **Datová knihovna (`RadimHub.Archivist.Data` 1.2.0):** Kompatibilní rozšíření `ICatalogBackupBridge`, `CatalogBackupMatch`, `MediaBackup.PreparePending` / `CurrentFingerprint` a `MediaStatus.FindArchive` přes můstek Shellu.

## 1.2.1 – 2026-12-24

Pět cílených vylepšení na základě praktického používání 1.2.0, bez změny datového formátu, profilu ani ostatních modulů.

- **Dialog sjednocení názvů obrázků (R3):** Přidán filtr stavu (`Vše`, `Připraveno`, `Konflikty a kolize`, `Chybí soubor`, `Již správně` s počty), textové vyhledávání a vícenásobný výběr řádků. Tlačítko sjednocení zpracuje ručně vybrané připravené řádky, jinak všechny aktuálně vyfiltrované připravené řádky.
- **Obrázky ve velkém rozlišení:** Navýšeny limity dekódování (`256 MiB`, `300 MP`, `40 000 px`), serializace plného dekódování nad `80 MP` proti špičkám paměti a konkrétní diagnostika rozměrů při překročení limitu.
- **Obsazování děr v číselné řadě ID:** Nové záznamy (ručně i dávkově z obrázků) obsazují nejnižší volné `P000001..` po smazaných záznamech při zachování ochrany aktivních záznamů, kolekcí, konfliktů, karantény i existujících souborů `Pxxxxxx_*` ve složce médií.
- **Našeptávání země v editoru:** Pole `Země` při ručním psaní přednabízí návrhy z offline číselníku ISO 3166-1 (kód, český i anglický název bez diakritiky) se zachováním možnosti volného vlastního textu.
- **Klikací zóny karet v galerii:** Jednoklik na oblast obrázku okamžitě otevře zvětšený náhled; prostor pod obrázkem jednoklikem vybere kartu a dvojklikem otevře detail (jednotně v katalogu, kolekcích i Hledám).
- **Datová knihovna (`RadimHub.Archivist.Data` 1.1.1):** Kompatibilní rozšíření limitů dekódování, obsazování děr v ID (`NextId`/`NextFreeIds`) a výběru podmnožiny plánu R3 (`ImageRenamePlan.Subset`).

## 1.2.0 – 2026-12-21

Prezentační detail záznamu, místa se zeměmi, dohledání přesunutých obrázků a úpravy galerie a editoru. Datový formát se rozšiřuje jen kompatibilně: katalogy z 1.2.0 otevře a uloží i 1.1.0.

- **Prezentační detail:** Pohlednice vlevo jako fyzický předmět (Líc a rub / Jen líc / Jen rub, náhledy součástí, zvětšení), údaje vpravo v přehledných blocích s hlavičkou, kolekcemi a polohou na mapě z uložených dlaždic. Lišta záznamu s návratem do katalogu, listováním ve výběru, Na mapě, Tisk, Upravit a nabídkou •••. Přizpůsobuje se malému oknu, DPI a tmavému motivu.
- **Galerie a karty:** ID jako hlavní nadpis a vlastní název jako druhý řádek bez prázdného místa, jeden model rozložení karty pro katalog, kolekce i Hledám. Jednoklik otevře zvětšený náhled, dvojklik a Enter detail. „Vybráno: N“ a „Zrušit výběr“ jsou trvale v liště, Esc ruší výběr.
- **Generátor názvů:** Přirozený popis z místa, motivu a období bez ID a technických kódů, v editoru i v hromadných úpravách.
- **Místa a země:** Úplný slovník zemí ISO 3166-1 (Unicode CLDR 47, česky a anglicky), země u míst, filtr podle země, detail místa s aliasy a počtem záznamů a „Zobrazit v galerii“.
- **Obrázky:** Hromadné dohledání přesunutých obrázků pod složkou médií s náhledem a potvrzením. Editor má sekci Obrázky s přetažením líce a rubu. Dialog sjednocení názvů předvolí rozsah a ukazuje počty.
- **Editor:** Sekce jako karty ve dvou sloupcích a rychlejší otevření.
- **Datová knihovna (`RadimHub.Archivist.Data` 1.1.0):** Slovník zemí, země u míst, plán dohledání obrázků a čtení mapových dlaždic jen z mezipaměti; vše jako kompatibilní rozšíření.

### Známá omezení

- Při ručním sloučení stejnojmenných míst ve verzi 1.1.0 se může ztratit země jednoho z nich.
- Fyzické přetažení z Průzkumníku Windows, skutečné nastavení DPI a režim vysokého kontrastu Windows nebyly automaticky ověřeny, jen emulovány.

## 1.1.0 – 2026-12-21

Modernizace sběratelského UX bez změny datového formátu, profilu, záloh ani ostatních modulů.

- **Katalog a náhledy:** Velké obrazové karty (100 % / 140 % měřítko s poměrem stran bez ořezu), samostatná stránkovací a výběrová lišta mimo posuvný viewport, vyšší hrany náhledů 320 / 768 px a paměťový rozpočet LRU (240 položek / 96 MiB).
- **Profil záznamu a editor:** Samostatná pracovní stránka profilu s lícem a rubem současně, asynchronním dekódováním (strop 1536 px), přepínáním dalších stran/součástí a zachováním návratového kontextu galerie; explicitní režim editoru s ochranou neuložených změn.
- **Kolekce, Hledám a štítky:** Vizuální portfolio kolekcí s obálkami a detail členů v uloženém pořadí; pohled Hledám (Wishlist) sdílející měřítko galerie se zdrojem, poznámkou a akcí Získáno; jednotné vykreslování štítků včetně stylů, ikon a kontrastu.
- **Opravy po review (HER-UX-REVIEW-FIX):** Zachování kontextu otevřeného profilu po uložení (včetně skrytí filtrem), obranná kontrola navigace `Browse()` mimo výsledky, konzistentní obnova katalogu po návratu z kolekce a čistý reset stavu při přepnutí katalogu.

## 1.0.0 – 2026-12-20

První produkční vydání. Heritage je nativní nástupce samostatné aplikace PostcardCollector 1.7.0, bez WebView a bez nové databáze.

- Katalogy pohlednic, fotografií a dokumentů v JSON se schématem, atomickým ukládáním, kontrolou vnější změny a ochranou rozepsaných úprav.
- Import exportu PostcardCollectoru 1.7.0 s rozborem předem, karanténou a doloženým výsledkem. Zdrojový soubor se nemění.
- Galerie se stránkováním, náhledy, hledáním a kombinovatelnými filtry; editor pěti typů záznamů, kolekce, Wishlist, štítky, slovník míst a hromadné úpravy.
- Původní obrázky zůstávají ve vlastní složce uživatele: prohlížeč, líc a rub, vytvoření záznamů z obrázků, diagnostika a bezpečné sjednocení názvů se žurnálem.
- Statistiky, mapa OpenStreetMap s polohou a směrem snímku, tisk štítků a záznamů.
- Katalogy jsou komponentou Backup V2. Originály má samostatná verzovaná záloha médií s ověřením SHA-256 a obnovou do nové složky, i společně s katalogy.

### Známá omezení

- V síťovém úložišti nelze zaručit, že se přečtený objekt do konce zálohy nezměnil. Taková záloha je úplná, ale neoznačí se jako ověřená; obsah potvrdí samostatné Ověřit úložiště. Skutečný NAS nebyl vyzkoušen.
- Důkladná záloha drží otevřené nejvýše 60 000 objektů. Při větším počtu se dokončí, ale obsah se neoznačí jako ověřený.
- Export zpět do formátu 1.7.0 je jen v nástroji příkazové řádky. Tisk nebyl fyzicky přeměřen.
