# E1 — rozhodnutí před vydáním, bez změny produkční politiky

Aktualizace po schválení E1: [E1a](IMAGE_CONVERTER_PHASE_E1A.md) realizuje
výchozí fail-closed CSV bez raw a XLSX. Původní rozhodovací návrh níže je
historický; nové [distribuční vyhodnocení](IMAGE_CONVERTER_NATIVE_DISTRIBUTION_DECISION.md)
upřesňuje skutečné linkování i použitelné licenční granty. E2 není schválena.

## CSV: doporučená minimální změna ke schválení

Současný serializer v `ImageBatchCsvExporter` uzavírá všech 34 polí do uvozovek,
zdvojuje uvozovky a publikuje nový soubor atomicky. To chrání strukturu CSV
a existující soubory, **nikoli interpretaci buňky jako vzorce**. Název souboru,
chyba, detail a varování mohou obsahovat nedůvěryhodný text. Výsledková cesta
obvykle začíná kořenem disku; na tuto vlastnost nelze spoléhat u ostatních polí.

Přebíráme skutečný [Excel probe D2d](evidence/image-converter-d2d/excel-probe.json):
Excel 16.0 build 20527 vyhodnotil pouze neškodné `=1+1` na 2 při běžném otevření
i General importu. Při explicitním Text importu vzorec nevznikl; SHA-256 CSV
se nezměnil. V E1 se Excel znovu nespouštěl, podle pokynu neopakovat hotové testy.
Jiný Excel, locale ani jiné tabulkové aplikace tím kvalifikované nejsou.

Navržené rozhodnutí **A (doporučeno, zatím neimplementováno)**:

1. Výchozí CSV zachová hodnoty přesně, ale před vytvořením finálního reportu
   odmítne celou dávku exportu při rizikové textové hodnotě. Pro kontrolu vytvoří
   analytickou kopii s Unicode NFKC; exportovaný řetězec se nikdy nepřepisuje.
   Zkontroluje každé pole po sestavení `Values`, před quotingem. Odmítne úvodní
   controls / format znaky (včetně BOM, TAB, CR, LF); po přeskočení úvodního
   whitespace v analytické kopii odmítne `=`, `+`, `-`, `@`, tedy i jejich
   fullwidth varianty. Konzervativní false positive se přizná uživateli.
2. Chyba uvede číslo řádku a název sloupce, nevytvoří finální soubor, zachová
   původní no-replace publikaci, cleanup a ochranu zdrojů. Kontrola musí
   zahrnout celý immutable snapshot, nikoli až výstup zčásti publikovat.
3. Volitelný **raw CSV** lze schválit samostatně jako výslovnou vedlejší akci
   s upozorněním před uložením. Přesné hodnoty a schéma zůstanou, ale žádný
   automatický fallback z odmítnutého bezpečného exportu. Raw nesmí být
   prezentován jako dokument bezpečný pro dvojklik v Excelu.
4. Textově typovaný **XLSX** je budoucí samostatný rozsah. Textové buňky,
   nikdy formula elementy; žádná nová závislost ani formát v E1.

Nutné testy po schválení: všechny textové sloupce, analytické Unicode varianty,
prázdná pole, normální hodnoty beze změny, `;`, `"`, CRLF a diakritika, odmítnutí
bez publikace a úniků temp, cancel a existující výsledky. Excel ověření jen
aritmetika v soukromé instanci; bez DDE, maker a externích odkazů.

