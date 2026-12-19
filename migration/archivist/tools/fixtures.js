// AR-01: deterministic synthetic fixtures for the PostcardCollector 1.7.0 contract.
// No real catalogue data. Usage: node fixtures.js            -> rewrites ../fixtures
//                              node fixtures.js volume N out.json
"use strict";
const fs = require("fs");
const path = require("path");

const T0 = "2024-03-01T08:00:00.000Z";
const T1 = "2025-11-20T18:45:30.125Z";

function location(over = {}) {
  return { label: null, countryCode: null, region: null, city: null, latitude: null, longitude: null, accuracy: null, ...over };
}

function page(id, pageLabel, pageOrder, imageSlot, image = {}) {
  return { id, pageLabel, pageOrder, imageSlot, image: "", imageKey: "", imageThumbKey: "", fileName: "", ...image };
}

function main(label, pages) {
  return { id: "main-document", componentType: "mainDocument", label, order: 0, pages };
}

const frontBack = (a, b) => [page("image-front", a, 0, "imageFront"), page("image-back", b, 1, "imageBack")];

function image(side, id, relativePath, original) {
  const file = relativePath ? relativePath.split("/").pop() : "";
  const key = relativePath || original ? `${id}_${side.toLowerCase()}` : "";
  return {
    [`image${side}`]: "", [`image${side}Key`]: key, [`image${side}FileName`]: file,
    [`image${side}OriginalName`]: original || null, [`image${side}RelativePath`]: relativePath || "",
    [`image${side}ThumbKey`]: key ? `${key}-thumb` : ""
  };
}

// Field order follows normalizePostcardData of the reference application.
// viewFov 30 and viewRange 0 without a heading: 1.7.0 turns null into these on the first import or reload.
function record(id, over = {}) {
  const { front = "", back = "", frontOriginal = null, backOriginal = null, ...rest } = over;
  return {
    id, title: "", city: "", germanName: "", country: "", year: "", category: "",
    documentType: "postcard", documentDetails: {}, components: [main("Pohlednice", frontBack("Obrazová strana", "Adresní strana"))],
    tags: [], label: null, ...image("Front", id, front, frontOriginal), ...image("Back", id, back, backOriginal),
    needsFileLink: false, wishlist: false, wishlistNote: "", wishlistSourceUrl: "", location: location(),
    viewHeading: null, viewFov: 30, viewRange: 0, hasStamp: false, isFilled: false, isPostmarked: false,
    notes: "", isPosted: null, sentDate: null, createdAt: T0, updatedAt: T0, ...rest
  };
}

const printSettings = {
  version: 1,
  labels: { labelWmm: 48.5, labelHmm: 25.4, cols: 4, rows: 11, gapXmm: 1, gapYmm: 0, offsetXmm: 2.5, offsetYmm: 0, paddingMm: 3, showCutMarks: false, showDottedGuide: true },
  typography: { id: { sizePt: 13, weight: 700, lineHeight: 1.15 }, city: { sizePt: 11, weight: 600, lineHeight: 1.2 }, de: { sizePt: 9, weight: 400, lineHeight: 1.2 } }
};

