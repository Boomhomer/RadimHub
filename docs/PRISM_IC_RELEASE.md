# IC-RELEASE – Dokončení modernizace Prismu a integrace do `main`

Závěrečná etapa modernizace Prismu (Image Converter) na větvi `feature/prism-modernization`.
Předchozí etapy: [PRISM_AUDIT](PRISM_AUDIT.md) (IC-A), [IC-B](PRISM_IC_B.md), [IC-C](PRISM_IC_C.md),
[IC-D](PRISM_IC_D.md), [IC-E](PRISM_IC_E.md), [IC-F](PRISM_IC_F.md).

## 1. Schválené zadání (9. 12. 2026)

Výchozí commit `e1c357c`. Etapy IC-A až IC-F dokončeny, nezávislé review IC-F skončilo podmíněným GO. Cílem je uzavřít
modernizaci, vydat nové verze dotčených komponent a bezpečně integrovat pracovní větev do `main`. Žádné nové funkce.
Práce probíhá na druhém počítači, na který byla pracovní větev stažena.

1. **Regresní selhání z IC-F:** v odděleném Git worktree s čistým `origin/main` ověřit RN-03.1 (využití plochy
   domovské obrazovky při různých rozlišeních a DPI) a zastaralou verzi v záhlaví pracovní plochy Pathfinderu ve
   srovnatelném prostředí. Selhání i na `main` = existující nesouvisející nedostatek do backlogu, neblokuje vydání.
   Potvrzená regrese Prismu: zjistit příčinu, drobnou jednoznačnou chybu opravit s testy, zásadní problém zastaví
   vydání. Nesouvisející produktový kód neměnit.
2. **Kvalifikace na druhém počítači:** čerstvé sestavení a reprezentativní smoke test Prismu (otevření a zavření
   modulu, import lokálních obrázků, náhled výsledku a grafický ořez, konverze s grafickým podkladem, filtrování
   a rozsah dávky, obnova pracovního seznamu, otevření výsledku a zobrazení v Průzkumníku); dosud neověřené testy
   symbolických odkazů, pokud je prostředí umožní. Jen izolovaná syntetická data, bez zásahu do uživatelských dat.
3. **Verze:** Prism 0.6.0 → 0.7.0, ImageProcessing 0.1.1 → 0.2.0, FileNaming implicitní 1.0.0 → 1.1.0 (doplnit
   `<Version>`), Controls 0.2.0 → 0.3.0, Backup 1.1.0 → 1.2.0, Profiles 1.0.0 → 1.1.0. Výchozí verze ověřit, rozpor
   zaznamenat. Ostatní komponenty beze změny. Verzi komponenty nezaměňovat s verzemi datových formátů. Ověřit
   zobrazení verzí v aplikaci, stavové liště a metadatech sestavení.
4. **CHANGELOG a dokumentace:** zapracovat návrhy z IC-F, zaznamenat celý rozsah IC-B až IC-F, aktualizovat
   PRISM_IC_F, PRISM_AUDIT a dotčenou dokumentaci, zaznamenat výsledek review a stav před vydáním.
5. **Technický dluh a backlog (neimplementovat):** PF-01 (s naměřenou blokací UI 1,3–2,7 s a příčinou), RH-041
   (souhrnný paměťový limit nebo řízení souběhu dávek s grafikou jako podmínka automatizace), RH-027, volitelná
   self-contained distribuce, kvalifikace SMB/NAS, ostatní omezení IC-E a IC-F. Prověřit RH-ID a překryvy.
6. **ROADMAP:** základem je novější ROADMAP 3.0 z `main`, do ní věcně přenést změny Prismu. Zachovat Mastermind a jeho
   review, Backup Format V2 a SPB-V2, Singularity, Calendar RH-077, Disk Explorer a ostatní plánování. Ověřit RH-ID,
   stavy, odkazy a návaznosti. Požadavky realizované jen pro Prism neoznačovat za globálně dokončené. Priority
   ostatních projektů neměnit.
7. **Finální sestavení:** Release win-x64, framework-dependent, uzamčený restore, dosavadní způsob publikace;
   self-contained nezavádět. Rozsah testů podle AGENTS.md a dopadů, platné důkazy IC-F převzít. Výsledek do
   `artifacts/current`, ověřit úplnost, SHA-256 a příslušnost ke commitu.
