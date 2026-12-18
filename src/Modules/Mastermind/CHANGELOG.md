# Mastermind

## 0.3.0 – 2026-12-18

- Grafické objekty nad společnou vrstvou (MM-GO): **Boundary** (ohraničení vybraných uzlů i celých větví včetně vnořených a překrývajících se skupin bez kolize nadpisů), **Summary** (souhrny souvislých sourozenců se závorkou a respektem ke všem čtyřem strukturám) a **Callout** (tažitelné komentáře připojené ke zdrojovému uzlu se zachováním relativní polohy).
- Rozšířené vztahové spojnice: editovatelný textový popisek s nekolizním umístěním a čitelným kontrastem na světlém i tmavém podkladu, nastavitelná barva, tloušťka, tři styly čáry (plná, přerušovaná, tečkovaná) a čtyři varianty šipek (žádná, začátek, konec, obě) se zachováním stylu a textu při obrácení směru.
- Obdélníkový výběr více uzlů (`Shift+tah` přidává, `Ctrl+Shift+tah` odebírá, `Esc` ruší) napříč zoom úrovněmi a strukturami s kontextovými akcemi pro vytváření Boundary a Summary.
- Systémová schránka s vlastním formátem (`Ctrl+C`, `Ctrl+X`, `Ctrl+V`, `Ctrl+D`) pro kopírování, bezpečné vyjmutí, vkládání a duplikování uzlů i větví v rámci listu, mezi listy i mezi dokumenty se zachováním obrázků, stylů, interních vztahů a grafických objektů, `Ctrl+kolečko` pro zoom a aktualizovaný přehled klávesových zkratek (`F1`).
- Schéma nativního formátu `.mmind` zvýšeno na verzi 3 (zpětně kompatibilní načítání v1/v2, ochrana proti přepsání starší verzí 0.2.0 i nepodporovanou budoucí verzí), plná podpora nových objektů v exportech PNG/PDF i v zálohování a selektivní obnově Backup V2.

## 0.2.0 – 2026-12-17

- Modernizace pracovního prostředí inspirovaná Xmindem (RH-081): kompaktní Fluent nástrojová lišta se sjednocenými ikonami, tooltipy a adaptivním rozložením pro menší okna.
- Kontextový inspektor pro plátno, jedno téma, více témat i vztah mezi uzly, s přímou editací poznámek, odkazů, ikon, priorit, zaškrtávátek a obrázků bez modálního dialogu.
- Sbalitelné a šířkově nastavitelné boční panely (knihovna s inline filtrem a skupinami + inspektor) se samostatným posouváním a pamatováním rozložení v `workspace.json`.
- Vizuální galerie čtyř struktur a galerie továrních i vlastních motivů se skutečnými barvami (včetně bezpečného smazání vlastního motivu bez dopadu na existující dokumenty).
- Volitelná jemná bodová mřížka (vyloučená z PNG/PDF exportů), spodní lišta listů, přehledné ovládání zoomu, inline vyhledávání (`Ctrl+F`), klávesová navigace po mapě a soustředěný režim (`F11` / `Esc`).
- Optimalizovaný organizační diagram se zarovnáním úrovní, oddělením podstromů, sdílenou sběrnicí spojnic a kompaktním svislým zavěšením hlubších úrovní u rozsáhlých map.

## 0.1.0 – 2026-12-17

- První vydání offline editoru myšlenkových map se čtyřmi strukturami, více listy, úpravou stylů a historií změn.
- Motivy, vložené obrázky, ikony, priority, zaškrtávátka, poznámky, odkazy a vztahové hrany.
- Knihovna map se skupinami a oblíbenými, dvě šablony, hledání napříč listy a export aktivního listu do PNG a PDF.
- Formát `.mmind` s vloženými obrazovými daty, zotavovací kopie a Backup V2 pro spravované mapy, metadata knihovny a uživatelské motivy.
