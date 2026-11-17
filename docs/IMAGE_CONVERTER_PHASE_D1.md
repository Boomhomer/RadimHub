# Image Converter — D1, pracovní plocha

Základ: `1c1111d47db92519257891c3eca05f14e74ca347`, pracovní větev
`feature/image-converter-0.2.0`. Uživatel schválil lokální D1 nezávisle na
otevřené C4d. Vzdálený produkční profil zůstává zakázaný. Verze 0.1.0.

## D1a — analýza a návrh

Prostudovány realizační plán, architektura, designový standard, report C4,
veřejné modely a streamové API knihovny, BatchPlan, ImageBatchTaskService,
ModuleHost a sdílená vektorová identita. Shell uchovává stejný UserControl;
ApplyTheme proto pouze přebarví existující kontroly. Nevzniká nové modulové API,
služba Shellu ani závislost knihovny na WinForms.

- Vlastní levý sloupec 280 logických px s posuvným nastavením. Pravá část:
  import, hledání / filtr, virtualizovaný ListView a spodní náhled se souhrnem.
  Při malé výšce se nastavení posouvá; sloupce seznamu mají vodorovný posuv.
- Jedna kolekce popisů zdrojů, zvlášť index viditelných řádků. ListView používá
  VirtualMode, nevytváří kontrolu ani bitmapu pro každý obrázek. Výběr se při
  řazení / filtrování váže na položku, nikoli na původní číslo řádku.
- Model nastavení je přímo ImageBatchSettings / ImageConversionOptions.
  UI pouze sestavuje hodnoty; geometrii, preflight ani kolize nepočítá.
  D1 nemá tlačítko ke spuštění konverze, výsledkové dialogy, retry ani CSV.
- Malé čtecí API knihovny znovu použije BatchPlan a jeho identity, zámky,
  procházení a C4 kvalifikaci. Náhled používá tutéž bezpečnou cestu a existující
  streamovou konverzi do omezeného PNG. Nevzniká druhý dekodér zdrojů v UI.
- Import / inspekce a náhled jsou skutečné úlohy TaskService. Import je jeden,
  náhled jeden aktivní a nejvýše jeden čekající výběr. Starý výsledek se zahodí
  podle generace. UI přebírá hotové výsledky na svém vlákně; bitmapy mají
  jednoho vlastníka. Shutdown zruší příjem práce a počká na skutečný konec
  včetně nativního kódu, teprve potom dovolí Dispose.
- Sdílené zdroje ModuleIdentity / ModuleArtworkDrawing se připojí stejně jako
  v Rozcestníku. Stávající geometrie ImageLayers se nemění. Compact v hlavičce,
  Background v brand panelu; Hero zůstává na existující domovské kartě Shellu.

## D1b — implementace

Placeholder a demonstrační tlačítko nahrazuje ConverterWorkspace. Sidebar má
280 logických px, posuvné nastavení a původní kresbu ImageLayers. Hlavní plocha
obsahuje skutečné výběrové dialogy, přetažení souborů / složek, volbu rekurze,
vyhledávání v cestách, filtr připravených / chybných položek, šest řaditelných
sloupců, souhrn a jediný náhled zdroje. Ctrl / Shift používají nativní ListView;
Ctrl+A vybírá zobrazené řádky, Delete je odebírá, Ctrl+F aktivuje hledání.
Odebrání a vymazání seznamu nikdy nemažou soubory.

ConverterSettingsPanel mapuje přímo neměnné modely knihovny: JPG / PNG / WebP /
AVIF, kvalitu / PNG kompresi / bezztrátový WebP, sedm režimů rozměrů, zvětšování,
bílý ořez včetně prahu a paddingu, metadata a výslovné GPS, výstupní složku,
tři struktury a Skip / Number / Overwrite. Default je Skip, bez ořezu, bez GPS
a bez změny rozměrů. JPEG a doplnění mají bílé pozadí. Neaplikovatelné volby
jsou vypnuté; uložený model neobsahuje konfliktní width / height / percent
ani GPS při odstranění metadat. Čistá ValidateOptions používá původní validátor
knihovny a chybu nastavení ukáže v souhrnu. UI nepočítá výslednou geometrii.

Nové čtecí API ImageSourceCatalog se opírá o BatchPlan. Nejde o alternativní
průchod cestami, identitu pomocí názvu nebo druhý preflight. Plan drží zdroje
a adresářové piny do konce inspekce; žádné výstupní adresáře nezakládá. Limit
20 000 a původní limit procházených aliasů zůstávají omezené. Chyba plánování
(např. chybějící cesta, neověřené SMB, nejednoznačná identita) odmítne celý
nový import a ponechá stávající seznam. Chyba jednotlivého existujícího obrázku
zůstane u řádku, ostatní obrázky se načtou. Další import znovu ověří stávající
materializované soubory společně s novými vstupy; fyzické aliasy tak neprojdou
přes pouhé porovnání textových cest. Odstraněné děti složky se neobnovují.

