# E1a — rozhodnutí o distribuci nativního enginu

Stav: technické podklady doplněné, **distribuční varianta není schválená**.
Magick.NET-Q8-x64 15.1.0 a DLL se nemění. Žádný rebuild ani změna backendu
se nevydává za provedenou. Tento dokument odlišuje důkazy od podmínek, které
je ještě nutné splnit a právně posoudit pro konkrétní distribuovaný balík.

## 1. Co je prokázané o linkování

Nový [audit PE](evidence/image-converter-e1a/native-pe.json) čte konkrétní DLL
SHA-256 `D0A95D90AED4B7A0012C15363012639DB7F5F3099412027890E2C4305FAF63AA`,
24 928 432 B, AMD64. Má 702 pojmenovaných exportů; jejich úplný seznam a hash
jsou v JSON jako výchozí podklad pro budoucí ABI porovnání.

Běžné importy: KERNEL32, USER32, ADVAPI32, api-ms-win-core-synch.
Zpožděné importy: bcrypt, WS2_32, urlmon, gdiplus, GDI32, SHELL32, ole32,
DNSAPI, IPHLPAPI, MSIMG32. **Ani jedna skupina neimportuje heif/de265/glib
nebo jiné samostatné LGPL DLL.** Samotný import table by ovšem nevyloučil
LoadLibrary a neukázal dead-stripped objekty; proto byl ověřen i zdroj buildů.

[Tři nově zkontrolované archivy](evidence/image-converter-e1a/source-archives.json)
Magick.Native, Configure a Dependencies odpovídají SHA-256 i délkám staršího
42archivového source kitu. Nic z nich nebylo spuštěno. Konkrétní
[zdrojové řádky](evidence/image-converter-e1a/link-source-evidence.json):

- `Magick.Native/build/windows/build.cmd:20` používá `/static`, Q8/x64,
  noHdri/noOpenMP a `/linkRuntime`, následně sestavuje statické ImageMagick řešení.
- `Magick.Native/src/Magick.Native/Stdafx.h:30–34` mění `MAGICK_NATIVE_LINK_LIB`
  na linker pragma pro `CORE_RL_<name>_.lib` v Release. Řádky 38–78 explicitně
  připojují heif, de265, croco, glib, lqr, raw, rsvg, pango, cairo a další.
- `Configure/src/Project.cpp:41–49` při static konfiguraci generuje
  `StaticLibrary`; funkce `additionalDependencies` a generátor Link přidávají
  konkrétní `.lib`. Native wrapper sám je výsledná DynamicLibrary.

Z kombinace těchto důkazů plyne monolitické statické přilinkování dependencies
do vyměnitelné Magick.Native DLL, **nikoli jejich samostatná dynamická
nahraditelnost**. Nemáme vendor link map/PDB ani originální `.obj`; netvrdíme
přesný seznam všech použitých funkcí z každého archivu. Dostupnost AVIF přes
libheif už prokazují skutečné dřívější konverzní testy.

## 2. Použitelné licence podle grantů knihoven

Přečteny jsou konkrétní pinned COPYING/COPYRIGHT a hlavičky knihovního kódu,
ne pouze texty licencí v Notice. [URL, commity, SHA a řádky](evidence/image-converter-e1a/license-grants.json)
a [úplné stažené podklady](evidence/image-converter-e1a/license-sources.zip).

