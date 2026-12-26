# RadimHub.PdfProcessing

## 0.1.0 – 2026-12-26

První vydání knihovny pro převod PDF na obrázky, kterou používá Scribe.

- Vykreslení stránek knihovnou PDFium přímo v aplikaci včetně anotací a vyplněných polí formulářů. Obrázky JPEG ukládá `RadimHub.ImageProcessing`.
- Dávkový převod s průběhem, zrušením a výsledkem každého souboru. Chyba jednoho PDF nezastaví ostatní a nezanechá neúplný obrázek.
- Limity: PDF do 1 GB a 5 000 stran, stránka do 512 MiB v paměti, 36 až 1 200 DPI.
- PDF chráněná heslem se nepodporují.
