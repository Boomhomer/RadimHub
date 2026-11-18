# Distribuční doprovod kandidáta Windows x64

**Stav: pouze místní kvalifikace.** Model pro review je původní vendor DLL z Magick.NET-Q8-x64 15.1.0 a souběžné předání přesného source/relink kitu každému příjemci. Veřejný distribuční kanál a konečné podmínky zatím nebyly schváleny. Modul zůstává 0.1.0.

## Co se dodává a komu patří kód

Shell je framework-dependent. Apphost používá .NET od Microsoftu a přispěvatelů (.NET MIT a přiložené notices); systémové knihovny Windows a nainstalovaný .NET Desktop Runtime se nedistribuují uvnitř tohoto balíku. Magick.NET, Magick.NET.Core a Magick.Native od Dirka Lemstry a přispěvatelů používají Apache-2.0. ImageMagick používá ImageMagick License. Shell, Contracts, Core, ImageProcessing, Rozcestník a Image Converter jsou projektové komponenty. Práva k jejich případné redistribuci musí potvrdit vlastník.

V ThirdPartyNotices je úplný vendor Notice, Apache licence, AOM PATENTS a index **components.json** s konkrétními verzemi, commity, zdroji a vazbou na link projekty. Pod **components/** je pro každou z 38 položek původní oddíl Notice včetně attribution, licenční texty a dostupné seznamy autorů z připnutých zdrojů. Původní copyright v jednotlivých souborech zůstává v odpovídajících zdrojových archivech. Seznam členů knihoven se vztahuje k odpovídajícímu buildu E1b; vendor link mapa nebyla dodána.

This software is based in part on the work of the Independent JPEG Group. Portions of this software are copyright © The FreeType Project (www.freetype.org). V kitu zůstávají zdroje s původními oznámeními včetně licencí přebíraných částí.

| Skupina | Grant a rozhodnutí pro kandidáta |
| --- | --- |
| libheif, libde265; liblqr | Knihovní kód prvních dvou LGPL-3.0-or-later, liblqr LGPL-3.0. MIT z příkladů se na knihovní kód nevztahuje. |
| GLib, FriBidi; gdk-pixbuf | První dvě LGPL-2.1-or-later. U gdk-pixbuf jsou hlavičky Library GPL 2-or-later a samostatný text 2.1. Zachovat oba podklady. |
| libcroco, Pango, librsvg | Library GPL 2 / granty 2-or-later podle souboru. U librsvg rozlišit COPYING a COPYING.LIB. |
| Cairo; LibRaw | Cairo nabízí LGPL-2.1 nebo MPL-1.1, LibRaw LGPL-2.1 nebo CDDL-1.0. Uchováváme dostupné granty obou variant. Závazná volba pro veřejnou distribuci ani plošná volba „or later“ zatím provedena nebyla. |
| FreeType, jpeg-turbo včetně 12/16, Highway, zstd | Podklady kandidáta pro permisivní cestu: FreeType Project License, IJG a BSD dle části, Highway BSD-3-Clause / Apache-2.0 s výjimkami dle souboru, zstd BSD. U alternativ potvrdit volbu při schválení. |
| AOM, Brotli, bzip2, OpenEXR, libffi, HarfBuzz, Imath, JPEG XL, lcms, OpenH264, OpenJPEG, OpenJPH, Pixman, libpng, libraqm, libtiff, WebP, libxml2, libzip, zlib, liblzma | BSD, MIT a příbuzné permisivní podmínky či vlastní licence dle konkrétního textu (bzip2, PNG, TIFF, zlib). U liblzma je knihovní grant 0BSD. Zachovat attribution, patenty AOM a podmínky jednotlivých převzatých souborů. Fontconfig je v Notice i kitu, v mapě Windows wrapperu chybí. |

## Instalace a uživatelský relink

1. Uschovejte původní adresář aplikace. Na Windows x64 spusťte celou kopii s .NET 10 Desktop Runtime x64. Produkční native DLL má SHA-256 `D0A95D90AED4B7A0012C15363012639DB7F5F3099412027890E2C4305FAF63AA`.
2. Pro úpravy opatřete doprovodný **source-relink.zip** se SHA-256 `55C9DF6838C62F9D3FF2854E19430C4A7A071CA8605F778A0DC44ECB170D5948`. V CMD ověřte `certutil -hashfile source-relink.zip SHA256`. Rozbalte do vlastní prázdné složky. Potřebné jsou Windows SDK 10, Visual Studio Community 2026 s v145 C++ pro x64 a Git pro Windows.
3. Upravte libheif v `native/src/ImageMagick/Dependencies/heif`; návod **RELINK.md** ukazuje konkrétní ověřenou změnu a příkazy. Z kořene kitu spusťte `relink.cmd`. Vygenerované projekty a statické knihovny ostatních komponent jsou v kitu. V `native/src/Magick.Native/bin/ReleaseQ8/x64` vznikne nová DLL.
4. Ukončete aplikaci, v pracovní kopii nahraďte stejnojmennou DLL, spusťte Shell a ověřte skutečnou konverzi. Změna libheif z E1b zanechá značku v AVIF. Je to identifikovatelné experimentální sestavení. Kontrolní hash vendor DLL slouží pro sestavení kandidáta; aplikační loader uživatelskou náhradu neblokuje.

## Checklist před veřejným předáním

- [x] Identifikované verze a zdroje, 42 archivů, dva projekty jpeg-turbo navíc, 43 samostatných statických knihoven, vygenerované projekty, build skripty a patch. Technická proveditelnost nahrazení libheif doložena E1b. Samostatně sestavených a následně nahrazených LGPL komponent byla **jedna**.
- [x] V předávacím kitu jsou samostatné statické knihovny v `native/src/ImageMagick/Artifacts/lib` a odpovídající zdroje. V E2 byly vypsány členy 11 knihoven s LGPL nebo alternativním grantem. Každé jméno objektu odpovídá zdrojovému vstupu či výslovnému názvu objektu v připnutém projektu. RadimHub nevyžaduje kontrolu podpisu náhradní DLL. Pro lokální kopii se neinstaluje ovladač ani služba.
- [ ] Vlastník distribuce musí určit způsob skutečného předání kitu spolu s konkrétní revizí binárek stejným příjemcům, doložit jeho dostupnost a retenční postup. Lokální soubor na build hostu tuto podmínku sám neplní.
- [ ] Pro každý relevantní grant posoudit hranici combined work, úplnost odpovídajícího kódu a požadavky na nezkombinovanou formu. Využít seznamy objektů a zdrojů, zohlednit kód zahrnutý přes hlavičky a přibalené části; podle výsledku doplnit cílený relink další komponenty. Samotná shoda jmen objektů právní dostatečnost nedokazuje.
- [ ] Vlastník s odborným posouzením potvrdí varianty Cairo a LibRaw, použitelné verze LGPL, výjimky a práva ke kodekům, patentům a redistribuci konkrétních build nástrojů v kitu. Musí zaznamenat rovněž práva k samotnému balíku RadimHub.
- [ ] Potvrdit finální distribuční a instalační podmínky včetně možnosti úprav a reverse engineeringu potřebného pro jejich ladění. U skutečného cílového způsobu instalace posoudit potřebné instalační informace. Pracovní podklady vycházejí z [LGPL 2.1 §6–7](https://www.gnu.org/licenses/old-licenses/lgpl-2.1.en.html) a [LGPL 3 §4–5](https://www.gnu.org/licenses/lgpl-3.0.en.html).

Tyto otevřené body blokují veřejné vydání. E2 nepředstavuje právní stanovisko.
