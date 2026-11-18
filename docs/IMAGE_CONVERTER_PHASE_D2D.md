# Image Converter — D2d: stabilita retry cest

Základ: `e4a289d7cf7f40ffc437cfb4b5da6cecbabf0a45`, větev
`feature/image-converter-0.2.0`. Verze 0.1.0, fáze E se nezahajuje.

## Reprodukce a potvrzený dopad

Na dosavadní implementaci byl přidán a spuštěn test se dvěma fyzicky různými
kořeny `first/photos` a `second/photos`, oba se souborem `same.png`.
První obrázek se skutečně převedl, druhý existující soubor měl neplatný obsah
a skončil Failed. Po opravě druhého souboru jej retry naplánoval samostatně,
se stejnou politikou a ochranným poolem obou originálů.

Před opravou všechny tři regresní scénáře selhaly očekávanou kontrolou cíle:

| Politika | Nesprávné chování původní D2 |
| --- | --- |
| Skip | Požadoval `out/photos/same.png` místo `out/photos (2)/same.png` a přeskočil chybu jako kolizi. |
| Number | Vytvořil `out/photos/same (1).png` ve špatném kořeni. |
| Overwrite | Nahradil již dokončené `out/photos/same.png`; skutečně se změnil SHA-256 prvního výsledku. |

Všechny originály zůstaly beze změny; poškozen byl odvozený dřívější výsledek
v soukromé syntetické fixture. Červený běh i konkrétní před / po hashe jsou
zachované v [before-fix evidenci](evidence/image-converter-d2d/before-fix.json)
a [původním logu](evidence/image-converter-d2d/before-fix.log).
Nejde pouze o hypotézu nebo mock plánovače: probe provedl skutečnou lokální
konverzi a publikaci. Nikdy nepracoval s osobními fotografiemi.

Příčina: BatchPlan přiděloval labely při průchodu aktuální konverzní podmnožinou.
Při retry byl původní druhý `photos` nově prvním. ProtectedSources sice chránil
originály, ale neznal původní importní kořen ani přidělený výstupní label.

## Nejmenší bezpečná oprava

- UI-neutral ImageBatchRootMap je immutable datový namespace vytvořený enginem,
  nikoli sada otevřených handle nebo klientem volně editovatelných labelů.
  Obsahuje vazby normalizovaná importní cesta → scoped fyzická identita → label.
  Veřejné Roots zpřístupňují jen read-only cestu / label; interní identita zůstává
  uvnitř knihovny. Nevzniká nová služba, projekt ani závislost na UI.
- Nová úplná dávka používá dosavadní způsob přidělování labelů podle fyzických
  kořenů, včetně rezervace kolizních jmen. Protection-only soubory již žádné
  výstupní labely nepřidělují. Mapa vznikne po plánování všech konverzních vstupů,
  takže zahrnuje i obrázky, které později skončí Failed.
- Výsledek nese RootMap. Retry ji předá requestu společně s původními ImportRoot;
  původní mapa se znovu používá beze změny. Kořen se bezpečně připne a aktuální
  scoped ID se porovná s původním. Neznámý kořen / vyměněný adresář se odmítne
  před prvním zápisem, neobdrží náhradní label.
- Nevybrané kořeny zůstávají rezervované bez znovuotevírání jejich složek.
  Výběr, filtr, pořadí, odstranění jiné položky ani ochranná podmnožina tedy
  nemění jméno druhého kořene. RootMap je bez prostředků a nemění rušení /
  Dispose; všechny skutečné piny a streamy nadále vlastní aktuální BatchPlan.
- UI uchovává kontext s jednotlivými výsledky, nejen v jednom globálním
  posledním requestu. Uchová jej také po neúspěšném retry nebo při dočasném
  přepnutí na společný výstupní adresář. Tree retry bez společné mapy chyb
  odmítne se srozumitelným důvodem; nebude vytvářet nový namespace ze selection.

RootMap=null znamená novou samostatnou dávku, nikoli pokračování předchozí.
Pokud úplné plánování vůbec nevzniklo, není možné důvěryhodně vrátit jeho mapu.
Host pak musí použít dříve předaný kontext, nebo pro tree režim spustit novou
úplnou dávku. Běžné konstruktory, dosavadní vstupy a ostatní výstupní režimy
zůstávají dostupné. Kodek, publisher, TxF, Source IDs, ProtectedSources a C4
kvalifikace se nemění; oprava stojí před výpočtem cíle, nikoli v publikačním
fallbacku. Publikují se stále pouze kompletní výsledky.

