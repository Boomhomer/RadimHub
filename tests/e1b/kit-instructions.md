# Ověřovací kit Windows x64

Rozbalte ZIP do prázdného adresáře na NTFS. V kořeni jsou samostatné
statické knihovny v native/src/ImageMagick/Artifacts/lib, včetně libheif,
a konfigurované odpovídající zdroje v native/src. Originální archivy a jejich
manifest jsou v archives a phase-b-manifest.json. sha256.json identifikuje
všechny vstupy. Texty licencí jsou také ve zdrojích a ThirdPartyNotices.

Z kořene rozbaleného kitu v CMD (VS Community 2026 s C++ pro x64,
v145, Windows SDK 10, Git pro Windows):

    pushd native\src\ImageMagick\Dependencies\heif
    git -c core.autocrlf=false apply ..\..\..\..\..\libheif-handler.patch
    popd
    relink.cmd

Patch přidává čitelný název obrazového handleru do kontejneru AVIF. Místo
něj můžete upravit vlastní kopii libheif. Skript znovu přeloží libheif a
wrapper, přičemž použije zbývající knihovny ze sestavení. Výsledek je
native/src/Magick.Native/bin/ReleaseQ8/x64/Magick.Native-Q8-x64.dll.
V uzavřené kopii win-x64 publish adresáře nahraďte stejnojmennou DLL,
spusťte aplikaci a ověřte konverzi. Přesnou kvalifikaci a kontrolu hashe
načteného modulu popisuje IMAGE_CONVERTER_PHASE_E1B.md v RadimHubu.
