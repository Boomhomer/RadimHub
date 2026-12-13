# ADX-02 – Informace a přizpůsobení

**Uzavřeno 13. 12. 2026 v [řádném vydání ADX](ADX_03.md).** Níže je původní předání pracovního sestavení.

Schváleno 13. 12. 2026 podle [RH-072 § 0](ADAPTIVE_DESKTOP_EXPERIENCE.md), navazuje na [ADX-01 F01–F03](ADX_01.md). Na feature/adx zachovat čtyři rozložení, kategorie, zkratku Nastavení, záložky a okamžité volby. Na Domů doplnit pravý skrytelný InfoCenter s nastavitelnou šířkou nad stávajícími čtecími zdroji, volitelné údaje Calendaru na kartě a ve Vzhledu pozadí, čas, datum a doplňky. Uložit předvolby ADX-01 i ADX-02 v existujícím nastavení a zahrnout je do přenosu a obnovy bez změny enginu.

Akceptace vyžaduje místní Release win-x64 v artifacts/current, reprezentativní kontrolu obou motivů, DPI, rozměrů, rozložení, panelu a karty, restart a přenos preferencí přes Backup V2 s kompatibilitou V1. Do 10 minut cílených testů mimo sestavení, pouze malá izolovaná data. Bez plošné regrese, vydání nebo ADX-03.

## Stav předání

Připraveno k osobnímu vyzkoušení na feature/adx. Celý Release win-x64 je v `artifacts/current/RadimHub.Shell.exe`. Shell ani XmlWorker před kopií neběžely, SHA-256 souhlasí u všech 235 souborů. Snímky jsou v `artifacts/adx02/screens/` (např. task, resized, narrow, scale125, restored). Na jiném PC je třeba nové sestavení. Bez vydání, změny verzí a changelogu, merge nebo ADX-03.

- Shell v Nastavení → Vzhled okamžitě ukládá viditelnost InfoCenter, živou kartu Calendaru, tónování pozadí, čas, datum a doplňky. Panel i živá karta jsou zpočátku vypnuté, aby zůstalo dosavadní Domů. Dělič funguje myší i šipkami, šířka je 280 až 600 logických px. Při nedostatku místa se panel dočasně skryje, po rozšíření se vrátí. Na nízkém okně jsou hodiny dostupné svislým posunem.
- MainForm, HubHome, HomeDashboard a ModuleCard sdílejí přehled Calendaru a TaskService. HubClock používá stávající kalendář. ShellComposition a V2Live čtou zvlášť poslední úspěch automatiky V1 a evidenci spravovaných úplných záloh V2 s dokončeným potvrzením. Ruční archivy ani vzdálené cíle se neprohledávají. Bez evidence nelze tvrdit, že záloha existuje.
- Core (ShellSettingsStore) a Integration (ShellComponent) přenášejí volitelné Cards a Appearance ve skupině Vzhled včetně náhledu a řešení konfliktu. Staré vstupy bez polí používají výchozí hodnoty. Společný formát i engine beze změny. Starší Shell může odmítnout nová pole nastavení i přenosu. Před návratem zachovat samostatnou kopii dat a použít nastavení či zálohu z doby před aktualizací.

### Nové cílené ověření

13. 12. 2026 od 16.26.04 do 16.35.06 podle místního času stroje, nejvýše 9 min 02 s i se sestavováním během kontrol a kopií. Žádné převzaté výsledky. Pouze izolované profily pod artifacts, tři události a jedna dočasná úloha. Změny zasáhly Domů a přenos nastavení Shellu, proto bez plošné regrese modulů.

- Prošly RadimNexusTests.ClockText, LayoutSettingsUi, OverviewStates, ShellComponentTests.HomeLayout (V1 včetně staršího vstupu) a kontrola hranic V2 publikovaného Shellu (0 chybějících, 0 neočekávaných).
- Ověřen skutečný MainForm z publikovaného sestavení v hostiteli WinForms. Přes Nastavení vyzkoušena všechna čtyři rozložení i návrat, tři styly a tři velikosti karet ve vzorku, skrytí připravovaných, živý Calendar a jeho otevření z panelu, průběh úlohy, skrytí a návrat panelu, změna šířky 320 → 376 myší a klávesnicí. Vizuálně zkontrolovány oba motivy, běžné, minimální a maximalizované okno, 100 % a simulace 125 % obsahu Domů a panelu.
- Opraven časovač po změně viditelnosti a přebytečný vodorovný posuvník po rozšíření. První pomocná sonda bez hlavní smyčky po DoEvents ztrácela kontext WinForms, objevila se výjimka při souběžném měření a nesprávná výška. Závěrečný průchod s Application.Run, ověřeným WindowsFormsSynchronizationContext a kontrolou přístupu z jiného vlákna prošel.
- V samostatných procesech prošla persistence po restartu a skutečný export Shellu přes V2 (Verified), změna na výchozí nastavení, ověření archivu, náhled, obnova Replace (Committed) a shoda nastavení i po dalším spuštění. Restart řídila sonda.
- Neprovedeno přepínání fyzických monitorů s různým DPI, automatické spuštění nástupnického EXE, úplný LiveTests ani matice kombinací. Na živé automatice s historií V2 se panel nezkoušel. Další krok je Radimovo osobní vyzkoušení.
