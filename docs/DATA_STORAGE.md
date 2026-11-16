# Vlastnictví dat

Kořen je %LOCALAPPDATA%\\RadimHub.
Shell používá Shell/settings.json (schéma 1). Moduly dostávají adresáře
Modules/Rozcestnik a Modules/ImageConverter, vytvářené při inicializaci.
Poznámky placeholderů jsou pouze v paměti, nikoli v souborech.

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

%LOCALAPPDATA%\\Rozcestnik\\links.json se neotevírá. Neexistuje automatická migrace,
kopírování původních zdrojů ani sdílení dat. Budoucí import bude samostatně schválený,
s kontrolou schématu, přesnou zálohou a možností bezpečně odmítnout zápis.
