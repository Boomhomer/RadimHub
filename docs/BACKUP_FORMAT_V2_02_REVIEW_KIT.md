# Backup Format V2 – podklady pro nezávislé review

Autor provedl cílenou vlastní kontrolu 02P. Nezávislé review a schválení uživatele jsou samostatné kroky. [Dokument etapy a úplná matice důkazů](BACKUP_FORMAT_V2_02.md#02p--konsolidace-důkazů-a-rozhodovací-brána)

## Revize a rozsah

Větev `feature/backup-v2`, výchozí revize `50ec0dca0f12f8ad7a5607d8d0ca66fde1f31cee`. Koncová revize je commit 02P obsahující tento soubor. Lze ji ověřit příkazem `git log -1 --format=%H -- docs/BACKUP_FORMAT_V2_02_REVIEW_KIT.md` a porovnat s `git ls-remote --heads origin refs/heads/feature/backup-v2`.

| Commit | Rozsah review |
|---|---|
| `7dbaf98` | Přesné ohraničení Deflate, CRC a jeden ZIP index. |
| `01036d6` | Hraniční a deterministické malé mutace. |
| `43d3371` | Publikace a nezávislé potvrzení kopie. |
| `58693e6` | Veřejné adaptéry a CAL-R07. |
| `08f1c9a` | Kandidát, plán, kapacita a CAL-R09. |
| `d753df5` | Procesové fault injection, žurnál a zotavení. |
| `6b971d1` | Roadmapa a aktivační brány 03–08. |
| 02P | Závěrečné důkazy a rozhodovací matice. |

`git diff --stat 50ec0dc..HEAD` ukáže izolovaný prototyp, harness i dokumentaci. Zkontrolovat také prázdný `git diff --name-only 9cb6c0d..HEAD -- src AGENTS.md`.

## Tvrzení k nezávislému ověření

1. **ZIP a integrita.** Projít [preflight](../prototypes/BackupV2/ZipPreflight.cs), [dekodér](../prototypes/BackupV2/DeflateMember.cs), [verifikaci](../prototypes/BackupV2/Container.cs) a [hraniční zkoušky](../prototypes/BackupV2/BoundaryChecks.cs). Prověřit shodu lokálních a centrálních hlaviček, těsné hranice, aritmetiku, přesný konec vůči `RemainingInput`, odmítnutí přebytečných bajtů a CRC při validním SHA. SHA a CRC chrání integritu, původ manifestu neověřují.
2. **Lokální publikace.** Zkontrolovat [Win32 handle](../prototypes/BackupV2/WindowsHandle.cs), [publikační kontrakt](../prototypes/BackupV2/Publication.cs) a [failpointy](../prototypes/BackupV2/PublicationChecks.cs). Nejdůležitější jsou nepřepsání existujícího cíle, stabilita identity a cesty, nesmazání cizích dat a rozlišitelnost selhání od stavu s platným receipt. Posoudit, kde produkce potřebuje trvalý receipt, silnější ACL a stálou vazbu na adresářový handle.
3. **Kompatibilita.** [Harness](../prototypes/BackupV2.Compatibility/Program.cs) čte skutečné V1 a validuje původní verze Prismu a Calendaru po přenosu. Ověřit hranici mezi touto zkouškou a budoucím přímým mostem do produkčního registru, CAL-R07 pro nečitelný workspace a schvalování volného textu XML. Úplná doménová integrace náleží 03–05.
4. **Předání důkazů obnově.** [Diskový kandidát](../prototypes/BackupV2/DiskCandidate.cs), [plán](../prototypes/BackupV2/RestoreModel.cs) a [procesové scénáře](../prototypes/BackupV2/RecoveryChecks.cs) mají doložit, že změna revize nebo rozhodnutí zneplatní potvrzení, opt-out nepřečte chybný cíl a nejednoznačné recovery nepokračuje v nebezpečném zápisu. Vysoký dopad mají identita ochranné kopie, mezistav mezi přejmenováními, ztracený žurnál a neúspěšný rollback.
5. **Rozhodovací brány.** Prověřit volbu jediného omezeného ZIP profilu a SharpZipLib 1.4.2, produktové limity, způsob ochrany při zápisu, oddělení od Singularity a odklad NAS a živé obnovy za skutečné aktivační brány. [Návrh etap](BACKUP_FORMAT_V2_02.md#02o--technická-roadmapa-produkčních-etap-0308)

## Reprodukce

Z kořene ověřeného checkoutu ve Windows x64, SDK 10.0.404 / runtime 10.0.15. Windows zkoušky reparse bodu vyžadují možnost vytvořit symbolický odkaz. Výstupy patří pouze do ignorovaného `artifacts/spb-v2-02/`. Sledujte návratový kód každého spuštění.

```powershell
dotnet build prototypes/BackupV2/BackupV2.csproj -c Release --artifacts-path artifacts/spb-v2-02/build -v quiet
$prototypeDll = 'artifacts/spb-v2-02/build/bin/BackupV2/release/BackupV2.dll'
foreach ($scenario in @('roundtrip','backend','security','boundaries','publication','candidates','recovery')) {
    dotnet $prototypeDll $scenario
    if ($LASTEXITCODE -ne 0) { throw "Scenario failed: $scenario" }
}
dotnet build prototypes/BackupV2.Compatibility/BackupV2.Compatibility.csproj -c Release --artifacts-path artifacts/spb-v2-02/compat-build -v quiet
dotnet artifacts/spb-v2-02/compat-build/bin/BackupV2.Compatibility/release/BackupV2.Compatibility.dll
```

Doplňkové režimy `bench small`, `bench entries` a `bench large` se spouštějí sériově. Pro velký běh nejdřív ověřte lokální pevné NTFS a alespoň 12 GiB skutečně volného místa. Program hlídá strop 10 GiB. NAS, FAT32, výpadek napájení a živé uživatelské prostředky do této reprodukce nepatří. Naměřené hodnoty, rozdíl historické a aktuální cesty a lokální protokoly jsou uvedeny v 02P. Na jiném počítači je nutné nové sestavení, Git nepřenáší protokoly z `artifacts/`.
