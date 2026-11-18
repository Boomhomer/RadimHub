# ImageProcessing — distribuce, LGPL a zdrojový doprovod

E2 používá původní vendor DLL a lokálně ověřený kit z E1b. Aktuální podmínky
a neuzavřené body uvádí [checklist konkrétního balíku](IMAGE_CONVERTER_RC_DISTRIBUTION.md).
Následující popis zachycuje historický návrh B. Samotných 42 archivů nestačí;
E1b doplnila také konfigurace jpeg-turbo-12 a jpeg-turbo-16, vytvořila statické
knihovny a prokázala použitelný relink libheif.

## Zvolený model

Windows x64 distribuce ponechá `Magick.Native-Q8-x64.dll` jako samostatnou
shared library a přiloží corresponding source/build podklady i notices.
RadimHub ji nespojuje staticky do EXE, nevynucuje Authenticode/hash při jejím
načtení a neomezuje úpravy nebo reverse engineering potřebný k ladění LGPL
částí. Aplikační kód zůstává oddělený. Inventura/fingerprint v přípravě balíčku
ověřuje původní distribuci, není to aplikační zákaz uživatelské náhrady.

Nejde o zjednodušené tvrzení „NuGet je Apache, tedy vše je permisivní“.
Monolitická native DLL zahrnuje také LGPL komponenty, i když veřejné API
přijímá pouze čtyři formáty. Podmínky příslušných LGPL verzí a jiných knihoven
jsou v úplném upstream Notice. K textu Notice je doplněna Apache licence
wrapperu a AOM Patent License, všechny kopírované transitive do publish.

## Přesná návaznost sestavení

| Část | Neměnný zdroj / návaznost |
| --- | --- |
| Magick.NET 15.1.0 | `80d8318173db37bd2ee9f3b53c4c736a1267e689` dle NuGet nuspec |
| Native version požadovaná tímto wrapperem | `2026.1101.825`, soubor `src/Magick.Native/Magick.Native.version` |
| Magick.Native | tag výše → `ce236bfba506817317517c3d6113b5566ecd03cd` |
| ImageMagick | native `ImageMagick.commit` → `5d1bcc55f2c83bc2ff802118b7369756610f3ad4` |
| Dependencies | ImageMagick downloader pin `2026.10.31.2057` → `8889f5cd9f0e0c1937a89350d95078d28a647a41` |
| Configure | ImageMagick downloader pin `2026.10.31.1239` → `cd4f71087861df15d781fb90b33556393825cf40` |
| Všechny jednotlivé native knihovny | 38 zdrojových commitů přímo v Notice; se čtyřmi uvedenými kořeny celkem 42 archivů |

Zdrojové podklady byly skutečně přečteny:
[native version](https://github.com/dlemstra/Magick.NET/blob/80d8318173db37bd2ee9f3b53c4c736a1267e689/src/Magick.Native/Magick.Native.version),
[native checkout](https://github.com/dlemstra/Magick.Native/blob/ce236bfba506817317517c3d6113b5566ecd03cd/src/ImageMagick/checkout.sh),
[ImageMagick pin](https://github.com/dlemstra/Magick.Native/blob/ce236bfba506817317517c3d6113b5566ecd03cd/src/ImageMagick/ImageMagick.commit),
[Dependencies downloader](https://github.com/ImageMagick/ImageMagick/blob/5d1bcc55f2c83bc2ff802118b7369756610f3ad4/.github/build/shared/download-dependencies.sh),
[Configure downloader](https://github.com/ImageMagick/ImageMagick/blob/5d1bcc55f2c83bc2ff802118b7369756610f3ad4/.github/build/windows/download-configure.sh).

## Příprava zdrojů

V CMD z kořene repo, .NET 10 SDK, bez PowerShellu. Poslední argument musí být
nový adresář; existující data se nepřepisují. Package-directory je standardní
NuGet cache nebo jiný explicitní kořen ověřeného balíčku.

```cmd
dotnet run --project tools/RadimHub.ImageProcessing.SourceKit --configuration Release -- --inventory C:/Users/Amend/.nuget/packages/magick.net-q8-x64/15.1.0 TestResults/image-processing/new-inventory
dotnet run --project tools/RadimHub.ImageProcessing.SourceKit --configuration Release -- --bundle C:/Users/Amend/.nuget/packages/magick.net-q8-x64/15.1.0 TestResults/image-processing/new-source-kit
dotnet run --project tools/RadimHub.ImageProcessing.SourceKit --configuration Release -- --verify C:/Users/Amend/.nuget/packages/magick.net-q8-x64/15.1.0 TestResults/image-processing/new-source-kit
```

Tool nejprve ověří SHA-256 přesné Windows DLL proti A. Z Notice sestaví seznam
neměnných commitů, doplní wrapper/native/build kořeny, uloží inventuru a Notice.
Bundle stáhne všechny source ZIPy, ověří ne-prázdnou archivní strukturu i
source commit, zapíše SHA-256 jednotlivých archivů. `bundle-complete.json`
vznikne jen po úspěchu všech přenosů. Neúplný adresář není hotový doprovod.
Archivy jsou zdrojové (ne pouze GitHub release binaries); nejsou automaticky
extrahovány nebo spouštěny. Právní texty v publish je třeba přiložit rovněž
ke zdrojovému doprovodu. Původní nupkg může sloužit jako archivní build vstup;
release pro uživatele má obsahovat jen podporované win-x64 runtime assets.

## Úprava a nové linkování upstreamu

Zdrojové archivy rozbalit do odděleného pracovního prostoru. Magick.Native
obsahuje `.github/workflows/main.yml`, `build/windows/build.cmd` a
`src/ImageMagick/checkout-release.cmd`; ImageMagick musí být v jeho
`src/ImageMagick/ImageMagick`. Nepoužívat místo uvedených source commitů
aktuální main. Dependencies/Configure a jejich build skripty jsou rovněž
součástí doprovodu; vlastní upravenou LGPL knihovnu je nutné sestavit a
přilinkovat odpovídajícími upstream skripty místo původního statického artefaktu.
Native workflow určuje Windows konfiguraci Release, Q8, x64, noHdri, noOpenMP.
Zachovat exportované Magick.Native ABI očekávané wrapperem 15.1.0.

Výslednou kompatibilní DLL lze v uzavřené aplikaci nahradit a aplikaci znovu
spustit. Nezávislé sestavení nativní knihovny ani bitová reprodukovatelnost
v této fázi nejsou tvrzeny; skutečné ověření náhrady souboru je zaznamenáno
v reportu B. Doprovod obsahuje source/build podklady a skutečné sha, nikoli
jen nezávazný odkaz na možný budoucí přístup ke zdrojům.

## Publikace RadimHubu

Použít win-x64 RID, aby se do uživatelského balíčku nepřimíchaly jiné platformy.
Nezasahuje se kvůli tomu do Shell projektu nebo jeho verze.

```cmd
dotnet publish src/RadimHub.Shell --configuration Release --runtime win-x64 --self-contained false -o TestResults/image-processing/radimhub-win-x64
```

S vydáním poskytnout plný publish adresář, ThirdPartyNotices a ověřený zdrojový
doprovod. Neměnit notices při instalaci, nepoužívat uzamčení native DLL nebo
EULA zakazující ladění LGPL úprav. Poskytnutí pouze EXE či pouze tří textových
licencí není zvolený distribuční postup. Budoucí změna verze/delegates musí
vytvořit novou odpovídající inventuru; starý doprovod se nevydává za nový.