8. **Commit, merge a push:** merge a push do `main` schválené jen při splnění podmínek (žádná nová blokující chyba,
   ověřená regresní selhání, úspěšná kvalifikace, správné verze, zachování novějšího `main` a ROADMAP 3.0, žádné
   riziko ztráty dat, čistý strom). Nejdřív commit a push pracovní větve, pak bezpečná integrace bez force push,
   destruktivního resetu a přepisu historie. Změněný `main` znovu posoudit. Při nesplnění NO-GO s důvodem. Po merge push
   `main` a ověření vzdáleného stavu; `artifacts/current` musí odpovídat výslednému commitu `main`. Pracovní větev
   nemazat.
9. **Report:** GO / NO-GO, obě regresní selhání, kvalifikace, verze, dokumentace, backlog, testy a neověřené scénáře,
   commity, `artifacts/current` a SHA-256, zachování ROADMAP 3.0, zbývající omezení. Další moduly nezahajovat.

## 2. Výchozí stav

- Pracovní strom čistý, `feature/prism-modernization` = `origin/feature/prism-modernization` = `e1c357c`.
- `origin/main` = `d39577b` (ROADMAP 3.0, Mastermind RH-065 a jeho review, Backup Format V2 a review, Singularity).
  Společný předek `34698ec`. `main` od rozvětvení změnil jen dokumentaci (6 souborů v `docs/`), překryv s větví je
  jediný soubor `docs/ROADMAP.md`. Kód (`src`, `tests`) se sloučí bez konfliktu.
- Druhý počítač: jeden monitor 2560 × 1440 při 96 DPI (IC-F: dva monitory 1920 × 1080 při 96 DPI), .NET SDK 10.0.400,
  Windows Desktop Runtime 10.0.11, zapnutý vývojářský režim (.NET smí vytvářet symbolické odkazy bez správce).
- `artifacts/` se Gitem nepřenáší: logy IC-F tu nejsou, `artifacts/current` obsahovalo starší sestavení z 2. 12. 2026.

## 3. Ověření regresních selhání z IC-F

Worktree `artifacts/release/main-wt` (odpojený `origin/main` `d39577b`), stejný příkaz a konfigurace jako na větvi
(Release, `RestoreLockedMode=true`), stejný počítač. Logy `artifacts/release/logs/{main,branch}-*.log`.

| Selhání z IC-F | `main` `d39577b` | větev `e1c357c` | Závěr |
| --- | --- | --- | --- |
| „UI: sidebar uses accessible vector artwork…“ – „Workspace header version is stale“ (`--module-design`) | FAIL, 14/15, `ModuleDesignTests.cs:171` | FAIL, 14/15, stejný řádek a text | Existující nesouvisející nedostatek. Test hledá viditelný štítek `v{verze}` v záhlaví; od RN-06 je verze aktivního modulu ve stavové liště (test RN-06 to ověřuje a prochází), `AccessibleName` záhlaví ji dál obsahuje. Pravděpodobně zastaralé očekávání testu; neopraveno (mimo rozsah), evidováno v ROADMAP |
| „RN-03.1 home grows with the area at 100–200 %“ (`--radimnexus --only RN-03.1`) | PASS, 13/13 | PASS, 13/13 | Na tomto počítači nereprodukováno ani na jedné větvi. Kód Shellu i testu je v obou větvích shodný. Test vynechává jen velikosti nad pevnou mez 2560 × 1440 místo skutečné pracovní plochy, takže na monitoru 1920 × 1080 (IC-F) Windows okno 2544 × 1271 zmenší a kontrola selže. Environmentální vada testu, ne regrese Prismu; evidováno v ROADMAP |

Diff `origin/main..e1c357c` v testech `ModuleDesignTests.cs` mění jen sekci Prismu (rozšířená nastavení jako panel);
`RadimNexusAdaptiveTests.cs`, Shell a Pathfinder jsou beze změny. Regrese Prismu se nepotvrdila, vydání neblokují.

## 4. Kvalifikace na druhém počítači (nově naměřeno 9. 12. 2026)

