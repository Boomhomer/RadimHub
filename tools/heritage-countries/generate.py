"""Regenerates the country list of Heritage (src/Modules/Archivist/Archivist.Data/CountryCatalog.cs) from Unicode CLDR.

Usage, from the root of the repository:
    python tools/heritage-countries/generate.py <cldr-json folder> [CLDR version]
The folder is a checkout or a download of https://github.com/unicode-org/cldr-json at the tag of the version. Only
cldr-json/cldr-localenames-full/main/{cs,en}/territories.json are read. The list between the markers is replaced;
the rest of the file stays. Licence of the data: Unicode License v3, see UNICODE-LICENSE.txt beside the catalogue.
"""
import json, os, re, sys

# Two-letter CLDR territories that are no officially assigned ISO 3166-1 alpha-2 code.
NOT_ISO = {"AC", "CP", "DG", "EA", "EU", "EZ", "IC", "QO", "TA", "UN", "XA", "XB", "XK", "ZZ"}
TARGET = os.path.join("src", "Modules", "Archivist", "Archivist.Data", "CountryCatalog.cs")
START, END = "    // <cldr>", "    // </cldr>"

def names(folder, locale):
    path = os.path.join(folder, "cldr-json", "cldr-localenames-full", "main", locale, "territories.json")
    with open(path, encoding="utf-8") as file:
        return json.load(file)["main"][locale]["localeDisplayNames"]["territories"]

def main():
    folder, version = sys.argv[1], (sys.argv[2] if len(sys.argv) > 2 else "")
    cs, en = names(folder, "cs"), names(folder, "en")
    codes = sorted(c for c in cs if re.fullmatch("[A-Z]{2}", c) and c not in NOT_ISO)
    if len(codes) != 249: sys.exit(f"expected 249 ISO 3166-1 alpha-2 codes, found {len(codes)}")
    quote = lambda text: '"' + text.replace("\\", "\\\\").replace('"', '\\"') + '"'
    lines = [START + (f" CLDR {version}" if version else "")] + [f"        new({quote(c)}, {quote(cs[c])}, {quote(en[c])})," for c in codes] + [END]
    with open(TARGET, encoding="utf-8") as file: text = file.read()
    begin, end = text.index(START), text.index(END) + len(END)
    with open(TARGET, "w", encoding="utf-8", newline="\n") as file: file.write(text[:begin] + "\n".join(lines) + text[end:])
    print(len(codes), "countries")

main()