function typical() {
  return {
    postcards: [
      record("P000001", {
        title: "Vzorov – náměstí", city: "Vzorov", germanName: "Musterstadt", country: "Vzorová země", year: "cca 1912",
        category: "pre1945", tags: ["náměstí", "kostel", "Litografie"], label: { status: "printed", printedAt: T1 },
        front: "1912/P000001_Vzorov_pre1945_front.jpg", frontOriginal: "sken 001.jpg",
        back: "1912/P000001_Vzorov_pre1945_back.jpg", backOriginal: "sken 002.jpg",
        location: location({ label: "Náměstí", city: "Vzorov", countryCode: "Vzorová země", latitude: 50.1234567, longitude: 14.7654321 }),
        viewHeading: 271, viewFov: 75, viewRange: 1200, hasStamp: true, isFilled: true, isPostmarked: true,
        notes: "První řádek\nDruhý řádek „uvozovky“ a <b>značky</b> & znak", isPosted: true, sentDate: "1912-07-04", updatedAt: T1
      }),
      record("P000002", {
        title: "Dopis z Příkladova", city: "Příkladov", country: "Vzorová země", year: "1938", category: "pre1945", documentType: "letter",
        documentDetails: { sender: "Odesílatel A", recipient: "Příjemce B", sentFrom: "Příkladov", sentDate: "1938-05-01", messageText: "Text\nna dvou řádcích", pageCount: "3", envelopeIncluded: true, backNote: "",
          photographerOrStudio: "skrytý údaj jiného typu" },
        components: [
          main("Dopis", [page("page-1", "Strana 1", 0, "imageFront"), page("page-2", "Strana 2", 1, "imageBack"),
            page("page-3", "Strana 3", 2, "", { imageKey: "P000002_main-document_page-3", imageThumbKey: "P000002_main-document_page-3-thumb", fileName: "dopis strana 3.jpg" })]),
          { id: "envelope-1", componentType: "envelope", label: "Obálka 1", order: 1, pages: [
            page("front", "Přední strana obálky", 0, "", { imageKey: "P000002_envelope-1_front", imageThumbKey: "P000002_envelope-1_front-thumb", fileName: "obalka.jpg" }),
            page("back", "Zadní strana obálky", 1, "")] }
        ],
        front: "dopisy/P000002_front.png", back: "dopisy/P000002_back.png", isPosted: true
      }),
      record("P000003", {
        title: "Portrét", documentType: "photograph", category: "communist", year: "1960",
        documentDetails: { photographerOrStudio: "Ateliér Vzor", photoPlace: "Vzorov", technique: "", originality: "original", sceneDescription: "Skupina", depictedPeople: "Osoba 1, Osoba 2", backNote: "věnování" },
        components: [main("Fotografie", frontBack("Líc", "Rub")),
          { id: "detailScan-1", componentType: "detailScan", label: "Detail scan 1", order: 1, pages: [page("detail", "Detail scan", 0, "")] }],
        front: "foto/Žluťoučký kůň – 📷.webp", location: location({ latitude: -33.5, longitude: -70.25 })
      }),
      record("P000004", {
        title: "Faktura č. 12", documentType: "invoice", category: "other", year: "1925",
        documentDetails: { issuerCompany: "Firma Vzor a syn", recipient: "Odběratel", invoiceNumber: "12/1925", issueDate: "1925-02-03", dueDate: "", currency: "Kč", amountText: "1.250,-", subject: "Zboží", paymentStatus: "paid", companyStamp: true, companySignature: false },
        components: [main("Faktura", [page("page-1", "Strana 1", 0, "imageFront"), page("page-2", "Strana 2", 1, "imageBack")])],
        front: "faktury/P000004_front.tif"
      }),
      record("P000005", {
        title: "Korespondenční lístek", documentType: "correspondenceCard", city: "Příkladov", country: "Vzorová země", category: "post1989", year: "1991",
        documentDetails: { sender: "A", recipient: "B", sentFrom: "", sentDate: "", messageText: "" },
        components: [main("Korespondenční lístek", frontBack("Přední strana", "Zadní strana")),
          { id: "postalReceipt-1", componentType: "postalReceipt", label: "Podací lístek 1", order: 1, pages: [page("page-1", "Strana 1", 0, "")] }],
        isPosted: false
      }),
      record("P000007", {
        title: "Hledaná pohlednice", city: "Vzorov", country: "Vzorová země", category: "pre1945", tags: ["náměstí"],
        wishlist: true, wishlistNote: "Nabídka na burze", wishlistSourceUrl: "https://example.org/nabidka?id=1&x=2"
      })
    ],
    collections: [
      { id: "col_00000000-0000-4000-8000-000000000001", code: "S0001", name: "Vzorov", description: "Ruční pořadí", createdAt: 1709280000000, updatedAt: 1732128330125, coverPostcardId: "P000007", postcardIds: ["P000007", "P000001"] },
      { id: "col_00000000-0000-4000-8000-000000000002", code: "S0003", name: "Prázdná", description: "", createdAt: 1709280000000, updatedAt: 1709280000000, coverPostcardId: null, postcardIds: [] }
    ],
    tagStyles: { "náměstí": { color: "#1b7f79", textColor: "#ffffff", borderColor: null, textShadowColor: null, icon: "⛪" }, "nepoužitý": { color: "#abc", textColor: null, borderColor: null, textShadowColor: null, icon: "" } },
    meta: { postalStatusMigrated: true, nextCollectionCodeNumber: 4 },
    projectSettings: { version: 1 },
    printSettings,
    placeDictionary: { version: 1, items: [{ id: "place_1_a", cz: "Vzorov", de: "Musterstadt", aliases: ["Vzorow", "Vzorov u Příkladova"] }], ignoredWarnings: ["typo:vzorov|vzorow"] }
  };
}

