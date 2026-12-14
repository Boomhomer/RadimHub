# Vlastnictví dat

Kořen je %LOCALAPPDATA%\\RadimHub.
Shell používá Shell/settings.json (schéma 1). Moduly dostávají adresáře
Modules/&lt;ID modulu&gt; (Rozcestnik, ImageConverter, XmlFeedExplorer, Kalendar, Memoir), vytvářené
při inicializaci. XML Feed Explorer v něm drží SQLite katalog, snapshoty a
indexy; popis je v [úložišti XML feedů](XML_FEED_STORAGE.md). Před prvním
otevřením novější verze modulu katalog zazálohujte, migrace schématu je jednosměrná.
Kalendář ukládá všechny poznámky do `Modules/Kalendar/calendar.json` (schéma 1)
stejným bezpečným zápisem jako Shell: poškozený, neznámý nebo externě změněný
soubor nepřepíše a zablokuje zápis. Zálohu a obnovu popisuje [Kalendář](KALENDAR.md).
Od RH-077 CAL-S1 (nevydáno) čte Kalendář schéma 1 i 2. Schéma 2 přidává volitelný
čas (`start` HH:mm a `durationMinutes`) a víceřádkový `detail`; soubor, který je
nikdy nepoužil, zůstává bajtově shodný se schématem 1. Po prvním přechodu zůstává
soubor trvale ve schématu 2. Převod existujícího souboru vytvoří a ověří přesnou kopii
původních bajtů v `Modules/Kalendar/migration/calendar.json.<guid>.pre-migration`.
Starší sestavení soubor schématu 2 neotevřou pro zápis a nezmění ho.
Preference rozložení jsou zvlášť v `Modules/Kalendar/workspace.json` (vlastní schéma 1,
`weekPercent` 20–80, výchozí 35); nečitelný soubor se nepřepisuje a poznámky neblokuje.
Podrobnosti: [Calendar RH-077](CALENDAR_RH077.md#12-realizace-cal-s1).
Memoir (od verze 0.1.0, vydáno 14. 12. 2026) ukládá bloky, stránky a poznámky do `Modules/Memoir/memoir.json` (schéma 1) stejným
bezpečným zápisem; poškozený nebo novější soubor otevře jen pro čtení. Od MEM-02 nese poznámka volitelné `pinned`
(zapisuje se jen `true`, soubor bez připnutí zůstává bajtově shodný). Zobrazení nástěnky na Domů je v
`Shell/settings.json` (`appearance.notes`, výchozí vypnuto se nezapisuje). Memoir je samostatná komponenta Backup V2
(sdílený registr komponent používá i interní formát V1 testů), preference nástěnky putuje v komponentě Shell; podrobnosti v
[Memoir RH-079](MEMOIR_RH079.md#mem-02c--backup-v2-a-obnova).
Omezení: ruční záloha V2 a obnova napřed uloží rozpracované změny, automatické zálohy V2 zachytí uložený soubor
(autosave 800 ms). Downgrade: sestavení MEM-01 zahodí `pinned`, Shell 0.8.0 vynechá `appearance.notes`.
Poznámka Image Converteru je pouze v paměti. Rozcestník používá původní osobní soubor dle níže uvedené výjimky.

Shell ukládá motiv, normální rozměry a polohu okna a příznak maximalizace.
Poslední modul se neukládá. Nedostupnou pozici po změně monitorů Shell přesune na primární monitor.

Čtení rozlišuje neexistenci a chybu. Neplatné, poškozené, neznámé či zamčené nastavení
zablokuje zápis a zobrazí upozornění; dočasné výchozí nastavení se přes originál neuloží.
Oprava vyžaduje opravit/obnovit soubor a restartovat aplikaci. Automatické opravy či migrace nejsou.

Zápis používá unikátní dočasný soubor ve stejné složce, WriteThrough, Flush(true)
a následné File.Move. První vytvoření nesmí přepsat mezitím vzniklý soubor.
U existujícího souboru se před nahrazením porovnává SHA-256 načtených bajtů.
Neřeší to absolutně závod s externím procesem mezi poslední kontrolou a nahrazením
ani fyzický výpadek úložiště. Zálohování a víceprocesové zamykání jsou budoucí práce.

Integrovaný Rozcestník je výjimka: po otevření používá původní
%LOCALAPPDATA%\Rozcestnik\links.json (schéma 4), pod původním singleton mutexem.
Žádná data se nekopírují a starší schémata se bez schválení nemigrují.
Podrobnosti a omezení Windows relace: ROZCESTNIK_INTEGRATION.md.