| Komponenta | Doložený grant / důležitá odlišnost |
| --- | --- |
| libheif 1.23.7 | LGPL-3.0-or-later v knihovním `heif.h`; MIT pro ukázky/Go/C++ wrappers neuděluje MIT licenci samotné C knihovně |
| libde265 1.1.3 | LGPL-3.0-or-later v `de265.h`; MIT vzorových aplikací není licence knihovny |
| liblqr 0.4.2 | `lqr.h` výslovně LGPL verze 3; nesmí se zaměnit za GPL text v souboru COPYING, pro knihovnu je i COPYING.LESSER |
| glib 2.64.3, fribidi 1.0.18 | Knihovní hlavičky LGPL-2.1-or-later |
| gdk-pixbuf 2.44.8 | Ověřená hlavička obsahuje Library/Lesser grant 2-or-later, COPYING uvádí 2.1; celý komponent nelze redukovat na jedinou hlavičku, konzervativně zahrnout pravidla 2/2.1 a ověřit všechny linkované soubory |
| pango 1.45.3, librsvg 2.40.20, libcroco 0.6.13 | Library GPL 2 / granty 2-or-later v knihovních hlavičkách; rsvg má GPL COPYING pro jiný obsah a samostatné COPYING.LIB pro knihovnu |
| Cairo 1.18.6 | COPYING a cairo.h dovolují volbu LGPL-2.1 **nebo MPL-1.1**, některé soubory jsou liberálnější; MPL je reálná alternativa, ne automaticky zvolená distribuce |
| LibRaw 0.22.3 | COPYRIGHT a libraw.h dovolují LGPL-2.1 **nebo CDDL-1.0**; CDDL má vlastní source/notices povinnosti a kompatibilitu je nutné posoudit v celém grafu |
| liblzma 5.8.4 | COPYING a lzma.h uvádějí **0BSD pro liblzma**. LGPLv2.1+ se vztahuje např. na getopt_long v některých nástrojích. Výskyt LGPL v Notice z něj nedělá LGPL knihovnu |
| Wrapper/ImageMagick/ostatní dependencies | Apache-2.0, ImageMagick License a konkrétní BSD/MIT/IJG/PNG/zlib/AOM podmínky z úplného Notice; zachovat attribution a AOM PATENTS |