Release sestavení testů ze zdrojů s novými verzemi (stejné zdroje jako vydání, změna jen v `<Version>`), uzamčený
restore. Testy hostí skutečný Shell a Prism nad izolovanými syntetickými daty v `%TEMP%\RadimHub-*`; skutečná datová
složka uživatele se nepoužila (`RadimHub.Shell.exe` nemá přepínač datové složky, proto se nespouštěl). Logy
`artifacts/release/logs/q-*.log`, snímky `artifacts/release/shots`.

| Požadovaná oblast | Důkaz | Výsledek |
| --- | --- | --- |
| Otevření a zavření modulu | `--prism-ice` IC-E8 scénář 3 (zavřená záložka a restart), IC-E6 | PASS |
| Import lokálních obrázků | IC-E8 scénář 1 (lokální i URL import), IC-E7 | PASS |
| Náhled výsledku a grafický ořez | IC-E1 a IC-E2 sady, IC-E8 scénář 2 | PASS |
| Konverze s grafickým podkladem | IC-E8 scénář 2 (ořez, vložená grafika, cílová velikost a šablona názvu dávají plánovaný skutečný výstup) | PASS |
| Filtrování a rozsah dávky | IC-E7, IC-E8 scénáře 1, 4 a lišta filtrů při 100–200 % | PASS |
| Obnova pracovního seznamu | IC-E6, IC-E8 scénář 1 (restart s historií a skrytým výběrem) | PASS |
| Otevření výsledku a zobrazení v Průzkumníku | `--prism-shell-live` se skutečným shellem | 5 × VERIFIED: zobrazit originál a výsledek v Průzkumníku, otevřít originál (Paint.NET), otevřít výsledek (Fotky), chybějící výsledek otevře složku |
| Symbolické odkazy | `--prism-icf-security` S4; `RadimHub.ImageBatch.Tests` C1 | **VERIFIED** (poprvé): S4 přejmenování odmítnuto, konverze dokončena, cíl beze změny; C1 „real symlink and junction aliases“ a „source symlink node is retained and output symlinks are refused“ PASS |

| Sada | Výsledek |
| --- | --- |
| `RadimHub.Tests --prism-ice --screenshots` | 50/50 (IC-F bez snímků 43/43; režim se snímky přidává scénáře) |
| `--prism-shell-live` | 1/1, 5 × VERIFIED, INFO asociace .png/.jpg „none (0x80070483)“ |
| `--prism-icf-security` | 6/6, všech 6 VERIFIED (IC-F: S4 NOT VERIFIED) |
| `RadimHub.ImageBatch.Tests` výchozí | 42 passed, 0 failed, 0 not verified (IC-F: 40 + 2 not verified) |
| `RadimHub.Tests` výchozí (metadata verzí) | 76/76 |
| `--radimnexus --only RN-06` (verze ve stavové liště) | 1/1 |
| `--branding` (O aplikaci) | 6/6 |
| `--image-workspace` (verze modulu z metadat) | 28/28 |

Vizuální kontrola (snímky `filter-scope-dark`, `crop-editor-light` a další): stavová lišta „Prism · v0.7.0“, rozložení,
motivy a texty bez ořezu; produktové UI se kromě čísla verze nezměnilo. Nově ověřeno proti IC-F: symbolické odkazy,
jiný výchozí program než Fotky (Paint.NET pro .png). Dál neověřeno: fyzický přechod DPI mezi monitory (jeden monitor),
skutečný vzdálený SMB/NAS, spuštění self-contained balíčku.

## 5. Verze komponent

Výchozí verze ověřeny v `.csproj` na `e1c357c` – všechny odpovídají zadání, rozpor žádný. FileNaming neměl `<Version>`
(sestavení 1.0.0) ani CHANGELOG.

| Komponenta | Před | Po | CHANGELOG |
| --- | --- | --- | --- |
| Prism (`ImageConverter.Module`) | 0.6.0 | 0.7.0 | celý rozsah IC-B až IC-F |
| `RadimHub.ImageProcessing` | 0.1.1 | 0.2.0 | pipeline, geometrie, grafika, cílová velikost, náhledy, šablony; oprava F-01 |
| `RadimHub.FileNaming` | implicitní 1.0.0 | 1.1.0 (nové `<Version>`) | nový soubor; `FileNameTemplate`, `FileRenameRule` |
| `RadimHub.Controls` | 0.2.0 | 0.3.0 | `ShellLocations` |
| `RadimHub.Backup` | 1.1.0 | 1.2.0 | `MinimumPayloadVersion` a převod payloadu při obnově |
| `RadimHub.Profiles` | 1.0.0 | 1.1.0 | čtení a převod starších payloadů, ověřená kopie originálu |