Náhled znovu kvalifikuje jediný soubor, nikoli adresář. Existující konvertor
provede preflight, EXIF orientaci a převod do sRGB, Fit nejvýše 640 × 420 bez
zvětšování a PNG do nejvýše 8 MiB. Teprve tento omezený PNG dekóduje UI adaptér
do bitmapy na workeru; zdroj nikdy neotevírá GDI+. Bitmapa se oddělí od streamu,
stream se uzavře a UI si převezme jediný hotový výsledek. Předchozí bitmapa
se uvolní při změně výběru. Generace brání přijetí starého výsledku; rychlé
přepínání nevytváří frontu desítek nativních dekódování.

WorkspaceJobs je soukromý modulový adaptér nad existujícím ITaskService,
bez nové služby Core nebo změny Contracts. Výsledky přebírá UI timer na UI
vlákně; worker nemění kontroly a nepoužívá asynchronní UI callbacky přežívající
ukončení. Import a náhled mají vlastní evidované úlohy, globální native admission
zůstává stejná. Globální chyba importu / náhledu je Failed; dokončená inspekce
s chybami jednotlivých souborů má popsané chybné řádky.

Shutdown zastaví přijímání práce a timer, zruší vlastní úlohy a awaituje jejich
skutečný konec včetně nativního návratu, streamů a registrací. Nevyzvednuté
bitmapy se potom uvolní. Modul uchovává jeden cleanup Task; token omezuje pouze
čekání volajícího. Dispose během práce se odmítne. Navigace práci neruší a motiv
jen přebarví stávající kontroly. Při aktivní dávce původního ImageBatchTaskService
se zamkne složení i nastavení; import, drop, odebrání a clear mají také přímou
kontrolu, nikoli jen vypnuté tlačítko.

D1a ověřila výchozí Release build (0 warnings / 0 errors). D1b prošla sestavením
a prvním úplným kontrolním bodem 27 nových UI scénářů; D1c přidala stabilizační
scénáře a finální společný běh níže.

## D1c — stabilizace a důkazy

Reprodukce v interaktivní Windows x64 relaci, bez PowerShellu:

```cmd
tests\RadimHub.Tests\run-image-workspace.cmd
```

Runner provede locked restore, Release build a všechny níže uvedené skupiny.
Samostatně lze novou sadu spustit:

```cmd
dotnet run --project tests/RadimHub.Tests -c Release --no-build -- --image-workspace --screenshots TestResults/image-workspace/screenshots
```

| Kontrola | Přijatý výsledek |
| --- | --- |
| Release solution | 0 warnings, 0 errors |
| Nové skutečné formuláře D1 | 29/29 |
| C1–C3 | 37/37 |
| Obrazová knihovna B | 119/119 |
| Service regrese | 61/61 |
| Dosavadní UI regrese | 47/47 |
| Dostupná C4 sada | 21/21 |

Původní regresní test placeholder poznámky nyní ověřuje skutečné hledání
Image Converteru. Syntetický navigation / shutdown test dál spouští stejnou
kontrolovanou práci přes TaskService, bez produkčního demo tlačítka. Nová sada
navíc používá skutečný katalog, kodeky a náhled. Test profilů zahrnuje také
novou připojenou kopii sdíleného zdroje v assembly Image Converteru.

Nové scénáře ověřují skutečné místní soubory, hardlinky a case aliasy, rekurzi,
drop události, chybné / nepodporované vstupy, zachování seznamu při chybě či
zrušení importu, řazení všech sloupců, filtry, nativní Shift+Down / Ctrl+Space,
Ctrl+A / Delete a pořadí Tab. Klávesový stav testovacího UI vlákna se obnovuje
v finally. Každý ze sedmi modelů resize projde i skutečnou konverzí. JPG, PNG,
WebP a AVIF mají skutečný náhled, včetně odmítnutí adresáře pro file preview API.

Test rychlého přepnutí zdrží starou práci testovací bránou, vybere nový soubor
a ověří správné výsledné pixely i nejvýše jeden aktivní preview job. Test timeoutu
nechá stejnou bránu ignorovat cancel, ověří stále živé prostředky a odmítnutí
Dispose a až pak ji uvolní. Brána je test orchestrace a lifetime UI; důkazy
o rušení skutečného native decode / encode zůstávají v současně spuštěných B/C
regresích. Nelze ji vydávat za nový důkaz přerušitelnosti opaque kodeků.

