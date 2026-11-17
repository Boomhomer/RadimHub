# Dávkový engine — testy C1/C2/C3

Windows x64, místní NTFS, .NET 10 desktop runtime; žádné osobní fotografie.
Testy vytvářejí vlastní dočasné stromy, skutečné hardlinky, symlinky a junction.
Symlinky vyžadují oprávnění systému / Developer Mode; neúspěch se vykáže jako
FAIL, nikoli skrytý skip. TxF overwrite se testuje skutečně, bez emulace.

Z kořene repozitáře v cmd.exe:

```bat
tests\RadimHub.ImageBatch.Tests\run-phase-c.cmd
```

Script provede locked restore, Release build, dávkové testy včetně 2 000
samostatných souborů, regresi B, původní service testy a skutečné UI regrese
stávajícího produktu. Poslední krok potřebuje interaktivní Windows relaci.
Samostatně: `dotnet run --project tests/RadimHub.ImageBatch.Tests -c Release`.
Návratový kód je nenulový při kterékoli chybě. JSON s konkrétními hashi,
počty kolizí, stavem před/po native návratu a měřením zátěže vzniká pod
`TestResults/image-batch`. Přijaté důkazy jsou v `docs/evidence/image-engine-phase-c`.

Testy native read/encode a output write používají řízené brány uvnitř skutečné
operace, nikoli falešný hotový Task. Veškeré brány se uvolňují v finally.
Timeout testu se nesmí zaměnit za mechanismus cancel produkční práce.
Win32 112 (disk full) se injektuje do vlastního temp zápisu/flush/commit boundary;
systémový disk se nezaplňuje. ACL odmítnutí zápisu je skutečné a obnovuje se
v finally. Cleanup fixture odstraní junction uzly bez průchodu do jejich cílů.
