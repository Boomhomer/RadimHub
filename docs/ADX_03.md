# ADX-03 – Dokončení a příprava vydání

Schváleno 13. 12. 2026 na feature/adx po [ADX-01](ADX_01.md) a [ADX-02](ADX_02.md). Oprava ADX-02-F01 odstraní Obecné, otevře Nastavení na Vzhledu a přesune popisy instalovaných modulů k verzím v O aplikaci. Zachovat okamžité volby, rozložení, výchozí viditelnost InfoCenter a kompatibilitu nastavení. Workspace Board pouze do roadmapy po ADX před System Tray.

Uživatel výslovně schválil výjimku z úplné předvydávací regrese. Nejvýše 10 minut cílených kontrol mimo sestavení, malé izolované profily, obě cesty do Nastavení, menu, verze, motivy, rozložení a InfoCenter. Připravit samostatný Release win-x64 v artifacts/adx03/candidate a návrh verzí a changelogů. Bez vydání, změn verzí, zásahu do artifacts/current nebo merge.

## Schválení vydání 13. 12. 2026

Uživatel schválil navržené verze a changelogy, dokončení ADX, aktualizaci artifacts/current, commit, merge do main a push. Pro kontrolu ořezu Profilů povolil nejvýše pět minut a jednoduchou bezpečnou opravu. Případné čistě vizuální omezení bez dopadu na funkčnost a integritu dat přijímá. Výjimka z plné regrese zůstává v platnosti.

## Stav předání

**GO se schválenou výjimkou. Vydáno 13. 12. 2026.** RH-072 včetně RH-061, RH-069 a všech tří bloků ADX je uzavřeno. Release win-x64 včetně XmlWorker se spouští z `artifacts/current/RadimHub.Shell.exe`. Na jiném počítači je nutné sestavení obnovit. Workspace Board zůstává pouze v backlogu.

Dodatečné ověření ProfilesInSettings od 20.45.23 do 20.49.26 včetně sestavení (4 min 03 s). Opakovaně prošly kontroly operací s profily, změn konceptu, exportu, importu a mazání. Test zůstává **FAIL** v poslední kontrole ořezu po zmenšení okna na 840 × 600. V posledním běhu měl nadpis šířku 903 px ve výřezu 619 px. Pokusy o omezení šířky polí a sloupce nebyly spolehlivé a byly odstraněny. Nebyla zjištěna chyba operací ani narušení dat. Uživatel přijal toto [vizuální omezení](ROADMAP.md#rh-072--radimnexus-adaptive-desktop-experience-adx). Pomůže rozšíření okna.

Ostatní výsledky níže jsou z pracovního kandidáta. Po schválení se v produkčním kódu změnila pouze čísla verzí v projektech. Úplná regrese byla se souhlasem uživatele vynechána.

### Historie pracovního kandidáta před schválením

**Původní doporučení bylo GO k osobní kontrole a NO-GO pro finální vydání.** Pracovní kandidát před verzováním na základu d47837f má kompletní sadu 235 souborů včetně XmlWorker. Spustit `artifacts/adx03/candidate/RadimHub.Shell.exe`. Snímky jsou v `artifacts/adx03/screens/`. Git je nepřenáší, na jiném počítači je nutné nové sestavení. Dosavadní artifacts/current zůstal beze změny.

Nastavení při každém otevření načte Vzhled až po přiřazení zdrojů preferencí. Zůstává šest sekcí s původními identifikátory. Odkazy na Obecné a Moduly byly jen v testech. O aplikaci čte Shell, Core, Contracts a API ze stejných zdrojů jako horní dialog, jména, verze a popisy z dostupného katalogu. Dashboard ani výchozí vypnutí InfoCenter se nemění. [Workspace Board](ROADMAP.md#workspace-board) zůstává v backlogu.

### Výsledky 13. 12. 2026

- Release win-x64 se zamčenými závislostmi 49,9 s, sestavení testů 33,3 s. Cílené běhy celkem přibližně 75 s, s vizuální kontrolou a diagnostikou do 4 minut aktivního ověřování. Bez plošné regrese podle schválené výjimky.
- Dva izolované průchody publikovaného Shellu přes ShellComposition a MainForm s normální smyčkou WinForms a restartem v novém procesu prošly. Ověřeno otevření z karty a horní lišty do stejné instance, fokus a výchozí Vzhled, šest sekcí, živé změny Compact, sekund a InfoCenter, všechny čtyři layouty, stav po restartu. Vizuálně zkontrolovány oba motivy, 1180 × 780 i minimum 840 × 600. O aplikaci odpovídá skutečnému katalogu (Pathfinder 1.16.0, Prism 0.8.0, Synapse 0.7.0, Calendar 0.6.0). Samostatný vstup přes EXE s osobním profilem nespouštěn.
- Prošly ShellUiTests.Settings, RadimNexusTests.LayoutSettingsUi, AdaptiveRules a ShellComponentTests.HomeLayout včetně staršího vstupu V1.
- **FAIL ShellUiTests.ProfilesInSettings.** Potvrzení konceptu při odchodu do Vzhledu (zůstat, zahodit, uložit) i operace s profily prošly. Po exportu, importu a smazání v syntetické sadě při zmenšení na minimum selže kontrola ProfileModule. Řádky zůstávají široké 909 px ve výřezu 619 px. Opakováno i s kratší dočasnou cestou. Na skutečném katalogu při běžném otevření a zmenšení se ořez neprojevil (profiles-min.png). Rozvržení SettingsPage ani SettingsProfiles se v diffu nezměnilo. Příčina ořezu a případná souvislost s navigací nejsou prokázány. Před vydáním vyřešit nebo výslovně přijmout riziko nedostupného pravého okraje při minimální šířce po práci s profily.
- Převzato z [ADX-02](ADX_02.md) pouze ověření přenosu preferencí přes V2 s obnovou na izolovaném profilu na stejném stroji. Oproti d47837f jsou Core, Integration, serializace, kód záloh a obnovy i projektové závislosti beze změny. Nový round-trip V2, objemové testy, fyzické přepínání DPI a úplná regrese neproběhly. Chybějící volitelná pole starších vstupů zachovávají výchozí chování. Starší Shell může odmítnout nová pole cards a appearance v nastavení či přenosu. Před návratem zachovat samostatnou kopii dat a použít kompatibilní nastavení či zálohu z doby před aktualizací.

### Schválené verze a changelogy

Výchozí verze ověřeny v csproj. Zvýšení MINOR za rozšíření funkcí, společný formát záloh zůstává zachován.

| Komponenta | Verze | Záznam |
|---|---|---|
| Shell | 0.7.0 → 0.8.0 | Domů s tematickými kategoriemi, nastavitelnými kartami a hodinami, živým Calendarem a volitelným InfoCenter. Okamžitá volba rozložení a vzhledu karet. Nastavení se otevírá na Vzhledu, přehled modulů je v O aplikaci. |
| Core | 0.3.0 → 0.4.0 | Přidány volitelné předvolby karet a vzhledu Domů, jejich validace a výchozí hodnoty pro starší nastavení. |
| Integration | 1.2.0 → 1.3.0 | Přenos a obnova vzhledu Domů včetně karet, hodin a InfoCenter přes V1 a V2, včetně náhledu změn a řešení konfliktů. |

Moduly, Contracts a zálohovací engine bez změny verze.