Skutečný MainForm test přepíná Domů → Rozcestník → Image Converter, oba motivy,
a kontroluje totožný Screen, handle seznamu, nastavení, filtr, výběr a bitmapu.
Zátěž kontroluje také scroll. Dlouhé české názvy včetně ampersandu se zachovají
v datech i tooltipu a neinterpretují se jako mnemotechnické značky.

Měření finálního běhu a jeho přesné logy jsou v
[evidenci D1](evidence/image-converter-d1/README.md). Jde o 5 000 samostatných
malých PNG souborů a o zvláštní 24Mpx PNG, nikoli o 5 000 velkých fotografií
nebo záruku tvrdého limitu RAM. Kontrola opakované výměny bitmap a počtů GDI /
process handles je konečný regresní scénář, nikoli absolutní důkaz neexistence
všech možných úniků. Zdrojové fixture mají kontroly SHA-256 před / po operacích.

| Finální místní měření | Hodnota |
| --- | --- |
| Import + inspekce 5 000 PNG | 14 237,712 ms |
| Řazení 5 000 řádků | 17,577 ms |
| UI heartbeat při importu | 821 ticků, nejdelší mezera 78 ms |
| Počet ovládacích prvků před / po zátěži | 75 / 75; žádné řádkové bitmapy |
| Náhled PNG 6 000 × 4 000 | 1 460,522 ms, 90 UI ticků, mezera nejvýše 32 ms |
| Po 40 výměnách náhledu | GDI 91 → 87; process handles 635 → 637 |

### Skutečné screenshoty

PrintWindow ze zobrazeného živého MainForm, 1360 × 850 client px, 100 % DPI,
syntetické obrázky a izolované dočasné údaje. Žádný mockup ani překreslený Shell.
Při vlastním review byly oba snímky otevřeny a vizuálně zkontrolovány.

![Image Converter – Dark](evidence/image-converter-d1/workspace-dark.png)

![Image Converter – Light](evidence/image-converter-d1/workspace-light.png)

## Vlastní review a hranice předání

Kontrola zahrnula všechny nové zdroje, vlastnictví streamů a bitmap, výběr /
generace / cancel, chybové výsledky TaskService, skutečný konec shutdownu,
immutable options, source guards a nepřítomnost zapisující cesty při přípravě.
Stabilizace opravila zejména pozdní zrušení hotového, dosud nepřevzatého importu,
vazby settings nezávislé na Enabled rodiče, odmítnutí adresáře v preview API,
čitelnost nativních dropdownů a vypnutých voleb v Dark a vykreslení ampersandů.
Owner draw zachovává standardní ovládání i accessible typy nativních kontrol;
nemění sdílenou geometrii. Výška položky combo reaguje také na font / DPI.

- Testy rozložení používají logické škálování 100 / 125 / 150 / 200 % v obou
  motivech a skutečné minimum hlavního okna. Nejde o změnu systémového DPI
  ani fyzický přesun mezi monitory. **Fyzická per-monitor DPI kvalifikace a ruční
  kontrola nativních file pickerů zůstávají neověřené.** Tuto mezeru neskrývají
  snímky 100 % ani test vektorových profilů. Souhrnná vizuální akceptace patří
  nezávislému review; D1 není vydání 0.2.0.
- Stav žije v téže instanci během navigace. D1 nepřidává persistenci či historii
  dávek po restartu. Nový import může znovu inspektovat již připravené soubory;
  je to záměrná konzervativní deduplikace bez vlastní UI databáze identit.
- Náhled zobrazuje zdroj s orientací / sRGB, nikoli výsledek aktuálních options.
  Dokončená inspekce není úplný decode ani garance budoucí konverze. Cesty /
  identity se před skutečnou dávkou musí znovu bezpečně naplánovat.
- Materializované položky uchovávají importní Root i po dalších importech.
  D2 musí při napojení spuštění zachovat tyto kořeny a vyřazené soubory,
  ne opětovně expandovat původní složku. D1 dávku z UI nesestavuje ani nespouští.
- C4d zůstává otevřená. Veřejný katalog a preview stejně jako dávka odmítají
  nekvalifikované UNC / SMB. Dostupný C4 loopback lab a negativní no-replace
  kvalifikace nejsou ověřením vzdáleného serveru. Žádný remote profil se nepovolil.
- LGPL distribuce a nezávislý native rebuild zůstávají otevřené podle
  [distribučního dokumentu](IMAGE_PROCESSING_DISTRIBUTION.md); změněný DLL hash
  není native rebuild. Nativní balíček ani jeho verze se neměnily.

Main, Shell, Rozcestník, Core, Contracts, sdílený artwork a jejich verze se
nemění. Image Converter zůstává 0.1.0. D2 ani E nebyly zahájeny. Po commitu /
push této D1 následuje zastavení a nezávislé review před další prací.
