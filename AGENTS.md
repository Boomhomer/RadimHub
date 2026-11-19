# Pracovní prostředí RadimHubu

- Při tvorbě každého modulu dodržuj [designový standard modulů](docs/MODULE_DESIGN_GUIDELINES.md) včetně povinné vizuální kontroly před dokončením.

- Jediným pracovním kořenem je aktuální kořen existujícího Git repozitáře RadimHub, ověřený pomocí `git rev-parse --show-toplevel`. Repozitář může být na různých počítačích umístěn v různých adresářích. Bez výslovného souhlasu nevytvářej další klony, worktree ani paralelní pracovní kopie. Všechny buildy a pracovní artefakty ukládej do existujících ignorovaných adresářů uvnitř aktuálního repozitáře.
- Build výstupy, lokální kandidáty a neregenerovatelné pracovní artefakty ukládej do vhodných podsložek `artifacts/`. Git musí tento adresář ignorovat.
- Při každém požadavku na sestavení aplikace pro místní testování aktualizuj celé sestavení Release pro Windows x64 v `artifacts/current/`. Uživatel vždy spouští `artifacts/current/RadimHub.Shell.exe`.
- Duplicitní kopie projektu a velké archivy vytvářej pouze při konkrétní potřebě.
- Po každé vývojové fázi ukliď nepotřebné regenerovatelné výstupy.
- Před mazáním ověř vlastníka a účel dat, skutečnou cestu včetně případných přesměrování a zda jsou data nahraditelná.
