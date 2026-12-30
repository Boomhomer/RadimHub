# RadimHub.PdfProcessing

## 0.2.0 – 2026-12-30

- Skládání obrázků a PDF do jednoho PDF nebo do samostatných PDF. Stránky PDF se kopírují beze změny, JPEG v RGB nebo šedé si ponechá původní data. Výsledek má limit 5 000 stran a 1 GB.
- Vytažení obrázků vložených v PDF: JPEG s původními daty, ostatní jako PNG. Opakovaný obrázek se v jednom PDF uloží jednou.
- Převod stránek také do PNG a jen pro zvolený rozsah stránek.

## 0.1.0 – 2026-12-26

První vydání knihovny pro převod PDF na obrázky, kterou používá Scribe.

- Vykreslení stránek knihovnou PDFium přímo v aplikaci včetně anotací a vyplněných polí formulářů. Obrázky JPEG ukládá `RadimHub.ImageProcessing`.
- Dávkový převod s průběhem, zrušením a výsledkem každého souboru. Chyba jednoho PDF nezastaví ostatní a nezanechá neúplný obrázek.
- Limity: PDF do 1 GB a 5 000 stran, stránka do 512 MiB v paměti, 36 až 1 200 DPI.
- PDF chráněná heslem se nepodporují.
