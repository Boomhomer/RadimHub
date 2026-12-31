# Harvester 0.2.1 – vlastní prohlížeč

**Stav:** rozsah a testy schválil Radim 31. 12. 2026 s prohlížečem z Windows (WebView2). Bloky 1 a 2 jsou hotové (§ 6 a 7), čeká se na kontrolu na Windows. Sloučení a vydání potřebují samostatný souhlas.
**Navazuje** na [verzi 0.2.0](HARVESTER_0_2_0_PLAN.md) a upřesňuje rozhodnutí HV-D09 v [HARVESTER_DECISIONS.md](HARVESTER_DECISIONS.md).

## 1. Cíl

Zadání Radima z 31. 12. 2026: Harvester musí mít svůj prohlížeč, nebo Chromium. Některé weby (Elica) pustí jen skutečný prohlížeč, protože v něm nejdřív spustí vlastní skript. Obyčejný dotaz Harvesteru u nich skončí odmítnutím.

## 2. Který prohlížeč

| | Prohlížeč z Windows (WebView2) | Přibalené Chromium (Playwright) |
| --- | --- | --- |
| Základ | stejný jako Edge, tedy Chromium | Chromium |
| Velikost RadimHUB | naroste nepatrně | naroste asi o 390 MB |
| Aktualizace | sama s Windows | jen s novou verzí RadimHUB |
| Závislost | musí být ve Windows (ve Windows 11 je) | žádná |

**Rozhodnutí: WebView2.** Chromium zůstává jako záloha, kdyby zkouška ukázala, že WebView2 na některé weby nestačí. Oba najednou se nepřidají.

## 3. Rozsah

1. Harvester zkusí nejdřív obyčejný dotaz jako dnes. Prohlížeč spustí jen tehdy, když web dotaz odmítne nebo když stránka bez skriptů galerii neobsahuje.
2. Prohlížeč běží na pozadí, vždy jedna stránka najednou, a po skončení úlohy se zavře. U výsledku bude napsané, že stránka prošla prohlížečem.
3. Má vlastní prázdný profil, který se po úloze smaže. K Chromu, Edge, jejich přihlášení ani cookies se nedostane.
4. Obrázky dál stahuje společné stahování. Jen když je web odmítne, vezmou se z prohlížeče, se stejnými limity a kontrolou obsahu.
5. Adresy v místní síti zůstanou zakázané i pro prohlížeč.
6. Když prohlížeč ve Windows chybí, Harvester to napíše a ostatní weby fungují dál.

**Mimo rozsah:** přihlašování, řešení CAPTCHA, maskování prohlížeče a opakované dotazy na web, který hlásí příliš mnoho dotazů (HTTP 429). Když web odmítne i skutečný prohlížeč, Harvester napíše důvod.

**Společné části:** nový balíček `Microsoft.Web.WebView2` a jeho knihovna v sestavení pro vydání. Ostatní moduly se nemění.

## 4. Postup

| Blok | Obsah | Kdo |
| --- | --- | --- |
| 1 | Malá zkouška: Elica, Dyson, Shark a Ninja, KitchenAid, Thomson v prohlížeči | cloud připraví, agent na Windows spustí |
| 2 | Zapojení do Harvesteru podle výsledku | cloud |
| 3 | Kontrola na Windows, sloučení a vydání po samostatném souhlasu | agent na Windows |

Když blok 1 ukáže, že WebView2 nestačí, práce se zastaví a rozhodne se o Chromiu.

## 5. Ověření

| Kontrola | Obsah |
| --- | --- |
| Automatické | Asi 8 nových testů na vymyšlených stránkách z místního testovacího serveru: spuštění jen po odmítnutí, stránka vykreslená skriptem, čas vypršel, zrušení, zakázaná adresa, chybějící prohlížeč, smazání profilu, žádný zapomenutý proces |
| Beze změny | Všechny testy Harvesteru z 0.2.0 |
| Praxe na Windows | Pět webů z bloku 1 a jedna běžná tabulka |
| Regrese | Jednou před vydáním podle AGENTS.md |

## 6. Výsledek bloku 1 (31. 12. 2026)

WebView2 159, okno mimo obrazovku, prázdný profil, bez maskování a bez zásahu člověka.

| Web | Výsledek |
| --- | --- |
| Elica | 3 obrázky za 16 s |
| Dyson | 10 obrázků za 15 s, prohlížeč se do 10 s nezavřel |
| Shark a Ninja | 15 obrázků za 13 s |
| KitchenAid, Thomson | server neodpověděl ani v běžném okně, zkoušené adresy asi nejsou v provozu |

Prohlížeč je potřeba jen pro stránku. Obrázky ze všech tří webů šly stáhnout i společným stahováním, brát je z prohlížeče proto není nutné a bod 4 rozsahu se zjednoduší. Zavírání prohlížeče u Dysonu je potřeba ve 0.2.1 dořešit.

## 7. Provedení bloku 2 (31. 12. 2026)

- Prohlížeč se spustí po odpovědi HTTP 202, 403 nebo 406, nebo když běžná stránka galerii nemá. Po HTTP 429, 404 a poruše webu se nespouští. Známá značka se do prohlížeče posílá jen po odmítnutí, změněná stránka se tak dál hlásí jako nález v kontrole webů.
- Běží na vlastním vlákně, jedna stránka najednou, nejdéle 35 sekund. Když se proces do 5 sekund po konci práce nezavře, Harvester ukončí jen tento svůj proces a smaže profil. To řeší nález u Dysonu.
- Obrázky stahuje dál jen společné stahování. Vzít je z prohlížeče nebylo potřeba, proto to verze neumí.
- Adresy v místní síti blokuje podle stejného pravidla jako společné stahování. Projekt `RadimHub.ImageDownloading` k tomu jen zpřístupnil toto pravidlo Harvesteru, jeho chování se nemění.
- **Známé omezení:** kontrola adres se týká stránek a jejich souborů, spojení WebSocket nehlídá.
- Zkušební projekt z bloku 1 je odstraněný, nahradily ho testy `--harvester-browser`.
- **Ověřeno v cloudu:** Harvester.Tests 49 z 49, projekty pro Windows se sestaví bez varování. **Neověřeno:** sedm testů `--harvester-browser` a živé weby, prohlížeč v cloudu neběží.
