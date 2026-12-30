"""Synthetic PDFs of the PDF-A probe. No real labels. Needs reportlab, pikepdf and the DejaVu Sans font.
Usage: python make_fixtures.py [output directory]"""
import io, os, sys
import pikepdf
from pikepdf import Array, Dictionary, Name, String
from reportlab.lib.colors import CMYKColor, HexColor, black, white
from reportlab.lib.pagesizes import A4
from reportlab.lib.units import mm
from reportlab.pdfbase import pdfmetrics
from reportlab.pdfbase.ttfonts import TTFont
from reportlab.pdfgen import canvas

OUT = sys.argv[1] if len(sys.argv) > 1 else os.path.dirname(os.path.abspath(__file__))
FONTS = "/usr/share/fonts/truetype/dejavu/"
pdfmetrics.registerFont(TTFont("Sans", FONTS + "DejaVuSans.ttf"))
pdfmetrics.registerFont(TTFont("SansBold", FONTS + "DejaVuSans-Bold.ttf"))
CLASSES = ["00A651", "50B848", "BFD730", "FFF200", "FDB913", "F37021", "ED1C24"]

def new(size):
    buffer = io.BytesIO()
    return buffer, canvas.Canvas(buffer, pagesize=size, invariant=1)

def label(c, note):
    """An invented label in the size of a usual energy label, with small text and saturated colours."""
    w, h = 96 * mm, 192 * mm
    c.setFillColor(HexColor("#003399")); c.rect(0, h - 22 * mm, w, 22 * mm, stroke=0, fill=1)
    c.setFillColor(white); c.setFont("SansBold", 20); c.drawString(6 * mm, h - 14 * mm, "ZKUŠEBNÍ ŠTÍTEK")
    c.setFillColor(black); c.setFont("Sans", 9); c.drawString(6 * mm, h - 29 * mm, "Výrobce: Příklad s.r.o."); c.drawRightString(w - 6 * mm, h - 29 * mm, note)
    for i, color in enumerate(CLASSES):
        y = h - (42 + 11 * i) * mm
        c.setFillColor(HexColor("#" + color)); c.rect(6 * mm, y, (26 + 6 * i) * mm, 9 * mm, stroke=0, fill=1)
        c.setFillColor(black); c.setFont("SansBold", 16); c.drawString(8 * mm, y + 2.4 * mm, "ABCDEFG"[i])
    c.setFont("SansBold", 34); c.drawCentredString(w / 2, 52 * mm, "123"); c.setFont("Sans", 11); c.drawCentredString(w / 2, 45 * mm, "kWh/1000h")
    c.setLineWidth(.25); c.line(6 * mm, 40 * mm, w - 6 * mm, 40 * mm)
    c.setFont("Sans", 6); c.drawString(6 * mm, 34 * mm, "Příliš žluťoučký kůň úpěl ďábelské ódy, 6 bodů")
    c.setFont("Sans", 4); c.drawString(6 * mm, 30 * mm, "Drobný text 4 body: 2019/2013, 220-240 V~, 50/60 Hz, ěščřžýáíé")
    for x in range(21):
        for y in range(21):
            if (x * 7 + y * 13 + x * y) % 3 == 0: c.rect((6 + x * .8) * mm, (8 + y * .8) * mm, .8 * mm, .8 * mm, stroke=0, fill=1)
    c.showPage()

def write(name, data):
    with open(os.path.join(OUT, name), "wb") as f: f.write(data)

def save(c, buffer):
    c.save(); return buffer.getvalue()

b, c = new((96 * mm, 192 * mm))
for page in range(1, 4): label(c, f"strana {page}")
LABEL = save(c, b); write("stitek.pdf", LABEL)
b, c = new((96 * mm, 192 * mm)); label(c, "jiný soubor"); write("stitek_2.pdf", save(c, b))

# Twenty A4 pages: a red square marks the visual top left before rotation; page n is rotated by (n - 1) * 90 degrees.
b, c = new(A4)
for page in range(1, 21):
    c.setFillColor(HexColor("#FF0000")); c.rect(0, A4[1] - 40 * mm, 40 * mm, 40 * mm, stroke=0, fill=1)
    c.setFillColor(black); c.setFont("SansBold", 60); c.drawCentredString(A4[0] / 2, A4[1] / 2, str(page)); c.showPage()