Automatické prefixování apostrofem/TAB/mezerníkem mění data a není zvolené řešení.
Ani kontrola prefixů není univerzální certifikace libovolného konzumenta CSV.
Zdroj: [OWASP CSV Injection](https://owasp.org/www-community/attacks/CSV_Injection).

**Rozhodnutí B (omezené interní použití)**: ponechat raw CSV a nařídit explicitní
import všech sloupců jako Text v důvěryhodném procesu. To lze zvážit jen jako
výslovně schválený omezený rozsah; nynější UI tuto podmínku nevynucuje.
**Pro běžné vydání s exportem nabízeným koncovým uživatelům zůstává CSV
blokujícím rozhodnutím.** E1 nevyhlašuje omezené vydání automaticky.

## Licence a distribuce: konkrétní podmínky a blokátory

Ověřen je stejný Magick.NET-Q8-x64 15.1.0, stejný native SHA-256
`D0A95D90AED4B7A0012C15363012639DB7F5F3099412027890E2C4305FAF63AA`.
Rozhodující úplný text je [upstream NOTICE](evidence/image-converter-e1/upstream-NOTICE.txt)
se 38 native source commity a wrapperem; [index sekcí](evidence/image-converter-e1/license-sections.json)
uvádí přesné verze a offsety. Textový výskyt GPL přílohy není tvrzení, že
celý produkt má GPL licenci. U alternativních licencí je třeba zaznamenat
zvolenou možnost, nikoli automaticky sčítat všechny texty v Notice.

| Podklad / skupina | Podmínka před distribucí |
| --- | --- |
| Magick.NET / Core, Apache-2.0 | Licence, copyright a attribution, zachování notices, označení vlastních změn |
| ImageMagick License | Plný text licence a attribution; bez tvrzení endorsement |
| AOM/BSD a PATENTS | Přiložit BSD copyright/conditions i přesný AOM patentní text |
| BSD/MIT/IJG/PNG/zlib a další permisivní části | Zachovat konkrétní texty a podmínky všech komponent z Notice, nikoli jen čtyři viditelné kodeky |
| LGPL části včetně libheif, de265, croco, fribidi, gdk-pixbuf, glib, lqr, pango, raw a rsvg | Odpovídající zdroje/build podklady a podmínky použitých verzí/alternativ, možnost úpravy a relinku, bez zákazu potřebného reverse engineeringu |
| .NET self-contained runtime, pokud bude vydáván | Samostatně zkontrolovat jeho ThirdPartyNotices a distribuční obsah; volba self-contained není nyní rozhodnuta |

Výchozí projekt už kopíruje plný Notice, Apache licenci a AOM PATENTS do
výstupu/publish. E1 kontroluje přítomnost a SHA, ale z jejich přítomnosti
nevyvozuje automatické splnění všech LGPL povinností.

Přebíráme [ověření 42 zdrojových archivů z B](evidence/image-engine-phase-b/source-kit-verified.log)
a [manifest s SHA-256](evidence/image-engine-phase-b/source-kit-bundle-complete.json).
Nové stahování ani toto ověření se neopakovalo. Samotné ZIPy nejsou součástí
Gitu; před vydáním je nutné zpřístupnit skutečný kompletní doprovod, ne pouze
tento manifest. Doplnit všechny notices a způsob dodání zdrojů, instalační
informace tam, kde je licence vyžaduje, a návaznost konkrétního balíčku.

**Native rebuild nebyl proveden.** Zde není MSVC/MSBuild ani vswhere;
upstream používá Windows VS2026. Původní náhrada DLL změnila souborový hash,
nikoli původ knihovny. Monolitická DLL staticky obsahuje LGPL součásti:
nahraditelnost celé DLL sama neprokazuje možnost relinku těchto vnitřních částí.
Konkrétní distribuční řešení této kombinace musí být uzavřeno před veřejným
vydáním. [Pinned libheif COPYING](https://raw.githubusercontent.com/ImageMagick/heif/498042a72e805c50e5e84b57e15327f3cfdf6a63/COPYING)
obsahuje LGPL-3.0, GNU GPL a podmínky combined works/libraries; tento report
není prohlášení o již splněné kompatibilitě distribučního modelu.

Reprodukovatelný **návrh postupu pro oprávněný build host**, nikoli úspěšný log:

1. Obnovit 42 přesně hashovaných archivů z manifestu B a ověřit SourceKit
   `--verify`; rozbalit do nového izolovaného prostoru. Nepoužít aktuální main.
2. Připravit MSVC/SDK podle [pinned workflow](evidence/image-converter-e1/native-workflow.txt)
   a `tools/windows/init.visualstudio.cmd`. Magick.Native commit
   `ce236bfba506817317517c3d6113b5566ecd03cd`, ImageMagick commit
   `5d1bcc55f2c83bc2ff802118b7369756610f3ad4`, Dependencies/Configure dle
   distribuční dokumentace. Auditovat, které závislosti jsou převzaté binaries.
3. Přestavět zvolenou LGPL část ze zdroje se zaznamenanou neškodnou změnou,
   přelinkovat ImageMagick/native wrapper; konfigurace `Release Q8 x64 noHdri
   noOpenMP`. Použít pinned `build/windows/build.cmd` z evidence. Zákaz
   vydávat pouhé stažení dependency artefaktů za jejich nezávislý rebuild.
4. Zaznamenat compiler/SDK/verze a SHA vstupů i výsledné DLL, ověřit ABI
   wrapperu 15.1.0, spustit B/C regresní testy a skutečnou aplikaci s touto DLL.
5. Dodat použitelný source/relink kit a uzavřít právní podobu distribuce.
   Pokud se zvolí jiný backend či permisivní native build, vyžaduje to nové
   schválení; E1 jej neimplementuje.

Blokátory veřejné distribuce: nedokončený nezávislý rebuild/relink důkaz,
potvrzení konkrétního LGPL modelu monolitické DLL a skutečné dodání odpovídajících
zdrojů/notices. Interní technické testování tím není zakázáno.

## Návrh E2 a finální dokumentace 0.2.0

Teprve po schválení: uzavřít CSV a licenční rozhodnutí, určit místní rozsah
Windows x64 / ověřené NTFS operace, rozhodnout o chybějící symlink kvalifikaci
hostu a případné delší endurance zkoušce. Remote profil zůstane vypnutý bez
skutečného vzdáleného SMB prostředí. Loopback není NAS kvalifikace.

Návrh changelogu 0.2.0: příprava a virtuální seznam, sedm resize režimů,
čtyři formáty, metadata/ořez, skutečné dávky s cancel, výsledky a chráněný retry,
schválený design D3b. CSV text musí popisovat až skutečně schválenou politiku.
README/návod musí uvést lokální omezení, TxF jen pro náhradu existujícího
NTFS cíle, nejistou publikaci bez automatického retry a známé mezery ověření.

Verzi Image Converteru změnit na 0.2.0 až v samostatné E2. Shell 0.2.0,
Rozcestník 1.11.0 a schéma 4 zachovat. Doplnit manifest komponent, plný
win-x64 publish a zdrojový doprovod, čistý Windows smoke test a instalační
informace. E1 nevytváří release, instalační balík ani merge do main.
