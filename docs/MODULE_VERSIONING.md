# Nezávislé verzování

Autoritativní MAJOR.MINOR.PATCH je Version v jednotlivých csproj.
Verze na kartách a v O aplikaci se čtou z assembly metadat, ne z duplicitních
UI konstant. Tabulka uvádí verze vydání RH-050 schválené 5. 12. 2026, které je
v `main` od commitu `7662179`. Sloupec RH-066 uvádí verze připravené ve větvi `feature/radimnexus` v RN-04 (zdůvodnění v
[RadimNexus](RADIMNEXUS.md#verzování)); vydané budou až schváleným merge do `main`. Zobrazované názvy modulů
jsou od RH-066 Pathfinder, Prism, Synapse a Calendar; ID, assembly a datové složky se nemění.

| Komponenta | Vydání RH-050 (`main`) | RH-066 RadimNexus (připraveno v RN-04) | CHANGELOG |
| --- | --- | --- | --- |
| Shell | 0.5.0 | 0.6.0 | `src/RadimHub.Shell/CHANGELOG.md` |
| RadimHub.Core | 0.2.0 | 0.3.0 | `src/RadimHub.Core/CHANGELOG.md` |
| RadimHub.Contracts | 0.1.0 | 0.2.0 | `src/RadimHub.Contracts/CHANGELOG.md` (od RH-066) |
| RadimHub.Controls (sdílené ovládací prvky) | 0.1.1 | 0.1.1 | `src/Shared/Controls/CHANGELOG.md` |
| Rozcestník (Pathfinder) | 1.14.0 | 1.15.0 | `src/Modules/Rozcestnik/Rozcestnik.Module/CHANGELOG.md` |
| Image Converter (Prism) | 0.5.0 | 0.6.0 | `src/Modules/ImageConverter/ImageConverter.Module/CHANGELOG.md` |
| XML Feed Explorer (Synapse) | 0.6.0 | 0.7.0 | `src/Modules/XmlFeedExplorer/CHANGELOG.md` |
| Kalendář (Calendar) | 0.3.0 | 0.4.0 | `src/Modules/Kalendar/CHANGELOG.md` |
| RadimHub.ImageProcessing | 0.1.1 | 0.1.1 | `src/RadimHub.ImageProcessing/CHANGELOG.md` |
| RadimHub.XmlWorker | 0.4.0 | 0.4.0 | `src/RadimHub.XmlWorker/CHANGELOG.md` |
| RadimHub.XmlProcessing | 0.3.0 | 0.3.0 | vlastní `CHANGELOG.md` v projektu |
| RadimHub.XmlFeeds | 0.4.0 | 0.4.0 | vlastní `CHANGELOG.md` v projektu |
| RadimHub.Storage, Profiles | 1.0.0 | 1.0.0 | vlastní `CHANGELOG.md` v projektu |
| RadimHub.Backup, Integration | 1.0.0 | 1.1.0 | vlastní `CHANGELOG.md` v projektu |
| RadimHub.Restore | 1.0.0 | 1.0.1 | vlastní `CHANGELOG.md` v projektu |

Knihovny RadimHub.ImageDownloading a RadimHub.FileNaming (zavedené pro
správce obrázků XML Feed Exploreru) zatím vlastnost `<Version>` ani
CHANGELOG nemají. Doplní se při jejich prvním schváleném vydání.

Interní knihovny mají vlastní verze; jejich zavedení ani změna
nepřečíslují automaticky moduly, které je používají, ani Shell.
Modulové API zůstává 1. Katalog XML Feed Exploreru 0.6.0 má vlastní schéma v15,
oddělené od čísla verze modulu. Migrace katalogu v12 → v14 i v14 → v15 je jednosměrná.
Ochranná kopie před migrací v15 je v `Recovery\catalog-migration`, viz [provozní postupy](RECOVERY_OPERATIONS.md).

Posouzení vydání na konci každé etapy upravuje [AGENTS.md](../AGENTS.md).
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
