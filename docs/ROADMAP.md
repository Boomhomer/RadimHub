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

XML Feed Explorer prošel etapami 0–E (engine, zdroje, mapování, index,
aktualizace), F1–F6 (uživatelské rozhraní), G (analytika, export, správce
obrázků) a H1–H3. Verze 0.4.0 s katalogem v12 je začleněná do `main`
(merge `7dc726c`, 2. 12. 2026). Zbývá plná kvalifikace Release Candidate
podle etapy H plánu: audit distribuce a licencí, kvalifikace na čistých
Windows a schválené vydání.
[Fázový plán](XML_FEED_EXPLORER_PLAN.md) · [Předání H3](XML_FEED_EXPLORER_PHASE_H3.md)

Modul Kalendář 0.1.0 (týdenní poznámky místo papírového kalendáře) je na větvi
`feature/kalendar` hotový včetně zapojení do Shellu. Zbývá závěrečné ověření,
sestavení k místnímu testování a schválení vydání a sloučení do `main`.
[Zadání a stav](KALENDAR.md)
