# Image Converter 0.2.0 – E1b

**A. Provedený a funkčně ověřený rebuild/relink.** Z rozbaleného kitu vznikla
AMD64 DLL s upraveným libheif 1.23.7. Při volání veřejného ImageProcessoru
v publikovaném RadimHub.Shell.exe se změna projevila v uloženém AVIF.
Tento výsledek se vztahuje na popsanou konfiguraci Windows a připnuté verze.

| Knihovna načtená v Shellu | SHA-256 | Značka v AVIF |
| --- | --- | --- |
| Magick.NET 15.1.0, původní vendor DLL | `D0A95D90AED4B7A0012C15363012639DB7F5F3099412027890E2C4305FAF63AA` | ne |
| První build ze zdrojů | `F1FD80CEEF69C874AEBB6D144B108B2004FEBB20A87F59B4E9009CDB61EC3C01` | ne |
| Po úpravě libheif a relinku z kitu | `0D6D9B92F82651D86BD45D82DD00B59A227EAEDD9C38DC4952F66317C03E866D` | ano |

[Načtení první vlastní DLL](evidence/image-converter-e1b/baseline-shell.json)
a [výsledek po relinku](evidence/image-converter-e1b/modified-shell.json)
uvádějí absolutní cesty. Testovací hook pracoval ve skutečném procesu Shellu
po vytvoření okna, bez zásahu do produkčního kódu.

## Výchozí stav a host

Práce začala na čisté aktivní větvi `feature/image-converter-0.2.0`, HEAD
`b7b653aa4a5708beb2cf26554f1037163147a03b`, origin
`https://github.com/Boomhomer/RadimHUB.git`. Build probíhal mimo RadimHub
v `D:\Projects\RadimHub-E1b-native`. [Audit hostu](evidence/image-converter-e1b/host.json)
a [verze a cesty programů](evidence/image-converter-e1b/toolchain.json) zachycují
VS Community 2026 18.9.2, v145 (cl 19.51.36256), x64 MSBuild 18.9.1,
Windows SDK 10.0.26100.0, NASM 2.16.01, CMake 4.3.1-msvc1, Ninja 1.13.2
a .NET SDK 10.0.400. Pinned workflow používá windows-2025-vs2026. Místní
Community má potřebné C++ nástroje. Actions byly v repozitáři povolené,
počet vlastních runnerů i existujících workflow byl nula. Build běžel lokálně
s procesním prostředím VsDevCmd. Nebyla provedena systémová instalace.

## Odpovídající vstupy

[Nové hashování](evidence/image-converter-e1b/source-archives.json) ověřilo všech
42 ZIPů obnovených z neměnných URL původního [manifestu B](evidence/image-engine-phase-b/source-kit-bundle-complete.json).
Souhlasí délky i SHA-256. Wrapper Magick.NET 15.1.0 připíná Native release
`2026.1101.825` v `src/Magick.Native/Magick.Native.version`. Native commit
`ce236bf` připíná ImageMagick `5d1bcc5` (7.1.2-35). Zdroj Windows projektů
je Configure `cd4f710`; názvy a revize delegate checkoutů pocházejí ze
skriptu Dependencies `8889f5c`.

Při porovnání wrapperových linker pragmat s manifestem vyšly najevo dva
další nutné vstupy: **jpeg-turbo-12 a jpeg-turbo-16**. Oba jsou skutečně
samostatné projekty/link knihovny. Doplňkové stromy obsahují build konfigurace,
které odkazují na společný zdroj Dependencies/jpeg-turbo. Jejich plné revize, Git tree a SHA-256
souboru vytvořeného příkazem `git archive -o zdroj.tar <commit>` jsou v
[doplňkovém manifestu](evidence/image-converter-e1b/extra-sources.json).
[Checkout log](evidence/image-converter-e1b/source-checkouts.log) eviduje
přesné revize včetně LGPL komponent z E1a. Volitelné fftw/flif/jbig nebyly
zapnuty. Fontconfig patří do NonWindowsDependencies.

