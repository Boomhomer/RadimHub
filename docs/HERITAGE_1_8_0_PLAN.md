# Heritage 1.8.0: nové karty katalogu

**Stav: vydáno 30. 12. 2026 jako Heritage 1.8.0**, viz [Vydání 1.8.0](#vydání-180-30-12-2026). Do `main` sloučeno 30. 12. 2026 (8689de4, PR 18). Rozsah, testy i volitelné řazení v záhlaví schválil Radim 30. 12. 2026 kartou „Ano, i s řazením v záhlaví“, včetně toho, že Heritage 1.8.0 programuje cloudové vlákno na větvi `claude/project-thread-bdk7zj`. Agent na PC Heritage mezitím nemění. Vychází z `main` 6a8c55d (Heritage 1.7.0). Makety jsou mimo repozitář v souborech projektu, protože obsahují skutečné skeny.

## Záměr

Při procházení zhruba 520 pohlednic je na první pohled vidět, co na kartě je a odkud. Karty slouží k prohlížení obrazů, Lístky k práci s údaji a k hledání, co ještě chybí vyplnit.

## Nutný rozsah

1. **Volba vzhledu v Nastavení Heritage:** oddíl Vzhled katalogu, volba Karty nebo Lístky. Platí hned a pamatuje se, výchozí jsou Karty. (Radim, 30. 12. 2026: „výběr vzhledu dej do nastavení“)
   **Přepínač dlaždice / seznam v liště katalogu** jako v Průzkumníku Windows: dvě ikony, aktivní je vyznačená. Nahrazuje tlačítko Seznam. (Radim, 30. 12. 2026: „to by chtělo přepínač mezi seznamem a boxíky“)
2. **Karty (A):** celý obraz, pod ním název a rok, na dalším řádku město česky a německy, dole štítky, Rub, rok odeslání, poloha a malé číslo.
3. **Lístky (C):** obraz vlevo, vpravo název a pevná pole Město, Německy, Místo, Období, Odesláno. Nevyplněné pole má pomlčku. Dole štítky, číslo, Rub a poloha.
4. **Bez opakování:** když název končí závorkou se stejným rokem nebo obdobím, karta ji neukáže. Na Kartách se neopakuje ani město shodné s názvem. Uložený název se nemění a při najetí myší se ukáže celý.
5. **Bez názvu** je na jeho místě číslo záznamu. Druh dokumentu se píše jen u jiných druhů než pohlednice.
6. **Výběr** je kolečko v rohu obrazu. Ukáže se pod myší, u aktuální karty z klávesnice a u vybraných karet. Když je něco vybrané, je vidět na všech kartách.
7. **Tlačítko Rub** otočí kartu jako dnes, otočená karta má na obraze nápis Rub.
8. **Stejná podoba všude:** katalog, obsah kolekce i Hledám. V Hledám zůstává zdroj, poznámka a Označit jako získané.
9. Posuvník velikosti 80 až 140 % platí pro Karty i Lístky. Když je místa málo, ubude sloupců a štítky se zkrátí na „+3“.

10. **Seznam jako tabulka** (Radim, 30. 12. 2026: „seznamové zobrazení taky prosím vylepšit“): malý náhled a sloupce Název, Město s německým názvem, Místo, Období, Odesláno, Štítky, ikony Rub a poloha, Číslo. Záhlaví zůstává při posouvání nahoře. Vlevo je kolečko pro výběr, klik na náhled otevře velký obrázek.
11. **Užší okno v Seznamu:** sloupce Místo, Odesláno a Číslo se schovají a číslo se přesune pod název.

Klikání, dvojklik, klávesy, hromadný výběr a filtry zůstávají, jak jsou.

## Schválené rozšíření

- **Řazení klepnutím na záhlaví Seznamu:** Název, Město, Období a Číslo, vzestupně i sestupně. V 1.7.0 jde řadit jen podle čísla a stáří. Je i v nabídce řazení a platí pro všechny vzhledy. Prázdné údaje jsou vždy na konci. Pořadí členů kolekce se nemění.

## Není součástí

- Úpravy údajů přímo na kartě, volba vlastních polí na Lístku.
- Obrazová stěna (varianta B). Zůstává jako nápad.
- Změna dat katalogu, náhledů nebo záloh. Přibude jediná místní volba zobrazení.
- Přehled kolekcí s obálkami.

## Technicky

Mění se kreslení a rozměry karet a řádků v `GalleryView.cs`, nový oddíl v `SettingsView.cs` a jedna volba v `LocalSettings.cs`. Společné části RadimNexusu se nemění.

## Ověření

- Nový test na zhruba 15 vymyšlených záznamech: všechny stavy z maket, obě zobrazení, velikosti 80, 100 a 140 %, oba motivy, nic se nepřekrývá ani neořezává.
- Nový test pravidla pro závorku v názvu a zapamatování zobrazení. Test pořadí s českou abecedou a prázdnými údaji.
- Dotčené dosavadní testy galerie, výběru, Hledám a kolekcí. Testy, které hlídají starou podobu karty, se upraví na novou.
- Kontrola snímků tady, potom krátká kontrola na Windows včetně plynulosti posouvání tvého katalogu.
- Celá testovací sada ani velké zátěžové testy se nespouští.

## Hotovo znamená

Karty, Lístky i Seznam fungují v katalogu, kolekci i Hledám, vybrané zobrazení vydrží po restartu, údaje v záznamech se nezměnily a Radim schválil vzhled ve své aplikaci. Sloučení a vydání schvaluje Radim zvlášť.

## Stav předání

Naprogramováno na větvi `claude/project-thread-bdk7zj`, celý schválený rozsah včetně řazení v záhlaví. Sloučení i vydání schválil Radim 30. 12. 2026.

- `Archivist.Data`: `CardLook` a řazení v `CatalogSort`. Nastavení starší verze se načte, chybějící vzhled znamená Karty. Verze 1.7.0 čte neznámé řazení jako „Podle ID“.
- `GalleryView.Layout.cs` drží rozměry a slova karet, lístků a řádků, `GalleryView.Drawing.cs` kreslení, `GalleryView.cs` chování.
- Uložená data, formát katalogu, náhledy ani zálohy se nemění.

Testy v cloudu (Wine 9, pomocná kopie se zástupnými úpravami pro Wine, které v repozitáři nejsou):

- Nové: HER-18-A až HER-18-D a „Search: order by title, city and period“ prošly.
- Upravené a dotčené: HER-12-REVIEW-FIX galerie při 100, 125, 150 a 200 %, HER-12-A, HER-12-1, HER-13-01, HER-14, HER-UX-03, HER-UX-04, HER-UX-06-DPI, HER-UX-RV-01 až RV-03, HER-DETAIL navigace, AR-05A-01 stránky, AR-05A-02, AR-05B kolekce a Hledám, AR-07A rozměry nastavení prošly.
- Selhávají pod Wine stejně i na `main` 6a8c55d: AR-05A-01 klávesnice („Enter goes to the detail“), AR-07A texty nastavení, AR-06A pás obrázků, AR-04B ořez („Typ dokumentu“). AR-06A náhledy v obou verzích nedoběhne. Tyto testy je potřeba pustit na Windows.
- „Settings: gallery“ projde kontrolou uloženého vzhledu a řazení, pak pod Wine skončí stejně jako na `main` na výpisu souborů katalogu (náhrada přejmenování).

Kontrola na Windows 30. 12. 2026 (100 %, izolovaný profil, vymyšlený katalog s 520 záznamy a obrázky). Jedna chyba větve opravena, viz níže.

- Sestavení Release: 0 chyb, 0 varování.
- Prošly: HER-18-A až D, HER-12-REVIEW-FIX galerie, HER-12-A, HER-12-1, HER-UX-0 (3 testy), AR-05B Hledám, „Search:“ (9 testů) a „Settings: gallery“.
- Selhávají stejně i na `main` 909f542, větev je nezpůsobila: AR-05A-01 klávesnice („Enter goes to the detail“), AR-07A texty nastavení, AR-04B ořez při 956×721 a 125 %. AR-06A náhledy nedoběhly do 7 minut na větvi ani na `main`.
- Ručně v pořádku: Karty a Lístky z nastavení hned i po restartu, přepínač dlaždic a seznamu, světlý i tmavý vzhled, řazení čtyř záhlaví tam i zpět, neměnné pořadí v kolekci, velikosti 80, 100 a 140 %, užší okno, kolečko výběru, Rub, klepnutí na obrázek, dvojklik, Hledám se zdrojem, poznámkou a Označit jako získané v obou vzhledech.
- Tato část běžela na skryté ploše a ovládala se zprávami oken. Posun, nápovědy, měřítko a kontrast níže se ověřily na skutečné obrazovce skutečným kurzorem.
- Nález mimo větev, neopraveno: posuvník velikosti karet se klávesami se šipkami pohne, ale karty ani procenta se nezmění. Myší funguje. Příčina je ve společném `FluentSlider`, který větev nemění; nejspíš jeho překreslení přečte novou hodnotu dřív, než se ohlásí změna.
- Drobnost k rozhodnutí: když se první štítek do sloupce nebo na kartu nevejde, je vidět jen „+N“ bez názvu.

Na skutečné obrazovce:

- Opraveno v `GalleryView.cs`: při posunu Seznamu záhlaví problikávalo. Windows posunul hotový obraz i se záhlavím a teprve potom se okno překreslilo; záhlaví chybělo ve 22 ze 104 snímků při kolečku a v 61 ze 175 při tažení posuvníku. Seznam teď během posunu drží obraz a překreslí se naráz i s posuvníkem. Po opravě bylo záhlaví beze změny ve všech 375 snímcích (kolečko, posuvník, klávesy). Karty a Lístky se posouvají jako dřív. Automatický test na to není, blikání je vidět jen na skutečné obrazovce.
- Po opravě sestavení 0 chyb a 0 varování. Dotčené testy znovu se stejným výsledkem, AR-06A se neopakoval.
- Posun: obsah se měnil skoro v každém snímku. U Karet a Lístků byla nejdelší mezera do 60 ms, u Seznamu po opravě při kolečku a posuvníku do 110 ms. Snímalo se asi po 30 ms, jemnější trhnutí by tedy nebylo vidět.
- Nápovědy: záhlaví, název, ikona rubu v Seznamu, Rub na kartě i lístku, obálka a kolečko výběru se ukázaly správně. Nápověda špendlíku se v měření nezobrazila, zůstává neověřená.
- Měřítko Windows 150 %: Karty, Lístky, Seznam, Hledám i nastavení bez ořezu a překryvu. Vyhledávací pole bylo po prvním otevření bez rámečku, po přepnutí stránky se objevil. Neopraveno, na `main` neporovnáno.
- Vysoký kontrast (černý motiv): Karty, Lístky, Seznam i Hledám jsou čitelné, výběr je zřetelný. Pozadí okna a vyhledávací pole zůstávají světlé a nápověda v poli je slabá; galerie se to netýká, neopraveno.
- Nastavení Windows je vrácené: 100 %, vysoký kontrast vypnutý, motiv, barvy a tapeta shodné se stavem před kontrolou.

Úpravy po kontrole na Windows (cloud):

- Posuvník velikosti: Heritage po stisku klávesy hodnotu dorovná sám. Společný `FluentSlider` se nemění, stejná příčina se může týkat i dalších modulů a její oprava potřebuje samostatný souhlas. Chyba se pod Wine neprojeví, opravu je proto nutné ověřit na Windows (HER-18-B má nový krok se šipkami).
- Když se první štítek nevejde, zobrazí se zkrácený a za ním „+N“.
- V cloudu znovu prošly HER-18-B, HER-18-C, HER-12-REVIEW-FIX galerie při 100 % a HER-UX-04.

Ověření po sloučení úprav z cloudu s opravou záhlaví (Windows, 100 %, skrytá plocha):

- Sestavení 0 chyb a 0 varování. Prošly HER-18-A až D, HER-12-REVIEW-FIX galerie, HER-UX-04 a AR-05B Hledám.
- Posuvník velikosti: šipky, PgDn, Home a End mění karty i procenta v Kartách i Lístcích, 80 až 140 %.
- Zkrácený první štítek s „+N“ je vidět v úzkém Seznamu.
- Špendlík: HER-18-B nově hlídá, že každý zobrazený špendlík má nápovědu „Má polohu na mapě“. Při dřívější kontrole na obrazovce kurzor mířil vedle něj. Samotná bublina nad špendlíkem na obrazovce vidět nebyla, u ostatních ikon se stejnou cestou zobrazila. Na přeplněné kartě se špendlík záměrně vynechá.

**Další krok:** žádný povinný, viz Vydání 1.8.0.

## Vydání 1.8.0 (30. 12. 2026)

- Sloučení i vydání schválil Radim 30. 12. 2026. Proti sloučenému kódu mění jen verze, CHANGELOG a dokumenty. Heritage 1.7.0 → 1.8.0, `Archivist.Data` 1.6.0 → 1.7.0.
- `main` obsahuje i vydaný Scribe 0.2.0. Sestavení Release z 8689de4: 0 chyb, 0 varování, HER-18 prošlo 4 ze 4.
- S verzí 1.8.0 znovu prošly HER-18 (4 ze 4) a `--settings-modernization` s kontrolou changelogů a stránky O aplikaci (9 z 9). Kompletní regrese neběžela, mění se jen Heritage.
- **Sestavení k vydání:** `artifacts/current` nahrazeno 30. 12. 2026 sestavením z `main` (07ee741), všech 566 souborů je podle SHA-256 shodných s publikovaným výstupem. Izolované sestavení stejného kódu se spustilo nad prázdnými daty a Heritage hlásí verzi 1.8.0. Samotné `artifacts/current` agent nespouštěl, protože používá ostrý profil.
- **Úklid:** kandidát a zkušební data kontroly jsou smazané. Na jiném počítači je potřeba nové sestavení.
- Čtyři nápady a nálezy jsou zapsané v [ROADMAP](ROADMAP.md), nic z nich se neopravovalo.
- **Akceptace:** vzhled ve své aplikaci potvrdil Radim 31. 12. 2026 po vydání. Etapa je uzavřená.
