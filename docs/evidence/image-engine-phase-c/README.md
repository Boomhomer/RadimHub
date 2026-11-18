# Přijaté důkazy fáze C

Syntetické fixture, Windows x64 / .NET 10.0.13, 2026-11-17.
Základ `477750abb57b058b8c6bac7172cffd362158db0f`. Produkční komponenty zůstávají
na svých verzích; nic nepochází z osobních fotografií.

- `batch-framework-dependent.json`: poslední C běh 37/37, konkrétní source
  hashe před/po, kolize 12 současných dávek, native Running → Canceled,
  transakční rollback a měření 2 000 skutečných souborů.
- `batch-self-contained.json`: stejné testy 37/37 z win-x64 self-contained
  publish; metadata potvrzují vlastní runtime a PATH pouze System32.
- `image-processing-regression.json`: 119/119 regresí společné knihovny B.
- `validation.log`: celý původní locked restore/Release + C 37 + B 119 +
  service 61 + interaktivní UI 47; skutečný návratový kód scriptu 0.
- `final-build.log`, `final-batch.log`: závěrečný locked restore/build a C37
  po zpřísnění kontroly case-sensitive předků a doplnění lifecycle assertion.
- `publish.log`, `self-contained.log`: publish a poslední publikovaný C37 běh,
  oba skutečný návratový kód 0.
- `source-sha256.json`: 40 vstupů sestavení, SHA-256 po normalizaci CRLF → LF;
  zahrnuje library, modul, oba obrazové testy a sdílenou fixture B. Hash slouží
  k přiřazení zdrojů k této evidenci, nikoli jako application loader lock.

Testy používají skutečné hardlinky/symlinky/junction a ACL. Win32 112 se
injektuje do owned výstupu či hranice flush/commit; nejde o zaplnění disku.
Zátěž používá 2 000 malých samostatných souborů, ne 2 000 velkých fotografií.
Timeout při native bráně není ukončení operace: JSON odděluje stav před a po
skutečném návratu. Pro opaque kodek se neslibuje konstantní cancel latence.

Native balíček se v C nemění. LGPL companion a omezení nezávislého rebuildu
zůstávají podle [distribučního dokumentu](../../IMAGE_PROCESSING_DISTRIBUTION.md).
Test nahrazeného DLL s jiným hashem z B **není native rebuild**; C to nijak
nepřeklasifikuje. Další platformní podmínkou explicitního overwrite je dostupné
TxF bez nebezpečného fallbacku, podrobně v [reportu C](../../IMAGE_ENGINE_PHASE_C.md).
