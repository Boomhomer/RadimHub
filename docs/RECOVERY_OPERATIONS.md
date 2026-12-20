# Provozní postupy obnovy a záloh RadimHubu

Dokument je určený uživatelům a správcům RadimHubu. Popisuje bezpečné postupy pro stavy, které RadimHub nevyřeší sám. Platí od vydání RH-050 (Settings, Profiles & Backup).

## Kde jsou data

Výchozí datová složka je `%LOCALAPPDATA%\RadimHub`.

| Složka nebo soubor | Obsah |
|---|---|
| `Shell`, `Modules\<modul>` | Nastavení a data modulů. Katalog XML je `Modules\XmlFeedExplorer\library\feed.db`. |
| `Backups\V2` | Zálohy V2 (`*.rhbackup`): ruční zálohy a ověřené načtené kopie v `archives`, automatické zálohy a jejich evidence v `managed`. Jediný podporovaný formát záloh od SPB-V2-CLEANUP. |
| `Backups\Automatic` | Dřívější automatické zálohy V1 `radimhub-auto-*.json` a jejich evidence `automatic-state.json`. Od SPB-V2-CLEANUP nevznikají ani se nečtou; RadimNexus je nemaže a nelze z nich obnovit. |
| `Recovery` | Soukromá složka obnovy: rozpracovaná obnova (`pending`, `active`), přípravy (`staging-*`), dokončené body návratu (`completed-*`) a ochranné kopie migrace katalogu (`catalog-migration`). |
| `Modules\Kalendar\migration` | Ochranné kopie Kalendáře před převodem `calendar.json` ze schématu 1 na 2 (RH-077, zatím nevydáno). Obsahují soukromé poznámky. |

Složka `Recovery` smí mít oprávnění jen pro aktuálního uživatele a SYSTEM. RadimHub tato oprávnění sám nepřepisuje.

Pro přenos dat mezi počítači nebo instalacemi používejte zálohu a obnovu RadimHubu: Nastavení › Zálohování › Ruční záloha a na cílové instalaci Nastavení › Zálohování › Obnova. Kopírování datové složky je jen záložní postup, viz níže.

## Stav Deferred: zotavení je dočasně nedostupné

**Hlášení:** „Zotavení přerušené obnovy je dočasně nedostupné, protože některé úložiště používá jiný program.“ RadimHub neotevře žádné editory a nic nezapíše.

Postup:

1. Zavřete všechna okna RadimHubu, i v jiných relacích Windows téhož uživatele.
2. Zavřete programy, které mohou mít otevřené soubory z datové složky. Typicky jde o prohlížeče databází SQLite, synchronizační klienty, zálohovací nástroje nebo náhled v Průzkumníku.
3. Spusťte RadimHub znovu. Zotavení proběhne automaticky.
4. Pokud stav trvá i po restartu Windows, postupujte jako u stavu Blocked.

## Stav Blocked: obnovu nelze bezpečně dokončit

**Hlášení:** „Blocked · při startu se nepodařilo bezpečně dokončit přerušenou obnovu dat…“. Stejný stav nastane i za běhu, když selže návrat po neúspěšné obnově. RadimHub pak zablokuje všechny zápisy, neotevře editory a ponechá evidenci obnovy beze změny. Data se v tomto stavu nemění.

Postup:

1. Nic ve složce `Recovery` nemažte, nepřesouvejte ani nepřejmenovávejte. Totéž platí pro data modulů.
2. Zavřete RadimHub a pořiďte kopii celé datové složky do jiného umístění. Kopie slouží k analýze a jako pojistka. Obsahuje soukromá data.
3. Obraťte se na správce RadimHubu. Popis operace je v `Recovery\pending\journal.json`: identita operace, dotčená úložiště, cesty a revize, bez obsahu dat. Soubory `original-*.bin` vedle něj obsahují úplné kopie původních úložišť.
4. Správce porovná živá úložiště s revizemi v žurnálu a s ochrannými kopiemi a rozhodne o ručním vyřešení. RadimHub zatím nemá nástroj pro odblokování. Stav Blocked záměrně neřeší přepsáním dat, která nelze prokazatelně přiřadit.

