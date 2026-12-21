# Heritage 1.2.0 – plán vydání

Výchozí stav: Heritage 1.1.0. Cíl: dokončení UX modernizace, geografický slovník a výkon editoru. Zachovat plynulost současné aplikace. Jeden opravný balík, jedna vývojová větev, společná kvalifikace a vydání po schválení.

Stav: schválený rozsah po praktickém testování 1.1.0; 11 implementačních bloků. Navigace a běžná práce jsou podle uživatele plynulé.

## RV-04A – Katalogové karty
- Varianta B: ID jako hlavní nadpis, nepovinný vlastní název jako druhý řádek, bez rezervovaného prostoru při prázdném názvu.
- Metadata bez duplicitního ID; zachovat typ, místo, období a štítky.
- Jednotné chování katalogu, kolekcí a Wishlistu.
- Zachovat editovatelné nepovinné pole Název a uložená data.

## RV-04B – Generátor názvů
- Zachovat a modernizovat existující generátor; tlačítko Navrhnout název.
- Přirozený popis z dostupného místa, motivu a období, bez ID, podtržítek a technických kódů. Vynechat prázdné údaje, nevymýšlet hodnoty.
- Ruční editace výsledku; potvrzení přepsání existujícího názvu.
- Prověřit všechny uživatele BulkPlan.TitleOf včetně hromadných operací; případné hromadné generování s náhledem.
- Staré generované názvy neměnit automaticky. Prověřit rozlišitelnost od ručních názvů a předložit návrh jednorázového vyčištění; nevytvářet migrační nástroj.

## RV-05 – Detail pohlednice
- Profesionální prezentační rozložení: dominantní obrazová plocha, zachování poměru stran, efektivní líc/rub/další součásti; chybějící rub nezabírá polovinu plochy.
- Zachovat a modernizovat existující Hero Header: výrazné ID, nepovinný název, lokalita, období, štítky, navigace a hlavní akce. Kompaktní výška; odstranit duplicity.
- Opravit oříznutí spodního panelu: využít celou dostupnou výšku, jeden hlavní vertikální scrollbar, všechny údaje dosažitelné, přepočet při změně velikosti. Ověřit DPI 100/125/150/200 % a krátké i dlouhé záznamy.
- Prověřit dostupnost akce smazání záznamu v detailu a stávající potvrzovací dialog; neměnit pravidla mazání souborů bez schválení.
- Logické skupiny lokality, zařazení, poštovních údajů, poznámek a ostatních existujících metadat.
- Zachovat všechny funkce a dostupnost údajů. Světlý/tmavý motiv, DPI a malé okno.

## RV-06 – Výkon editoru
- Změřit konstrukci, načítání slovníků, dat a médií, layout a první použitelné vykreslení; rozlišit první a opakované otevření.
- Optimalizovat podle zjištěných příčin, nikoli naslepo. Cíl první otevření <=500 ms, opakované <=200 ms; doložit prostředí, metodiku, výsledky před/po a odchylky.
- Zachovat izolaci draftů, validaci, ukládání, zrušení, přepínání záznamů a katalogů. Žádné zastaralé údaje ani blokování UI.

## RV-07A – Místa
- Vlastní hlavička Místa bez označení Katalog.
- Moderní seznam a detail místa, vyhledávání, filtr země, přidání/editace, alternativní názvy.
- Počet souvisejících záznamů a přechod do filtrované galerie namísto dlouhého textového výpisu.
- Zachovat stávající funkce slovníku.

## RV-07B – ISO-2 a integrace
- Kompletní offline číselník ISO 3166-1 alpha-2, české a anglické názvy, zdroj a verze dat; sdílený referenční zdroj bez serveru.
- Místo má nepovinný ISO-2 kód současné geografické příslušnosti. Vyhledávání zemí podle kódu a názvů, filtrování a rozlišení stejnojmenných míst.
- Výběr místa doplní zemi a dostupný německý název do prázdných polí editoru. Konflikt s existující hodnotou vyžaduje potvrzení; ruční zadání zůstává možné. Pozdější změna slovníku nepřepisuje uložené záznamy.
- Audit existujícího schématu před implementací; minimální kompatibilní rozšíření, neznámé země ponechat neurčené, žádné hádání. Ověřit migraci, opakované otevření, Backup V2 a obnovu.

## RV-08 – Dialog R3
- Existující výběr: vybrané záznamy první a předvolené. Bez výběru celý katalog; z detailu aktuální záznam. Zobrazit počty rozsahů.
- Zachovat náhled, potvrzení, kontrolu kolizí, žurnál, zotavení, obrazové vazby a mechanismus R3. Nezaměňovat generátor názvů záznamů s přejmenováním souborů.