twenty = pikepdf.open(io.BytesIO(save(c, b)))
for i, page in enumerate(twenty.pages): page.obj.Rotate = i % 4 * 90
twenty.save(os.path.join(OUT, "dvacet-stran.pdf"), deterministic_id=True)

# Left: CMYK primaries. Right: a half transparent green rectangle over black and over the paper.
b, c = new((100 * mm, 100 * mm))
for i, color in enumerate([(1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 1, 0), (0, 0, 0, 1)]):
    c.setFillColor(CMYKColor(*color)); c.rect(0, (75 - 25 * i) * mm, 25 * mm, 25 * mm, stroke=0, fill=1)
c.setFillColor(black); c.rect(50 * mm, 50 * mm, 50 * mm, 50 * mm, stroke=0, fill=1)
c.setFillColor(HexColor("#00FF00")); c.setFillAlpha(.5); c.rect(50 * mm, 25 * mm, 50 * mm, 50 * mm, stroke=0, fill=1)
c.showPage(); write("cmyk-pruhlednost.pdf", save(c, b))

def blank(size=(200, 200)):
    b, c = new(size); c.setFont("Sans", 8); c.drawString(10, 10, "podklad"); c.showPage()
    return pikepdf.open(io.BytesIO(save(c, b)))

def store(pdf, name, **options):
    pdf.save(os.path.join(OUT, name), deterministic_id="encryption" not in options, **options)

def appearance(pdf, content, w, h, resources=None):
    form = pdf.make_stream(content); form.Type = Name.XObject; form.Subtype = Name.Form
    form.BBox = Array([0, 0, w, h]); form.Resources = resources or Dictionary()
    return pdf.make_indirect(form)

# A square annotation: solid magenta, 80 x 80 points in the middle.
pdf = blank()
pdf.pages[0].Annots = Array([pdf.make_indirect(Dictionary(Type=Name.Annot, Subtype=Name.Square, Rect=Array([60, 60, 140, 140]), F=4,
    AP=Dictionary(N=appearance(pdf, b"1 0 1 rg 0 0 80 80 re f", 80, 80))))])
store(pdf, "anotace.pdf")

# Filled text fields: the upper one has an appearance stream, the lower one relies on NeedAppearances.
pdf = blank()
helv = pdf.make_indirect(Dictionary(Type=Name.Font, Subtype=Name.Type1, BaseFont=Name.Helvetica, Encoding=Name.WinAnsiEncoding))
def field(name, rect, **extra):
    return pdf.make_indirect(Dictionary(Type=Name.Annot, Subtype=Name.Widget, FT=Name.Tx, T=String(name), V=String("HODNOTA"),
        DA=String("/Helv 24 Tf 0 g"), Rect=Array(rect), F=4, P=pdf.pages[0].obj, **extra))
first = field("s_podobou", [20, 120, 180, 160], AP=Dictionary(N=appearance(pdf, b"/Tx BMC q BT /Helv 24 Tf 0 g 4 10 Td (HODNOTA) Tj ET Q EMC",
    160, 40, Dictionary(Font=Dictionary(Helv=helv)))))
second = field("bez_podoby", [20, 50, 180, 90])
pdf.pages[0].Annots = Array([first, second])
pdf.Root.AcroForm = Dictionary(Fields=Array([first, second]), NeedAppearances=True, DA=String("/Helv 24 Tf 0 g"), DR=Dictionary(Font=Dictionary(Helv=helv)))
store(pdf, "formular.pdf")

# Other field types without stored appearances, with actions and scripts on the document, the page and the fields.
pdf = blank((200, 400))
def script(code): return Dictionary(S=Name.JavaScript, JS=String(code))
def widget(name, y, **extra):
    options = dict(Type=Name.Annot, Subtype=Name.Widget, T=String(name), DA=String("/Helv 18 Tf 0 g"), Rect=Array([20, y, 180, y + 34]), F=4,
        P=pdf.pages[0].obj, MK=Dictionary(BC=Array([0]), CA=String("4")), BS=Dictionary(W=2, S=Name.S))
    return pdf.make_indirect(Dictionary(**(options | extra)))
