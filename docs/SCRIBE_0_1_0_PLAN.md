# Scribe 0.1.0 — PDF na obrázky (PDF-A až PDF-C)

**Projekt:** Boomhomer/RadimHub · nový modul Scribe (technické ID `PdfConverter`)  
**Stav:** návrh k posouzení připraven 25. 12. 2026; PDF-A schváleno 25. 12. 2026 (R7) a provedeno 26. 12. 2026, kontroly na Windows prošly a Radim obrázky posoudil jako v pořádku; PDF-B schváleno a provedeno 26. 12. 2026, kontroly na Windows prošly, sloučeno; PDF-C schváleno a provedeno 26. 12. 2026. **Vydání 0.1.0 schválil Radim 26. 12. 2026.**  
**Základ:** Shell 1.0.1, ImageProcessing 0.4.0, `main` na `4d0aa1a` (při zahájení ověřit skutečný stav).  
**Větve:** PDF-A a PDF-B `claude/project-thread-7fbvyk` (cloudové vlákno), PDF-C `feature/scribe-module` (PC).  
**Zdroje:** [ROADMAP – Scribe](ROADMAP.md#scribe-pdf-converter) (RH-007, RH-008), [audit Prismu § 6.3](PRISM_AUDIT.md#63-sdílení-se-synapse-a-použitelnost-pro-scribe-op), [architektura](ARCHITECTURE.md), [standard UI](MODULE_DESIGN_GUIDELINES.md), [AGENTS.md](../AGENTS.md).

Schváleny jsou bloky [PDF-A](#zadání-pdf-a-schváleno-25-12-2026), [PDF-B](#zadání-pdf-b-schváleno-26-12-2026) a [PDF-C](#zadání-pdf-c-schváleno-26-12-2026). Sloučení a vydání se schvaluje samostatně. Rozhodnutí, která jsou potřeba, shrnuje [§ 9](#9-rozhodnutí-pro-radima).

**Značení:** **[O]** ověřeno v kódu, dokumentaci nebo metadatech balíčku. **[P]** předpoklad či odhad, který je nutné potvrdit. Značky popisují stav návrhu z 25. 12. 2026; co bylo od té doby sestaveno a změřeno, uvádějí výsledky PDF-A a PDF-B v § 6.

## 1. Záměr a uživatelský scénář

Radim má dávku PDF, typicky energetických štítků, a potřebuje z každé stránky obrázek JPEG. Scribe to má umět přímo v RadimNexusu. Původní Python skript, ze kterého vycházela roadmapa, není podkladem ani měřítkem (rozhodnutí Radima 25. 12. 2026, R1); výchozí hodnoty určuje tento plán:

1. Přetáhne soubory nebo složku do Scribe.
2. Ponechá výchozí profil Energetické štítky a stiskne **Převést**.
3. Vidí průběh a výsledek každého PDF. Vadný soubor nezastaví ostatní.
4. Otevře výstupní složku.

Předpokládané použití **[P]**: jednotky až nízké stovky PDF v dávce, převážně jednostránkových, z místního disku. Skutečný objem se upřesní při používání.

## 2. Rozsah první verze

### Nutné

| Položka | Zdůvodnění |
| --- | --- |
| Dávka PDF → JPEG, každá stránka zvlášť (RH-007) | Jediný účel první verze |
| Vestavěný profil Energetické štítky | Obvyklé použití bez nastavování |
| Vlastní profily (RH-008) s nastavitelnou kvalitou JPEG a DPI | Rozhodnutí Radima 25. 12. 2026 (R2); společný základ RH-050 existuje **[O]** |
| Průběh, zrušení, výsledek po souborech, otevření výstupu | Bez toho nelze dávku prakticky používat |
| Zachování zdrojových PDF a existujících souborů | Ochrana uživatelských dat |

### Užitečné, odloženo do dalších verzí (R5)

- Výstup PNG vedle JPEG. ImageProcessing jej umí **[O]**, přibude volba v UI a testy. Pro 0.1.0 stačí JPEG.
- Výběr stránek (například jen první stránka).
- Náhled vybrané stránky před převodem.

### Další verze

**Návrh pro 0.2.0: obrázky → PDF (RH-036).** Radim se na opačný směr ptal 25. 12. 2026. Základ: více obrázků do jednoho PDF v nastaveném pořadí, nebo každý obrázek zvlášť; velikost stránky podle obrázku nebo A4. Podrobný rozsah se schválí samostatně. Převod dokumentů Office do PDF v tom není, vyžadoval by jinou technologii.

**Bez zařazení:** extrakce vložených obrázků (RH-035), slučování a organizace stránek (RH-037), extrakce textu a OCR (RH-038), WebP/AVIF/TIFF, sledované složky (RH-041), předání výsledku do Prismu (RH-014).

### Mimo rozsah

Úpravy a podepisování PDF, zadávání hesel, vyplňování formulářů, převod do Wordu, tisk, síťové stahování, automatické mazání zdrojů, změny ostatních modulů. PDF chráněné heslem se rozpozná a odmítne s vysvětlením.

## 3. Podporovaný převod

| Vlastnost | Návrh pro profil Energetické štítky | Podklad |
| --- | --- | --- |
| Vstup | `.pdf`, ověřený otevřením v rendereru, nikoli jen příponou | návrh |
| Výstup | JPEG, RGB, bílý podklad | roadmapa **[O]** |
| Rozlišení | 200 DPI; stránka A4 má zhruba 1654 × 2339 px | roadmapa **[O]** |
| Kvalita | nastavitelná v profilu, výchozí 90; progresivní, optimalizovaný | rozhodnutí R2, výchozí hodnota z roadmapy **[O]** |
| Názvy | `base.jpg`, další stránky `base_2.jpg`, `base_3.jpg` | roadmapa **[O]** |
| Umístění | nová časová složka pro každou dávku | roadmapa **[O]**, návrh názvu `Scribe_2026-12-25_22-30-00`, výchozí umístění vedle prvního zdroje **[P]** |
| Otočení stránky | respektuje údaj v PDF | **[P]** |
| Anotace | vykreslí se | **[P]** |
| Vyplněná pole formulářů | ověřit v PDF-A, PDFium pro ně má samostatné volání | **[P]** |

Dvě zjištění, která musí návrh vyřešit:

- **Rozdílná kvalita.** Roadmapa uvádí 90, ale existující `ImageConversionPresets.EnergyLabel` má 80 **[O]** a stejnou hodnotu má kontrakt Harvesteru **[O]**. Rozhodnuto (R2): kvalita je volba profilu, žádná hodnota není pevná. Scribe má vlastní profil a sdílený preset se nemění, protože jej používá Prism.
- **Kolize názvů.** Druhá stránka `stitek.pdf` i první stránka `stitek_2.pdf` by daly `stitek_2.jpg`. Totéž hrozí u stejných názvů z různých složek. Scribe proto naplánuje všechny názvy předem a kolidující výstup označí ` (2)`, nic nepřepíše. Tento tvar je návrh **[P]**.

## 4. Výběr rendereru

Stav balíčků a licencí byl načten z NuGetu 25. 12. 2026. Následující tabulka není právní posudek.

| Kandidát | Licence | Pro | Proti |
| --- | --- | --- | --- |
| **A. PDFium přímo**, `bblanchon.PDFium.Win32` 162.0.8230 | Balíček deklaruje Apache-2.0 | Udržovaný (21. 12. 2026), žádná spravovaná závislost, `pdfium.dll` x64 má 7,9 MB, varianta bez V8 | Vlastní úzká vrstva P/Invoke; balíček neobsahuje texty licencí, je nutné je doplnit |
| **B. `PDFtoImage` 6.1.0** (obal nad PDFium) | MIT | Hotové API v C# | Vyžaduje SkiaSharp 4.159.0 a vyšší, ale Mastermind připíná přesně 3.119.4. Verze 5.2.0 žádá 3.119.1, má však starší PDFium 139 |
| **C. `Windows.Data.Pdf`** | Součást Windows | Žádná nová knihovna k distribuci | WinRT vyžaduje změnu cílového frameworku; méně kontroly nad vykreslením; výsledek závisí na verzi Windows **[P]** |
| **D. `Docnet.Core` 2.6.0** | MIT | Jednoduchý obal nad PDFium | Poslední vydání ze září 2023, tedy i staré PDFium |
| **E. `MuPDF.NET` 4.3.0** | Artifex Community License, jen nekomerční užití | Kvalitní renderer | Nevhodné, pokud štítky slouží k práci; mnoho závislostí |
| **F. `Ghostscript.NET` 1.3.8** | AGPL nebo komerční | Osvědčený renderer | Podmínky AGPL nejsou pro tento účel přiměřené |

**Doporučení: A.** Potřebná část API je malá (otevřít, počet a rozměr stránek, vykreslit do bitmapy, uvolnit). Nevzniká kolize se SkiaSharp Mastermindu ani závislost na údržbě obalu. Verze se připne přesně a uzamkne v lock souboru jako u stávajících knihoven. Varianta C je záloha, pokud by PDFium v prototypu nevyhovělo.

**Pro pozdější verze:** RH-036 lze řešit přes SkiaSharp, který již v Mastermindu PDF zapisuje **[O]**. Pozor na PDFsharp: 6.2.4 je pod MIT, ale 6.5.0 a novější pod AGPL-3.0. Pro text (RH-038) připadá v úvahu PdfPig 0.1.16 (Apache-2.0).

**Zdroje:** [PDFium.Win32](https://www.nuget.org/packages/bblanchon.PDFium.Win32) a [jeho sestavení](https://github.com/bblanchon/pdfium-binaries), [PDFtoImage](https://www.nuget.org/packages/PDFtoImage), [Windows.Data.Pdf](https://learn.microsoft.com/uwp/api/Windows.Data.Pdf.PdfPage), [Docnet.Core](https://www.nuget.org/packages/docnet.core), [MuPDF.NET](https://github.com/ArtifexSoftware/MuPDF.NET), [Ghostscript.NET](https://github.com/ArtifexSoftware/Ghostscript.NET), [PDFsharp](https://github.com/empira/PDFsharp).

## 5. Technický návrh a začlenění do Shellu

```
RadimHub.Shell
  -> src/Modules/PdfConverter/RadimHub.PdfConverter.csproj   (modul, WinForms)
       -> Contracts, Controls, Storage, Profiles, Backup, Restore, ImageProcessing
       -> src/RadimHub.PdfProcessing                         (net10.0, bez WinForms)
            -> bblanchon.PDFium.Win32 [připnutá verze]
```

- **Shell.** Modul se registruje v `ShellComposition` jako ostatní. Neaktivní karta v `PlannedModules` má ID `PdfConverter` a skutečný modul se stejným ID ji nahradí automaticky; položku pak smazat **[O]**. Domů už ID řadí mezi Pracovní nástroje **[O]**. `IModule` ani verze API 1 se nemění. Upraví se testy, které placeholder očekávají.
- **Tok stránky.** PDFium vykreslí stránku do bitmapy v paměti, ta se předá jako stream do `ImageProcessor.ConvertAsync`. Samotné PDF do obrazového enginu nikdy nevstoupí **[O, kontrakt ImageProcessing]**. Dávkový engine Prismu pracuje jen se soubory **[O]**, Scribe proto řídí malou vlastní dávku a sdílené dávkové API se nerozšiřuje.
- **Souběh.** PDFium není vláknově bezpečné, v procesu smí běžet jediné volání najednou **[O, `fpdfview.h`]**. Vykresluje proto jedno vlákno a paralelně běží jen kódování JPEG, nejvýše dvě operace a s omezeným počtem stránek v paměti.
- **Umístění rendereru.** Doporučeno přímo v procesu aplikace, je to nejjednodušší. Riziko: pád nativní knihovny na poškozeném PDF ukončí celý RadimNexus včetně neuložené práce v jiných modulech. Oddělený proces podle vzoru `XmlWorker` riziko odstraní, ale přidá zhruba jeden blok práce **[P]**. Rozhodnutí R4.
- **Údaj DPI v souboru.** Nastavení rozlišení v enginu není **[O]**. PDF-A ukázalo, že se údaj ze vstupní bitmapy přenese, jen zaokrouhlený na 198 DPI; počet pixelů je přesný. Rozhodnuto (R3): zůstane tak a ImageProcessing se nemění.
- **Úlohy.** Dávka běží přes `ITaskService.StartTracked`. Zrušení se projeví mezi stránkami, hotové soubory zůstanou a úloha skončí až po skutečném dokončení.
- **Zápis.** Soubor vzniká pod dočasným jménem ve výstupní složce a po dokončení se přejmenuje bez přepsání. Při chybě se dočasný soubor smaže.
- **Limity.** Stránka smí mít nejvýše 32 768 px na stranu (ImageProcessing) a její bitmapa 512 MiB, tedy asi 178 Mpx; vejde se A0 při 300 DPI. Rozměr se kontroluje před vykreslením. Jedno PDF smí mít nejvýše 1 GB a 5 000 stran (v kódu `PdfLimits`). Kontroluje se při otevření, před plánováním názvů; soubor nad limitem dostane chybu a dávka pokračuje. Důvod: štítky mají jednotky stran, 5 000 stran pokryje i velké dokumenty (podle rychlosti naměřené na Radimově PC asi 11 minut převodu) a poškozený údaj o počtu stran nemůže vyčerpat paměť. PDF se čte po částech, 1 GB je proto jen pojistka proti omylem vybranému souboru.
- **Data.** Profily přes `RadimHub.Profiles`, zápis přes `EnterWriter()` a účast v Backup V2 podle vzoru Singularity. Do zálohy patří profily a nastavení, nikoli PDF ani obrázky.
- **UI.** Vlevo `ModuleSidebar` s profilem a volbami, uprostřed seznam PDF se stavem a počtem stránek, nahoře **Přidat**, **Převést**, **Zrušit** a **Otevřít výstup**. Výsledek dávky se zapíše i do textového logu ve výstupní složce. Použijí se sdílené Controls, `WorkspaceBackdrop`, oba motivy a ikona PDF z `FileTypeIcons`. Modul potřebuje vlastní akcent a motiv; návrh vznikne v PDF-A jako maketa ke schválení.

## 6. Bloky práce

Roadmapa odhaduje první verzi na 4–5/10 a 5–7 bloků. Bez užitečných rozšíření lze cílit na spodní hranici **[P]**.

| Checkpoint | Obsah | Výstup |
| --- | --- | --- |
| PDF-A | Malý prototyp PDFium, převod ukázkových PDF, soupis licencí, maketa UI a artworku | Rozhodnutí GO/NO-GO k rendereru; Radim posoudí obrázky |
| PDF-B | `RadimHub.PdfProcessing`: vykreslení, dávka, názvy, chyby, zrušení, cílené testy | Knihovna bez UI |
| PDF-C | Modul, profily, Backup V2, registrace v Shellu, vizuální kontrola, kandidát | Použitelný modul v aplikaci |

PDF-A je krátká zkouška před závazkem, nikoli dokončená funkce. Pokud kvalita obrázků nevyhoví, práce se zastaví a rozhodne se o variantě C.

### Zadání PDF-A (schváleno 25. 12. 2026)

Provádí cloudové vlákno projektu RadimHUB (změna 25. 12. 2026); kontroly, které potřebují skutečný Windows, spustí Radim s agentem na PC. Výsledkem je podklad pro rozhodnutí, nikoli modul.

1. Použít několik PDF, která Radim vybere (stačí 3 až 5, ideálně energetické štítky). Uložit je jen lokálně do ignorovaného `artifacts/`, nikdy necommitovat. Pokud je nedodá, použít syntetická PDF a uvést, že skutečné štítky nebyly ověřeny.
2. Vytvořit samostatný konzolový projekt `tests/RadimHub.PdfEngine.Probe` s připnutým `bblanchon.PDFium.Win32`. PDFium běží přímo v procesu sondy. Shell, ostatní moduly ani `PlannedModules` se nemění.
3. Převést je na JPEG přes stávající ImageProcessing s výchozími hodnotami z § 3 (200 DPI, kvalita 90). Ověřit počet, názvy a rozměry; čitelnost drobného textu a barvy posoudí Radim proti PDF otevřenému v běžném prohlížeči.
4. Ověřit syntetická PDF: více stránek s otočením, anotace a vyplněný formulář, poškozený soubor, soubor s heslem, nadměrná stránka. Zaznamenat i případný pád procesu jako podklad pro R4.
5. Sepsat licence PDFium a jeho součástí, které musí být v distribuci. Balíček je neobsahuje.
6. Připravit maketu hlavní plochy a návrh akcentu a motivu, světlou i tmavou.

**Hotovo, když** Radim posoudil obrázky, výsledky jsou zapsané v tomto dokumentu a je doporučeno GO nebo NO-GO pro PDFium. Cílené ověření do 10 minut bez sestavení. Bez změny verzí, merge a zahájení PDF-B. Pracovní větev je `claude/project-thread-7fbvyk`.

### Výsledek PDF-A (26. 12. 2026)

**Doporučení: GO pro PDFium.** Podmínky, tedy kontrola na skutečném Windows a Radimovo posouzení obrázků, jsou splněné od 26. 12. 2026. Sonda byla v `tests/RadimHub.PdfEngine.Probe` mimo `RadimHub.slnx` a aplikaci neměnila; v PDF-B ji nahradila knihovna. Běžela jako `win-x64` pod Wine 9 na Linuxu, tedy se stejnou `pdfium.dll`, ale ne na skutečném Windows ([záznam](evidence/scribe-pdf-a/verify-wine.log), [ukázka výstupu](evidence/scribe-pdf-a/ukazka-stitek-200dpi-q90.jpg)).

| Kontrola (umělá PDF) | Výsledek |
| --- | --- |
| Štítek 96 × 192 mm, 3 strany: názvy, 756 × 1512 px, RGB, progresivní JPEG, kvalita 90 | PASS |
| Kolize `stitek` a `stitek_2`, stejný název dvakrát, diakritika v názvu | PASS, nic se nepřepsalo |
| 20 stran A4 s otočením 0/90/180/270° | PASS |
| CMYK, průhlednost, anotace | PASS |
| Vyplněná pole formuláře, i bez uložené podoby | PASS, kreslí se samostatným voláním PDFium |
| Poškozený, prázdný, cizí soubor, heslo, stránka 40 000 px | PASS, česká chyba a ostatní soubory se převedly |
| PDF nad 5 000 stran a nad 1 GB | PASS, česká chyba před plánováním názvů |
| Zrušení mezi stránkami, zbylé dočasné soubory, nezměněné zdroje | PASS |
| 100 PDF, 300 stran | PASS, asi 21 s a špička 228 MiB pod Wine; údaj není měřením Windows |
| 1 800 náhodně poškozených kopií tří PDF | PASS, žádný pád procesu |

**Zjištění pro další bloky**

- **R4:** PDFium v procesu aplikace se v této zkoušce neukázalo jako problém. Zkouška pád nevylučuje. Doporučení zůstává: přímo v aplikaci.
- **R3:** údaj o rozlišení se do JPEG přenese i bez změny ImageProcessing, ale jako 78 bodů na cm, takže programy ukážou 198 DPI místo 200. Počet pixelů je přesný. Doporučení: ponechat.
- **CMYK:** černá složená jen ze složky K vyjde jako tmavě šedá (35/31/32). Tak vychází i drobný text na skutečných štítcích, šipka třídy je plně černá.
- **Skutečné štítky (26. 12. 2026, pod Wine):** 3 energetické štítky od Radima, jednostránkové, vektorové, v CMYK a s vloženými písmy. Výstup 756 × 1511 px, 114 až 116 KiB, QR kód ve všech třech obrázcích se strojově přečetl se správnou adresou, drobný text je čitelný a nic nechybí. Proti jinému rendereru (Poppler) se liší jen odstíny barev, protože PDF přesný převod CMYK neurčuje; nejvíc modrá (12/77/161 proti 37/74/165). Štítky ani obrázky nejsou v repozitáři. Barvy Radim 26. 12. 2026 posoudil jako v pořádku.
- **Názvy:** plánují se po otevření každého PDF, protože závisí na počtu stránek.
- **Neověřeno:** písma nevložená v PDF na Windows, PDF nad 100 MB.

**Licence k distribuci.** Balíček NuGet texty neobsahuje. Vydání `chromium/8230` na GitHubu obsahuje bajtově shodnou `pdfium.dll` (SHA-256 `1e87882fd4e480fc1ced12d6fb5c1b39f0d920f00a228832422cc8bbc128cb8f`) a složku `licenses`: PDFium, abseil, agg23, brotli, dragonbox, fast_float, FreeType, HarfBuzz, highway, ICU, lcms, libjpeg-turbo, OpenJPEG, libyuv, llvm-libc, simdutf, zlib a souhrn knihoven Rust. K tomu patří licence MIT samotného sestavení. V PDF-C se celá sada přiloží do `ThirdPartyNotices` ve verzi odpovídající připnuté DLL. Sestavení je bez V8 a XFA, skripty v PDF se tedy nespouštějí.

**Maketa a motiv** ([tmavá](evidence/scribe-pdf-a/mockup-dark.png), [světlá](evidence/scribe-pdf-a/mockup-light.png)): stránka, pero a vznikající obrázek. Varianta A je smaragdová (`#3CCB7F` / `#167A46`), B inkoust a pergamen (`#C99B5F` / `#85602A`). C fialový inkoust (`#B57CF2` / `#7A35C2`). A je téměř shodná s barvou schválenou pro Cookbook (`#46CF74`) a B je blízko Synapse, proto Radim 26. 12. 2026 vybral C ([porovnání](evidence/scribe-pdf-a/barvy-modulu.png)). Maketa je v barvě C.

### Kontroly na Windows

Provedeno 26. 12. 2026 se sondou `RadimHub.PdfEngine.Probe`, kterou v PDF-B nahradil projekt `RadimHub.PdfProcessing.Tests`.

Agent na PC, z kořene repozitáře na větvi `claude/project-thread-7fbvyk`, bez zásahu do `artifacts/current/`:

1. `dotnet run --project tests/RadimHub.PdfEngine.Probe -c Release -- verify artifacts/scribe-pdf-a`
   Očekává se `VŠE PASS` a návratový kód 0. Zapsat čas a špičku paměti u dávky.
2. `dotnet run --project tests/RadimHub.PdfEngine.Probe -c Release -- fuzz tests/RadimHub.PdfEngine.Probe/Fixtures/stitek.pdf 1000 600`
   Očekává se text „bez pádu“. Zopakovat s `formular.pdf`.
3. Se štítky od Radima: `dotnet run --project tests/RadimHub.PdfEngine.Probe -c Release -- convert artifacts/scribe-pdf-a <složka s PDF>`
   Radim porovná obrázky s PDF v běžném prohlížeči při 100 %: drobný text, barvy, QR kód (načíst telefonem), chybějící prvky.
4. Štítky ani jejich obrázky necommitovat. Výsledky doplnit do této části jako PASS, FAIL nebo NOT RUN a odeslat na stejnou větev. Kód sondy bez domluvy neměnit a PDF-B nezačínat.

#### Výsledky na Windows (26. 12. 2026)

Windows 11 (10.0.26300), .NET 10.0.16, sonda z commitu `cddf268`, sestavení Release bez varování. Sonda se sestavila jednou předem, příkazy proto běžely s `--no-build`.

| Kontrola | Výsledek |
| --- | --- |
| 1. `verify`, umělá PDF | PASS: `VŠE PASS`, návratový kód 0, celkem 53 s |
| Dávka 100 PDF, 300 stran | PASS: 39,3 s, 131 ms na stránku, špička paměti 168 MiB |
| 2. `fuzz` `stitek.pdf`, 600 kopií od 1000 | PASS: vykresleno 412, odmítnuto 188, bez pádu |
| 2. `fuzz` `formular.pdf`, 600 kopií od 1000 | PASS: vykresleno 394, odmítnuto 206, bez pádu |
| 3. `convert` se štítky od Radima | PASS: 3 PDF, 3 obrázky za 0,7 s, návratový kód 0; 756 × 1511 px, 113 až 115 KiB, progresivní JPEG, zdrojová PDF beze změny (SHA-256) |
| 3. Prohlídka agentem | PASS: ve všech třech obrázcích je drobný text čitelný a nic nechybí; jeden štítek porovnán přímo s PDF, bez viditelného rozdílu |
| 3. Porovnání Radimem s PDF v prohlížeči při 100 % | PASS: obrázky odpovídají PDF |
| 3. QR kód telefonem | PASS: ověřil Radim, QR kódy fungují |

Dávka trvala déle než pod Wine (asi 21 s), příčina se nezkoumala. Hodnoty CMYK jsou jako pod Wine u černé (35/31/32) a údaj o rozlišení je také 198 DPI. Agent si prohlédl umělý štítek a formulář: text včetně diakritiky a drobného písma je čitelný a nic nechybí.

### Zadání PDF-B (schváleno 26. 12. 2026)

**Cíl:** z ověřené sondy vznikne knihovna `src/RadimHub.PdfProcessing` (net10.0, bez WinForms). Aplikace se nemění a modul v ní ještě nebude.

1. Otevření PDF, počet stránek, limity, anotace a formulářová pole, české chyby.
2. Vykreslení stránky a převod do JPEG přes `ImageProcessor` bez jeho změny, volitelné DPI a kvalita.
3. Plán názvů, výstupní složka, zápis přes dočasný soubor bez přepsání.
4. Dávka s průběhem po souborech a stránkách, chyby jednotlivých souborů, zrušení mezi stránkami. Vykresluje jedno vlákno, kódují nejvýše dvě.
5. Projekt `tests/RadimHub.PdfProcessing.Tests` převezme kontroly a umělá PDF ze sondy. Sonda se potom odstraní, aby kód nebyl dvakrát.
6. Jediná společná změna: zápis knihovny a testů do `RadimHub.slnx`.

**Testy:** sady Kvalita, Více stránek, Chyby, Názvy a Dávka z § 7, do 10 minut bez sestavení, na závěr jednou na Radimově Windows. Bez kompletní regrese, protože aplikace knihovnu ještě nepoužívá.

**Hotovo, když** testy na Windows projdou a tři štítky dají stejný výsledek jako v PDF-A. Verze, CHANGELOG, registrace v Shellu a PDF-C nejsou součástí. Merge až na zvláštní pokyn.

**Kde:** v cloudovém vlákně na větvi `claude/project-thread-7fbvyk`, výjimka je v AGENTS.md. Závěrečný test proběhne na Radimově Windows.

#### Výsledek PDF-B (26. 12. 2026)

Knihovna `src/RadimHub.PdfProcessing` má dvě veřejné části. `PdfDocument` otevře PDF a zná počet stránek, `PdfBatch.RunAsync` převede dávku, hlásí průběh a vrátí výsledek každého souboru. Zrušení je běžný výsledek, ne výjimka, a stránky rozpracované v tu chvíli se ještě dokončí. V paměti jsou nejvýše dvě stránky, stránka s bitmapou nad 120 MiB vždy jen jedna. Sonda PDF-A je odstraněna, její kontroly a umělá PDF převzal projekt `tests/RadimHub.PdfProcessing.Tests`. ImageProcessing ani aplikace se nezměnily.

| Kontrola | Pod Wine | Windows |
| --- | --- | --- |
| `verify`, 17 kontrol ([záznam](evidence/scribe-pdf-a/pdf-b-verify-wine.log)): 12 z PDF-A, nově průběh, zrušení před začátkem, chyby čtení a zápisu, cesta nad 260 znaků, DPI a kvalita | PASS | PASS, `VŠE PASS`, návratový kód 0, celkem 47 s |
| 100 PDF, 300 stran | PASS, 8,8 s (sonda asi 20 s), špička 265 MiB | PASS, 30,1 s (sonda 39,3 s), špička 184 MiB |
| 1 800 poškozených kopií tří PDF | PASS, bez pádu | PASS v zadaném rozsahu: 600 kopií `stitek.pdf` od 1000, vykresleno 412, odmítnuto 188, bez pádu |
| 3 skutečné štítky | PASS, obrázky bajtově shodné se sondou | PASS, SHA-256 všech tří obrázků shodné s výstupem PDF-A na stejném PC |
| Sestavení celého `RadimHub.slnx` | PASS, bez varování (na Linuxu) | PASS, bez chyb a varování, 1 min 27 s |

Na Windows ověřeno 26. 12. 2026: Windows 11 (10.0.26300), .NET 10.0.16, commit `cc932de`. Testy běžely ze sestavení z kroku 1 s `--no-build`.

**Kontroly na Windows** z kořene repozitáře na větvi `claude/project-thread-7fbvyk`, bez zásahu do `artifacts/current/`:

1. `dotnet build RadimHub.slnx -c Release` bez chyb a varování.
2. `dotnet run --project tests/RadimHub.PdfProcessing.Tests -c Release -- verify artifacts/scribe-pdf-b` vypíše `VŠE PASS`, návratový kód 0. Zapsat čas a špičku paměti dávky.
3. `dotnet run --project tests/RadimHub.PdfProcessing.Tests -c Release -- fuzz tests/RadimHub.PdfProcessing.Tests/Fixtures/stitek.pdf 1000 600` skončí textem „bez pádu“.
4. `dotnet run --project tests/RadimHub.PdfProcessing.Tests -c Release -- convert artifacts/scribe-pdf-b artifacts/scribe-pdf-a/vstup` převede tři štítky. Obrázky porovnat pomocí `Get-FileHash` s výstupem PDF-A na stejném PC, mají být shodné.

#### Připomínky z nezávislého review (26. 12. 2026)

Review popisovalo sondu PDF-A. Nálezy byly ověřeny proti sloučené knihovně `13e8bce`; tabulka výše platí pro stav před opravou.

| Nález | Platí pro knihovnu | Výsledek |
| --- | --- | --- |
| B1 formulář se při selhání tiše vykreslí bez hodnot | Ano | Opraveno, soubor skončí chybou. |
| B1 chybějící callbacky mohou shodit aplikaci | Pád se nepotvrdil: 8 dalších typů polí s akcemi a skripty se vykreslilo i bez nich | Přesto doplněny prázdné funkce `FormCallbacks`, hlavička PDFium je u části z nich vyžaduje. |
| B2 nedostatek paměti shodí dávku | Zčásti: při vykreslení byl ošetřen, při ukládání ne | Opraveno, jakákoli chyba ukončí jen svůj soubor. |
| B2 strop podle bajtů | Zčásti: velké stránky se už nesčítaly, strop byl ale v pixelech | Strop je 512 MiB na bitmapu. Naměřená špička celého procesu u největší stránky je asi 1,7 GB. |
| B3 kontrola DPI a argumentů | V knihovně už byla, testovací program padal | Srozumitelná hláška v programu, české zprávy v knihovně. |

**Ověření opravy pod Wine:** `verify` 20 kontrol PASS (nově další typy polí, největší stránka a nedostatek paměti ve zvláštním procesu), 2 400 poškozených kopií čtyř PDF bez pádu, tři štítky bajtově shodné s PDF-A.

**Ověření opravy na Windows 26. 12. 2026** (Windows 11 10.0.26300, .NET 10.0.16, větev `feature/scribe-module`):

| Kontrola | Windows |
| --- | --- |
| `verify`, 20 kontrol | PASS 20/20, `VŠE PASS`, celkem 42 s |
| Dávka 100 PDF, 300 stran | PASS, 20,9 s, 70 ms na stránku, špička 193 MiB |
| Největší povolená stránka | PASS, 8,5 s, špička 1608 MiB; o pár pixelů větší se odmítne |

**Zbývající omezení (B4):**

- Název výstupu delší než 255 znaků skončí chybou daného souboru, nezkracuje se.
- Dvě dávky spuštěné současně ve stejné vteřině by mohly dostat stejnou složku. Existující soubor se ani tak nepřepíše; modul spouští vždy jen jednu dávku.
- `PdfDocument` je určen pro jedno vlákno. Souběžné zavření je nově bezpečné.
- Dojde-li paměť uvnitř samotného PDFium, může to ukončit proces. Riziko vyplývá z R4 a snižuje ho strop stránky.

### Zadání PDF-C (schváleno 26. 12. 2026)

**Cíl:** Scribe 0.1.0 jako použitelný modul v aplikaci, vzhled podle [tmavé](evidence/scribe-pdf-a/mockup-dark.png) a [světlé](evidence/scribe-pdf-a/mockup-light.png) makety.

1. **Data.** Modul `src/Modules/PdfConverter` (ID `PdfConverter`), vestavěný profil Energetické štítky (200 DPI, kvalita 90), vlastní profily, zapamatovaná výstupní složka, účast v Backup V2 a obnově podle vzoru Singularity.
2. **Okno.** Přidání souborů, složky a přetažení; seznam s počtem stránek, stavem a chybou; **Převést**, **Zrušit**, **Otevřít výstup**; průběh přes `ITaskService.StartTracked`; textový záznam dávky ve výstupní složce; bezpečné zavření během práce. Převod dělá `PdfBatch` beze změny.
3. **Vzhled.** Motiv stránka, pero a obrázek z SVG v `docs/evidence/scribe-pdf-a`, akcent `#B57CF2` a `#7A35C2`, kompaktní značka, světlý a tmavý motiv, vysoký kontrast.
4. **Zapojení.** Registrace v Shellu místo neaktivní karty a `ThirdPartyNotices` s licencemi PDFium podle výsledku PDF-A.

**Společné části, které se změní:** Shell (`ShellComposition`, `HubComponents`, `PlannedModules`, profil vzhledu, popisek na stránce Zálohování a `RadimHub.Shell.csproj`), `VisualIdentity` (nový motiv a paleta) a `RadimHub.slnx`. Jde jen o přidání a o odstranění neaktivní karty, stávající cesty se nemění. Testy, které neaktivní kartu Scribe očekávají, se upraví. Přesný seznam potvrdí implementace; cokoli navíc vyžaduje souhlas. ImageProcessing, Backup a Restore se nemění.

**Testy:** cílené testy dat, zálohy a obnovy v izolovaném profilu, dávky z okna, registrace a karet Domů, do 10 minut bez sestavení. Vizuální kontrola podle standardu modulů se snímky skutečné aplikace, 100 a 150 % DPI. Před vydáním jednou kompletní regrese podle AGENTS.md (R6).

**Hotovo, když** jsou splněná kritéria v § 8 a Radim v kandidátovi `artifacts/candidates/PdfConverter/app` převede vlastní štítky. Verze, CHANGELOG, sloučení a vydání až na zvláštní pokyn.

**Po vydání:** přibude nový účastník zálohy. Ověřit, zda automatické zálohy pokračují bez zásahu; u Memoiru 0.2.0 bylo potřeba v Nastavení jednou potvrdit Uložit nastavení.

**Kde:** na PC ve VS Code, větev `feature/scribe-module` z aktuálního `main`. Průběžné commity a push na tuto větev jsou schválené zadáním, sloučení ne.

**Postup a zastavení:**

0. Na začátku spustit na Windows `verify` knihovny (`dotnet run --project tests/RadimHub.PdfProcessing.Tests -c Release -- verify artifacts/scribe-pdf-b`), očekává se 20 kontrol PASS, a výsledek zapsat k připomínkám z review.
1. Data, profily, záloha a obnova s testy.
2. Okno, vzhled a zapojení do Shellu. Potom **zastavit** a ukázat Radimovi snímky skutečné aplikace ve světlém i tmavém motivu; pokračovat až po jeho souhlasu.
3. Vizuální kontrola, kandidát, regrese a závěrečný report v této sekci. Potom zastavit a čekat na rozhodnutí o vydání.

Mastermind 0.7.0 vzniká souběžně na jiné větvi a může se sloučit dřív. V tom případě převzít nový `main` sloučením, znovu sestavit a cíleně ověřit.

## 7. Testování a review

| Sada | Data |
| --- | --- |
| Kvalita a rozměry | 3 až 5 PDF od Radima; názvy podle § 3, rozměry podle DPI a velikosti stránky (odchylka nejvýše 1 px), vzhled posouzený proti PDF v prohlížeči |
| Více stránek | 1 syntetické PDF s 20 stránkami, jedna otočená |
| Chyby | poškozené PDF, PDF s heslem, prázdný soubor, soubor s příponou `.pdf` a jiným obsahem, nadměrná stránka |
| Názvy | diakritika, dlouhá cesta, stejné názvy ze dvou složek, dvojice `stitek.pdf` a `stitek_2.pdf` |
| Dávka | 100 kopií ukázkových PDF: průběh, zrušení uprostřed, zavření aplikace během práce, paměť; čas jen orientačně |
| Data | uložení a načtení profilu, záloha a obnova v izolovaném profilu |
| UI | světlý a tmavý motiv, běžné a minimální okno, logické 100/150 % DPI, klávesnice |

- Skutečné štítky zůstanou mimo veřejný repozitář, testy v něm použijí jen syntetická PDF.
- Navržený rozpočet **[P]**: do 10 minut cílených testů na blok a do 15 minut závěrečného ověření, bez sestavení.
- Regrese: testy registrace a karet Domů v Shellu. ImageProcessing se nemění (R3), Prism, Heritage a Synapse se proto nedotýká.
- Kompletní regresi před vydáním AGENTS.md vyžaduje. Její spuštění nebo výjimku schvaluje Radim (R6).
- Vše testuje Windows x64. Bez rozsáhlých benchmarků.

## 8. Akceptační kritéria

- [x] Radim v aplikaci převede vlastní dávku štítků a výsledek může rovnou použít.
- [x] Názvy, počet obrázků a rozměry odpovídají schválenému profilu.
- [x] Vadné nebo chráněné PDF má srozumitelnou českou chybu a ostatní soubory se převedou.
- [x] Zrušení ani chyba nezanechá neúplný obrázek; zdroje a existující soubory zůstanou beze změny.
- [x] Aplikace během dávky reaguje a jde bezpečně zavřít.
- [x] Vlastní profil přežije restart i zálohu a obnovu.
- [x] Vizuální kontrola podle standardu modulů je doložena snímky skutečné aplikace.
- [x] Release obsahuje `pdfium.dll` a úplné licenční texty v `ThirdPartyNotices`.

**Vydání po schválení:** Scribe 0.1.0, `RadimHub.PdfProcessing` 0.1.0, Shell 1.1.0 (nový modul). Aktualizovat CHANGELOG, MODULE_VERSIONING, ARCHITECTURE, ROADMAP a INDEX. Merge, push do `main` a publikace až na výslovný pokyn.

## 9. Rozhodnutí pro Radima

| # | Otázka | Doporučení |
| --- | --- | --- |
| R1 | Je potřeba původní Python skript? | **ROZHODNUTO 25. 12. 2026:** ne. Scribe vzniká bez něj, shoda s ním se neověřuje. |
| R2 | Kvalita štítků 90 (roadmapa), nebo 80 (Prism a Harvester)? | **ROZHODNUTO 25. 12. 2026:** nastavitelná v profilu. Výchozí 90 je návrh. |
| R3 | Musí mít JPEG v hlavičce údaj 200 DPI? | **ROZHODNUTO 26. 12. 2026:** ne. Zůstane 198 DPI, ImageProcessing se nemění. |
| R4 | PDFium přímo v aplikaci, nebo v odděleném procesu? | **ROZHODNUTO 26. 12. 2026:** přímo v aplikaci. |
| R5 | Která užitečná rozšíření z § 2 zahrnout? | **ROZHODNUTO 25. 12. 2026:** pro 0.1.0 stačí PDF → JPEG. Ostatní zůstává pro další verze. |
| R6 | Platí rozpočet testů z § 7 a kompletní regrese před vydáním? | **ROZHODNUTO 26. 12. 2026** se zadáním PDF-C: rozpočet platí, kompletní regrese jednou před vydáním. |
| R7 | Schvaluješ renderer A a zahájení PDF-A? | **ROZHODNUTO 25. 12. 2026:** PDF-A schváleno s rendererem A v procesu. PDF-B a PDF-C potvrdit podle výsledku. |
| R8 | Barva modulu: A smaragdová, B inkoust a pergamen, nebo C fialový inkoust? | **ROZHODNUTO 26. 12. 2026:** C, tmavý akcent `#B57CF2`, světlý `#7A35C2`; motiv stránka, pero a obrázek. |


## Stav předání

| Oblast | Stav |
| --- | --- |
| Plán Scribe 0.1.0 | Připraven k posouzení 25. 12. 2026 |
| Rozhodnutí R1, R2, R5, R7 | ROZHODNUTO 25. 12. 2026 |
| Rozhodnutí R3, R4, R6, R8 | ROZHODNUTO 26. 12. 2026 |
| Prototyp PDF-A, umělá PDF pod Wine | PASS 26. 12. 2026 |
| PDF-A, 3 skutečné štítky pod Wine | PASS 26. 12. 2026, barvy schválil Radim |
| PDF-A na skutečném Windows, umělá PDF | PASS 26. 12. 2026 |
| PDF-A na skutečném Windows, převod 3 štítků od Radima | PASS 26. 12. 2026 |
| PDF-A na skutečném Windows, posouzení Radimem a QR kód telefonem | PASS 26. 12. 2026 |
| PDF-B, knihovna a testy pod Wine | PASS 26. 12. 2026 |
| PDF-B na skutečném Windows | PASS 26. 12. 2026 (`cc932de`) |
| PDF-B, opravy po review | PASS pod Wine i na Windows 26. 12. 2026 (`verify` 20/20) |
| PDF-C, krok 1: data, profily, záloha a obnova | PASS 26. 12. 2026 |
| PDF-C, krok 2: okno, vzhled a zapojení do Shellu | PASS 26. 12. 2026, vzhled schválil Radim |
| PDF-C, krok 3: vizuální a ruční kontrola, kandidát, regrese, závěrečný report | PASS 26. 12. 2026, regrese bez nových selhání proti `main` |
| Převod vlastních štítků Radimem v kandidátovi | PASS 26. 12. 2026 |
| Nezávislé review kroku 3 (cloudové vlákno) | PASS 26. 12. 2026, bez nálezu, 12/12 testů pod Wine |
| Vydání Scribe 0.1.0, `main` a `artifacts/current` | HOTOVO 26. 12. 2026 (`6d709ea`) |
| Vydaná verze v běžném provozu a záloha po vydání | PASS, potvrdil Radim |

**Další krok:** žádný, etapa je uzavřená, viz [vydání](#vydání-010-26-12-2026). Podrobnosti etapy jsou v [závěrečném reportu](#pdf-c-krok-3-a-závěrečný-report-26-12-2026).

### PDF-C po kroku 2 (26. 12. 2026)

**Testy na Windows, sestavení Release, umělá PDF, izolovaný profil:**

| Test | Výsledek |
| --- | --- |
| `--scribe`: data, záloha a obnova, registrace, dávka, zrušení, zavření aplikace, profily, rozložení | PASS 9/9 |
| `--radimnexus`: Domů a vzhled Shellu, spuštěno samostatně | PASS 51/51 |
| `--module-design` | PASS 15/15 |
| `--archivist-backup` | PASS 81/81 |
| `--settings-composition`, jen 4 testy sestavy Shellu | PASS 4/4 |
| `--settings-modernization` | 8 PASS, 1 FAIL, nesouvisí |

- Nesouvisející selhání: `SET-D: O aplikaci` čeká 14 komponent, `ChangelogCatalog.Components()` jich má 16. Větev tento soubor ani test nemění.
- Test tahání záložek (`RN-02.1`) při souběhu s jinými okny selhává, samostatně prochází.
- `--radimnexus` nespouštět souběžně s jinými testy UI.

**Upravené testy:** karty Domů čekají neaktivní AddressBook a MyCookbook, Scribe mezi nimi už není. Kontrola pořadí skupin odpovídá tomu, že se samotná skupina MyCookbook vejde vedle kalendáře.

Odchylky z tohoto kroku a tehdy neověřené oblasti řeší krok 3 níže.

### PDF-C, krok 3 a závěrečný report (26. 12. 2026)

Větev `feature/scribe-module` s převzatým `main` `d31b4cb`. Tato část popisuje stav před vydáním, vlastní vydání je na konci dokumentu.

**Změny v kroku 3**

- `V2Page.cs` zná název Scribe a rozsah „profily převodu a výstupní složka“. Test zálohy Archivistu čeká 10 komponent, SET-D „O aplikaci“ 16.
- Neočekávaná chyba při zjišťování stránek skončí jen u svého souboru. Dříve zjištěná chyba po odmítnuté dávce zůstane. Obojí má test.
- Opraveno navíc, nalezeno při kontrole okna:
  - Uříznutá výstupní cesta se po najetí myší neukázala.
  - Po dávce v malém okně a jeho zvětšení zmizely řádky seznamu.
  - Seznam mohl spadnout, když Windows znovu vytvoří jeho okno, například při změně motivu.
- V cizím testu `MemoirEditorTests.cs` je jen `ScaledSystem` nově `internal`, aby ho mohl použít test 150 %.

**Vizuální a ruční kontrola**

Ruční položky proběhly v kandidátovi se skutečnou myší a klávesnicí, s umělými PDF a při 100 % DPI.

| Kontrola | Výsledek |
| --- | --- |
| 100 % DPI, světlý a tmavý motiv, běžné a minimální okno | PASS ([tmavý](evidence/scribe-pdf-c/scribe-done-dark-1280.png), [světlý](evidence/scribe-pdf-c/scribe-done-light-1280.png), [minimální okno](evidence/scribe-pdf-c/scribe-done-light-840.png)) |
| 150 % DPI | PASS v napodobení ([snímek](evidence/scribe-pdf-c/scribe150-done-dark-1920.png)), na skutečném monitoru NOT RUN. Malé písmo v polích DPI a Kvalita je vlastnost napodobení. |
| Vysoký kontrast | PASS v napodobení, jen prvky Scribe ([snímek](evidence/scribe-pdf-c/scribe-kontrast-1280.png)). Skutečný režim Windows NOT RUN, přepnul by celou plochu. |
| Jen klávesnice: otevření, přidání, převod, zrušení, odebrání, profil, výstupní složka | PASS |
| Přetažení souborů i složky z Průzkumníka | PASS |
| Stavový řádek po dávce nehlásí „Probíhá“ | PASS, změna do jedné sekundy, hlídá ji i test |
| Uříznutá chyba a uříznutá výstupní cesta se po najetí ukážou celé | PASS |
| Zvětšení okna po dávce v malém okně | PASS |
| Zavření aplikace během dávky | PASS: „Zrušit“ nechá dávku běžet, „Ne“ ji přeruší a aplikace skončí za 0,7 s. Zůstanou celé obrázky a záznam. |
| Výstupní složka a vlastní profil po restartu | PASS |

**Kandidát** `artifacts/candidates/PdfConverter/app/RadimHub.Shell.exe`, data vedle v `data`. Titulek uvádí „Mastermind · izolovaný profil“, protože sestavení používá stejný přepínač jako kandidát Memoiru. `pdfium.dll` má SHA-256 `1e87882fd4e480fc1ced12d6fb5c1b39f0d920f00a228832422cc8bbc128cb8f` a `ThirdPartyNotices/PDFium` je shodná se zdrojem (22 položek). Git ho nepřenáší, na jiném počítači je potřeba nové sestavení.

**Kompletní regrese**

Selhání byla ověřena na testech sestavených z `main` `d31b4cb` na stejném PC.

| Oblast | Výsledek |
| --- | --- |
| Scribe | PASS 12/12 |
| Knihovna PdfProcessing, `verify` | PASS 20/20 |
| Knihovny: Backup, Backup.Compatibility, Restore, Profiles, Archivist, ArchiveProcessing, ImageBatch, ImageDownloading, ImageProcessing, XmlProcessing a 16 sad XmlFeeds | PASS |
| Výchozí sada, Kalendar, Memoir, Singularity, Mastermind (model, NC, GS), katalog ikon, branding | PASS |
| Nastavení (modernizace, sestava, integrace, Shell, Pathfinder), záloha Archivistu, standard modulů, sdílené prvky, Pathfinder | PASS |
| `--radimnexus` | 50 z 51, `RN-02.1` tahání záložek; samostatně 17/17 PASS |
| `--shell-ui` | 10 PASS, 3 FAIL, na `main` stejná |
| `--review-ui` | 5 PASS, 1 FAIL, na `main` stejné |
| `--ui` | 91 PASS, 6 FAIL, na `main` stejných 6 a ještě RN-01, které tato větev opravuje |
| `--settings-imageconverter` | 32 PASS, 2 FAIL, na `main` stejná |
| `--image-workspace` | 23 PASS, 5 FAIL, na `main` stejná |
| `--image-redesign` | 17 PASS, 1 FAIL, na `main` stejné |
| `--image-batch-retry` | 5 FAIL z 5, na `main` stejná |
| `--image-batch-ui`, po jednotlivých testech | 20 PASS, 6 FAIL, na `main` stejná |
| `--archivist`, po jednotlivých testech | 86 PASS, 15 neprošlo (11 FAIL, 4 nedoběhly do 150 s), na `main` stejná |

- Žádné selhání se neobjevilo jen na této větvi. Příčiny starších selhání se nezkoumaly.
- `--archivist` a `--image-batch-ui` se jako celek zastavily, pravděpodobně na okně čekajícím na odpověď. Proto běžely po jednotlivých testech, na `main` jen ty, které na větvi neprošly (u `--image-batch-ui` všechny).
- `D2b PublicationUncertain` selhal jednou při souběhu, ve dvou opakováních prošel na větvi i na `main`.
- Sada `--settings-ui` je i na `main` záměrně prázdná. Nespuštěno: sady nad velkými daty a měření výkonu mimo výše uvedené, `--mastermind-clipboard` (přepisuje schránku), sady nad vydaným sestavením a pokusné sondy.

**Zbývá a omezení**

- Skutečné 150 % DPI, skutečný vysoký kontrast a čtečka obrazovky neověřeny.
- Ve vysokém kontrastu jsou řádky seznamu asi o 7 px vlevo proti hlavičce.

### Vydání 0.1.0 (26. 12. 2026)

Radim převedl v kandidátovi vlastní štítky, výsledek označil za v pořádku a schválil sloučení a vydání. Nezávislé review kroku 3 v cloudovém vlákně skončilo bez nálezu, 12/12 testů pod Wine.

- **Verze:** Scribe 0.1.0, `RadimHub.PdfProcessing` 0.1.0, Shell 1.0.1 → 1.1.0. Ostatní komponenty beze změny.
- **Historie změn:** nová pro Scribe a PdfProcessing, doplněná pro Shell; všechny jsou v „O aplikaci“, které nově uvádí i PdfProcessing (17 komponent).
- **Kompletní regrese** se neopakovala, vydání mění jen verze, historii změn a „O aplikaci“.

| Test vydané verze, Windows | Výsledek |
| --- | --- |
| `--scribe` | PASS 12/12 |
| `--settings-modernization` | PASS 9/9, včetně 17 komponent a přibalených changelogů |
| `--radimnexus`, samostatně | PASS 51/51 |
| `--settings-composition`, 4 testy sestavy Shellu | PASS 4/4 |

**Po vydání ověřeno:** Radim potvrdil, že Scribe ve vydané verzi funguje a záloha proběhla.

**Automatické zálohy:** Radim potvrdil, že je v nich Scribe zaškrtnutý. Plán uložený před vydáním ho podle kódu sám nezahrne, přidává se v Nastavení › Zálohování › Automatické zálohy a tlačítkem Uložit nastavení.
