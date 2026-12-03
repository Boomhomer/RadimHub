# RadimHub.XmlWorker

## 0.4.0 – 2026-12-03

- Analýza a indexace sestavují přehled největších délek hodnot v jednotkách UTF-16.
- Worker vrací strukturovanou diagnostiku prvního překročení limitu při Stop.
  Při Omit dopočítá délku bez hromadění nadlimitního textu a předá evidenci vynechání.
- Worker se dodává s odpovídajícím hostitelem a vlastním runtime v podsložce `XmlWorker`.

## 0.3.0 – 2026-12-02

Přibalená verze mapovacího enginu podporuje předponu, příponu,
převod roků na měsíce a souhrn vnořených diagnostik.

## 0.2.0 – 2026-12-01

Izolovaný worker podporuje typované kolekce produktových parametrů při
mapování a indexaci. Dosavadní požadavky zůstávají čitelné.

## 0.1.0 – 2026-11-27

První verze izolovaného Windows x64 procesu s protokolem RHB1. Nad standardním vstupem volá schválený XML engine a posílá omezený náhled kořene a souhrn validace. [Životní cyklus a protokol](../../docs/XML_FEED_EXPLORER_PHASE_B.md)