// Old export: a bare array; also the shape of "Export výběru" (postcards_filtered.json).
function legacy() {
  return [
    { id: "PC-12", title: "Starší záznam", city: "Vzorov", country: "Vzorová země", year: "1905", category: "pre1945", tags: "náměstí, kostel ,, ", imageFrontFileName: "stary.jpg", hasStamp: "true", isPosted: 1 },
    { id: "P000003", title: "Bez součástí", location: { latitude: "50,5", longitude: " 14.25 " }, viewHeading: "-90" },
    { title: "Bez ID" }
  ];
}

function edge() {
  return {
    futureSection: { keep: ["me", 1.0] },
    postcards: [
      record("P000001", { title: "První se stejným ID", futureField: { nested: [1, null, "ž"] }, location: location({ latitude: 91, longitude: 14, what3words: "a.b.c" }) }),
      record("P000001", { title: "Druhý se stejným ID" }),
      { ...record("x"), id: 42, title: "Číselné ID" },
      { ...record("x"), id: undefined, title: "Chybějící ID" },
      record("P000002", { title: "Kolize s generovaným ID" }),
      record("P000010", { title: "Číselný rok", year: 1912, notes: 5 }),
      record("P000011", { title: "Neznámý typ", documentType: "blueprint", documentDetails: { scale: "1:100" }, category: "interwar" }),
      record("P000012", { title: "Neznámá součást a doplňky", documentType: "letter", components: [
        { ...main("Vlastní název", [page("page-1", "Titul", 5, "imageBack", { scanDpi: 600 })]), extra: true },
        { id: "seal-1", componentType: "waxSeal", label: "Pečeť", order: 7, pages: [page("p", "Líc", 0, "")] },
        { id: "attachment-1", componentType: "attachment", label: "Příloha 1", order: 2, pages: [] }] }),
      record("P000013", { title: "Null úhel a dosah", viewHeading: 45, viewFov: null, viewRange: null }),
      (({ viewFov, viewRange, ...rest }) => rest)(record("P000014", { title: "Chybějící úhel a dosah", viewHeading: 45 })),
      record("P000015", { title: "Klíč konceptu A", imageFrontKey: "-imageFront", imageFrontThumbKey: "-imageFront-thumb", imageFrontFileName: "a.jpg" }),
      record("P000016", { title: "Klíč konceptu B", imageFrontKey: "-imageFront", imageFrontThumbKey: "-imageFront-thumb", imageFrontFileName: "b.jpg" }),
      record("P000017", { title: "Vložený obrázek", imageFront: "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==" }),
      record("P000018", { title: "NFC é × NFD e\u0301, \ud83d\udc68\u200d\ud83d\udc69\u200d\ud83d\udc67, \u202eRTL", city: "Pr\u030Ciklad", tags: ["Ulice", "ulice", " ulice ", "a,b"], front: "nfd/Pr\u030Ciklad.jpg" }),
      record("P000019", { title: "Únik z kořene", front: "../../tajne/soubor.jpg", back: "C:\\Windows\\win.ini" }),
      record("P000020", { title: "Stejný soubor dvakrát", front: "dup/a.jpg", back: "dup/a.jpg", hasFrontImage: true }),
      record("P000021", { title: "Nebezpečný odkaz", wishlist: "true", wishlistSourceUrl: "javascript:alert(1)", isPosted: false, sentDate: "" }),
      record("P000022", { title: "Faktura starší", documentType: "invoice", documentDetails: { issuer: "Původní vystavitel" } }),
      null,
      "text"
    ],
    collections: [
      { id: "col_a", code: "S0001", name: "Cizí odkazy", description: "", createdAt: 1, updatedAt: 2, coverPostcardId: "P999999", postcardIds: ["P999999", "P000010", "P000010", 42], color: "#fff" },
      { id: "col_a", code: "S12345", name: "Stejné ID kolekce", description: "", createdAt: "2024", updatedAt: null, coverPostcardId: null, postcardIds: ["P000002"] }
    ],
    tagStyles: { Ulice: { color: "red", customProp: 1 } },
    meta: { postalStatusMigrated: false, nextCollectionCodeNumber: 2, futureMeta: "x" },
    projectSettings: { version: 1, futureSetting: true },
    printSettings: { version: 2, labels: { ...printSettings.labels, future: 1, cols: "4" }, typography: { id: { sizePt: 13, weight: 650, lineHeight: 1 } } },
    placeDictionary: { version: 1, items: [{ id: "place_1", cz: "Vzorov", de: "", aliases: [], note: "bez němčiny" }, { id: "place_2", cz: "Příkladov", de: "Beispielstadt", aliases: ["Příkladov", "Beispiel"], note: "doplněk" }], ignoredWarnings: [], future: 1 }
  };
}