choices = Array([String("Prvni"), String("Druhy")])
fields = [
    widget("zaskrtnuti", 340, FT=Name.Btn, V=Name.Yes, AS=Name.Yes, DA=String("/ZaDb 18 Tf 0 g")),
    widget("prepinac", 300, FT=Name.Btn, Ff=1 << 15, V=Name.Yes, AS=Name.Yes, DA=String("/ZaDb 18 Tf 0 g")),
    widget("tlacitko", 260, FT=Name.Btn, Ff=1 << 16, MK=Dictionary(BC=Array([0]), CA=String("Tlacitko")), A=script("app.alert('x')")),
    widget("rozbaleni", 220, FT=Name.Ch, Ff=1 << 17, Opt=choices, V=String("Druhy")),
    widget("seznam", 180, FT=Name.Ch, Opt=choices, V=String("Prvni"), I=Array([0])),
    widget("viceradku", 140, FT=Name.Tx, Ff=1 << 12, V=String("Radek 1\rRadek 2"), DA=String("/Helv 0 Tf 0 g")),
    widget("heslo", 100, FT=Name.Tx, Ff=1 << 13, V=String("tajne")),
    widget("vypocet", 60, FT=Name.Tx, V=String("12,5"), AA=Dictionary(F=script("AFNumber_Format(2,0,0,0,'',true)"), C=script("event.value=1"), PO=script("1"))),
    widget("podpis", 20, FT=Name.Sig)]
pdf.pages[0].Annots = Array(fields)
pdf.pages[0].obj.AA = Dictionary(O=Dictionary(S=Name.Named, N=Name.NextPage))
pdf.Root.OpenAction = script("app.setTimeOut('1', 10)")
zadb = pdf.make_indirect(Dictionary(Type=Name.Font, Subtype=Name.Type1, BaseFont=Name.ZapfDingbats))
helv = pdf.make_indirect(Dictionary(Type=Name.Font, Subtype=Name.Type1, BaseFont=Name.Helvetica, Encoding=Name.WinAnsiEncoding))
pdf.Root.AcroForm = Dictionary(Fields=Array(fields), CO=Array([fields[7]]), NeedAppearances=True, DA=String("/Helv 18 Tf 0 g"),
    DR=Dictionary(Font=Dictionary(Helv=helv, ZaDb=zadb)))
store(pdf, "formular-druhy.pdf")

store(pikepdf.open(io.BytesIO(LABEL)), "heslo.pdf", encryption=pikepdf.Encryption(user="tajne", owner="vlastnik", R=6))
store(pikepdf.open(io.BytesIO(LABEL)), "jen-omezeni.pdf", encryption=pikepdf.Encryption(user="", owner="vlastnik", R=6))
b, c = new((14400, 14400)); c.setFont("Sans", 400); c.drawString(400, 7000, "200 palců"); c.showPage(); write("nadmerna.pdf", save(c, b))
write("poskozeny.pdf", LABEL[: len(LABEL) // 10])
write("prazdny.pdf", b"")
write("neni-pdf.pdf", b"\x89PNG\r\n\x1a\n" + bytes(200))

# Stored images on two pages: a photo used twice, the same photo with other pixels in a form object, a picture with
# transparency, a CMYK photo and an icon below the usual size limit.
from PIL import Image, ImageDraw
from reportlab.lib.utils import ImageReader
def photo(color, mode="RGB", size=(320, 240)):
    image = Image.new("RGB", size, color); d = ImageDraw.Draw(image); d.rectangle((0, 0, 79, 59), fill="#FF0000")
    data = io.BytesIO(); image.convert(mode).save(data, "JPEG", quality=92); data.seek(0); return data
clear = Image.new("RGBA", (200, 150), (0, 0, 255, 255)); ImageDraw.Draw(clear).rectangle((0, 0, 99, 149), fill=(0, 0, 0, 0))
b, c = new(A4)
rl = lambda data: ImageReader(data)
blue = rl(photo("#003399"))
c.drawImage(blue, 50, 500, 320, 240); c.drawImage(rl(clear), 50, 300, 200, 150, mask="auto")
c.drawImage(rl(Image.new("RGB", (24, 24), "#00FF00")), 400, 700, 24, 24); c.showPage()
c.drawImage(blue, 50, 500, 160, 120)
c.beginForm("vnorena"); c.drawImage(rl(photo("#009933")), 0, 0, 320, 240); c.endForm()
c.saveState(); c.translate(50, 200); c.doForm("vnorena"); c.restoreState()
c.drawImage(rl(photo("#993300", "CMYK")), 300, 500, 160, 120); c.showPage()
write("obrazky.pdf", save(c, b))
