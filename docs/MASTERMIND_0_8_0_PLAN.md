# Mastermind 0.8.0 — Data Exchange & Print (MM-DX)

**Projekt:** Boomhomer/RadimHub · RadimHub.Mastermind  
**Stav:** detailní implementační plán vycházející ze schválené produktové roadmapy; implementace nezahájena.  
**Základ:** vydaný Mastermind 0.7.0; skutečný SHA a verze komponent ověřit při zahájení.  
**Navržená větev:** `feature/mastermind-data-exchange` (po souhlasu; pouze ve stávajícím pracovním kořeni).  
**Zdroj:** [ROADMAP.md – Mastermind](ROADMAP.md#mastermind--produktový-plán-po-rh-081-schváleno-17-12-2026), [RH-065](MASTERMIND_RH065.md), [0.6.0 Graphics & Styles](MASTERMIND_0_6_0_PLAN.md), [0.7.0 Document Management](MASTERMIND_0_7_0_PLAN.md), [standard UI](MODULE_DESIGN_GUIDELINES.md), [AGENTS.md](../AGENTS.md).

Schváleno je zpracování a uložení plánu; konkrétní technický rozsah, měřitelný testovací rozpočet, volitelné položky a zahájení etapy podléhají souhlasu podle AGENTS.md. Způsoby importu/exportu zakládající změnu bezpečnostních kontraktů potvrdit před implementací. Není schválen vývoj XLSX/CSV či .xmind.

## 1. Záměr, scénář a formáty

Radim vytvoří mapu a exportuje její SVG do grafického editoru, Markdown do poznámek či dokumentace, OPML do outlineru a JSON pro zpracování dalších dat. Naopak může vložit existující strukturovaná data do nové mapy bez ručního přepisu hierarchie. Pro tisk nastaví list a rozsah, zkontroluje náhled, vytiskne jednu přehlednou stránku nebo větší mapu na několik fyzických archů.

| Formát | Navržený skutečný rozsah 0.8.0 | Věrnost |
|---|---|---|
| .mmind | Stávající nativní čtení/zápis | Autoritativní úplný dokument |
| PNG/PDF | Stávající export, zachovat rozhraní i výsledek; tiskově vhodný PDF výstup dle schváleného rozsahu | Vizuální |
| SVG | Vektorový export aktivního listu | Vizuální, ne editovatelná mapa |
| JSON | Strukturovaný export a import jasně verzovaného dialektu Mastermind | Dokumentová struktura; omezení dle zvoleného kontraktu |
| Markdown | Export/import strukturované osnovy | Obsahová hierarchie a výslovně podporovaná metadata |
| OPML | Export/import standardní osnovy | Obsahová hierarchie |
| Tisk | Náhled, orientace, okraje, měřítko, rozsah, vícestránkový výstup | Stejná geometrie jako plátno |
| XLSX/CSV | Nice to Have — mimo implementaci a akceptaci | Samostatná budoucí etapa |
| .xmind | Odloženo | Bez implementace |

Směr SVG pouze export a omezená obsahová věrnost Markdown/OPML jsou návrhová rozhodnutí k potvrzení v A: nepožadují univerzální převod libovolného obrázku nebo dokumentu do mapy. Nedodělané parsování nesmí být prezentováno jako hotový univerzální import.

**Nutné:** tři strukturované výměnné formáty a SVG export, zachování stávajících PNG/PDF a pokročilý tisk. **Volitelné k rozhodnutí:** batch export více listů do samostatných souborů, tisk do jednoho vícestránkového PDF z náhledu (pokud nejde přímo realizovat v rámci stávajícího PDF exportu), přesná míra JSON fidelity. **Mimo rozsah:** rekonstrukce .mmind z SVG/PDF/PNG, obecné importy Word/Excel, .xmind, OCR, cloud, úpravy jiných modulů, převod libovolného HTML nebo MathJax, externí tiskové služby a synchronizace.

## 2. Výchozí technické řešení (ověřeno na dostupném kódu 0.5.0)

- [Export.cs](../src/Modules/Mastermind/Export.cs): SkiaSharp PNG/PDF export pro jeden aktivní list používá `Geometry`, `Renderer.Draw`, omezení rozměrů, dočasný soubor a bezpečnou publikaci výsledku. [Workspace.Documents.cs](../src/Modules/Mastermind/Workspace.Documents.cs) obsahuje `ExportSheet(bool pdf)`; stávající příkazy jsou napojeny na UI.
- [Map.cs](../src/Modules/Mastermind/Map.cs) reprezentuje uzly, hierarchii, styly, ruční pozice, sedm struktur, více listů, grafické objekty a vztahy. [MapFile.cs](../src/Modules/Mastermind/MapFile.cs) validuje nativní ZIP v5 (16 MiB), odmítá nepovolené položky a neznámou verzi. V 0.6/0.7 může dojít k cíleným změnám schématu.
- [MASTERMIND_NODE_CONTENT.md](MASTERMIND_NODE_CONTENT.md) má potvrzené datové limity u v5, formátované poznámky, SHA-256 binární přílohy a interní odkazy. Tyto kontrakty jsou vstupem při návrhu výměny.
- Export v 0.8 musí používat skutečně vydaný renderer (včetně ikon/děděných stylů 0.6) a dokumentové relace 0.7, ne předpokládanou implementaci. V A ověřit závislosti a nízkoúrovňovou možnost skutečně vektorového SVG (např. podporovaný Skia backend) a tisku na Windows. Nevyvíjet druhý renderer/geometrický algoritmus.

## 3. MM-DX-01 — Jednotný pracovní tok výměny dat

- Přehledné menu Export/Import s formáty, stručnou informací o účelu a rozsahem (aktivní list vs. celá mapa). Uvést, co výstup zachovává, co nepřenáší; stávající PNG/PDF zůstanou dostupné jednoduchým příkazem.
- Výstup vždy ze stabilního konzistentního snapshotu konkrétní aktivní relace po dokončení pending inline editace. Export nemění dokument, zdroj, knihovnu, historii ani dirty stav (mimo korektní předchozí commit rozepsané editace).
- Před přepsáním existujícího cíle zřetelné potvrzení. Temp + ověřená publikace v cílovém prostoru, ochrana před přepsáním původního .mmind nebo jiného souboru při chybě; u zamčeného cíle srozumitelná chyba. Validovat přípony, názvy, cesty a velikost; výsledky neotevírat automaticky ani neposílat na síť.
- Import probíhá do validovaného dočasného doménového návrhu, až po náhledu se vytvoří nová nezávislá mapa/relace. Uživatel vidí počet listů a uzlů, odhadované nepřenosné vlastnosti a konflikty; k nové mapě přidělit ID korektně nebo přemapovat interní vazby. Nikdy tiše nepřepisovat současnou mapu. Obecné vkládání/import do existujícího uzlu pouze pokud předem schváleno.
- Centrální seznam podporovaných formátů a matice přenositelných vlastností je implementační dokument, nikoliv nový obecný pluginový framework. Každý formát použije stávající validaci doménového modelu, zohlední limity vstupu/dekodéru a umí vrátit diagnostiku bez částečných zápisů.
- Import/export velkého vstupu bez blokování UI v rozsahu běžné mapy; uživatelská možnost zrušení, pokud běh překročí obvyklé krátké zpracování. Zrušení nezanechá trvalý nesprávný nebo napůl zapsaný výstup.

## 4. MM-DX-02 — SVG: skutečný vektorový výstup

- Export aktivního listu s úplnými hranicemi mapy, vlastním viewBox a přiměřeným okrajem. Zachovat barvy, text, font/style, křivky, čáry, tvary, vztahy, grafické objekty, štítky/karty uzlů, ikony a vložené obrázky dle skutečně podporovaných rendererových možností.
- Geometrie, efektivní styly, režimy zobrazení a složené větve vycházejí ze stejného Geometry/Renderer jako PNG/PDF. Export bez výběrových rámečků, minimapy, editačních affordancí a editorové mřížky.
- Použít stávající Skia backend, pokud jeho SVG výstup prokazatelně zachovává potřebné vektorové tvary a text; ověřit malým prototypem. Pokud není schopen, zvolit minimální sdílený výstupní adaptér existujícího layoutu po schválení, nikoliv potichu rastrovou mapu v SVG kontejneru. Schválit kompromisy u fontů (běžný text vs. křivky) a grafických efektů podle reálného testu.
- PNG obrázky smí být vložené uvnitř výstupu, běžná geometrie mapy však vektorová. Žádné automatické externí odkazy ani přístup ke zdrojům, skripty, foreignObject, udalostní atributy, aktivní HTML, externě načítané fonty nebo soubory. Escapovat obsah uživatelských textů. Odkazy nepřenášet jako aktivní prvky bez schválené bezpečné politiky.
- Zmínit případné fontové substituce při otevření v jiném prohlížeči/grafickém editoru; nevkládat licenci neumožňující fontová data.
- Náhled či porovnání SVG otevřeného v běžném nezávislém prohlížeči a stejného exportu do PNG/PDF. Vektorová mapa se musí při rozumném zoomu zobrazit ostrá; provést kontrolu struktury SVG, ne pouze test přípony.

**Akceptace:** referenční mapa s vlastní ikonou, vztahy, grafickým objektem a dlouhým textem vytvoří skutečný vektorový výstup bez oříznutého obsahu, s odpovídajícími vizuály i v samostatném prohlížeči. Export nepřepíše dokument.

## 5. MM-DX-03 — JSON: programová výměna mapy

- Zvolit jeden dokumentovaný veřejný verzovaný UTF-8 výměnný formát, oddělený od interního `map.json` ZIP kontejneru. Jednoduchá obálka `format`, `version`, metadata dokumentu a `sheets[]`; přesné schéma, číselné rozsahy, pořadí a datové typy zafixovat v A. Export nemá vypadat jako nativní .mmind se změněnou příponou.
- Minimální export/import: více listů, stabilní zdrojové identity použité k přemapování, hierarchie, pořadí, text uzlů, poznámky (prostý text nebo schválený bezpečný strukturovaný formát), podtitulek, štítky, stav, průběh, typovaná vlastní pole a podporovaná struktura mapy.
- Navržené rozšířené zachování: vztahy se všemi potřebnými ID, ruční pozice, layouty větví, grafické objekty, efektivní styly / přenositelné definice v rozsahu bezpečného modelu aktuální 0.6.0. V A stanovit explicitní matici, zda přenášet plné styly/poznámky nebo pouze obsahovou hierarchii; volit nejmenší užitečný kontrakt a nedeklarovat plný round-trip při nepokrytí polí.
- Binární přílohy, obrázky a vlastní ikony: navržený první JSON formát bez bajtů a bez cest na disk. Před exportem uvést vynechané prostředky a jejich počty; neukládat lokální absolutní cesty. Neimportovat externí soubor prostřednictvím manifestu. Pokud bude schválen přenos binárních dat, přidat limity a validaci analogicky .mmind; není povinný pro minimální obsahovou výměnu. Pro bezeztrátovost uživatele odkázat na .mmind.
- Odkazy a vztahy zachovat pouze bezpečně přeložitelné, vynechané či externí vazby viditelně reportovat. Nová importovaná mapa i její listy a uzly mají nové interní identity, současné odkazy přemapovat pomocí explicitní mapy. Neimportovat neexistující cíl jako funkční odkaz ani automaticky přistupovat k síti.
- Přísné validace: verze, duplicitní klíče, povolené hodnoty, omezená velikost/hloubka, unikátní ID, existence rodiče/kořene, acyklická hierarchie, pořadí, zlomkové/nekonečné hodnoty, strukturální pravidla, platné reference. Neznámé kritické prvky odmítnout nebo zobrazit transparentní diagnostiku dle schématu. Nepovolovat obecnou typovou deserializaci vstupu.
- Export/import potvrdit normalizovaným round-tripem na stejných podporovaných polích, nikoli shodou celého interního JSON. Zdokumentovat příklad ručně napsaného veřejného formátu a jeho mapování, uživateli zobrazit konkrétní omezení.

**Akceptace:** více listů s datovými poli, hierarchií, odkazy a jedním schválně nepřenositelným prostředkem se vyexportuje s pravdivým přehledem. Import vytvoří samostatný dokument, zachová všechna deklarovaná pole, odmítne cyklus, neplatnou referenci a nepodporované schéma.

## 6. MM-DX-04 — Markdown a OPML

### Markdown

- Export aktivního listu jako jednoduchou lidsky čitelnou UTF-8 osnovu (název/kořen, vnořené odrážky) s jednoznačnou dokumentovanou konvencí odsazení. Rozhodnout v A, zda exportovat všechny listy jedním souborem s oddělenými nadpisy nebo pouze vybraný list; základ jeden aktivní list.
- Import dokumentované podmnožiny: hierarchie nadpisů a pravidelně odsazených seznamů, prostý text; zachytit neprázdné odstavce jako poznámku, pokud jednoznačně náleží uzlu. Oddělit technickou syntaxi a doslovné znaky uživatelského textu. Smíšený vstup, nejasné odsazení a unsupported tabulky/HTML označit nebo odmítnout s pozicí; neinterpretovat HTML, inline skripty, obrázky či vzdálené odkazy.
- Nepřidávat složitý Markdown engine bez potřeby. Ošetřit prázdné řádky, vícerádkové názvy (zvolená konvence), češtinu, UTF-8 BOM, úniky, odrážky `-`, `*` dle schválené podmnožiny. Exportované texty musí být bezpečně escapované a znovu čitelné.
- Obsahové poznámky a štítky jen v dokumentovaném rozsahu; grafické objekty, ruční pozice, styly, přílohy a úplná referenční síť nejsou slibem Markdown. Pokud nejsou přeneseny, export to sdělí.

### OPML

- Standardní bezpečný XML obal `opml` s `head` a `body`, rekurzivní `outline text="…"`. Podporovat OPML 2.0, kompatibilní vstupy 1.x pouze v rozsahu ověřeném prototypem. Zpracovávat výhradně bezpečnou podmnožinu; cizí rozšíření nevyhodnocovat.
- Hierarchie a pořadí odpovídají uzlům; při více kořenech vytvořit transparentní syntetický kořen v nové mapě. Výchozí název dle OPML head/title nebo jména souboru. Podpora poznámek jen dle zvolených dokumentovaných atributů; nikdy neslibovat standardizovaný formát cizích metadat bez ověření.
- XML parser s zakázaným DTD, externími entitami a resolverem, omezení velikosti/hloubky, počtu uzlů a textu; žádné automatické importy RSS či odkazy na internet. Escapovat XML atributy. Neplatný XML vstup odmítnout.
- Obsahové round-trip testy i s češtinou, ampersandem, uvozovkami, prázdným nebo vícekořenovým outline. Hodnoty nezkracovat tiše.

**Akceptace:** Markdown a OPML z běžné mapy zachovají dokumentovanou hierarchii a pořadí. Vstupy z testovaných osnov vytvoří editovatelnou mapu; nepodporované struktury jsou explicitně označené. Žádný soubor ze zdrojového adresáře se importem nepřepíše.

## 7. MM-DX-05 — Pokročilý tisk

### Uživatelský tok

1. Vybrat aktivní list (volitelně vybrané listy, pokud schváleno).
2. Vybrat zařízení/formát papíru, orientaci, okraje a režim měřítka.
3. Prohlédnout náhled skutečných tiskových stran, počet stránek a rozložení mapy.
4. Tisk jedné strany nebo rozsahu; PDF výstup z téhož plánování stránek dle schváleného rozsahu.

### Režimy a geometrie

- Přizpůsobit na jednu stránku (zachování poměru stran; upozornění na příliš malé měřítko), pevné měřítko (např. 100 %), dlaždicové rozdělení větší mapy na více fyzických archů. V A potvrdit rozumnou volbu měřítka a volitelný přesah pro spojování archů.
- Jeden model plánování stran odvozuje fyzický tisknutelný obdélník (skutečné okraje tiskárny a uživatelské okraje), transformaci souřadnic mapy a stránky, počet řádků/sloupců a posloupnost stran. Bez tiché nechtěné duplicity, ořezu a prázdných stránek. Omezit počet náhledových stran; extrémní rozměry vyžadují vědomou změnu měřítka.
- Společný snapshot a Geometry/Renderer pro náhled, tisk a případný PDF výstup. Vykreslování pouze tisknutelného výřezu, zachovat proporce, text a stav zvoleného režimu listu. Nesnímat UI obrazovku ani vyrábět jediný mohutný bitmapový pás pro všechny stránky.
- Přepínání světlého/tmavého UI nesmí měnit vzhled mapy. Volba tisku bez pozadí nebo s mapovým pozadím, pokud ji lze provést přes stávající renderer bez nezamýšlené změny kontrastů; navržený default tisk věrný mapě. Volitelná číslování stránek a ořezové značky řešit jen při schválení.
- Stávající export do velkého jednostránkového PDF neodstranit. „Exportovat PDF“ a „Tisk / Náhled tisku“ mají odlišný účel; volitelný vícestránkový PDF v tiskovém toku nesmí tiše změnit původní PDF příkaz.
- Skutečný tisk pouze z uživatelsky potvrzeného dialogu; žádné automatické tiskové úlohy v testech. V testu používat plán stránek a virtuální/izolovaný tisk, fyzické zařízení jen se souhlasem. Při zrušení, chybě tiskárny či nepodporovaném formátu původní dokument beze změny.

**Akceptace:** skutečná mapa s různými typy uzlů a grafikou se zobrazí v náhledu A4 portrait/landscape, v režimu fit i vícestránkovém. Geometricky je ověřeno, že tisknutelné výřezy pokryjí zamýšlený rozsah. Výsledný tisk nebo odsouhlasený virtuální výstup odpovídá náhledu; fyzický tisk případně zůstane NOT RUN a vyžaduje samostatné rozhodnutí uživatele.

## 8. Kompatibilita, ochrana dat a integrace 0.7.0

- Výchozí cíl neměnit nativní formát map ani knihovny: výměna má své vlastní verze. Pokud je přidání nového trvalého pole pro tisk či výměnu skutečně nutné, zvolit stávající preferenční úložiště/kontrakt s migrací a po schválení. Nepoužívat starý JSON reader k nové mapě bez validace.
- Všechny importy využijí stávající dokumentovou relaci a validovaný způsob ukládání z 0.7.0. Nový, případně nespravovaný dokument se stává součástí knihovny/Backup V2 až standardní schválenou akcí Save/Import. Žádné dodatečné backup členy v adresáři map samotným exportem.
- Vstupní formáty nejsou nativní .mmind, nepředávat je `MapFile.Read` jako archive payload. Vždy limitovat vstup před alokacemi, počty uzlů/listů/hloubky/textu podle skutečných limitů editace. Nezvyšovat limity kvůli patologickým souborům.
- Při selhání a zrušení importu/exportu a tisku zůstanou aktivní mapy, historie, originální soubory a katalog beze změny; zdrojová data nevystavovat ani nepřipojovat k exportu bez explicitního účelu.
- Při skutečné změně mapového formátu nebo Backup V2 provést test odpovídajících konzumentů a rollback. Jinak cíleně ověřit, že importovaná mapa při nativním uložení projde stávajícím Capture/Restore bez změn sdíleného enginu.

## 9. Checkpointy a navržené ověření

| Blok | Obsah | Brána |
|---|---|---|
| A — audit a kontrakt | Reálný 0.7.0, matice formátů, minimální SVG proof, tiskové plánování, UI návrh | odsouhlasený směr formátů a omezení |
| B — SVG a JSON | MM-DX-01/02/03 | reálná vektorová ukázka, round-trip + chybové soubory |
| C — Markdown/OPML a tisk | MM-DX-04/05 | round-trip osnov, náhled a vícestránková geometrie |
| D — integrace | kvalitativní a kompatibilitní ověření | izolovaný kandidát, screenshoty a kontrolované výstupy |

Navržená reprezentativní data:
- 3 mapy po 10–30 uzlech: jednoduchá hierarchie, kombinované větve s grafickými objekty, více listů s poznámkami, styly, vztahy a přílohou.
- 1 mapa 200 uzlů (měření PNG/PDF/SVG a vícestránkového tisku, kontrola limitů a odezvy).
- 1 Markdown a OPML dokument z reálného pracovního scénáře (syntetické texty s diakritikou), zpětně exportované osnovy.
- Jedna malá sada negativních fixture pro cyklus/duplicitní ID/hloubku/velikost, vadné XML/DTD, escape text, neplatnou verzi, konflikt a chybu zápisu.
- Ověřit shodu výstupu pro všech sedm struktur doménovým testem geometrie; reálný vizuální výběr Mind, Organization a kombinovaná větev, tři režimy obsahu, světlo/tma, malé a běžné okno, 100/150 % DPI. SVG otevřít nezávisle, vyexportovaný JSON porovnat s deklarovanou maticí, tisková data ověřit plánem stránek a virtuálním výstupem. Zaznamenat skutečný čas a náročnost. Bez plošných regresí na každý formát.
- Navržený čas cílených testů 5–10 min/blok, závěrečné relevantní ověření do 15 min bez buildu, relevantní kompletní regrese před vydáním dle AGENTS.md a samostatného schválení. Skutečný fyzický tisk a nezávislé vizuální review doložit, jinak označit NOT RUN.

## 10. Definition of Done

- [ ] SVG je skutečně vektorové a odpovídá existující geometrii; PNG/PDF nevykazují regresi.
- [ ] JSON/Markdown/OPML dosahují deklarované obsahové věrnosti; nepřenosná data jsou transparentně oznámená.
- [ ] Všechny importy vytvářejí bezpečné samostatné mapy a neplatné vstupy nepůsobí změny.
- [ ] Náhled a tisk sdílejí plán stránek, podporují orientaci, okraje, měřítko, rozsah a větší mapu.
- [ ] Uložení/backup/restore nové mapy fungují; žádný neoprávněný zásah do ostrých souborů.
- [ ] XLSX/CSV a .xmind nejsou podmínky vydání.
- [ ] Ověřené skutečné výstupy, izolovaný kandidát a samostatné schválení vydání.

## Práce, předání a vydání

- Před zahájením přečíst aktuální AGENTS.md a relevantní dokumentaci, ověřit Git status, vzdálenou větev, baseline a že jiný agent v projektu nepracuje. Bez schválení nevytvářet worktree/klon ani neprovádět pull.
- Po schválení zadání realizovat bloky plynule. Každý dokončený blok sestavit, cíleně ověřit a dokumentovat v tomto souboru; commit/push na pracovní větev pouze v rámci odsouhlaseného oprávnění. Nepřidávat nové funkce či zátěžové testy mimo rozpočet bez souhlasu.
- Při známém riziku ztráty dat zastavit dotčenou práci; běžné vady uvnitř rozsahu samostatně opravit a cíleně ověřit. Neopakovat plošnou kvalifikaci po každé kosmetické opravě.
- Na konci doložit Release win-x64, skutečně spuštěný izolovaný kandidát v `artifacts/mm-dx/candidate` s identitou buildu, snímky reálného UI, přehled PASS/FAIL/NOT RUN, případná omezení a postup regenerace. Nezapisovat do ostrého profilu ani nepoužít ostré mapy pro poruchové testy. Respektovat schválené postupy pro `artifacts/current` a kandidáty podle aktuálního AGENTS.md.
- Autorské ověření nenahrazuje nezávislé review. Praktické vyzkoušení a schválení vydání jsou samostatné brány; kompletní relevantní regrese před vydáním dle AGENTS.md a odsouhlaseného rozpočtu. Verze, CHANGELOG, main a produkční build měnit až při schváleném vydání. Čísla sdílených komponent určit podle skutečného diffu; bez zbytečných změn.
- Žádné automatické vydání ani rozsah navíc. Nové RH-ID přidělit jen v souladu s roadmapou, nikoliv v tomto plánu.

## Stav předání

| Oblast | Stav |
|---|---|
| Plán MM-DX | Připraven |
| Implementace, migrace, testy | NOT STARTED |
| Kandidát, nezávislé review, vydání | NOT RUN |

**Další krok:** potvrdit rozsah a časový rozpočet před zahájením etapy. Po dokončení zde průběžně uvádět SHA, testy, výsledky, vady, neověřené oblasti a další krok.
