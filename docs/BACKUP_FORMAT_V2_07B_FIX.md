
# SPB-V2-07B-FIX • interní opravy

Schváleno společným zadáním 21A8BA254723D5B3B8ADC2EA04AB047FCE725D9DA081237392C5B7903B3BD1DE. Výchozí SHA 07A dee51f3c37943342b4cdcf4a9accc466ad73b0ed, ověřený [checkpoint RO](BACKUP_FORMAT_V2_07B_RO.md) a6cb646c860571afb2cfbd7ee74a4dd9e6fced90 se shodným originem a čistým stromem, main 9cb6c0d. Lokální G07 odpovídá hash v 07A. P-06 a CAL-R07/R09 beze změny. Pouze interní enginy, testy a dokumentace, bez aktivace UI, skutečných profilů, síťových cílů, migrace uživatele, vydání, verzí, merge, 08 a current. Brána po 7 blocích je cílené nezávislé review.

## BFX-1 • inventura a předpoklady

| ID a vlastník | Zjištěný kontrakt a požadovaná bezpečná větev | Sonda a brána |
|---|---|---|
| G07-F01 Backup | CaptureManagedAsync → rezervace → PublishV2Async → RecordAsync. RecoverCaptureAsync používá Occupied podle jména, DecideManagedAsync ztrácí bound. Před Save ověřit konkrétní závazek, plán i společný součet, jinak ponechat důkazy. | ReturnProbe, dva plány a hraniční součet před plánováním |
| G07-F02 a OBS02 Backup | RecordAsync vyžaduje now ≥ started. Při rozporu izolovat prokázanou publikaci i sequence, nepřepisovat čas. Zkontrolovat rozsah retry, hold a tolerance. | ClockProbe a nové procesy před recovery |
| Q04-F03, OBS01/03 Backup | DecideManagedAsync vyžaduje stejnou revizi. RecordAsync vždy přepisuje progress. Oddělit historické ověření, nejistotu chránit. Pouze BoundedArchive může doložit rozpočtový limit. | Q04-R3, LateProgress a dvě kategorie limitů před rozhodováním |
| Q05-F01 a G07-F03 Restore | QualificationWorkspace.Create(parent, forbidden) skutečně přijímá dobrovolný seznam, RequireTarget neověřuje link count. Dispose nesmí zasáhnout cizí metadata. Vyžadovat povinné kořeny, při nejistotě zbytek ponechat. | Q05-W1–6, Links a izolovaný roundtrip před kvalifikací |
| Adaptéry Restore + moduly | MemoryPath vyžaduje doložené umístění celého zápisu. Nedoložené nebo víceobjektové cíle nepřipojit. | Audit Pathfinder a Prism, samostatná brána před změnou povolení |
| Integrace | Zachovat V1, automatiku mimo veřejné cesty, neměnit formát archivu ani validaci již přijatých formátů. | BFX-7 a nezávislé review |

Vstup zapisujících cest drží PrivateBackupDirectory, LockIndex nad automatic.lock a engine.EnterLocalBackup. LoadIndex ověřuje migrační intent, commit, identitu a digest. Save pod revizí zapisuje nový soubor a nahrazuje předchozí stav. Číslování vzniká jedině v rezervaci. Vedlejší důkazy intent, complete a staging řeší publikaci mezi zápisy. VerifiedLease znovu váže soubor na důkaz. Retence navíc vyžaduje ochranu, coverage a ověření fyzického objektu, přenos má samostatný stav.

## Stav předání

### BFX-1 • reprodukováno před opravami

Výstup artifacts/spb-v2-07b-fix. V original jsou nezměněné zdroje a logy z artifacts/review-spb-v2-gate07, kontrolní součty v original.csv. V harness se liší pouze výběr scénářů a názvy projektů g1–g4. Zachovaná očekávání. SDK 10.0.405 Windows x64, TEMP/TMP i test root pod tmp. Příkazy v runs.txt, lokální definice v probe.ps1 (host nepovoluje přímé načtení ps1, příkazy spuštěny v relaci PowerShell). SHA-256 soupisu logů baseline.csv E68C2A3A64B2C9AB8BDE82FC256FCC8E1178E4CE4BD230951B1325AA687A6BEC.

Všech pět procesů exit 0 znamená úspěšnou reprodukci chyb. Původní stav není PASS.

- g1.log po návratu hodin třikrát Uncertain, revize 4, pending 1, jeden soubor, žádný záznam. Kontrola při 1 600 B pojme 1 338 B.
- g2.log po přemístění rezervace 1 B místo 669, druhá capture Verified, pozdní přijetí 1 338 B proti 1 050. Při zámku zůstalo 669 B. Links změnil ReadOnly vnějšího syntetického sentinelu na Normal při stejném obsahu.
- g3.log s připnutými syntetickými délkami druhého plánu 34 359 738 656 proti 34 359 738 368 B. Fyzicky pouze malé soubory.
- g4.log po 40 dnech záznam sekvence 1 vymazal čtyři novější chyby a potřebu rozhodnutí, posunul Verified na dobu kontroly.
- Q.log po změně revize dvakrát NeedsDecision a trvale držených 674 B. W1 a W2 přijaly chráněný adresář při prázdném seznamu a aliasu, sentinel zůstal obsahově stejný. W3–W6 ukázaly mimo jiné přijetí hardlinku. Další krok BFX-2.