Upstream Native release postup stahuje sestavený archiv dependencies
`windows-x64-static-noOpenMP-linked-runtime.zip`. Zde generátor místo toho
viděl přímo adresáře Dependencies a ImageMagick vedle sebe. Vygeneroval
statické projekty ze zdrojů. [Inventář](evidence/image-converter-e1b/inputs.json)
udává typy vstupů jednotlivých projektů. Předkompilované **nástroje** jsou
Configure.Release.x64.exe z release 2026.10.31.1239 (pin v ImageMagick) a NASM
z Configure/Tools. Jejich hashe jsou v auditu hostu. Konfigurační soubory
pocházejí ze zdrojového ZIPu Configure. PathTool.exe je součást instalátoru,
autorun.exe je testovací fixture glib; soubory COPYING.LIB jsou texty licencí.

## Opakování z čistého pracovního adresáře

Spustit z kořene RadimHubu v PowerShellu. Zvolit nový adresář pod ignorovaným artifacts/,
s dostatkem místa pro zdroje, objekty, statické knihovny, kit a jeho rozbalení.
Pro obnovu z upstreamu je třeba síť. Skripty používají Python 3.11+, Git,
VS2026 Community a Windows SDK.

~~~powershell
$w = Join-Path $PWD 'artifacts\e1b-run'
python tests/e1b/restore.py $w
python tests/e1b/stage.py $w
tests\e1b\build.cmd $w
~~~

Po každém kroku ověřit nulový návratový kód. build.cmd volá Configure
s /VS2026 /static /Q8 /opencl /noDpc /noHdri /noOpenMP /x64 /linkRuntime,
poté MSBuild Release|x64 a ReleaseQ8|x64. Directory.Build.targets stejně
jako pinned Native skript nastaví název DLL pro MagickCore. Generované
projekty používají statický CRT. Pro kontrolní konverze se do oddělených
adresářů publikují aplikace a testy:

~~~powershell
$env:NUGET_PACKAGES = "$w\nuget"
foreach ($p in 'tests/RadimHub.ImageProcessing.Tests','tests/RadimHub.ImageBatch.Tests','tests/RadimHub.Tests','src/RadimHub.Shell') {
    dotnet publish $p -c Release -r win-x64 --self-contained false -o "$w\publish\$(Split-Path $p -Leaf)"
    if ($LASTEXITCODE) { throw "publish $p" }
}
dotnet build tests/e1b/ShellProbe -c Release
python tests/e1b/qualify.py $w "$w/nuget/magick.net-q8-x64/15.1.0/runtimes/win-x64/native/Magick.Native-Q8-x64.dll" vendor
~~~

Testovací startup hook v izolovaném publikovaném Shellu počká na vytvoření okna
a zavolá veřejný RadimHub ImageProcessor. Při konverzi PNG → AVIF zachytí cestu
i SHA-256 načteného modulu přes Process.Modules, dekóduje výsledek a hledá
značku z libheif. Referenční běh s vendor DLL obsahuje původní hash E1a
a značku neobsahuje. [Kontrolní běh](evidence/image-converter-e1b/vendor-shell.json)

Po úspěšném baseline buildu je kontrola exportů opakovatelná pomocí dumpbin
z výše uvedeného toolchainu. Pro každý export se ověřuje jméno, ordinál i
přítomnost odpovídající C deklarace v připnutém wrapperu. Skript porovnává
soubory skutečně použitého wrapperu s původním ZIPem a čte z obou DLL údaje
o Q8, verzi, delegates a features. Formální typ volání se v PE export table
neukládá; jeho původ zde dokládají stejné deklarace, definice a x64
konvence MSVC. Volání spravovaného API a callbacků ověřují samostatné testy.

~~~powershell
$dump = 'C:\Program Files\Microsoft Visual Studio\18\Community\VC\Tools\MSVC\14.51.36231\bin\Hostx64\x64\dumpbin.exe'
$rel = 'native/src/Magick.Native/bin/ReleaseQ8/x64/Magick.Native-Q8-x64.dll'
python tests/e1b/abi.py $w "$w/$rel" $dump
python tests/e1b/qualify.py $w "$w/$rel" baseline
python tests/e1b/package.py $w
python tests/e1b/replay.py $w
python tests/e1b/abi.py $w "$w/r/$rel" $dump
python tests/e1b/qualify.py $w "$w/r/$rel" modified
~~~

## Symlinky

Na tomto hostu uspělo vytvoření skutečného symlinku. Oba původní scénáře
`RadimHub.ImageBatch.Tests --e1-symlinks` prošly i s engine assertions
(2/2). Pokrývají také rekurzivní junction, zachování vstupního symlinku
a odmítnutí výstupního. [Výsledek na výchozím enginu](evidence/image-converter-e1b/symlinks.json)