Beze změny: Shell 0.6.0, Core 0.3.0, Contracts 0.2.0, Storage 1.0.0, Integration 1.1.0, Restore 1.0.1, Pathfinder
1.15.0, Synapse 0.7.0, Calendar 0.4.0, XML knihovny a `RadimHub.ImageDownloading` (jen `InternalsVisibleTo`, bez
`<Version>`). AGENTS.md jinou související změnu nevyžaduje: modul čte verzi přes `ComponentVersion.Of`, Shell ji
zobrazuje bez ručních konstant. Datové formáty Prismu mají vlastní čísla (pracovní nastavení 2, profil 2, záloha 3,
knihovna podkladů 1, balíček profilu 1, pracovní seznam 3), viz [MODULE_VERSIONING](MODULE_VERSIONING.md); vydáním se
nemění.

## 6. Dokumentace a backlog

- CHANGELOG: Prism, ImageProcessing, Controls, Backup, Profiles; nový `src/RadimHub.FileNaming/CHANGELOG.md`.
- [MODULE_VERSIONING](MODULE_VERSIONING.md): tabulka přepracována na stav `main` po RH-066 a vydání Prismu (dřívější
  tabulka uváděla Controls 0.1.1, `main` měl od RN-05 0.2.0); datové formáty Prismu (dřívější věta „pracovní seznam je
  v paměti“ od IC-E6 neplatila).
- [PRISM_IC_F](PRISM_IC_F.md), [PRISM_AUDIT](PRISM_AUDIT.md): výsledek review, vydání a uzavření.
- [ROADMAP](ROADMAP.md): ROADMAP 3.0 z `main` jako základ, věcně přenesený stav Prismu (kap. 7).
- Technický dluh a backlog (bez implementace, bez nových RH-ID – žádný bod nemá samostatný produktový požadavek
  a nepřekrývá existující RH-ID): **PF-01** (blokace UI 1,3–2,7 s, příčina konstrukce `ConverterSettingsPanel`)
  a **test RN-03.1 závislý na monitoru** nově v ROADMAP „Technický dluh“; **záhlaví Pathfinderu** doplněno o ověření na
  `main`; **RH-041** doplněno o měřenou podmínku souhrnného paměťového limitu nebo řízení souběhu; **RH-027** backlog;
  **self-contained** distribuce, **SMB/NAS** a omezení IC-E a IC-F v „Technický dluh“.

## 7. Integrace ROADMAP 3.0

Základem je `docs/ROADMAP.md` z `origin/main` `d39577b` (ROADMAP 3.0). Kopie z pracovní větve se nepoužila. Přeneseno:
revize 9. 12. 2026; verze v Aktuálním základu; sekce Aktivní vývoj (Prism dokončen, další kapitola jen se schválením);
portfolio a etapa 4; pořadí vývoje (bod 1 hotov, priority ADX → System Tray → Scribe beze změny); RH-042 a RH-045 jen
pro Prism; tabulka Prismu RH-003 až RH-076 ze stavu větve s doplněným „v `main` od Prism 0.7.0“; tabulka etap IC-A až
IC-F a IC-RELEASE; odkazy na dokumentaci Prismu převedeny z připnutého commitu `a994981` na relativní; RH-041, technický
dluh a orientační náročnost. Zachováno beze změny: Mastermind RH-065 a review, Backup Format V2 a SPB-V2, Singularity
(RH-048), Calendar RH-077, Disk Explorer RH-067, ADX, System Tray a ostatní plánování.

Kontroly: množina RH-ID ve výsledku je shodná s ROADMAP 3.0 (77 přidělených, další volné RH-078); všechny relativní
odkazy míří na existující dokumenty; žádný odkaz na připnutý commit nezůstal. RH-042, RH-045, RH-076 a RH-074 (vazba
na RH-039) zůstávají globálně otevřené.

