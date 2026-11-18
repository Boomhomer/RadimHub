# Evidence C4 — dostupná část, C4d otevřená

Základ: schválený návrh `cbd18a05c8460b443ed4e881e025bbc6f7694b10`.
Windows x64 / .NET 10.0.13, 17. listopadu 2026, pouze syntetické fixture.
**Tato evidence není schválení obecné síťové podpory ani dokončení C4.**

- `c4-final-validation.log`: locked restore, Release build, C37, B119,
  service61, UI47 a C4 21. Script vrátil skutečný exit code 0.
- `batch-regression.json`, `image-regression.json`: raw regrese C37 a B119.
- `c4-framework-dependent.json`: raw C4 21, native alternativy, skutečný SMB
  loopback a negativní no-replace kvalifikace (1/10/1 winner/collision/denied).
  Proto nejsou v tomto běhu pozitivní remote výstupy ani SMB zátěž.
- `c4-self-contained.json`, `c4-self-contained.log`: raw C4 21 z publikovaného
  EXE, vlastní runtime a PATH pouze System32. No-replace probe 1/11/0 zde prošel,
  následovaly pozitivní loopback výstupy, kolize enginu a 2 000/2 000 zátěž.
  Skutečný exit code 0.
- `c4-publish.log`: win-x64 self-contained publish, skutečný exit code 0.
- `source-sha256.json`: 46 vstupů sestavení, SHA-256 po CRLF → LF. Zahrnuje
  knihovnu, adaptér/modul, oba obrazové testy, solution/build props a fixture B.

Transport je doložen FileRemoteProtocolInfo: Protocol 131072, verze 3.1.1,
LOOPBACK flag. Použité UNC, dočasné mapování, více procesů a hash/decode kontroly
jsou skutečné. **Neproběhl** vzdálený server/VM, druhý stroj, NAS/Samba, skutečný
výpadek sítě ani ztráta serverové odpovědi při živé SMB publikaci.

`injected-lost-reply-*` a `injected-uncertain-owned-temp` jsou jasně označené
injekce. Ověřují rozhodnutí neuklízet/neopakovat; neověřují fyzické odpojení.
Nejistý temp zůstane zachovaný v okamžiku aserce. Až následný testovací vlastník
odstraní svůj celý soukromý strom; to není cleanup produkčního publisheru.
Native alternativy pracují s úmyslně nebezpečnými kandidáty pouze ve fixture.
Nepřijatý běžný replace/ReplaceFile nahradil source alias, originální source
bajty zůstaly zachované; produkční engine tyto postupy nepoužívá.

Veřejný engine nemá kvalifikovaný remote profil a vzdálené batch operace
odmítá. Interní lab scope není veřejný opt-in ani povolení podle typu serveru.
Nejsou změněny Shell/Core/Contracts/moduly/artwork/build props ani verze.
LGPL native rebuild zůstává neověřený; změněný DLL hash z B jej nenahrazuje.
Detaily a zbývající práce: [report C4](../../IMAGE_ENGINE_PHASE_C4.md).
