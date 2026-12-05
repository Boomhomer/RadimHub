# Knihovny katalogu XML a jejich licence

Katalog XML Feed Exploreru (`RadimHub.XmlFeeds`) distribuuje tyto knihovny třetích stran. Verze odpovídají
`packages.lock.json`. Licenční texty pocházejí z upstream repozitářů uvedených verzí a musí být součástí
distribuovaného výstupu.

| Součást | Verze | Soubory ve výstupu | Licence | Podklad |
|---|---|---|---|---|
| Microsoft.Data.Sqlite, Microsoft.Data.Sqlite.Core | 10.0.15 | `Microsoft.Data.Sqlite.dll` | MIT | `Microsoft.Data.Sqlite-10.0.15-LICENSE.txt` (dotnet/efcore, tag v10.0.15) |
| SQLitePCLRaw.core, .provider.e_sqlite3, .bundle_e_sqlite3 (`batteries_v2`), .lib.e_sqlite3 | 2.1.13 | `SQLitePCLRaw.core.dll`, `SQLitePCLRaw.provider.e_sqlite3.dll`, `SQLitePCLRaw.batteries_v2.dll`, `e_sqlite3.dll` (packaging) | Apache-2.0, Copyright 2014-2024 SourceGear, LLC | `SQLitePCLRaw-2.1.13-LICENSE.txt`, `SQLitePCLRaw-2.1.13-NOTICE.txt` (ericsink/SQLitePCL.raw, větev maint_21 verze 2.1.13, shodné s tagem v2.1.12) |
| SQLite (nativní `e_sqlite3.dll`) | 3.53.3 | `e_sqlite3.dll` | Public domain | `SQLite-3.53.3-PUBLIC-DOMAIN.txt` (sqlite.org/copyright.html) |
| SharpZipLib | 1.4.2 | `ICSharpCode.SharpZipLib.dll` | MIT, Copyright © 2000-2018 SharpZipLib Contributors (LICENSE tagu v1.4.2) | `SharpZipLib-1.4.2-LICENSE.txt` (icsharpcode/SharpZipLib, tag v1.4.2) |

NOTICE SQLitePCL.raw obsahuje i licence SQLCipher a OpenSSL. Ty se týkají jiných variant balíčku; RadimHub používá
variantu `e_sqlite3` bez SQLCipher a OpenSSL. Soubor je přesto přiložen beze změny.

Verzi SQLite vrací `select sqlite_version()` nad `e_sqlite3.dll` z publikovaného výstupu. Při změně verze balíčků
je nutné podklady aktualizovat.