## Zkopírovaná datová složka nebo obnova z externí zálohy

**Hlášení:** „RadimHub se nespustil, protože složka obnovy Recovery nemá soukromá oprávnění…“. Typicky po zkopírování datové složky na nový počítač nebo po obnově z Historie souborů. Zkopírované soubory dědí oprávnění nadřazené složky. Nejde o nedokončenou obnovu a RadimHub data nezměnil.

Hlášení samo rozliší dva případy:

- **Složka neobsahuje žádnou nedokončenou obnovu.** Zavřete RadimHub a složku `Recovery` přejmenujte, například na `Recovery-kopie`. Po spuštění RadimHub vytvoří novou složku se správnými oprávněními. Přejmenovanou složku nemažte, dokud neověříte data. Může obsahovat dokončené body návratu a ochranné kopie katalogu se soukromými daty. Později ji můžete odstranit jako celek.
- **Složka obsahuje evidenci nedokončené obnovy** (`pending`, `active` nebo `staging-*`). Složku neměňte. Kopie byla pořízena během obnovy. Spusťte RadimHub na původním počítači, nechte zotavení dokončit a data přeneste zálohou RadimHubu. Pokud původní instalace už neexistuje, postupujte jako u stavu Blocked.

Pokud hlášení uvádí, že složku obnovy nelze bezpečně použít (například není na místním disku NTFS nebo je přesměrovaná), přesuňte datovou složku na místní pevný disk NTFS bez symbolických odkazů a junction.

Katalog XML, který vytvořila obnova do instalace bez katalogu, má stejně jako složka `Recovery` oprávnění jen pro vlastníka a SYSTEM. Nástroje, které při kopírování zachovávají oprávnění (například `robocopy /SEC`), přenesou i tato oprávnění. Pod jiným uživatelským účtem pak katalog nepůjde otevřít. Přenos zálohou RadimHubu toto omezení nemá.

## Zálohy V1 po přechodu na V2 (SPB-V2-CLEANUP)

Zálohování a obnova používají jen formát V2 (Nastavení › Zálohování › Ruční záloha, Automatické zálohy, Obnova). Soubor
zálohy V1 (JSON) Obnova odmítne s vysvětlením a nic nezapíše; soubor zůstane beze změny. Dřívější plán automatických záloh
V1 se nepřevádí: pokud byl zapnutý a evidence V2 zatím neexistuje, karta Automatické zálohy na to upozorní a předvyplní
interval. Počet uchovávaných záloh, výběr komponent a strop doplňte, založte evidenci a uložte povolený plán. Externí
složka a retence V1 se nepřenášejí. Dřívější soubory V1 lze po vytvoření a ověření zálohy V2 odstranit ručně.

## Nečitelná evidence automatických záloh V1 (historické, do Shellu 0.9.0)

**Hlášení:** „Automatické zálohy se nevytvářejí: evidenci automatických záloh (automatic-state.json ve složce Backups\Automatic) nelze přečíst…“. Zobrazuje se ve stavovém řádku a v Nastavení › Zálohování › Automatické zálohy. Evidence je prázdná, poškozená, nebo ji zapsala novější verze RadimHubu.

RadimHub evidenci nepřepíše ani nesmaže a existující zálohy zůstanou. Postup:

1. Soubor `automatic-state.json` přesuňte mimo složku `Backups\Automatic`.
2. V Nastavení › Zálohování › Automatické zálohy použijte Zkontrolovat termín. RadimHub vytvoří novou zálohu a novou evidenci.
3. Dřívější automatické zálohy zůstanou ve složce jako běžné soubory. Automatické mazání podle počtu uchovávaných záloh se na ně nevztahuje. Lze je použít k obnově a odstranit ručně.

## Velikost a ruční úklid ochranných kopií

Nastavení › Úložiště ukazuje velikost dokončených bodů návratu, ochranných kopií migrace katalogu a automatických záloh. Přehled jen čte velikosti souborů. Nezamyká úložiště, nepřerušuje probíhající obnovu a nenásleduje přesměrované cesty.

Velikosti jsou orientační:

