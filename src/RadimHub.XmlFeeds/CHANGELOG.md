# RadimHub.XmlFeeds

## 0.4.0 – 2026-12-05

Katalog v15 přidává značku revize pro bezpečnou obnovu. Migrace v14 → v15 je
jednosměrná a předchází jí ověřená ochranná kopie, starší vydání katalog v15
odmítnou bez zápisu. Přibyla transakční aplikace obnovy s kontrolou revize,
návrat z ochranné kopie v jedné transakci a logické čtení konfigurace pro zálohu.
Distribuce obsahuje licenční upozornění SQLite, SQLitePCLRaw,
Microsoft.Data.Sqlite a SharpZipLib (`ThirdPartyNotices`).

## 0.3.0 – 2026-12-02

Katalog v12 přidává výchozí pole záruky. Aktualizační pokusy ukládají
bezpečné diagnostické kódy, fázi a typ výjimky. Přenosné konfigurace
podporují předponu a příponu při zachování pravidel ochrany adres.
Porovnávání a obohacování zpřesňují práci s důkazy produktových parametrů.

## 0.2.0 – 2026-12-01

Katalog v11 ukládá strukturované parametry v rámci ověřených generací.
Přidána příprava výchozího schématu, JSON mapovacích profilů v3 a čtení
pojmenovaných parametrů v detailu, analytice, obohacování a exportu.

## 0.1.0 – 2026-11-27

První verze katalogu feedů pro .NET 10. Zahrnuje SQLite knihovnu, skupiny a priority zdrojů, konfigurační JSON, DPAPI úložiště, akvizici lokálních, síťových a HTTP zdrojů, ZIP/GZIP, ověření ve workeru a publikaci snapshotů podle SHA-256. [API a omezení](../../docs/XML_FEED_EXPLORER_PHASE_B.md)
