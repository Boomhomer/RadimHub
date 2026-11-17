# ImageProcessing — implementace fáze B

Rozsah: pouze B1–B3 podle schváleného plánu. Fáze A byla schválena uživatelem;
C vyžaduje další schválení. Větev `feature/image-converter-0.2.0`, výchozí commit
`0feb692a9e8e54aba5962ebb2b4726c184173344`. Hranice: žádné změny main, Shellu,
Core, Contracts, Rozcestníku, artworku nebo jejich verzí. Image Converter
zůstává placeholder 0.1.0, nová interní knihovna má verzi 0.1.0.

**Výsledek:** B1, B2 i B3 jsou dokončeny. Knihovna je použitelná samostatně
bez UI; připojená reference v Image Converteru nemění jeho placeholder.
Fáze C se nezahajuje bez dalšího schválení. Souhrn: **119/119** scénářů
knihovny, **61/61** základních a **47/47** UI regresí, Release build bez chyb
a varování, skutečně ověřené publish a náhrada native DLL.

## B1 — API, preflight a vlastnictví

Založena knihovna `src/RadimHub.ImageProcessing` (`net10.0`, WinForms=false),
samostatný konzolový testovací projekt a reference pouze z Image Converteru.
Oba projekty jsou v solution. Knihovna neodkazuje na jiné projekty; nativní
závislost je přesně Magick.NET-Q8-x64 15.1.0 s lockfile. Veřejné records/enums
neobsahují žádný native/WinForms typ, chyby mají stabilní kódy.

Preflight nepoužívá přípony ani pseudo-cesty enginu. PNG kontroluje chunk
strukturu/CRC, rozměry, IHDR depth, acTL/fcTL/fdAT a omezené rozbalení metadat.
WebP kontroluje RIFF délku, VP8X/VP8/VP8L a anim flags/chunky. AVIF kontroluje
BMFF box boundaries, značky a časované tracks, primary image, items, extenty,
property associations, av1C/pixi hloubku, ICC/nclx a rozměry. Neznámé povinné
AVIF vlastnosti, externí reference a šifrované nebo komprimované metadata jsou
odmítnuty. Zvláštní limity vstupu, pixelů, profilu, metadat a počtu položek.

Request limity mohou pouze zpřísnit pevné procesové limity. Inicializace probíhá
jednou pod zámkem. Dvě admission místa omezují počet živých nativních operací
napříč spotřebiteli; nejde o implementaci dávkové fronty C. Jednobarevný interní
canvas vyžaduje povolený XC coder; veřejný vstup je vždy ověřený stream se
vynuceným skutečným formátem, XC/pseudo-cesty z veřejného API přijmout nelze.

Seekable stream je relativní bounded view od aktuální pozice; non-seekable
vstup se jednou spooluje do omezeného vlastního souboru DeleteOnClose. Caller
stream se nikdy nezavírá. Native work se awaituje v plném rozsahu, timeout
neautorizuje Dispose. Procesový config/cache žije do process exit, jednotlivé
spool soubory se likvidují při dokončení operace.

Průběžné ověření B1: `dotnet run --project tests/RadimHub.ImageProcessing.Tests
--configuration Release --no-restore -- --b1`: **14 prošlo, 0 selhalo**.
Knihovna se sestavila s 0 chybami a varováními. Další adversarial scénáře
a regrese jsou součástí B3.

NuGet audit endpoint byl při zahájení B nedostupný (NU1900, ověřeno i curl).
Pro průběžný vývoj byl pouze na příkazové řádce použit `-p:NuGetAudit=false`;
nastavení projektu ani pravidlo TreatWarningsAsErrors se neoslabuje. Balíček
zůstává přesně ve schválené verzi/hashi A. Endpoint se obnovil; finální locked
restore/build/publish běžely bez tohoto přepínače. NuGet audit nehlásil známé
zranitelné balíčky. Není to úplný audit každé statické C/C++ závislosti.

## B2 — obrazová pipeline

Implementována kompletní file/stream pipeline: preflight → native read bez
warnings → EXIF auto-orient → ICC/sRGB → volitelný světlý ořez → sedm resize
režimů → metadata/GPS politika → encode → bezpečná publikace. Žádný neprofilovaný
CMYK fallback. Přesné režimy vyžadující zvětšení bez AllowUpscale vrací validační
chybu; Fit/Pad jen ponechají velikost obsahu a případně doplní canvas. FillCrop
má středovou kotvu, racionální výpočet rozměrů a limity i na mezivýsledek.

Ořez pracuje po řádcích bez celé bitmapy v managed byte[], translucentní pixels
nepovažuje za bílé a jednolitý světlý obraz nechá neporušený. Výchozí metadata
jsou odstraněna včetně GPS, cílový sRGB profil se znovu přidá. Preserve zachovává
standardní EXIF bez zastaralé geometrie/thumbnail. Při PreserveGps=false odstraní
GPS/MakerNote a konzervativně vynechá XMP/IPTC s výslovným warningem; při
výslovném PreserveGps=true zachová i XMP/IPTC a normalizuje XMP geometrii.