Tato tabulka opravuje případné plošné výklady původního Notice. Neznamená,
že všechny granty jednoho stromu byly plošně převedeny na novou licenci.
Volbu „or later“, MPL/CDDL ani hranici combined work nelze rozhodnout jen
grepem; před distribucí se musí zaznamenat zvolené varianty a kompatibilita.
Primární podklady např. [libheif COPYING](https://raw.githubusercontent.com/ImageMagick/heif/498042a72e805c50e5e84b57e15327f3cfdf6a63/COPYING),
[Cairo COPYING](https://raw.githubusercontent.com/ImageMagick/cairo/4334da83d8f44abe5aab1a11956e3f8e6e58eac7/COPYING),
[LibRaw COPYRIGHT](https://raw.githubusercontent.com/ImageMagick/raw/71399d76efc3fa915bf3fb01ddede994b549a80a/COPYRIGHT),
[liblzma COPYING](https://raw.githubusercontent.com/ImageMagick/lzma/131e9a49425f51b8dd8710c57fbaa527baed3989/COPYING).

## 3. Varianta A — zachovat současný balíček

Technicky nejmenší změna: ponechat wrapper, ABI i vendor DLL. Není nutné
automaticky přelicencovat RadimHub nebo vyměnit AVIF backend. Nestačí však
jen přibalit 42 ZIPů nebo umožnit přepsání celé DLL souborem s jiným hashem.

Konkrétní připravovaný balík musí obsahovat:

1. Plný Notice, všechny použitelné licenční texty/copyright, Apache attribution
   a AOM PATENTS. Výslovně uvést LGPL použití i místo zdrojů; zvolené varianty
   a změny zdokumentovat. Instalační/EULA podmínky nesmějí bránit potřebným
   úpravám a reverse engineeringu pro ladění těchto úprav.
2. Skutečné odpovídající zdroje knihoven a jejich úprav, konfiguraci, generátory,
   patch set, build/link skripty a přesnou návaznost verzí. Manifest se 42
   commity a hashi je seznam, nikoli sám takový source/relink kit.
3. Pro staticky zahrnuté LGPL části použitelný způsob opětovného sestavení a
   relinku celé Native DLL s upravenou LGPL částí. Podle LGPL 2/2.1 §6 nebo
   LGPL 3 §4(d)(0) to může být odpovídající aplikační kód **v objektové nebo
   zdrojové podobě**, umožňující relink. Není univerzální povinnost dodat vždy
   `.obj`, pokud je skutečně použitelná odpovídající zdrojová cesta. Při
   objektové cestě dodat odpovídající ne-LGPL `.obj`/statické `.lib`, jejich
   konfigurace, příkazy, export definice a práva umožňující potřebný relink.
   Pouhá importní `.lib` pro již hotovou Native DLL to neřeší.
4. Posoudit samostatně případ combined libraries podle LGPL 2/2.1 §7 a
   LGPL 3 §5: nezkombinovanou formu LGPL částí, její licenci a informace, kde
   je dostupná. Nezaměňovat ji s pouhým celým monolitickým wrapperem.
5. Ověřit způsob dodání source/object kitu, případnou odpovídající písemnou
   nabídku a její podmínky, instalační informace tam, kde je licence vyžaduje,
   a funkční uživatelskou výměnu upravené ABI kompatibilní DLL. Právně potvrdit
   konkrétní provedení a kombinace licencí.

**Prokázáno:** výměna vendor DLL není aplikací blokovaná a všechny potřebné
zdroje jsou připnuté. **Neprokázáno:** použitelný relink s upravenou vnitřní
LGPL knihovnou. V Gitu není plný source/object kit, originální vendor objekty
ani jeho link map. Nepředpokládáme automaticky, že je musíme získat od vendora:
ověřitelná cesta z úplných zdrojů je možná alternativa, kterou je nutné doložit.

## 4. Varianta B — skutečný rebuild/relink na build hostu

Nejde nutně o změnu produktu. Nejprve ověřit schopnost uživatele upravit a
přelinkovat stávající Native DLL ze stejného zdrojového grafu; rozhodnutí,
zda dodávat vlastní nebo původní binárku, přijde až potom.

Zdejší [toolchain audit](evidence/image-converter-e1a/toolchain.json) nenašel
MSVC/MSBuild ani vswhere. Pinned workflow používá VS2026. Není dodaný vhodný
build host; instalace nástrojů nebo systémové změny nebyly provedeny.
**Rebuild/relink je neprovedený, nikoli neúspěšně předstíraný.**

Reprodukovatelný plán ověření po zpřístupnění hostu:

1. Ověřit všech 42 konkrétních archivů proti manifestu B; jejich nové hashování
   v E1a se týká jen tří zkoumaných build archivů. Rozbalit do izolovaného kořene,
   zachovat licence a připravit přesné mapování checkoutů podle pinned skriptů.
2. Zaznamenat MSVC/VS2026, Windows SDK, MSBuild a potřebné generátory/dependency
   build nástroje. Magick.NET `80d831…`, Native `ce236b…`, ImageMagick `5d1bcc…`,
   Dependencies `8889f5…`, Configure `cd4f71…`; celé hashe jsou v distribuční
   dokumentaci a evidence source-archives. Nepoužívat současný upstream main.
3. Sestavit odpovídající LGPL závislosti ze zdrojů a všechny ostatní potřebné
   link vstupy. Upstream `checkout-release.cmd` může přebírat hotové dependency
   artefakty: jeho prosté spuštění není nezávislé sestavení těchto knihoven.
   Zaznamenat každý přebíraný objekt i případné patchování.
4. Konfigurace: Windows x64, Release, Q8, noHdri, noOpenMP, stejně zvolený CRT.
   Postupovat podle Windows jobů pinned Dependencies/Native workflow a
   `build/windows/build.cmd`; generovat statické ImageMagick projekty a pak
   Native wrapper. Teprve skutečný log může tento plán změnit na ověřený návod.
5. V nové pracovní kopii provést neškodnou doloženou změnu LGPL zdroje,
   znovu sestavit danou knihovnu a přelinkovat wrapper bez změny jeho ABI.
   Uložit SHA změněného zdroje, objektů i nové DLL a úplné build logy.
6. Porovnat AMD64, Native version očekávanou wrapperem 15.1.0, exporty/names/
   ordinals proti novému baseline. Shoda 702 jmen je **nutná, nikoli dostatečná**:
   ověřit i signatury/calling convention a skutečné B119/C37 konverze, callbacky,
   cancel, lifetime a UI s touto DLL. Čtyři formáty a veřejné kontrakty zachovat.

Není potřeba dokazovat bitovou shodu s vendor DLL; potřeba je důkaz funkčního
upraveného buildu/relinku a skutečně použitelných distribuovaných podkladů.
Ani odlišný hash, ani úspěšné nakopírování DLL tento důkaz nenahrazuje.

## 5. Alternativní modely C

**C1 — samostatně vyměnitelné LGPL DLL:** zachovat Magick.NET ABI a obrazové
formáty, ale sestavit ImageMagick/Native tak, aby relevantní knihovny byly
opravdu dynamické. Ověřit pomocí PE importů i runtime, každou kompatibilně
upravenou knihovnu nahradit samostatně. LGPL shared-library cesta může omezit
potřebu aplikačních relink objektů, nikoli odstranit notices a corresponding
source povinnosti. Není to pouhé přepnutí `/static` na `/dll`: některé projekty
jsou pevně StaticLibrary, musejí se ověřit exporty, CRT, zámky/loader, balení,
transitivní závislosti a bezpečné hledání DLL. Významná změna distribuce,
**vyžaduje schválení**.

**C2 — omezený vlastní Native build:** vypnout nepoužívané SVG/text/RAW/LQR
závislosti a případně HEVC dekodér de265. JPG/PNG/WebP lze ponechat; AVIF přes
současný libheif ale stále znamená LGPL. Odstranění nepotřebných kodeků
neznamená, že lze licenční závazky povolených knihoven ignorovat. Přesné
feature/ABI/preflight testy a vlastní inventura by se musely kvalifikovat.
**Neimplementováno; vyžaduje schválení.**

**C3 — AVIF přes jiný backend, např. libavif:** technicky možná samostatná
integrace, ale nikoli náhrada prostým zkopírováním DLL pod stávající ABI.
Průzkum [upstream API/build dokumentace](https://github.com/AOMediaCodec/libavif)
potvrzuje C encode/decode včetně alfa a nutnost zvolit AV1 codec; základní
[licence libavif](https://github.com/AOMediaCodec/libavif/blob/main/LICENSE)
má BSD dvouklauzulový grant i další attribution pro převzaté části. To není
licence automaticky všech zvolených codec/color dependencies. Pro případnou
implementaci připnout release a znovu auditovat konkrétní skladbu, ne main.
Nutno posoudit přesnou verzi a závislosti, alfa/metadata/ICC/orientaci,
container guard, fidelity, limity, cancel a licenci celé sestavy. AVIF se
nesmí tiše vypustit. Vyšší rozsah a riziko regresí; **není schváleno**.

| Varianta | Pracnost — orientační technický odhad, ne příslib | Riziko / podmínka |
| --- | --- | --- |
| A + zdrojová/objektová cesta | 2–5 člověkodnů inventura a balení navíc k ověření B; právní posouzení zvlášť | Neúplné odpovídající build vstupy, nevyřešená role combined libraries |
| B na vhodném hostu | 3–10 člověkodnů první build/relink/ABI kvalifikace, více při problému toolchainu | Upstream přebírá binaries, některý vstup může chybět; zatím neprovedeno |
| C1 dynamické LGPL dependencies | 1–3 týdny + testy a právní kontrola | Rozdělení statických komponent, ABI/CRT/loader a distribuce |
| C2 minimalizovaný Native build | 1–2 týdny + kvalifikace | Menší graph, ale libheif LGPL zůstává; jiné build features |
| C3 jiný AVIF backend | Několik týdnů podle rozsahu | Významná změna enginu a nové bezpečnostní/licenční ověření |

## Doporučení a podmínka vydání

Doporučuji **ponechat nynější technickou variantu A a nejprve doložit B na
vhodném hostu**, následně dodat použitelný source/relink kit a nechat potvrdit
konkrétní licenční model. Má nejmenší dopad na schválený produkt a zachovává
všechny čtyři formáty. Pokud relink podklady nepůjdou spolehlivě dodat,
předložit C1 jako samostatnou změnu ke schválení; nic z C se nyní neimplementuje.

E1a uzavírá technický popis způsobu linkování a opravuje příliš hrubou licenční
klasifikaci. **Neuzavírá distribuční blokátor:** bez skutečného relink důkazu,
dodaných podkladů a případného právního posouzení není vydání licenčně připravené.
E2, změna verze a release zůstávají neschválené.