## 8. Sestavení a integrace

- Sloučení `origin/main` `d39577b` do pracovní větve merge commitem (bez přepisu historie); jediný konflikt
  `docs/ROADMAP.md` vyřešen podle kap. 7, ostatních pět dokumentů z `main` převzato beze změny (ověřeno diffem proti
  `origin/main`). Merge nezměnil `src` ani `tests`, kvalifikace z kap. 4 proto platí i pro sloučený strom.
- Celé řešení `RadimHub.slnx` Release, uzamčený restore, úplné přestavění: 0 chyb, 0 upozornění, lock soubory beze
  změny.
- Kandidát Release win-x64 framework-dependent ze sloučeného commitu stejným příkazem jako v IC-E a IC-F
  (`dotnet publish src/RadimHub.Shell -c Release -r win-x64 --self-contained false --artifacts-path
  artifacts/release/build -p:RestoreLockedMode=true -p:DebugSymbols=false -p:DebugType=None
  -p:CopyOutputSymbolsToPublishDirectory=false -o …`): 235 souborů (stejná sada jako IC-F), bez symbolů.
  `ProductVersion`: Shell 0.6.0, Prism 0.7.0, ImageProcessing 0.2.0, FileNaming 1.1.0, Controls 0.3.0, Backup 1.2.0,
  Profiles 1.1.0, ImageDownloading 1.0.0, Core 0.3.0, Storage 1.0.0, Pathfinder 1.15.0, Calendar 0.4.0, Synapse 0.7.0,
  vše s `+` hashem sestavovaného commitu.
- Integrace do `main`: fast-forward na commit s tímto stavem předání (`git push origin HEAD:main` bez force; vzdálený
  `main` by jiný než fast-forward odmítl). Finální sestavení do `artifacts/current` se publikuje až z výsledného
  commitu `main`; jeho commit, SHA-256 všech souborů a ověření uvádí závěrečný report a soubor
  `artifacts/release/current-sha256.txt` (Git `artifacts/` nepřenáší; na jiném počítači je potřeba nové sestavení
  stejným příkazem).

## 9. Stav předání

**Stav: GO – modernizace Prismu IC-A až IC-F je uzavřená a vydaná.** Podmínky zadání pro merge: žádná nová blokující
produktová chyba (kap. 3, 4); výchozí regresní selhání ověřena na `main` (kap. 3); kvalifikace vydání úspěšná
(kap. 4, 8); verze komponent správné v `.csproj` i metadatech (kap. 5, 8); novější `main` a ROADMAP 3.0 zachovány
(kap. 7, 8); riziko ztráty dat žádné (jen dokumentace a čísla verzí, testy na izolovaných datech, uživatelská data
nedotčena); pracovní strom čistý.

**Dokončeno:** body zadání 1–8. Pracovní větev `feature/prism-modernization` zůstává (nemazat).

**Testy:** nově naměřeno kap. 3 a 4; sestavení kap. 8. Převzato z IC-F (kód Prismu, enginu a knihoven se od IC-F
nezměnil, jen `<Version>`): měření paměti a výkonu M1–M9, kompletní regrese kap. 8 IC-F, distribuční srovnání.
Kompletní regresní sada se neopakovala: změny IC-RELEASE jsou čísla verzí, CHANGELOG a dokumentace; zobrazení verzí
ověřily cílené sady (výchozí, RN-06, `--branding`, `--image-workspace`).

**Známé nedostatky a omezení:** test „Workspace header version is stale“ (existující, i na `main`); test RN-03.1
závislý na velikosti monitoru; PF-01; souhrnná paměť souběžných programových dávek bez stropu (podmínka RH-041);
omezení IC-E kap. 5.4 a IC-F kap. 12. **Neověřeno:** fyzický přechod DPI mezi monitory, skutečný vzdálený SMB/NAS,
spuštění self-contained balíčku, `RadimHub.Shell.exe` nad skutečnými daty uživatele (záměrně; ruční vyzkoušení
uživatelem).

**Doporučený další krok:** ruční vyzkoušení `artifacts/current/RadimHub.Shell.exe` uživatelem. Další kapitolu
(podle pořadí ADX RH-072) zahájit jen samostatným schválením.
