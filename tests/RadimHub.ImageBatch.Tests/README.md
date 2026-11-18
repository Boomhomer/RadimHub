# Dávkový engine — testy C1/C2/C3 a C4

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

## C4 — dostupné implementační a loopback testy

```bat
tests\RadimHub.ImageBatch.Tests\run-phase-c4.cmd
dotnet run --project tests/RadimHub.ImageBatch.Tests -c Release -- --c4
```

První příkaz provede všechny regrese a následně nové scénáře C4. Druhý spustí
jen C4. Vyžaduje již funkční SMB loopback administrativní share pro TEMP drive
pod aktuálním účtem. Runner sám nezapíná server, nevytváří share, nemění ACL
serveru, firewall ani credentials. Vytváří pouze vlastní GUID fixture a vlastní
nepersistentní mapování do jejího kořene; uklidí pouze toto písmeno. Pokud
server není dostupný, test neprohlásí úspěšnou SMB kvalifikaci.

Testy zaznamenávají skutečný protokol/LOOPBACK flag, nativní závody více procesů,
UNC/mapped dedup a konkrétní povolení či odmítnutí remote no-replace v daném
lab běhu. Není to certifikace NAS nebo vzdáleného serveru. Case/full native
rename experimenty běží výhradně v soukromém kořeni; test zkráceného jména má
také vlastní řízený cwd. Native ReplaceFile/replace counterexamples nikdy
nepoužívá produkční publisher.

Injekce ztracené odpovědi je jasně označený unit fault, ne skutečné odpojení
SMB. Ponechaný nejistý temp se před fixture teardown ověří; následný vlastník
testu smí odstranit svou celou fixture, nikoli produkční sweep.
Výsledky C4 jsou pod `TestResults/image-batch-c4`; přijatá evidence pod
`docs/evidence/image-engine-phase-c4`. Chybějící vzdálené/výpadkové testy
uvádí [report C4](../../docs/IMAGE_ENGINE_PHASE_C4.md). C4d zůstává otevřená.
