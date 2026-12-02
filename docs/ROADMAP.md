# Roadmapa

0. Základ Shellu, explicitní moduly, domovská navigace, motivy, oddělené nastavení,
   evidencia úloh, dva placeholdery a automatické testy.
1. Samostatně navrhnout integraci Rozcestníku: vlastnictví dat, import se souhlasem,
   zachování stávajícího UI a bezpečnostních ochran. Zdroj 1.8.0 zůstává samostatný.
2. Navrhnout Image Converter: vstupní/výstupní formáty, validační pravidla, frontu
   a teprve potom vybrat knihovny. Etapa 0 obrázky nezpracovává.
3. Doplnit přehled úloh s ovládáním jednotlivých operací, oznámení, dostupnost,
   finální ikonu, více DPI a ruční ověření více monitorů.
4. Připravit Windows distribuci (dotnet publish / případně MSIX), podpis a instalátor.
   Monorepo se zpočátku vydává jako celek s manifestem verzí komponent.
5. Samostatné aktualizace DLL nebo dynamické pluginy až po návrhu kompatibility,
   podpisů, obnovy po chybě a bezpečného rollbacku. Zatím se nepoužívají.

Bez automatického zakládání vzdáleného repozitáře, bez push a bez zásahu do původního projektu.

Etapa 1 nyní integruje Rozcestník se schématem 4, beze změn původního repozitáře.
Migrace starších schémat a protokol sdílení napříč Windows relacemi zůstávají
samostatně schvalovanou prací; viz ROZCESTNIK_INTEGRATION.md.

Image Converter 0.2.0 se realizuje podle [fázového plánu](IMAGE_CONVERTER_PLAN.md).
A–D dodaly engine, dávky přes TaskService a pracovní rozhraní D3b. E1a
uzavřela výchozí CSV guard a E1b ověřila relink libheif. E2 předává lokální
win-x64 kandidát pro [nezávislé review](IMAGE_CONVERTER_PHASE_E2.md).
Před verzí 0.2.0 zbývá schválení konkrétní distribuce a předání source kitu.

XML Feed Explorer navazuje na schválený backend E1. Pořadí prací v UI je
F1 Module Foundation & UI Shell, F1.1 Unified Module Layout & Sidebar,
F2 Feed Library & Update Management (předáno k nezávislému review),
F3 Universal XML Viewer, F4 Visual Mapping Editor, F5 Search & Record Detail
a F6 UI Hardening & Polish. Na UI navazují G Analytics & Export a H Release Candidate.
[Fázový plán](XML_FEED_EXPLORER_PLAN.md) · [Předání F1](XML_FEED_EXPLORER_PHASE_F1.md) · [Předání F2](XML_FEED_EXPLORER_PHASE_F2.md)