// Odd values in every field that 1.7.0 normalizes, with valid unique IDs. Qualifies the C# model of its losses.
function normalization() {
  const part = (id, componentType, over = {}) => ({ id, componentType, label: "", pages: [], ...over });
  return {
    postcards: [
      record("P000001", { year: 1912, notes: null, title: false, documentType: " letter ", tags: [1, " a ", "", null, true, "a"], viewHeading: -90, viewFov: "200", viewRange: "x", hasStamp: 1, isFilled: "1", isPostmarked: "yes", wishlist: "true", isPosted: "0", sentDate: "  " }),
      record("P000002", { viewHeading: "725.5", viewFov: 10, viewRange: 9000, isPosted: "true", sentDate: " 1912-01-01 ", tags: "x, y ,,z", label: "printed", location: { label: 5, latitude: " 50,25 ", longitude: "x", accuracy: "10", extra: 1 }, createdAt: 5 }),
      record("P000003", { documentType: "invoice", documentDetails: { issuer: " Firma ", issuerCompany: "  ", big: 9007199254740992, small: 0.1 }, components: [
        null, "text", part("", "envelope", { order: "3" }), part(" sc ", "detailScan", { label: " Sken ", order: 1, pages: [null, { id: " p ", pageOrder: "7", imageSlot: 5, note: "ž" }, {}] }),
        { componentType: "mainDocument", label: "Jiný", order: 9, custom: 1, pages: [{ id: "a", pageLabel: "x", pageOrder: 4 }, null, { imageKey: "k" }, {}] }, part("second-main", "mainDocument", { order: 2 })] }),
      record("P000004", { documentType: "photograph", components: "none", documentDetails: ["list"], tags: {}, location: null, viewHeading: "", viewFov: "", viewRange: null, label: { status: "printed", extra: 1 } }),
      record("P000005", { documentType: "correspondenceCard", components: [], imageFrontKey: " ", imageBackKey: "k", imageBackOriginalName: "  ", imageFrontRelativePath: " a/b.jpg ", imageFrontThumbKey: 4 }),
      record("P000006", { imageBack: "data:image/png;base64,AA==", imageBackKey: "old", imageFront: "https://example.org/a.jpg", viewHeading: 360, isPosted: 1, unknown: { a: 1 } }),
      { id: "jen-id" }
    ],
    collections: [
      { id: " c1 ", code: " s0007 ", name: "  ", description: 5, createdAt: 10, updatedAt: null, coverPostcardId: " P000001 ", postcardIds: [" P000001 ", "P000001", "P000002", null, {}] },
      { id: "c2", code: "S0000", name: " X ", createdAt: 1.5, updatedAt: 3, coverPostcardId: "P000003", postcardIds: ["P000001"] },
      { id: "c3", code: "bad", name: "Y", createdAt: 1, updatedAt: 2, postcardIds: "P000001" }
    ],
    tagStyles: { a: { any: [1, "x"] } },
    meta: { nextCollectionCodeNumber: "5", other: null },
    projectSettings: { version: 9, keep: true },
    printSettings: { labels: { labelWmm: "60", labelHmm: -1, cols: 2.5, rows: 0, gapXmm: -2, gapYmm: "1,5", offsetXmm: null, offsetYmm: "", paddingMm: 0, showCutMarks: "false", showDottedGuide: false }, typography: { id: { sizePt: "12", weight: 600.4, lineHeight: 0 }, city: 5 } },
    placeDictionary: { items: [{ id: " x ", cz: " Nové   Město ", de: "Neustadt", aliases: ["nove mesto", "Novák", "novak", 5, " "] }, { id: "y", cz: "A", de: "B", aliases: "b, c ,C, d" }, { id: "z", cz: "bez" }, 5], ignoredWarnings: [" w ", "w", "", 3] }
  };
}

