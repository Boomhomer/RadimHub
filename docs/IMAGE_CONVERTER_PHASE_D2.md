# Image Converter — D2

Schválený základ: `775c5d0a60f2b82ddfd9dd642c353cf7c92e6c0e`, větev
`feature/image-converter-0.2.0`. Verze 0.1.0; C4d a LGPL zůstávají otevřené.

## D2a — návrh a napojení

Prostudován plán, report D1, knihovní modely, BatchPlan / publisher, source
catalog, adaptér TaskService a životní cyklus pracovní plochy. Materializované
vstupy dostávají ImportRoot: engine je nesmí znovu expandovat jako složku,
kořen je součástí immutable snapshotu a relativní cesta nesmí uniknout ven.
Výstupní labely nadále vycházejí ze skutečné identity kořenů.

Volitelná kontrola ValidateBeforeProcessing (UI ji vždy použije) kvalifikuje
existující předky cílových adresářů bez vytváření souborů a znovu inspektuje
právě otevřené, chráněné zdroje. Konverze používá tytéž streamy a celý pool
originálů. Následuje původní kompletní decode / encode a publisher C4.
Header inspekce není úplný decode ani příslib oprávnění budoucího zápisu.
Průběh dostává konzistentní počty výsledných stavů; UI čte snapshot adaptéru,
worker nesmí zapisovat do kontrol.

ProtectedSources v requestu připne i originály mimo konverzní podmnožinu.
Při retry i běžném spuštění UI předá všechny aktuální zdroje, včetně
nepodporovaných obrázků. Nevybraný originál ani jeho hardlink nelze přepsat.
Chybějící ochranný soubor odmítne plán před prvním výstupem; uživatel jej musí
opravit nebo výslovně odebrat. Prázdný ochranný pool u původních klientů
zachovává dosavadní význam dávky. Dvouparametrový konstruktor zůstává dostupný.

D2a prošla Release buildem bez warnings / errors a 9 úvodními scénáři:
kořeny, stejná jména kořenů, výměna souboru za složku, relativní únik,
chybějící / změněné zdroje, neplatný cíl, nekvalifikovaný UNC cíl a počítadla.

## D2b — spuštění, průběh a výsledky

Spustit sestaví immutable request z právě připravených platných řádků,
nezávisle na filtru / výběru. Žádný původní folder input z UI neopouští.
Před zařazením ověří čistou validaci options a přítomnost výstupní složky;
veškeré filesystem / obrazové ověření běží v evidované operaci TaskService.
Konverze používá původní dva pracovníky, omezenou frontu a publisher. Nastavení,
import, drop, odebrání a clear jsou zamčené až do převzetí dokončeného výsledku.

Kompaktní řádek a samostatné modeless okno zobrazují celkem, dokončeno,
přeskočeno, chyby, zrušeno, aktivní pracovníky a procenta. Kontrola zdrojů je
odlišená a neurčitý začátek používá marquee. Zavření / Skrýt pouze skryje
okno; stejný dialog lze znovu zobrazit. Explicitní Zrušit žádá TaskService
o cancel a dál čeká na skutečnou Completion. Modeless formuláře nevlastní práci.

Native worker do kontrol nevstupuje. Adaptér uloží neměnný progress pod zámkem;
UI jej přečte svým timerem. Zpráva s 100 % neznamená povolení Dispose. Teprve
Completion po konci enginu, workerů a cleanup převede položky do výsledkových
stavů a odemkne plochu. Chyba progress observeru také musí vrátit strukturovanou
chybu až po drainu. Shell a jeho bezpečnostní pravidla se nemění.

Sedmý virtuální sloupec obsahuje skutečnou publikovanou cestu; nepožadovaný /
nepotvrzený výstup ji nemá. Stav uvádí chybu nebo důvod přeskočení. Při chybě
plánu nemá engine naplánované výsledky: UI označí zasažené připravené řádky
Failed s globálním důvodem a prázdnou výstupní cestou, nevymýšlí publikaci.
Nově sloučený fyzický alias má explicitní Skipped, nikoli falešné dokončení.
Finální UI počty zahrnují také tyto materializované řádky.

Filtr Chyby konverze odlišuje neúspěšné výsledky od původních chyb importu.
Opakovat výběr chyb použije pouze vybrané Failed položky a aktuální nastavení,
nový request, nový preflight a ochranný pool všech zbývajících originálů.
Dokončené / přeskočené / zrušené se tímto tlačítkem neopakují. Předchozí
nevybrané výsledky zůstávají v seznamu, včetně původního nastavení pro CSV.

PublicationUncertain se nečistí ani neopakuje. Přítomnost takového řádku
konzervativně odmítne také nové spuštění ostatních konverzí v téže ploše:
jméno nepotvrzeného výstupu by se mohlo překrývat s novým Overwrite. Nejprve
ručně ověřit soubory a výslovně odebrat vyřešený řádek. CSV a čtení detailu
zůstávají dostupné. Test této UI politiky používá výslovně syntetický výsledek,
nikoli předstíraný skutečný SMB výpadek.

