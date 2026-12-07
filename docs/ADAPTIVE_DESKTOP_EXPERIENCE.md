# RH-072 – RadimNexus Adaptive Desktop Experience (ADX)

Podrobná specifikace kapitoly ADX. Hlavním zdrojem vývojového plánu, priorit, závislostí a stavu zůstává
[ROADMAP.md](ROADMAP.md#rh-072--radimnexus-adaptive-desktop-experience-adx); tento dokument rozpracovává designové
a implementační podrobnosti.

- **Stav:** plán, nezahájeno. Žádná část ADX není implementovaná. Zadání zařadil uživatel 7. 12. 2026 při uzavření
  RH-066 ([RadimNexus](RADIMNEXUS.md)).
- **Zahrnuté požadavky:** RH-061 Live Module Cards a RH-069 InfoCenter; obě ID zůstávají stabilní a mají vlastní
  historii. RH-072 rozšiřuje původní myšlenku Advanced Appearance na zastřešující kapitolu.
- **Navazuje na:** RH-066 RadimNexus (header a dynamické záložky, Command Center se čtyřmi layouty, hodiny, přehled
  s datovou vrstvou `HomeDashboardData`, `ModuleIdentity`, `WorkspaceBackdrop`).
- **Schvalování:** každá etapa ADX-00 až ADX-09 má vlastní schválené zadání, dokument stavu předání a ověření.
  Rozsah testů určuje implementující agent podle [AGENTS.md](../AGENTS.md).

## 1. Vize a designové principy

RadimNexus má působit jako moderní profesionální desktopové pracovní prostředí.

- Funkčnost před dekorací.
- Efektivní využití velkých monitorů.
- Přizpůsobitelnost uživatelským preferencím.
- Konzistentní vizuální identita (navazuje na [designový standard modulů](MODULE_DESIGN_GUIDELINES.md)).
- Přiměřená informační hustota.
- Nízké systémové nároky.
- Zachování současné architektury a frameworku WinForms; přechod na jiný UI framework není součástí kapitoly.
- Použitelnost při různých velikostech okna a DPI.
- Žádný mobilní launcherový design, žádné marketingové prezentační bloky, žádná fiktivní provozní data.

## 2. Domovská obrazovka (ADX-02)

### 2.1 Odstranění prezentačního headeru

Odstraní se úvodní sekce s texty „Nástroje pro každý den“, „Váš pracovní prostor“ a „Všechny vaše nástroje na
jednom místě“. Neposkytuje praktickou hodnotu a zabírá nepřiměřenou plochu. Nenahrazuje se jiným prezentačním
blokem, rychlými akcemi ani dekorací. Hlavní navigační lišta Shellu zůstává.

### 2.2 Existující layouty

Zachovají se všechny čtyři režimy: Classic Grid, Dashboard Workspace, Application Dock a Editorial Workspace. Všechny
se revidují podle nového designového systému (ADX-01). Kde to layout umožňuje, oddělí se preference celkového
rozložení od stylu a velikosti modulových karet (ADX-03).

### 2.3 Využití prostoru

Problém: při maximalizaci, zejména na monitorech s vysokým rozlišením, jsou karty příliš velké. Dostupný prostor má
určovat hlavně rozmístění a počet sloupců, nikoli neomezené zvětšování karet. Volný prostor nemusí být za každou cenu
zaplněn.

## 3. Adaptive Module Cards (ADX-03)

### 3.1 Velikost

| Režim | Chování |
| --- | --- |
| Kompaktní | Nejmenší čitelná karta |
| Standardní | Výchozí velikost |
| Velké | Větší karta pro velké monitory |
| Adaptivní | Jediný režim, ve kterém karta roste s plochou (v mezích) |
| Vlastní | Velikost z posuvníku nebo číselného vstupu |

Rozměry se definují v logických jednotkách a respektují DPI. Mimo režim Adaptivní karty nikdy nerostou nad nastavenou
velikost. Velikost je společná preference, ne nastavení jednotlivých modulů.

### 3.2 Styly karet

| Styl | Popis |
| --- | --- |
| Classic | Původní výrazný artwork |
| Watermark | Průsvitný artwork jako pozadí karty |
| Compact | Horizontální karta |
| Minimal | Typografická karta s barevným akcentem |
| Icon | Ikona a název modulu |
| List | Kompaktní seznam modulů |

Všechny styly používají společný systém vykreslování a společná metadata modulů (`ModuleInfo`, `ModuleIdentity`,
`ModuleArtworkDrawing`). Nevznikají paralelní renderery.

### 3.3 Artwork

Zachovají se existující artworky a jejich identita (Hero, Background, Compact z jednoho modelu). Způsoby prezentace:
samostatná grafická plocha, průsvitné pozadí, menší doprovodná ilustrace, ikona, úplné skrytí. Opacity artworku je
nastavitelná 0–100 %; orientační výchozí hodnota Watermark je 15 %. Watermark je pozadí, ne dominantní obsah. Poměr
stran se zachovává; bez deformace, nevhodného překrytí textu a ztráty čitelnosti.

### 3.4 Připravované moduly

Placeholdery a jejich neaktivní stav zůstávají. Sekci Připravujeme lze zobrazit kompaktně nebo skrýt. Kvůli vizuálním
placeholderům nevznikají nefunkční modulové projekty ani služby.

## 4. RH-061 – Live Module Cards (součást ADX-05)

Karta zůstává primárně prostředkem pro otevření modulu. Doplňkové informace jsou stručné, volitelné, nejvýše
na jeden až dva řádky, ze skutečných dat a dostupné bez inicializace celého modulu, pokud existuje bezpečné datové
rozhraní. Podrobnější informace patří do InfoCenter. Původní rozsah RH-061 (volitelné rozšíření kontraktu, první
konzument Calendar, stávající moduly se nemění) zůstává; datové poskytovatele sdílí s InfoCenter (oddíl 5.4).

## 5. RH-069 – InfoCenter (ADX-05)

### 5.1 Účel

Společné informační centrum s přehledem aktuálního stavu aplikace, modulů a automatizovaných procesů. Nenahrazuje
modulová rozhraní, centrum oznámení (RH-012) ani správce úloh (RH-011, TaskService).

| Systém | Odpovědnost |
| --- | --- |
| InfoCenter (RH-069) | Aktuální stav |
| Centrum oznámení (RH-012) | Události a upozornění |
| TaskService, přehled úloh (RH-011) | Prováděné operace |

### 5.2 Umístění a ovládání

- Dokování vpravo nebo vlevo, šířka tažením myši.
- Sbalení do kompaktní postranní lišty, úplné skrytí.
- Zapamatování polohy, šířky a viditelnosti.
- Volitelná dostupnost i při práci v modulech.
- Přizpůsobení malým oknům; panel nesmí zbytečně omezovat pracovní prostor aktivního modulu.
- Přechod do příslušného modulu, pokud je relevantní.

### 5.3 Informační zdroje (podle dostupnosti skutečných rozhraní)

| Zdroj | Obsah |
| --- | --- |
| Shell | Aktuální stav aplikace |
| Calendar | Dnešní a nadcházející poznámky |
| Synapse | Stav feedů, aktualizací a chyb |
| Prism | Aktivní zpracování, budoucí sledované složky (RH-041) |
| Pathfinder | Dostupnost sledovaných cest a odkazů, bude-li implementována (RH-021) |
| TaskService | Aktivní, čekající a dokončené operace |
| Backup | Stav automatického zálohování a poslední záloha |
| Diagnostics | Provozní problémy vyžadující pozornost (RH-015) |
| Budoucí moduly | Informace přes společné rozhraní |

Synapse a Pathfinder dnes bezpečné čtecí rozhraní pro přehled nemají (RN-03.1); jejich sekce vzniknou až s ním.

### 5.4 Přizpůsobení a datová architektura

- Zapnutí, vypnutí, pořadí a sbalení sekcí; nastavení se pamatuje. Žádný obecný systém widgetů ani volný editor.
- Navazuje na infrastrukturu dashboardu RN-03.1 (`HomeSources`, `HomeDashboardData`): jeden systém poskytovatelů pro
  InfoCenter, doplňkové informace karet (RH-061) a přehledy layoutů. Nevznikají paralelní systémy pro totožná data.
- Zobrazení InfoCenter samo nespouští aktualizace feedů, zálohování, síťové kontroly ani jiné náročné operace.
- Poskytovatelé respektují životní cyklus modulů, cachují, čtou bezpečně mimo UI vlákno a pozastaví nepotřebné
  aktualizace (např. skryté okno, RH-071).

## 6. Layered UI a design tokens (ADX-01)

| Vrstva | Použití |
| --- | --- |
| L0 – Base | Hlavní pozadí aplikace |
| L1 – Surface | Pracovní plochy a modulové karty |
| L2 – Panel | InfoCenter a vedlejší panely |
| L3 – Overlay | Nabídky, dialogy a překryvné prvky |

Vrstvy se odlišují hlavně odstínem, kontrastem a jemnou hloubkou; omezit nadbytečné rámečky, výrazné stíny a těžká
ohraničení. Design tokens centralizují barvy, barvy povrchů, akcenty, typografii, rozestupy, zaoblení, ohraničení,
stíny, průhlednost a parametry animací. Komponenty nezavádějí vlastní nekonzistentní hodnoty; nové moduly používají
společný systém. Výchozím bodem jsou dnešní `ControlTokens`, `ShellPalette` a `ModuleLayoutTokens` (audit ADX-00).

## 7. Ambient Design (ADX-06)

Decentní obohacení hlavní pracovní plochy: jednobarevné pozadí, jemný gradient, ambientní osvětlení, jemné tónování
akcentem, průsvitné grafické prvky (navazuje na `WorkspaceBackdrop`). Nastavitelná intenzita a úplné vypnutí. Bez
výrazných neonových efektů a rušivých textur, bez snížení čitelnosti. Světlý i tmavý motiv. Žádné nepřetržité
překreslování.

## 8. Adaptive Density (ADX-04)

Globální hustota Kompaktní, Standardní, Komfortní a Vlastní. Ovlivňuje vnitřní a vnější odsazení, mezery, výšky
řádků, rozměry ovládacích prvků, výšky panelů, velikost vybraných textů a hustotu karet. Velikost karet zůstává
samostatnou preferencí. Hustota nenahrazuje systémové DPI ani nastavení přístupnosti Windows. Zavádí se nejprve
v Shellu, pak v modulech přes společné komponenty (`RadimHub.Controls`).

## 9. Hodiny a datum (ADX-07)

Velké hodiny vpravo dole na Domů zůstávají a nezávisí na viditelnosti InfoCenter. Nastavitelné: velikost hodin,
formát času, sekundy, velikost data, číslo týdne, jmeniny, státní a ostatní svátky a viditelnost doplňkových údajů.
Zachovává se stávající kalendářová infrastruktura (`CzechCalendar`, jmeniny) a úsporná aktualizace (`HubClock`
běží jen na viditelném Domů); nevzniká paralelní zdroj kalendářových údajů.

## 10. Micro-interactions (ADX-06)

Možné efekty: plynulé zvýraznění karty při najetí, změna intenzity artworku, vysunutí a sbalení InfoCenter, reakce
na stisk, přechody stavů, nenápadná indikace operací, animace otevření a zavření záložky, přechod při změně motivu,
bude-li technicky vhodný. Animace nesmí zpomalit práci ani bránit okamžité akci, respektují systémové omezení animací,
lze je úplně vypnout a nejsou nepřetržité ani čistě dekorativní.

## 11. Theme Studio (ADX-07)

### 11.1 Parametry

Světlý a tmavý motiv, akcentní barva, odstíny povrchů, zaoblení rohů, intenzita ohraničení, ambientní pozadí,
hustota rozhraní, typografie, styl a velikost karet, průhlednost artworků, vzhled hodin a intenzita animací.

### 11.2 Profily vzhledu

Nad existující infrastrukturou `RadimHub.Profiles` (bez paralelní infrastruktury): vestavěné výchozí motivy chráněné
proti přepsání, vlastní pojmenované profily, duplikace, úprava, odstranění, výchozí profil, import a export, obnovení
výchozích hodnot.

### 11.3 Živý náhled

Změny se dají zobrazit před uložením: karty, texty, barevné vrstvy, ovládací prvky, InfoCenter a hodiny. Neuložené
změny lze bezpečně zahodit (navazuje na ochranu neuložených změn v Nastavení z RH-050).

## 12. Experimentální systémové materiály Windows (ADX-08)

Nejprve omezený technický prototyp Mica, Mica Alt, Acrylic a nativních efektů oken. Vyhodnotit kompatibilitu
s WinForms, podporované verze Windows, výkon a spotřebu, chování při změně motivu, více monitorů a DPI, vzdálenou
plochu, přístupnost a kontrast. Vždy bezpečný fallback na neprůhledné povrchy. Etapa je volitelná a neblokuje vydání
ostatních etap.

## 13. Struktura nastavení

```
Nastavení
└── Vzhled
    ├── Obecné
    ├── Motivy a profily vzhledu
    ├── Domovská obrazovka
    ├── Modulové karty
    ├── Pozadí a vizuální efekty
    ├── Hustota rozhraní
    ├── Hodiny a datum
    ├── InfoCenter
    ├── Animace
    └── Experimentální funkce
```

Nastavení je srozumitelné a výchozí konfigurace je plně použitelná bez individuálního nastavování.

## 14. Ukládání, zálohování a kompatibilita

Využít existující Settings, Storage, Profiles, Backup a Restore: centralizované typované nastavení, validace,
bezpečné výchozí hodnoty, zachování existujících preferencí (včetně `homeLayout` z RN-03.1), vzhled a jeho profily
v zálohách, obnova a přenos mezi instalacemi, bezpečné chování při neplatné nebo nekompatibilní konfiguraci
a dokumentace omezení při návratu ke starším verzím. Žádné izolované úložiště vzhledu.

## 15. Výkon a přístupnost

Systémové DPI a vysoká rozlišení, různé velikosti okna, světlý, tmavý a vysokokontrastní režim, ovládání klávesnicí
s viditelným focusem, omezení animací, cache odvozených grafických prostředků, minimum překreslování, pozastavení
vizuálních aktualizací při skrytí aplikace, korektní uvolňování prostředků, žádné náročné operace jen kvůli
vizualizaci.

## 16. Etapy

| Etapa | Náplň | Priorita |
| --- | --- | --- |
| ADX-00 Architecture & Audit | Audit Shellu, vykreslování a společných komponent, nastavení a profilů, datových poskytovatelů; architektura, rizika, závislosti | Kritická |
| ADX-01 Design Foundation | Design tokens, Layered UI, společné základy, povrchy, světlý a tmavý motiv, společné komponenty | Vysoká |
| ADX-02 Home Refinement | Odstranění headeru, ergonomie Domů, čtyři layouty, využití plochy | Vysoká |
| ADX-03 Adaptive Module Cards | Velikosti, styly, společné vykreslování, Watermark, opacity, kompaktní režimy, viditelnost Připravujeme | Vysoká |
| ADX-04 Adaptive Density | Globální hustota, rozestupy, typografie, rozměry prvků, integrace | Vysoká |
| ADX-05 InfoCenter | RH-069 panel, šířka a poloha, společné zdroje, sekce, RH-061 v kartách | Vysoká |
| ADX-06 Ambient & Motion | Atmosférická pozadí, gradienty, intenzita, mikrointerakce, volitelné animace | Střední |
| ADX-07 Theme Studio | Správa vzhledu, profily, živé náhledy, import a export, zálohy, hodiny a datum | Střední |
| ADX-08 Native Materials | Prototyp Mica, Mica Alt, Acrylic, fallback | Experimentální, neblokující |
| ADX-09 Qualification | Regrese, výkon, kompatibilita, přístupnost, dokumentace, příprava vydání | Kritická |

Závislosti etap a jejich stav vede [roadmapa](ROADMAP.md#rh-072--radimnexus-adaptive-desktop-experience-adx).

## 17. Kritéria dokončení

- Domovská obrazovka neobsahuje nadbytečný prezentační header.
- Modulové karty nekontrolovaně nerostou při maximalizaci.
- Uživatel může nastavit velikost, styl a průhlednost artworků.
- Čtyři existující layouty zůstávají zachované.
- InfoCenter poskytuje skutečné informace bez zbytečné inicializace modulů.
- Vizuální systém je konzistentní napříč komponentami Shellu.
- Nastavení vzhledu je trvalé a zálohovatelné, profily vzhledu jsou přenositelné.
- Vizuální efekty neomezují výkon ani přístupnost.
- Existující funkce, moduly, data a záložky zůstávají zachované.
- Experimentální funkce mají bezpečné náhradní řešení.
- Implementace je zdokumentovaná a připravená k samostatnému schválení vydání.

## 18. Související požadavky

RH-011 (přehled úloh), RH-012 (centrum oznámení), RH-014 (předávání dat mezi moduly), RH-015 (diagnostika), RH-017
(příkazová paleta, plocha v headeru), RH-039 (historie zpracování), RH-040 (workflow), RH-041 (sledované složky),
RH-071 (System Tray Integration: pozastavení vizuálních aktualizací skrytého okna sdílí pravidla s ADX).
Kandidáti Keyboard Shortcuts Manager a Multi-Monitor Workspace nejsou součástí ADX. Zamítnuté návrhy (obecné
widgety, Personal Dashboard, Quick Actions bez jasného využití, oblíbené a naposledy použité moduly, Workspace
Sessions, hero sekce, mobilní launcher, fiktivní statistiky, povinné dekorativní animace) se nerealizují.
