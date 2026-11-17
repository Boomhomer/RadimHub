# Image Converter — D3: redesign pracovní plochy

Základ `4e67e41edde4c297c3232d7fbd5ce43d820f13e2`, větev
`feature/image-converter-0.2.0`. D2d byla schválena. Image Converter zůstává
0.1.0. Toto je prezentační etapa; fáze E se nezahajuje.

## Rozložení a zachování identity

Prostudovány designový standard, plán, reporty D1 / D2 / D2d, aktuální veřejné
API, workspace a všechny společné VisualIdentity zdroje. Geometrie, artwork,
paleta, typografie a akcenty `#8B8CF8` / `#524BAE` zůstávají původní.
Nevzniká nové RH logo, obrázkový mockup, závislost ani framework.

- Sidebar má 264 logických px, původní brand panel a pouze formát, kvalitu
  a režim rozměrů. Kvalita respektuje PNG / bezztrátový WebP stejně jako dříve.
  Dole je akce Rozšířená nastavení.
- Původní ostatní kontroly jsou v pravém překryvném panelu uvnitř modulu:
  formátové parametry, rozměry / ořez, metadata a umístění / kolize. Vlastní
  scroll, pevná hlavička s X, Escape, cyklický Tab / Shift+Tab uvnitř panelu
  a návrat focusu.
  Otevření nevytváří okno ani nepřestavuje seznam. Panel je modeless uvnitř
  modulu; nezakrytá část plochy i Shell navigace zůstávají dostupné. Tím se
  také nevyvolává nativní bílé disabled pozadí virtuálního ListView.
- Základní a pokročilá plocha mají různé původní kontroly, nikoli kopie téhož
  nastavení. Všechny události vedou do jediného původního UpdateSettings.
  Otevření / zavření nastavení nemění hodnoty ani immutable Settings snapshot.
- Nezalamovaná horní lišta obsahuje Přidat / Spustit konverzi / Další.
  Přidat obsahuje oba pickery a přepínač rekurze. Další a shodné kontextové
  menu seznamu obsahují retry, CSV, otevření výstupu, úplný detail, sekundární
  průběh, odebrání a vymazání. Identifikátory akcí zůstaly stejné, změnil se
  pouze typ vedlejších tlačítek na ToolStripMenuItem.
- Zrušit je viditelné jen pro právě probíhající import nebo dávku. Přístupný
  název rozlišuje tyto operace. Žádost o zrušení ihned vypne opakované klikání;
  původní cancellation / cleanup / TaskService se nemění.
- Výstupní řádek ukazuje společnou cestu, nebo výslovně Converted vedle
  každého zdroje. Změnit v tomto režimu otevře původní výběr struktury,
  nepředstírá změnu režimu pouhým výběrem společné cesty.
- Široká plocha používá seznam vlevo a větší náhled / detail vpravo.
  Pod 850 logických px samotného pracovního splitteru se náhled přesune pod
  seznam. Obě orientace mají vlastní zachovaný uživatelský poměr. ListView
  zůstává virtuální, se všemi sedmi sloupci, řazením, filtry, výběrem a dropem.
- Spodní část rozlišuje připraveno, import, kontrolu, konverzi, rušení, export
  a dokončení. Obsahuje původní přesná počítadla a vlastní akcentový bar.
  Počítadla 100 % nikdy nezpůsobí odemčení: bar je během práce nejvýše 99 %;
  skutečných 100 % dostane až po převzetí Completion. Samostatný modeless
  průběh zůstává sekundární akcí. Stejný finální souhrn se nevykresluje dvakrát.

## Bezpečnostní a architektonická hranice

RadimHub.ImageProcessing, BatchPlan / RootMap, publisher, CSV serializer,
ImageBatchTaskService, WorkspaceJobs, ImageConverterModule lifetime a společné
kontrakty se nemění. StartBatch / retry mají stejné vstupy a ochranný pool;
jediný nový příkaz při startu v Batch partial vynuluje starý prezentační
progress snapshot. Není to změna requestu ani stavu enginu.

Jeden nový Layout partial izoluje rozmístění a mapování nabídek na dosavadní
handlery. Dvě drobné lokální prezentační třídy vykreslují akcentový průběh
a barvy nativních nabídek. Používají stávající UI timer a WinForms.
Nevzniká obecná služba, nový runtime projekt ani paralelní model nastavení.

Shell, Rozcestník, Core, Contracts, sdílená identita a všechny verze jsou
porovnány se základem. CSV formula riziko z D2d zůstává otevřené a jeho
[samostatný návrh](IMAGE_CONVERTER_CSV_EXCEL_PROPOSAL.md) se zde neimplementuje.
C4d / nekvalifikované SMB a LGPL / nezávislý native rebuild zůstávají otevřené.

## Reprodukce a testy

```cmd
tests\RadimHub.Tests\run-image-redesign.cmd
```