Native výstup jde do omezeného seekable vlastního spoolu; caller výstup proto
může být write-only a non-seekable. Caller-output copy není transakce. File API
používá CreateNew temp v cílovém adresáři, flush(true), atomický File.Move bez
overwrite. Existující cíl se odmítá; textová shoda i Windows file ID odmítají
zdrojový alias. Žádná fronta, číslování nebo overwrite politika fáze C.

Průběžný běh B1+B2: **55 prošlo, 0 selhalo**, včetně 16 dvojic veřejné konverze,
sedmi režimů, alfy, orientace/GPS, ICC/CMYK, ořezu a bezpečného file create.
V B3 následují další negativní a životnostní testy a finální regrese.

## B3 — stabilizace, regrese a distribuce

Dokončeny negativní a životnostní testy, reálné decode/encode porovnání dat,
regrese a distribuční podklady. Podrobná reprodukce je v
[testovacím návodu](../tests/RadimHub.ImageProcessing.Tests/README.md).

| Skutečná kontrola | Výsledek |
| --- | --- |
| `tests\RadimHub.ImageProcessing.Tests\run-phase-b.cmd` | exit 0; locked restore, build, testy a dva publikované běhy |
| Knihovna z instalovaného runtime | 119 prošlo, 0 selhalo |
| Publikovaný self-contained EXE, systémový PATH | 119 prošlo, 0 selhalo |
| Privátní kopie publish se změněným hashem native DLL | 119 prošlo, 0 selhalo; REPLACEMENT PASS |
| `dotnet run --project tests/RadimHub.Tests --configuration Release --no-build` | 61 prošlo, 0 selhalo |
| Stejný runner s `--ui` | 47 prošlo, 0 selhalo, izolované skutečné formuláře |
| Release solution build | 0 chyb, 0 varování |
| win-x64 publish nezměněného Shell projektu | úspěch; runtime assets a ThirdPartyNotices se přenesly přes reference |
| NuGet vulnerability dotaz s transitivními balíčky | nehlásil známé zranitelné balíčky |
| SourceKit `--bundle`, následně `--verify` | 42 zdrojových archivů, délky a SHA-256 ověřeny |

### Co testy prokazují

- Všech 16 formátových dvojic skutečně konvertuje; výsledky se dekódují a
  ověřují se rozměry, pixely a barevné informace.
- Všechny EXIF orientace 1–8 na JPEG a orientace 6 také pro PNG/WebP/AVIF;
  nedochází k druhému otočení AVIF kontejnerové transformace. Neutrální Gray
  přechází do sRGB bez barevného nádechu.
- ICC AdobeRGB → sRGB mění samples na známý výsledek, profiled CMYK funguje,
  neprofilovaný CMYK je odmítnut. Alfa 0/128/255 přežije; průhledná JPEG
  plocha je bílá. PNG a WebP lossless zachovají přesné RGBA i skrytý RGB.
- Resize zachová sedm požadovaných režimů, central crop, barvu/alfu paddingu,
  explicitní upscale, žádné skryté porušení konfliktů. Transparentní modrá
  pod nulovou alfou neobarví červené hrany při zmenšení.
- Ořez rozlišuje threshold, padding, translucentní okraj, jednolitý světlý
  obraz a jediný tmavý pixel. Presety pro fotografie a štítky mají samostatné
  ověření; PDF se do enginu nepřijímá.
- Kvalita skutečně řídí lossy encoder; PNG úrovně komprese mění bajty, nikoli
  samples. Metadata default strip, GPS opt-in i odstranění zastaralé XMP/IPTC
  geometrie jsou otestované.
- Header mutační/trunkační korpus má 1024 syntetických variant. Další explicitní
  scénáře ověřují CRC, zkrácenou entropii JPEG, progresivní JPEG, skrytou AVIF
  sekvenci, HDR nclx, vysokou hloubku, přetečení boxů a expanzi PNG metadat.
  Nejde o plošný fuzz audit nativních kodeků.
- Non-seekable vstup/write-only výstup, offset vstupu, caller I/O chyby,
  nedokončené native čtení při cancel, atribuce tokenu a ponechání caller
  streamů otevřených. Rušení nevrací hotový Task ani Dispose před skutečným
  návratem native callbacku. Následný decode zůstává funkční.
- Atomický závod o cíl má jediného vítěze, hardlink zdroje je odmítnut,
  output size limit nemá publikovaný soubor, temp/cache se po operaci uklidí.
  24MP syntetický PNG projde produkční pipeline a SHA-256 zdroje se nezmění.