- Zahrnují jen soubory, které lze přečíst. Nepřístupné soubory a přesměrované cesty (symbolické odkazy, junction) se nezapočítají.
- Během zálohy nebo obnovy se obsah mění. Pokud se složka změní přímo během měření, stránka nabídne měření zopakovat.
- Velikost je součet délek souborů, ne místo obsazené na disku.

RadimHub body návratu ani migrační kopie sám nemaže. Každá obnova ponechá ve složce `Recovery\completed-<id>` úplné kopie původních úložišť včetně katalogu XML. Ten může mít jednotky GB. Kopie obsahují i data, která jste mezitím smazali.

Bezpečný ruční úklid:

1. Ukončete všechny spuštěné instance RadimHubu, i v jiných relacích Windows téhož počítače. Ve Správci úloh ověřte, že neběží žádný proces `RadimHub.Shell` ani `RadimHub.XmlWorker`. Mazání za běhu RadimHubu může zasáhnout právě vznikající bod návratu.
2. Ve složce `Recovery` smažte jen celé starší složky `completed-*`. Tím zanikne jen možnost ručního návratu k jejich stavu.
3. Ve složce `Recovery\catalog-migration` můžete smazat starší soubory `*.db`, pokud se ke starší verzi RadimHubu nebudete vracet. Viz další oddíl.
4. Nikdy nemažte `pending`, `active`, složky `staging-*`, soubor `restore.lock` ani ostatní obsah složky `Recovery`. Přehled na stránce Úložiště je uvádí jako obsah, který nemazat. Nedokončená nebo nejednoznačná evidence není běžný soubor k odstranění.
5. Počet automatických záloh omezuje nastavení Počet uchovávaných automatických záloh. Ruční a připnuté zálohy se nemažou.

Automatická retence a správa ochranných kopií v aplikaci jsou evidované jako budoucí rozšíření.

## Převod kalendáře na schéma 2 (RH-077, zatím nevydáno)

Calendar s časovanými událostmi (RH-077) převede `Modules\Kalendar\calendar.json` ze schématu 1 na schéma 2 až tehdy, když se poprvé uloží čas nebo podrobnosti záznamu, nebo když je přinese obnova zálohy. Samotné otevření ani čtení soubor nemění. Po převodu zůstává soubor trvale ve schématu 2.

- Před převodem RadimHub zapíše a ověří přesnou kopii původního souboru `Modules\Kalendar\migration\calendar.json.<guid>.pre-migration` a teprve pak publikuje nový obsah. Při převodu obnovou zálohy chrání původní soubor bod návratu v `Recovery\completed-*`.
- Selže-li kontrola po převodu, Calendar zablokuje další zápis a zpráva uvádí cestu ke kopii. Nic se automaticky neobnovuje; soubor ani kopii nemažte.
- Starší verze RadimHubu soubor schématu 2 neotevřou pro zápis a nezmění ho. Automatická i ruční záloha ve starší verzi pak skončí chybou, protože kalendář nepřečte.
- Zálohy nové verze obsahují Calendar ve verzi payloadu 2. Starší verze takovou část zálohy označí jako nepodporovanou a ostatní komponenty obnoví.

**Bezpečný návrat ke starší verzi.**

1. V nové verzi vytvořte ruční zálohu RadimHubu.
2. Pokud soubor ještě nebyl převeden, starší verze ho používá beze změny.
3. Pokud převeden byl, zavřete RadimHub, odložte aktuální `calendar.json` mimo datovou složku a ochrannou kopii z `Modules\Kalendar\migration` přejmenujte na `calendar.json`. Změny provedené po převodu v kopii nejsou a časy ani podrobnosti starší verze nezobrazí.
4. Bez kopie lze návrat provést jen s asistencí správce (ruční odebrání nových vlastností). Nástroj pro návrat se nedodává.

Při více počítačích aktualizujte všechny dřív, než začnete používat časované události. Kopie se automaticky nemažou; starší kopie můžete odstranit, až se ke starší verzi nebudete vracet.

## Katalogy Heritage

Modul se dřív jmenoval Archivist. Složka dat `Modules\Archivist`, formáty i zálohy platí dál beze změny; starší katalogové archivy s názvem `RadimNexus-Archivist-…` obnovíte stejně jako nové `RadimNexus-Heritage-…`.

