# Heritage (Archivist)

Modul vznikal pod názvem Archivist. Identifikátor modulu, složka dat a formáty souborů ho používají dál, proto zůstávají platné dřívější profily i zálohy.

## 1.0.0 – 2026-12-20

První produkční vydání. Heritage je nativní nástupce samostatné aplikace PostcardCollector 1.7.0, bez WebView a bez nové databáze.

- Katalogy pohlednic, fotografií a dokumentů v JSON se schématem, atomickým ukládáním, kontrolou vnější změny a ochranou rozepsaných úprav.
- Import exportu PostcardCollectoru 1.7.0 s rozborem předem, karanténou a doloženým výsledkem. Zdrojový soubor se nemění.
- Galerie se stránkováním, náhledy, hledáním a kombinovatelnými filtry; editor pěti typů záznamů, kolekce, Wishlist, štítky, slovník míst a hromadné úpravy.
- Původní obrázky zůstávají ve vlastní složce uživatele: prohlížeč, líc a rub, vytvoření záznamů z obrázků, diagnostika a bezpečné sjednocení názvů se žurnálem.
- Statistiky, mapa OpenStreetMap s polohou a směrem snímku, tisk štítků a záznamů.
- Katalogy jsou komponentou Backup V2. Originály má samostatná verzovaná záloha médií s ověřením SHA-256 a obnovou do nové složky, i společně s katalogy.

### Známá omezení

- V síťovém úložišti nelze zaručit, že se přečtený objekt do konce zálohy nezměnil. Taková záloha je úplná, ale neoznačí se jako ověřená; obsah potvrdí samostatné Ověřit úložiště. Skutečný NAS nebyl vyzkoušen.
- Důkladná záloha drží otevřené nejvýše 60 000 objektů. Při větším počtu se dokončí, ale obsah se neoznačí jako ověřený.
- Export zpět do formátu 1.7.0 je jen v nástroji příkazové řádky. Tisk nebyl fyzicky přeměřen.
