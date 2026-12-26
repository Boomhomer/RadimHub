"""Mockup of the Scribe main screen and its proposed artwork (PDF-A). Writes the SVG motifs and one HTML page per theme."""
import os
OUT = os.path.dirname(os.path.abspath(__file__))
# line, body1, body2, key1, key2, back, backline, recess, accent
PALETTES = {
    "a-dark": ("#A8F0C6", "#2E9460", "#1B5540", "#7BE5A8", "#3CCB7F", "#1F4344", "#4F8F78", "#17363B", "#3CCB7F"),
    "a-light": ("#0F6238", "#DDF5E7", "#A5E3BF", "#3CCB7F", "#1C8A52", "#E1F6EA", "#86B79C", "#FFFFFF", "#167A46"),
    "b-dark": ("#EBD3AE", "#8E6C42", "#54412F", "#E2BF8D", "#C99B5F", "#3C3A3B", "#8A785F", "#2D2E35", "#C99B5F"),
    "b-light": ("#6B4A1F", "#F6ECDC", "#E3CBA4", "#C99B5F", "#946A2E", "#F8F0E3", "#B8A283", "#FFFFFF", "#85602A"),
    "c-dark": ("#E3C8FF", "#7E4CB8", "#432A6B", "#CDA3F9", "#B57CF2", "#332F55", "#7F68A8", "#282845", "#B57CF2"),
    "c-light": ("#5B2596", "#F1E6FC", "#D3B5F3", "#B57CF2", "#7A35C2", "#F4ECFC", "#AF95CB", "#FFFFFF", "#7A35C2"),
}

def motif(key, compact=False):
    line, body1, body2, key1, key2, back, backline, recess, _ = PALETTES[key]
    ink = f'stroke-linecap="round" stroke-linejoin="round"'
    rear = "" if compact else f'''
<rect x="24" y="8.5" width="21" height="16.5" rx="2" fill="{back}" stroke="{backline}" stroke-width=".9"/>
<path d="M26 22.5l5.5-6 4 4 2.5-2.5 5 4.5z" fill="{backline}" {ink}/><circle cx="39.6" cy="13" r="1.7" fill="{backline}"/>
<path d="M37 25v3.5l2 2h5" fill="none" stroke="{backline}" stroke-width=".8" {ink}/><circle cx="45.2" cy="30.5" r="1.2" fill="{back}" stroke="{backline}" stroke-width=".8"/>'''
    text = "" if compact else f'<path d="M10.5 15h7M10.5 19h12M10.5 23h9" stroke="{line}" stroke-width="1.1" {ink}/>'
    w = 1.9 if compact else 1.25
    box = "0 0 40 40" if compact else "0 0 52 40"
    gid = key + ("c" if compact else "h")
    return f'''<svg xmlns="http://www.w3.org/2000/svg" viewBox="{box}"><defs>
<linearGradient id="{gid}b" x1="0" y1="0" x2=".45" y2="1"><stop offset="0" stop-color="{body1}"/><stop offset="1" stop-color="{body2}"/></linearGradient>
<linearGradient id="{gid}k" x1="0" y1="0" x2="1" y2="1"><stop offset="0" stop-color="{key1}"/><stop offset="1" stop-color="{key2}"/></linearGradient></defs>{rear}
<path d="M8 4h13l7 7v23a2 2 0 0 1-2 2H8a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z" fill="url(#{gid}b)" stroke="{line}" stroke-width="{w}" {ink}/>
<path d="M21 4v5a2 2 0 0 0 2 2h5z" fill="{recess}" stroke="{line}" stroke-width="{w}" {ink}/>{text}
<path d="M10.5 31.5c2.5-3 4 1.5 6.5-.8" fill="none" stroke="{line}" stroke-width="{w}" {ink}/>
<path d="M17 30.7l2.2-6.6L31.6 14.4a2 2 0 0 1 2.8.3l1.6 2a2 2 0 0 1-.3 2.8L23.4 29.3z" fill="url(#{gid}k)" stroke="{line}" stroke-width="{w}" {ink}/>
<path d="M17 30.7l4.3-3.9" stroke="{recess if "dark" in key else line}" stroke-width="{w * .8}" {ink}/></svg>'''

TOKENS = {"dark": ("#0B1220", "#111B2E", "#17243D", "#2A3B5C", "#F3F5FF", "#AFBBD3", "#EF4444", "#0B1220"),
          "light": ("#F4F6FC", "#FFFFFF", "#ECF0FA", "#BDC8DC", "#18243A", "#52617C", "#B42318", "#FFFFFF")}
ROWS = [("lednice-EL-2041.pdf", "1", "Hotovo", "1 obrázek", "ok"), ("mycka-DW-88.pdf", "1", "Hotovo", "1 obrázek", "ok"),
        ("pracka-WM-700.pdf", "3", "Převádí se", "stránka 2 ze 3", "run"), ("trouba-OV-12.pdf", "1", "Čeká", "", ""),
        ("smlouva-heslo.pdf", "–", "Chyba", "PDF je chráněné heslem", "err"), ("televize-QX-55.pdf", "1", "Čeká", "", "")]