Záloha V2 obsahuje všechny katalogy Heritage. **Původní obrázky neobsahuje.** Ty zálohuje Heritage zvlášť, viz [níže](#obrázky-heritage).

- **Záloha skončila chybou a zmiňuje katalog Heritage.** Katalog je poškozený nebo v něm neskončilo přejmenování obrázků. Archiv nevznikl. Nedokončené přejmenování vyřešte podle dalšího bodu. Poškozený katalog obnovte ze starší zálohy, nebo zálohujte ostatní moduly bez Heritage.
- **Záloha nebo obnova hlásí nedokončené přejmenování obrázků.** Data se nezměnila. Otevřete Heritage → Nastavení a stiskněte **Vyřešit…**, potom připravte náhled obnovy znovu. Když je odpojená složka s obrázky, nejprve ji připojte.
- **Záznam o přejmenování se nepodařilo smazat.** Obrázky i katalog jsou v pořádku, jen záznam drží jiný program nebo je jen pro čtení. Uvolněte ho a stiskněte **Vyřešit…** znovu.
- **Přejmenování nejde dokončit**, například kvůli poškozenému katalogu nebo poškozenému záznamu. Heritage nabídne záznam odložit. Záznam se nesmaže, jen přesune do `managed\set-aside`, a obnova pak projde. Obrázky se přitom nepřejmenují, takže po obnově může být potřeba srovnat vazby v nabídce Diagnostika a párování obrázků. Deník nikdy nemažte ani nepřesouvejte ručně.
- **Automatický plán uložený dříve** Heritage neobsahuje. Přidejte ho na stránce Automatické zálohy a plán uložte.
- **Obnova umí jen Nahradit místní data.** Katalogy, které v záloze nejsou, se odstraní, náhled je počítá předem. Poškozené místní katalogy obnově nebrání.
- **Po obnově na jiném počítači** zvolte v Heritage znovu složku médií. Nastavení počítače záloha nepřenáší.

Složky `Modules\Archivist\managed` a její soubory ručně nekopírujte ani nepřejmenovávejte. Uspořádání a kontrakty popisuje [AR-07A](ARCHIVIST_AR07A.md).

## Obrázky Heritage

Obrázky se nezálohují samy ani v automatickém plánu. Zálohu spouštíte ručně v Heritage → Nastavení → Záloha médií, když je zapnutý režim **Katalog a média**. Úložiště není šifrované.

**Co k sobě patří.** Každá záloha obrázků se váže k jedné katalogové záloze `.rhbackup`. Uchovejte obě. Katalogovou zálohu pro média ukládejte do vlastní složky, ne mezi automatické zálohy, které RadimNexus časem maže.

**Obnova jen obrázků.** Heritage → Nastavení → **Obnovit média…**, vyberte zálohu a pro každou složku novou prázdnou složku. Nic se nepřepisuje. Katalog se k obnovené složce sám nepřipojí, nastavíte ji u něj ručně.

**Obnova katalogů i obrázků, třeba na novém počítači:**

1. V Heritage vyberte existující úložiště. Jen se připojí, jeho zálohy zůstanou.
2. **Obnovit média…**, vyberte úplnou zálohu, zapněte **Obnovit společně s katalogy**. Heritage najde odpovídající archiv sám, jinak ho vyberte. Archiv, který k obrázkům nepatří, odmítne.
3. Po obnově obrázků otevřete Nastavení RadimNexusu → Zálohování → Obnova a obnovte stejný archiv, jen komponentu Heritage, režim **Nahradit**. Nahradí se všechny současné katalogy.
4. Po restartu potvrďte v Nastavení Heritage **Připojit…**. Do té doby katalogy obnovené obrázky nepoužívají. Katalogy mezitím neupravujte, jinak už je nejde připojit najednou a složku nastavíte ručně.

**Když něco nesedí:**

- **Chybí odpovídající katalogová záloha.** Najděte soubor `.rhbackup`, jehož název a čas popis zálohy uvádí. Na názvu nezáleží, Heritage pozná pravou podle obsahu. Bez ní obnovíte jen obrázky.
- **Záloha médií se na konci odmítla.** Během ní se změnil katalog nebo obrázek. Vytvořte novou katalogovou zálohu a spusťte ji znovu, zkopírované obrázky se nekopírují podruhé.
- **Záloha je neúplná.** Náhled i historie vyjmenují, co v ní chybí. Obrázky z ní obnovíte, společně s katalogy ne.
- **Záloha médií nezačala.** Heritage nemohl na tento počítač zapsat záznam o zahájení. Zkontrolujte místo na disku a přístup ke složce s daty programu. V úložišti se nic nezměnilo.
- **Obrázky jsou obnovené, obnova ale není uzavřená.** Soubory jsou na místě, jen se nepodařilo uložit stav. Zvolte **Dokončit**: soubory se zkontrolují a nic se nepřepíše. Katalogy obnovujte až potom.
- **Obnova neskončila.** V Nastavení je **Dokončit** a **Uklidit…**. Úklid maže jen připravené soubory, jejichž obsah souhlasí se zálohou. Ostatní nechá být. Když už byla část souborů na místě, zůstanou a ve složce přibude `OBNOVA NENÍ ÚPLNÁ.txt`.
- **Obnova hlásí, že disk není připojený nebo je pod písmenem jiný.** Připojte původní disk a akci zopakujte. Do té doby Heritage na rozdělanou obnovu nezapomene a nic nemaže.
- **Po dokončení zůstala složka `.radimnexus-obnova-…` se soubory `odlozeno-…`.** Připravený soubor mezitím někdo změnil. Heritage ho odložil a ze zálohy obnovil správný. Odložený si prohlédněte a smažte sami.
- **Úložiště má poškozená data.** Zprávu ukáže **Ověřit úložiště…** nebo záloha s volbou **Ověřit celý obsah**. Rychlá záloha kontroluje u dříve uložených obrázků jen délku. Vraťte poškozený objekt z kopie úložiště. Když ji nemáte, přesuňte ho mimo úložiště a spusťte zálohu znovu. Pokud originál ještě existuje, uloží se znovu. Poškozené a dotčené zálohy nejde obnovit, ostatní ano.
- **Záloha je úplná, ale neověřená.** Úplná znamená, že k ní nic nechybí. Ověřený obsah znamená, že každý objekt byl přečtený, souhlasil s SHA-256 a nikdo ho do konce zálohy nemohl změnit. To u síťového úložiště ani nad 60 000 objektů zaručit nejde. Jistotu dá **Ověřit úložiště…**. Skutečný NAS nebyl vyzkoušen, do zkoušky ho berte jen jako druhou kopii.
- **Složka úložiště chybí.** Připojte disk nebo síť. Nastavení zůstává a nic se nezakládá znovu.

Soubory v úložišti ručně neupravujte ani nemažte. Celou složku můžete zkopírovat jinam, kopie je rovnocenné úložiště. Uspořádání a kontrakty popisuje [AR-07B](ARCHIVIST_AR07B.md).

## Jednosměrná migrace katalogu XML v14 → v15

RH-050 při prvním otevření XML Feed Exploreru převede katalog `feed.db` ze schématu 14 na schéma 15. Migrace probíhá pod branou zápisů a nemění obsah katalogu. Před ní RadimHub vytvoří a ověří ochrannou kopii stavu v14 v `Recovery\catalog-migration`.

- Migrace je jednosměrná. Starší verze RadimHubu katalog v15 odmítnou otevřít.
- Ochranná kopie zůstává pro ruční návrat ke stavu před migrací. Změny katalogu provedené po migraci v ní nejsou. Návrat ke starší verzi není podporovaný postup a provádí se jen s asistencí správce.
- Obnova XML ze zálohy vyžaduje katalog v15. Katalog v14 obnova odmítne s návodem nejdříve otevřít XML Feed Explorer.

Návrh textu do poznámek k vydání:

> **XML Feed Explorer – jednosměrná migrace katalogu.** Při prvním otevření modulu se katalog převede na novou verzi schématu (v15). Před převodem RadimHub uloží ověřenou ochrannou kopii do `%LOCALAPPDATA%\RadimHub\Recovery\catalog-migration`. Starší verze RadimHubu převedený katalog neotevřou. Před aktualizací doporučujeme vytvořit ruční zálohu RadimHubu.