Runner navazuje na úplnou dosavadní sadu 367 testů a přidává 13 D3 testů
skutečných formulářů. Zahrnuje původní stress 5 000 skutečných souborů,
nativní konverze, rušení, zavření aplikace, retry D2d i SHA-256 kontroly.
Nové scénáře provádějí skutečné menu click / drop, scroll, preview, focus,
Tab / Shift+Tab / Escape, formátovou matici, kontextové cancel a navigaci
během skutečné AVIF dávky. Injekce pozdního 100% progressu testuje pouze
prezentaci při stále živé skutečné úloze; nevydává se za native cancellation.

Release build a konečné počty jsou zaznamenány v
[evidenci D3](evidence/image-converter-d3/README.md).
Závěrečný běh po poslední úpravě UI skončil s **380/380** a nulovým počtem
warnings / errors. Předchozí kontrolní běh byl také zelený; do přijaté evidence
patří až opakování nad konečnými zdroji.

| Sada | Výsledek |
| --- | --- |
| C37 / B119 | 37/37 / 119/119 |
| service61 / UI47 | 61/61 / 47/47 |
| C4 / D1 | 21/21 / 29/29 |
| D2 engine / UI | 18/18 / 22/22 |
| D2d engine / UI | 8/8 / 5/5 |
| D3 skutečné UI | 13/13 |

## Skutečné screenshoty a omezení ověření

Snímky vznikají PrintWindow ze zobrazeného živého MainForm s izolovanými
syntetickými PNG, nikoli generováním ilustrace nebo dodatečnou montáží UI.
1440 × 900 je client area, minimum je skutečné podporované minimum hlavního
okna. Vizuální review zahrnuje oba motivy, panel, průběh, výsledky a minimum.

![Dark — pracovní plocha](evidence/image-converter-d3/basic-dark.png)

![Light — pracovní plocha](evidence/image-converter-d3/basic-light.png)

[Panel Dark](evidence/image-converter-d3/advanced-dark.png),
[panel Light](evidence/image-converter-d3/advanced-light.png),
[konverze](evidence/image-converter-d3/progress.png),
[výsledky](evidence/image-converter-d3/results.png),
[minimální okno](evidence/image-converter-d3/minimum.png).

Automatická matice používá oba motivy, měřítka 100 / 125 / 150 / 200 %,
1440 × 900, menší 1100 × 760 a podporované minimum. Škáluje **bounds i fonty**
skutečných kontrol; ověřuje nezalamování / viditelné hranice toolbaru, seznam,
hlavičku panelu a dostupnost zavření. JSON zaznamenává také skutečné DeviceDpi.
Jde o logické škálování, ne o změnu fyzického DPI monitoru. Skutečná relace má
96 DPI. Fyzické přechody mezi různými monitory a skutečné 120 / 144 / 192 DPI
nejsou tímto kvalifikované; zůstávají výslovně neověřené. Stejně tak nebyla
ručně kvalifikována interakce systémových pickerů a samostatného Exploreru.

## Vlastní review a rozsah souborů

Review kontroluje jediné vlastnictví hodnot / kontrol, mapování menu na původní
handlery, lock do Completion, zachování RootMap / retry, full accessible text,
focus při návratu a navigaci, theme změnu při otevřeném panelu, poměry obou
orientací, dispose menu / fontů / bitmap a hranice diffu vůči základu.
Vizuální kontrola opravila původně oříznutou hlavičku panelu explicitním
procentním řádkem TableLayoutPanel a odstranila duplicitní finální souhrn.
Původní funkční assertion nebyla odstraněna kvůli novému designu.

| Soubor / skupina | Změna |
| --- | --- |
| ConverterWorkspace.cs | Rozmístění delegované Layout partial, příkazové nabídky, focus routing, obě settings plochy zamčené společně |
| ConverterWorkspace.Layout.cs | Sidebar, panel, toolbar, výstup, adaptive splitter, inline průběh, lokální menu paleta |
| ConverterWorkspace.Batch.cs | Typ vedlejších akcí / tooltipy a reset pouze prezentačního progressu |
| ConverterSettingsPanel.cs | Rozdělení původních kontrol při jediném settings builderu, sdílený picker |
| ConverterControls.cs | Jediný lokální akcentový progress renderer |
| ImageWorkspaceTests / ImageBatchUiTests | Pouze legitimní nový primární menu anchor, šířka 264 a obě orientace splitteru |
| ImageRedesignTests / Program / run-image-redesign.cmd | Nová skutečná UI sada a reprodukovatelný společný runner |
| README / plán / changelog / tento report / evidence | Ovládání, schválený rozsah, měření a skutečné screenshoty |

Adaptivní přesun náhledu dolů v malém okně je záměrná implementace požadované
responzivity. Panel se otevře ihned v pravé části modulu bez dekorativní
animace. Žádná funkční odchylka od schváleného rozsahu se nezavádí.
Po samostatném commitu a push se práce zastaví pro nezávislé review D3.
Fáze E vyžaduje nové schválení.