def page(theme):
    canvas, panel, raised, border, text, muted, error, on = TOKENS[theme]
    key = "a-" + theme; accent = PALETTES[key][-1]
    rows = "".join(f'<div class="row {c}"><span>{n}</span><span class=num>{p}</span><span class=st>{s}</span><span class=mu>{d}</span></div>' for n, p, s, d, c in ROWS)
    field = lambda label, value, kind="": f'<label>{label}</label><div class="field {kind}">{value}</div>'
    variants = "".join(f'<div class=var><div class=art>{motif(k + "-" + theme)}</div><div class=sm>{motif(k + "-" + theme, True)}</div><b>{t}</b></div>'
                       for k, t in (("a", "A · smaragdová"), ("b", "B · inkoust a pergamen")))
    return f'''<!doctype html><meta charset=utf-8><style>
*{{box-sizing:border-box}}body{{margin:0;width:1280px;height:920px;background:{canvas};color:{text};font:13px "Segoe UI","Noto Sans","DejaVu Sans",sans-serif;display:grid;grid-template-columns:232px 1fr;grid-template-rows:800px 120px}}
.side{{background:{panel};border-right:1px solid {border};padding:14px;position:relative}}.brand{{height:186px;text-align:center}}.brand svg{{height:112px}}.brand h1{{font-size:18px;margin:8px 0 0}}.brand p{{margin:2px;color:{muted};font-size:12px}}
label{{display:block;margin:12px 0 5px;color:{muted};font-size:12px}}.field{{height:36px;border:1px solid {border};border-radius:6px;background:{raised};padding:0 12px;display:flex;align-items:center;justify-content:space-between}}.drop:after{{content:"▾";color:{muted}}}
.btn{{height:36px;border:1px solid {border};border-radius:6px;background:{raised};padding:0 16px;display:inline-flex;align-items:center}}.pri{{background:{accent};border-color:{accent};color:{on};font-weight:600}}
.main{{padding:22px 26px;position:relative;overflow:hidden}}h2{{margin:0 0 14px;font-size:19px}}.bar{{display:flex;gap:8px}}.out{{display:flex;align-items:center;justify-content:space-between;margin:16px 0;color:{muted}}}.out b{{color:{text};font-weight:400}}
.row{{display:grid;grid-template-columns:1fr 90px 130px 260px;height:40px;align-items:center;padding:0 14px;border-bottom:1px solid {border}}}.head{{color:{muted};font-size:12px;height:32px}}.list{{background:{panel};border:1px solid {border};border-radius:8px}}.list .row:last-child{{border:0}}.mu{{color:{muted}}}
.run{{background:{raised};box-shadow:inset 3px 0 {accent}}}.run .st{{color:{accent}}}.ok .st:before{{content:"✓ "}}.err .st,.err .mu{{color:{error}}}.err .st:before{{content:"! "}}
.prog{{margin-top:16px;height:6px;border-radius:3px;background:{raised}}}.prog i{{display:block;height:6px;border-radius:3px;width:42%;background:{accent}}}.main>svg{{position:absolute;right:-30px;bottom:-34px;width:420px;opacity:.16}}
.strip{{grid-column:1/3;border-top:1px solid {border};background:{canvas};display:flex;align-items:center;gap:60px;padding:0 26px}}.var{{display:flex;align-items:center;gap:16px}}.art svg{{height:84px}}.sm svg{{height:34px}}
</style><div class=side><div class=brand>{motif(key)}<h1>Scribe</h1><p>PDF na obrázky</p></div>
{field("Profil", "Energetické štítky", "drop")}{field("Rozlišení (DPI)", "200")}{field("Kvalita JPEG", "90")}<label>Názvy</label><div class=mu>stitek.jpg, stitek_2.jpg, …</div>
<div class=btn style="position:absolute;left:14px;right:14px;bottom:14px;justify-content:center">Uložit jako profil…</div></div>
<div class=main>{motif(key)}<h2>Soubory PDF</h2><div class=bar><div class=btn>Přidat ▾</div><div class="btn pri">Převést</div><div class=btn>Zrušit</div><div class=btn>Otevřít výstup</div></div>
<div class=out><span>Výstup: <b>D:\\Štítky\\Scribe_2026-12-26_08-15-00</b></span><div class=btn>Změnit…</div></div>
<div class=list><div class="row head"><span>Soubor</span><span>Stránky</span><span>Stav</span><span>Podrobnosti</span></div>{rows}</div>
<div class=prog><i></i></div><p class=mu>Převádí se 3. soubor z 6 · 1 chyba, ostatní pokračují</p></div>
<div class=strip><span class=mu>Návrh motivu</span>{variants}</div>'''

for k in PALETTES:
    open(os.path.join(OUT, f"scribe-hero-{k}.svg"), "w", encoding="utf8").write(motif(k))
    open(os.path.join(OUT, f"scribe-compact-{k}.svg"), "w", encoding="utf8").write(motif(k, True))
for t in TOKENS: open(f"/tmp/mock-{t}.html", "w", encoding="utf8").write(page(t))