### Vlastní code review a opravená zjištění

1. Win32 normalizuje koncovou mezeru/tečku v cestě. Validace nyní kontroluje
   původní segmenty před Path.GetFullPath, ADS a device jména se odmítají.
2. Native encoder může spolknout výjimku managed stream callbacku a vrátit
   obecný blob error. Vlastní input/output wrappers uchovávají původní I/O nebo
   resource failure; veřejné API vrátí správný strukturovaný kód. Je na to
   samostatný regresní test, ne potlačení chyby enginu.
3. Destination temp se smí uklízet jen po vlastním úspěšném CreateNew;
   neúspěšné vytvoření nesmí autorizovat smazání cizího stejnojmenného souboru.
4. JPEG preflight zkontroluje i scan marker boundaries/progresivní scany,
   nikoli jen poslední dvě bajtové hodnoty. PNG CRC/metadata mají streaming
   rozpočet, komprimovaná metadata i souhrnný limit po rozbalení.
5. AVIF ověřuje extenty uvnitř mdat/idat, neexistující reference, grid cykly,
   essential properties a souhrnnou práci: nejvýše 32 obrazových itemů a součet
   jejich deklarovaných pixelů <= 4× hlavní obraz. Velké pomocné obrazy tak
   neobejdou samotnou kontrolu primary rozměrů.
6. Native warnings se neskladují v neomezeném seznamu. Geometrie používá
   fyzické rozměry po AutoOrient/ResetPage; FillCrop má racionální ceil.
7. RuntimeIdentifiers=win-x64 stabilizuje lockfile mezi normálním buildem a
   publish RID. Nebyla kvůli tomu změněna globální Directory.Build.props ani Shell.
8. Ověřeny veřejné typy a assembly reference: žádná WinForms/Shell/Contracts
   závislost knihovny, žádný native typ ve veřejných signaturách. Zdroje Shellu,
   Core, Contracts a Rozcestníku se proti výchozímu commitu nezměnily.

### Licence a distribuce

[Distribuční postup](IMAGE_PROCESSING_DISTRIBUTION.md) určuje oddělenou
dynamickou DLL, notices a odpovídající zdrojový doprovod. SourceKit obsahuje
38 native knihovních source commitů z Notice + 4 wrapper/build kořeny. Nativní
verze 2026.1101.825, ImageMagick i Dependencies/Configure byly dohledány přesně,
ne odhadnuty z aktuálního main. Archivy se opravdu stáhly a ověřily; velké
zdroje zůstávají v ignorovaném TestResults, jejich manifest/hashes jsou v důkazech.

Náhrada DLL se ověřila na privátním publish adresáři změnou nevykonávaného
rezervovaného DOS-header bajtu. Změnil se hash, všechny skutečné codec
testy pokračovaly. To prokazuje, že loader v ověřeném prostředí nevyžaduje
původní binární otisk; samostatný podpisový audit neproběhl.
**Nejde o test nezávislého rebuild/relink upstreamu nebo jeho bitové shody**.
Tuto hranici zdrojový doprovod i distribuční návod výslovně uvádějí.

### Zbývající hranice

- Q8 je pouze pro <=8 bitů. Animace, HDR deklarované v nclx a nepodporované
  barevné/essential varianty se odmítají. Neprofilovaný RGB bez barevných
  informací má explicitní předpoklad sRGB; engine není univerzální AVIF editor.
- Header preflight není úplný validátor všech pixelových bitstreamů. Chyby
  vlastního decode/encode se musí zachytit i po úspěšném preflightu.
- Cache policy není hard cap celého procesu a cancel nemá konstantní latenci
  uvnitř opaque kodeku. Žádný předčasný Dispose ani oslabení Shell ochran.
- Preserve bez výslovného PreserveGps vynechá XMP/IPTC s warningem; nejde o
  neomezené round-trip zachování každého proprietárního profilu.
- B nedodává batch overwrite/numbering, ochranu všech zdrojů celé dávky,
  TaskService adaptér, UI ani CSV. To jsou samostatné C/D/E.

## Reprodukce a další krok

Z kořene repo v CMD: `tests\RadimHub.ImageProcessing.Tests\run-phase-b.cmd`.
UI: `dotnet run --project tests/RadimHub.Tests --configuration Release --no-build -- --ui`.
Archiv konkrétních skutečných výsledků: `docs/evidence/image-engine-phase-b/`.
Významné soubory: Models/Validation, Preflight/AvifPreflight, ImageProcessor,
ImageTransforms, OwnedStreams/SafeFiles, testy a SourceKit. Fáze B má společný
commit na pracovní větvi; finální SHA je uvedeno v předávacím reportu v chatu.
Následující C připraví bounded dávky, politiku jmen/kolizí a napojení TaskService
nad touto knihovnou — až po dalším schválení uživatele.