Otevřít výstup používá adresář skutečného publikovaného výsledku vybrané
položky, případně prvního skutečného výsledku. Existence a předání Exploreru
jsou evidovaná operace; argument se předává strukturovaným ArgumentList,
nevzniká shellový příkaz z cesty. Životnost samotného uživatelského Exploreru
se nesnažíme vlastnit. UI test zachytí předaný adresář testovací akcí a zbytečně
neotevírá okna Exploreru; nativní picker / Explorer interakce není ručně ověřená.

### CSV

ImageBatchCsvExporter v UI-neutral knihovně přijímá řádky source / result /
settings a chráněné cesty. Nepřidává reference na WinForms, Core ani Contracts.
Všechny hodnoty i hlavičky jsou v uvozovkách, vnitřní uvozovky se zdvojí,
vložené CR/LF a středníky zůstanou uvnitř polí. UTF-8 s BOM pro běžné importéry,
oddělovač středník, řádky CRLF, čísla invariantní. Export obsahuje všech 34
polí: cesty / importní kořeny, původní formát / rozměry / velikost, výstupní
formát / rozměry / velikost, požadovanou a skutečnou cestu, stav / kód / plnou
chybu / detail / warnings, dobu a použité parametry. Údaje o zdroji jsou výslovně
označené jako snímek při importu; výsledné údaje pocházejí z konverze.

Export se streamuje do vlastního drženého CreateNew temp ve stejném připnutém
adresáři (limit 64 MiB), dokončí writer, flush a fsync a znovu použije guarded
BatchPublication s no-replace. Nepřepisuje ani starý report a nepoužívá TxF.
Tím chrání i neznámé existující hardlink / symlink aliasy. Cílové .csv navíc
nesmí být deklarovanou cestou zdroje či výsledku. Vlastní nedokončený temp se
uklidí přes handle. Platí stejná C4 pravidla kvalifikace a neurčité publikace.
Pozdní cancel po commit pointu nepřekryje potvrzený kompletní export tvrzením,
že soubor nebyl publikovaný.

D2b prošla sestavením, 17 knihovními scénáři a 21 novými testy skutečných UI
formulářů. CSV ověřuje nezávislý TextFieldParser včetně české diakritiky,
uvozovek, středníku, multiline a prázdných hodnot; osm souběžných exporterů
proti jednomu jménu má jediného vítěze. Samostatný cancel exportu ověřuje
nepřítomnost částečného finálního souboru i úklid drženého temp.

## D2c — stabilizace a review zjištění D1

1. Výběr se při změnách nahrazuje jen ve viditelné části. Skryté vybrané cesty
   zůstávají v modelu; odstraněné skutečné položky se protnou s novým seznamem.
   Souhrn uvádí také počet skrytých vybraných položek. Odebrat výběr zahrnuje
   všechny tyto vybrané řádky; nikdy nemaže soubory.
2. Kořeny jdou přímo jako ImportRoot a znovu se připínají. Materiálizovaný soubor
   změněný na adresář nesmí znovu expandovat žádné děti. Labely více kořenů se
   nadále odvozují od fyzické identity a původní bezpečné disambiguace.
3. Úplný detail je modeless readonly TextBox se scrollbary, výběrem / kopií,
   přístupným názvem a úplnou AccessibleDescription. Cesty / chyby nepoužívají
   ampersand jako mnemonic. Kratší buňky a labely mají tooltip / accessible
   popis; dlouhé zprávy nejsou odkázané pouze na oříznutý text nebo tooltip.

Nastavitelný SplitContainer nahrazuje dosavadní pevný poměr seznam / náhled
v témže místě. Nejde o nový design plochy. Změny motivu a navigace zachovají
instanci i pozici splitteru. Test minimálního okna odhalil neplatný součet
minimálních výšek panelů, při němž WinForms ponechal staré dětské bounds.
Minima byla opravena; list nesmí přesahovat pracovní plochu a existující D1
kontrola zůstává zachovaná. Fyzické per-monitor DPI se touto změnou neprohlašuje
za kvalifikované; nadále běží logické škálování D1 v obou motivech.

Regrese C37 odhalila unikající výjimku nového finálního progress callbacku.
Oprava zachovává drain všech workerů a strukturovaný výsledek. Přidán obdobný
scénář pro callback při preflightu. Konzistentní počty a snížení Active se
publikují společně pod zámkem. Nezměnily se publisher, TxF protokol ani nativní
kodek. Nová reportovací cesta používá původní publisher bez jeho fallbacku.

## Reprodukce a konečné důkazy

```cmd
tests\RadimHub.Tests\run-image-batch-ui.cmd
```

Runner provádí locked restore, Release solution, dosavadní sady C37 / B119 /
service61 / UI47 / C4, D1 včetně screenshotů, nové knihovní --d2 a nové skutečné
--image-batch-ui včetně screenshotů. Pracuje výhradně s izolovanými syntetickými
fixture. Nepoužívá PowerShell, osobní fotografie ani produkční složky.