// verdict: ok = may be joined with the connected folder; reject = never touches the disk.
const paths = [
  ["1912/P000001_front.jpg", "ok"], ["1912\\P000001_front.jpg", "ok"], ["Žluťoučký kůň – 📷.webp", "ok"], ["nfd/Pr\u030Ciklad.jpg", "ok"],
  ["a b/c d.jpg", "ok"], ["..foo/bar..jpg", "ok"], ["./a.jpg", "ok"], ["a//b.jpg", "ok"], ["COM10.jpg", "ok"],
  ["", "reject"], ["../a.jpg", "reject"], ["a/../../b.jpg", "reject"], ["a/..", "reject"], ["/etc/a.jpg", "reject"], ["\\a.jpg", "reject"],
  ["C:/a.jpg", "reject"], ["C:a.jpg", "reject"], ["\\\\server\\share\\a.jpg", "reject"], ["\\\\?\\C:\\a.jpg", "reject"], ["//server/share/a.jpg", "reject"],
  ["a.jpg:stream", "reject"], ["NUL", "reject"], ["con.jpg", "reject"], ["x/COM1.jpg", "reject"], ["LPT¹.jpg", "reject"],
  ["a.jpg.", "reject"], ["a.jpg ", "reject"], ["a ./b.jpg", "reject"], ["a\u0000.jpg", "reject"], ["a?.jpg", "reject"], ["a*.jpg", "reject"],
  ["img:a.jpg", "reject"], ["https://example.org/a.jpg", "reject"]
].map(([value, verdict]) => ({ value, verdict }));

function volume(count) {
  const data = typical();
  const base = data.postcards;
  data.postcards = Array.from({ length: count }, (_, i) => {
    const id = `P${String(i + 1).padStart(6, "0")}`;
    const copy = JSON.parse(JSON.stringify(base[i % base.length]).replaceAll(base[i % base.length].id, id));
    copy.title += ` ${i}`;
    copy.city = `Vzorov ${i % 400}`;
    return copy;
  });
  data.collections[0].postcardIds = data.postcards.filter((_, i) => i % 7 === 0).map((p) => p.id);
  data.collections[0].coverPostcardId = null;
  return data;
}

const write = (file, value) => fs.writeFileSync(file, JSON.stringify(value, null, 2) + "\n");
if (process.argv[2] === "volume") {
  write(process.argv[4], volume(Number(process.argv[3])));
} else {
  const out = path.join(__dirname, "..", "fixtures");
  write(path.join(out, "typical.json"), typical());
  write(path.join(out, "legacy-array.json"), legacy());
  write(path.join(out, "edge-cases.json"), edge());
  write(path.join(out, "normalization.json"), normalization());
  write(path.join(out, "paths.json"), paths);
}
