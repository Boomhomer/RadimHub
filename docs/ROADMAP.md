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
A ověřila Magick.NET; B zavádí společnou obrazovou knihovnu, její bezpečný
preflight, transformace a file/stream API. Následující C (dávky/TaskService),
D (pracovní UI) a E (stabilizace) vyžadují další schválení. Placeholder v Shellu
zatím obrázky nekonvertuje. Distribuční model a zdrojový doprovod pro LGPL
popisuje [samostatný dokument](IMAGE_PROCESSING_DISTRIBUTION.md).