Přijaté logy, strukturované výsledky a fingerprinty zdrojů jsou v
[evidenci D2](evidence/image-converter-d2/README.md). Finální součet testů se
opírá o úspěšný doběh celého runneru: **354/354**, nulové warnings / errors.

| Finální skupina | Výsledek |
| --- | --- |
| D1 | 29/29 |
| C37 | 37/37 |
| B119 | 119/119 |
| service61 | 61/61 |
| UI47 | 47/47 |
| C4 | 21/21 |
| D2 knihovna | 18/18 |
| D2 skutečné UI | 22/22 |

Konkrétně skrytí průběhu nezrušilo 180 konverzí; všechny skončily Completed.
Explicitní cancel skončil 240 Canceled. Zavření skutečné aplikace během
nativní práce zachovalo 2 Completed a dokončilo 298 Canceled; TaskService byl
quiescent, temp uklizené, peak pracovníků 2 a fronty 8. Znovu provedená D1 zátěž
5 000 skutečných souborů měla stále 84 kontrol před i po, bez řádkových bitmap,
nejdelší UI mezeru 125 ms. Přesná čísla a omezení jsou v evidenci.

### Skutečné screenshoty

Oba snímky jsou z živého MainForm se stejnou schválenou identitou; pořízené
PrintWindow, 100 % DPI, syntetické zdroje. Vlastní vizuální review otevřelo
oba motivy, modeless průběh i minimum okna.

![Výsledky – Dark](evidence/image-converter-d2/results-dark.png)

![Výsledky – Light](evidence/image-converter-d2/results-light.png)

[Detailní průběh Dark](evidence/image-converter-d2/progress-dark.png),
[detailní průběh Light](evidence/image-converter-d2/progress-light.png),
[minimum hlavního okna](evidence/image-converter-d2/minimum.png).

### Vlastní code review

Provedena kontrola všech nových zdrojů a změn: API snapshoty / root boundaries,
ochranný pool mimo retry, identity a reparse pins, původní publikační protokol,
preflight → reset streamu → konverze, počítadla a observer faults, pozdní
cancel, životnost modeless formulářů, vlastnictví bitmap / job výsledků,
výběr skrytý filtrem, skutečné cesty a CSV quoting / BOM / atomic no-replace.
Opravy mají odpovídající regrese; kontroly C37 ani D1 nebyly odstraněny kvůli
novému UI. Původní D1 assertion počtu sloupců nyní vyžaduje přidaný výstupní
sloupec a assertion odstraněného demo tlačítka vyžaduje skutečné Spustit.
Shell, Core, Contracts, Rozcestník, sdílený artwork, Directory.Build.props a
verze jsou navíc porovnány proti schválenému základu a zůstávají beze změny.

## Hranice předání

- Při následném importu se soubory znovu inspektují. Stav i poslední výsledky
  žijí v paměti téže instance, bez persistence a historie mezi restarty.
  CSV exportuje aktuální výsledky v pracovní ploše, včetně skrytých filtrem;
  vymazání / odebrání seznamu odstraní také odpovídající výsledkové řádky.
- Importní metadata jsou snímek. Změněné, ale stále podporované zdroje se
  převedou z aktuálních chráněných streamů; změněná neplatná data dostanou
  Failed. Full decode může selhat i po úspěšném header preflightu. Chyba
  kvalifikace plánu / cíle nic nepublikuje; chyba jedné konverze ponechá jiné
  hotové výsledky. Oprávnění / místo a TxF se mohou definitivně projevit až
  při zápisu / publikaci; neexistuje nebezpečný fallback.
- Výsledkové řádky se převádějí po skutečném dokončení celé dávky. Během práce
  jsou živé počty; D2 nezavádí neomezený UI event log ani frontu celých bitmap.
- C4d zůstává otevřená a produkční SMB není povolené pro vstupy, obrázky ani
  CSV výstupy. Dostupné loopback / injekční testy nejsou důkaz vzdáleného SMB.
- Fyzické přechody DPI a ruční kontrola systémových file pickerů / Exploreru
  zůstávají neověřené. Automatická geometrie / motivy / keyboard testy je
  nenahrazují. Podrobný původní rámec uvádí [report D1](IMAGE_CONVERTER_PHASE_D1.md).
- LGPL a nezávislý native rebuild zůstávají distribuční podmínkou podle
  [distribučního dokumentu](IMAGE_PROCESSING_DISTRIBUTION.md). Změněný hash DLL
  není nezávislý rebuild. Žádný balíček se neaktualizoval.

Nevzniká nový projekt ani obecná systémová služba. Modulové API, Core, Shell,
Rozcestník, společná geometrie a verze zůstávají beze změny. Image Converter
zůstává 0.1.0. Fáze E se nezahajuje; po samostatném commitu / push D2 následuje
zastavení a nezávislé review.
