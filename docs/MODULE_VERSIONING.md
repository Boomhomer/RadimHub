# Nezávislé verzování

Autoritativní MAJOR.MINOR.PATCH je Version v jednotlivých csproj.
Aktuální verze: Shell 0.2.0, Core 0.1.0, Contracts 0.1.0,
Rozcestník 1.11.0 a Image Converter 0.1.0 (lokální E2 pro cílovou 0.2.0). Verze na kartách a v O aplikaci
se čtou z assembly metadat, ne z duplicitních UI konstant.

Interní knihovna RadimHub.ImageProcessing zavedená ve fázi B má vlastní
verzi 0.1.0. Její zavedení nepřečísluje Image Converter ani Shell.
Image Converter 0.2.0 je nadále cílové vydání až po dokončení a schválení funkcí
pozdějších fází. Modulové API zůstává 1.

Změna modulu nezvyšuje automaticky verzi Shellu ani jiného modulu.
Moduly a Shell mají vlastní CHANGELOG.md. API kontraktu má oddělené celé číslo
ModuleApi.Version. Změna API vyžaduje kontrolu kompatibility všech modulů.

Původní samostatný Rozcestník 1.8.0 není verze integrovaného modulu.
Schéma Shell nastavení je 1; pracovní seznam Image Converteru je v paměti a nemá vlastní persistentní schéma.
Budoucí modul definuje vlastní schéma odděleně od čísla své verze.

Etapa 1 zavedla integrovaný Rozcestník 1.9.0 se schématem 4,
odvozený od samostatné verze 1.8.0. Ostatní komponenty se automaticky nepřečíslují.
Shell 0.2.0 finalizuje schválený redesign prostředí bez změny API nebo datových schémat.
Rozcestník 1.10.0 přidává schválenou synchronizaci motivů při zachování schématu 4.
Rozcestník 1.11.0 finalizuje schválenou vizuální identitu: modulovou značku,
velký artwork, pozadí brand panelu a režimy Hero / Background / Compact nad
jediným geometrickým modelem. Původní tray ikona a veškeré datové a funkční
chování zůstávají zachované; samostatný Rozcestník se nepřečísluje.