## Co přesně příjemce přelinkoval

Kit `source-relink.zip` (967 126 721 B, SHA-256
`55c9df6838c62f9d3ff2854e19430c4a7a071ca8605f778a0dc44ecb170d5948`)
obsahuje originální archivy, zdroje použité k sestavení, vygenerované
konfigurace/projekty a hlavičky, 43 samostatných statických knihoven, patche,
postup, notices, licence a AOM PATENTS. ZIP je uložen v externím pracovním
adresáři. Všechny vstupy mají SHA-256 uvnitř kitu; při samostatném rozbalení
do adresáře `r` bylo ověřeno všech 34 979 souborů. Kopie neobsahovala hotový
wrapper ani jeho objekty. Opakovaný relink z kitu nepotřeboval síť.

[Jednořádkový patch](../tests/e1b/libheif-handler.patch) doplňuje volání
`m_hdlr_box->set_name("RadimHub E1b libheif")` při nastavování obrazového
handleru `pict`. Mění popisné pole kontejneru. Nové `file.obj` je uvedeno
v linker mapě u knihovny heif. Ze 43 statických vstupů změnil hash jen
`CORE_RL_heif_.lib`. Jeho 125 objektů a resource jsou rozepsané zvlášť.
Mapa obsahuje příspěvky ze 41 knihoven CORE, včetně heif, de265, croco, glib,
fribidi, gdk-pixbuf, pango, rsvg, lqr, cairo a raw. Mapa platí pro tento
relink. [Členy knihoven v mapě](evidence/image-converter-e1b/link-members.json),
[obsah samostatné heif knihovny](evidence/image-converter-e1b/heif-library-members.txt),
[hashe zdroje, objektu, lib a DLL](evidence/image-converter-e1b/native-lineage.json),
[ověření rozbaleného kitu](evidence/image-converter-e1b/kit-replay.json).

U výsledné DLL odpovídají jména a ordinály všech 702 funkcí, seznam běžných
i zpožděných importů, x64, Q8, výpis features a delegates. Řetězec verze
ImageMagick 7.1.2-35 se liší délkou zkratky téhož Git commitu (7 proti
9 znakům). FileVersion DLL je 7.1.2-35; výběr release wrapperu 2026.1101.825
dokládá [vazba tagů na commity](evidence/image-converter-e1b/release-pins.json).
Spravovaná Magick.NET-Q8-x64.dll načítaná z publish stromu má stejný SHA-256
jako net10.0 assembly v balíčku 15.1.0:
`9E4C7D3CD2EDDBC4DA1D422CD0BE1D80F0FFDF469EA7768521D78D93F597318A`.
[ABI výsledek](evidence/image-converter-e1b/modified-abi.json)

## Funkční kvalifikace

V devíti bězích původních testů prošlo **238/238** scénářů (včetně opakování
obou symlink scénářů v samostatné sadě). B 119/119 ověřilo matici JPG, PNG,
WebP a AVIF, metadata, orientaci, alfa kanál, životnost nativních objektů,
cancel a úklid. C 37/37 zahrnulo 2 000 skutečných zdrojů. D2 18/18,
D2d 8/8, CSV 12/12, symlinky 2/2, dávkové UI 22/22, retry UI 5/5 a
D3/D3b 15/15. V izolovaných publish adresářích byla pro každý běh osazena
stejná upravená DLL. Výstupní hook zaznamenal cestu a hash nativního
modulu pro procesy, které ho použily. SMB remote profil nebyl zapnut.
[Počty podle sad](evidence/image-converter-e1b/suites.json) a
[úplné logy, moduly, výsledky a linker mapa](evidence/image-converter-e1b/logs.zip).

## Distribuční rozhodnutí

Pro vybraný libheif je technicky doložena zdrojová úprava a použitelný
relink při zachování nynějšího backendu a všech čtyř formátů. Test příjemce
proběhl z oddělené kopie na stejném hostu s instalovaným toolchainem.
U dalších komponent doložených v mapě se samostatná modifikace netestovala.
Před distribucí zůstává otevřené nezávislé review konkrétního balení a právní
posouzení podmínek dodání odpovídajících zdrojů, nezkombinovaných forem,
licenčních voleb, notices a instalačních podmínek podle závěrů E1a.
Varianta A+B se ukázala proveditelná. Alternativy C se proto neotevírají.
Výsledkem E1b je podklad pro review. SMB remote profil zůstal vypnutý.