## Nové testy

Osm knihovních scénářů a pět skutečných UI scénářů ověřuje:

- Přesný požadovaný i skutečný cíl druhého kořene pro Skip / Number / Overwrite,
  původní SHA-256 obou originálů a všech již existujících výsledků. Oprava vstupu
  má samostatnou novou baseline; nepředstíráme, že testem opravené bajty musí
  být shodné s původním záměrně poškozeným souborem.
- Zachování celého namespace po odstranění prvního řádku z pracovní / ochranné
  podmnožiny; pořadí vstupů a opakované neúspěšné retry labely neposouvají.
- Výměna adresáře za nový objekt se stejnou cestou je bezpečně odmítnuta.
  Neznámý třetí kořen nesmí proniknout do zamrazeného kontextu.
- Skutečný virtualizovaný UI seznam, filtr chyb, výběr pouze druhé chyby,
  odstranění první položky a neúspěšný mezikrok ve společném adresáři. UI test
  ověřuje předanou mapu i výslednou cestu / hashe, nikoli jen vzhled tlačítka.

## CSV / Excel — samostatné ověření a návrh

Skutečný Excel 16.0 build 20527 vyhodnotil korektně quoted `=1+1` na `2` při
běžném otevření i General importu. Při explicitním Text importu všech 34 sloupců
zachoval přesný řetězec bez vzorce. Probe má jen neškodnou aritmetiku, nový
prázdný soukromý proces, zakázaná makra / events / odkazy, uzavření bez uložení
a kontrolu SHA-256 CSV před / po. Není to důkaz univerzální bezpečnosti CSV.

[Samostatný technický návrh](IMAGE_CONVERTER_CSV_EXCEL_PROPOSAL.md) doporučuje
výchozí odmítnutí rizikových CSV polí bez změny jejich hodnot, raw export jen
výslovným opt-in a případný textově typovaný XLSX jako samostatně schvalovaný
rozsah. Produkční serializer v této etapě **nemění hodnoty ani CSV politiku**.
Nebyl potichu přidán apostrof, TAB, mezera nebo vzorec. Riziko při přímém otevření
CSV tedy zůstává otevřené do rozhodnutí o této politice; nevydává se za opravené.
Původní quoting / atomická publikace / ochrana souborů zůstávají zachované.

## Regrese, vlastní review a předání

```cmd
tests\RadimHub.Tests\run-image-batch-retry.cmd
```

Runner obsahuje celý původní D2 runner: Release build, C37, B119, service61,
UI47, C4, D1, D2 knihovnu a D2 UI; pak nové knihovní / UI D2d scénáře. Volitelný
Excel COM probe je oddělený příkaz s jasnou závislostí na místním Office.
Finální runner skončil s **367/367** úspěšnými testy; samostatný skutečný Excel
probe má **1/1**. Release build má 0 warnings / 0 errors.

| Skupina | Výsledek |
| --- | --- |
| C37 / B119 | 37/37 / 119/119 |
| service61 / UI47 | 61/61 / 47/47 |
| C4 / D1 | 21/21 / 29/29 |
| D2 knihovna / UI | 18/18 / 22/22 |
| D2d knihovna / UI | 8/8 / 5/5 |
| Skutečný Excel, oddělený probe | 1/1 |

Přijaté JSON, logy, SHA a fingerprinty zdrojů jsou v
[evidenci D2d](evidence/image-converter-d2d/README.md). Červený výchozí probe
je uchován odděleně od zeleného regresního běhu a není počítán jako úspěšný test.

Vlastní review se zaměřuje na mapu / identitu / label, životnost dat proti
handle, pořadí a podmnožiny, přepnutí režimu, zachování původních pool guardů,
nedotčený publisher, skutečné SHA baseline a oddělení CSV návrhu od implementace.
Main, Shell, Core, Contracts, Rozcestník, shared artwork a verze zůstávají
beze změny; Image Converter je stále 0.1.0. C4d, fyzické DPI a LGPL / nezávislý
native rebuild zůstávají otevřené. Fáze E se nezahajuje.
