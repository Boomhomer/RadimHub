# Vlastnictví dat

Kořen je %LOCALAPPDATA%\\RadimHub.
Shell používá Shell/settings.json (schéma 1). Moduly dostávají adresáře
Modules/&lt;ID modulu&gt; (Rozcestnik, ImageConverter, XmlFeedExplorer, Kalendar), vytvářené
při inicializaci. XML Feed Explorer v něm drží SQLite katalog, snapshoty a
indexy; popis je v [úložišti XML feedů](XML_FEED_STORAGE.md). Před prvním
otevřením novější verze modulu katalog zazálohujte, migrace schématu je jednosměrná.
Kalendář ukládá všechny poznámky do `Modules/Kalendar/calendar.json` (schéma 1)
stejným bezpečným zápisem jako Shell: poškozený, neznámý nebo externě změněný
soubor nepřepíše a zablokuje zápis. Zálohu a obnovu popisuje [Kalendář](KALENDAR.md).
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
