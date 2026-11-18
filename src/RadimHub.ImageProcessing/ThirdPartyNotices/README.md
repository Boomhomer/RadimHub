# Obrazový engine a jeho licence

RadimHub používá Magick.NET-Q8-x64 15.1.0 / Magick.NET.Core 15.1.0
(Apache-2.0) a ImageMagick 7.1.2-35. Native Windows x64 DLL pochází z
Magick.Native 2026.1101.825. Licence všech přibalených součástí nejsou pouze
Apache: zejména libheif/libde265 a další nativní komponenty mají LGPL podmínky.

Tento adresář obsahuje Apache licenci, úplný upstream Notice.txt (přidaný při
build/publish), AOM patentní licenci a inventuru přesných source commitů.
Tyto soubory musí být součástí distribuovaného výstupu.

Nativní Magick.Native-Q8-x64.dll zůstává samostatnou dynamicky načítanou
knihovnou. Není vázaná na podpis nebo hash v aplikačním loaderu a lze ji
nahradit kompatibilní upravenou verzí. Podmínky aplikace neomezují úpravy
LGPL komponent ani reverse engineering potřebný k ladění těchto úprav.
Toto ustanovení nemění licence ostatních částí aplikace.

K binární distribuci přiložit odpovídající zdrojový doprovod včetně
Magick.Native, ImageMagick, všech přilinkovaných knihoven a build podkladů.
Nástroj tools/RadimHub.ImageProcessing.SourceKit jej připravuje z neměnných
commitů, kontroluje archivní strukturu a zapisuje SHA-256. Zdrojový doprovod
má být poskytnut stejným příjemcům a stejným způsobem jako binární distribuce;
samotný tento Notice ani pouhý odkaz na aktuální upstream main jej nenahrazují.

Místní kandidát E2 obsahuje původní vendor DLL. E1b prakticky ověřila
relink s upraveným libheif a načtení výsledku v Shellu. Pro ostatní staticky
linkované LGPL komponenty nebyla provedena individuální zkouška náhrady.
V kandidátním balíku najdete postup v RELINK.md a distribuční checklist
v DISTRIBUCE.md. Úplné znění upstream attribution je v Magick.NET-15.1.0.txt.
Zdrojový kit a podmínky jeho předání podléhají schválení před distribucí.
