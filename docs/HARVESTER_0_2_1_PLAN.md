# Harvester 0.2.1 – vlastní prohlížeč

**Stav:** rozsah a testy schválil Radim 31. 12. 2026 s prohlížečem z Windows (WebView2). Zkouška z bloku 1 je připravená v `tests/RadimHub.Harvester.BrowserTrial`, čeká na spuštění na Windows. Sloučení a vydání potřebují samostatný souhlas.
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