## RV-09 – Dohledávání přesunutých obrázků
- Nejprve audit existujícího párování a rekurzivního dohledávání; pokud již funguje, pouze kvalifikovat. Scénář: ruční sloučení či reorganizace podsložek při zachování kořenové složky a názvů souborů.
- Dohledat chybějící vazby rekurzivně pod kořenem; jednoznačné shody podle názvu a dostupných identifikačních údajů. Aktualizovat relativní cesty bezpečným katalogovým zápisem. Platné vazby neměnit.
- Hromadná kontrola a oprava; návrhově náhled před zápisem, souhrn opravených, nenalezených a nejednoznačných vazeb. Při duplicitách nehádat; nepřesouvat, nepřejmenovávat ani nemazat fyzické soubory.
- Bez opakovaného skenování disku při vykreslování karet; využít existující index/párování, pokud je vhodné. Ověřit přetrvání opravy po restartu, souběh s R3 a zálohu/obnovu. Testovat pouze syntetické soubory.

## RV-10 – Zrušení výběru
- Viditelné tlačítko Zrušit výběr v liště galerie, počítadlo výběru, návaznost na existující Vybrat vše. Zrušit výběr napříč stránkami, aktualizovat stav karet a dostupnost hromadných akcí.
- Jednotně katalog, kolekce a Wishlist. Esc pouze v kontextu galerie, bez konfliktu s dialogy, náhledem nebo editací.
- Ověřit výběr přes více stránek, filtry a následný dialog R3; nevytvářet paralelní model výběru.

## RV-11 – Drag & Drop v editoru
- Potenciální regrese: uživatel nedokázal spolehlivě zopakovat přetažení. Audit existující implementace, opravit pouze chybějící nebo vadné chování.
- Oddělené cílové plochy líc/rub, okamžitý náhled, alternativní výběr souboru, potvrzení nahrazení. Nové i existující záznamy a další součásti vícedílných dokumentů.
- Uložení vazeb až po potvrzení editace; zrušení nesmí poškodit původní soubory ani ponechat nežádoucí změny. Zachovat R3 a stávající pravidla práce s médii.
- Skutečný UI test přetažení z Průzkumníku Windows, líc i rub, nahrazení, uložení, zrušení, opětovné otevření; pouhá existence handleru nestačí. Pokud prostředí neumožní fyzický test, označit NOT RUN a předat k praktickému ověření.

## RV-12 – Interakce katalogových karet
- Jednoklik na kartu otevře zvětšený náhled pohlednice; dvojklik otevře detail záznamu. Náhled umožní přepnutí líc/rub a zavření Esc.
- Kliknutí na checkbox pouze mění výběr; pravé tlačítko otevře kontextovou nabídku. Jednotně katalog, kolekce a Wishlist.
- Rozlišit jednoklik a dvojklik podle systémového intervalu; dvojklik nesmí nejprve otevřít náhled. Zrušit čekající akci při změně kontextu. Ověřit rychlé klikání, navigaci, chybějící snímky a interakci s výběrem.

## Pořadí realizace a kvalifikace
1. Audit aktuálního main, AGENTS.md, schématu a měření editoru; izolovaná větev navržená jako feature/heritage-1.2.
2. RV-04A/B, RV-10, RV-08 a RV-12 jako související úpravy galerie; RV-07B datový základ před RV-07A a finální integrací editoru.
3. RV-05, RV-07A, RV-09 a RV-11 podle výsledku auditu; dokončení RV-06 včetně měření výsledné verze.
4. Společná kvalifikace: cílené funkční testy, regresní testy Heritage, R3, záloha/obnova, kompatibilita dat, navigace, výkon na syntetickém katalogu 3000 záznamů, vizuální důkazy světlý/tmavý motiv a různé DPI/velikosti.
5. Doložit akceptaci každého bloku, skutečné UI testy interakcí a přetažení, screenshoty detailu a míst, měření editoru před/po, testy přesunutých médií a obnovy. Rozlišit PASS/FAIL/NOT RUN; neoznačovat neprovedené testy jako úspěšné.
6. Izolovaný Release x64 kandidát, autorské předání a nezávislé review. Praktické ověření uživatelem. Teprve po výslovném souhlasu vydání 1.2.0, verze/changelog, merge a produkční sestavení dle AGENTS.md.

## Hranice
Bez reálných uživatelských dat v testech, bez změny ID, R3/R4, formátu obrazových vazeb nebo architektury Backup V2. Pouze nezbytné kompatibilní rozšíření slovníku míst. Bez dalších funkcí. Cíle výkonu a odhad náročnosti jsou návrhové, příčina zpomalení dosud nezměřena. Plán není implementace ani povolení k vydání.