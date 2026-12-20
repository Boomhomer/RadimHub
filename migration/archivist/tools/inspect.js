// Anonymous summary of a catalogue export. Prints counts only: no values, IDs, names, paths or pieces of the file, not even in errors.
// Counts what the catalogue DECLARES. It looks at no disk and no browser database, so it never says that an image exists.
// Runs locally and only reads. Usage: node inspect.js <export.json> [--field-names]
"use strict";
const fs = require("fs");
const MAX_BYTES = 256 * 1024 * 1024, MAX_DEPTH = 64;
const KNOWN_ROOT = ["postcards", "collections", "tagStyles", "meta", "projectSettings", "printSettings", "placeDictionary"];
const KNOWN = ("id title city germanName country year category documentType documentDetails components tags label imageFront imageFrontKey " +
  "imageFrontFileName imageFrontOriginalName imageFrontRelativePath imageFrontThumbKey imageBack imageBackKey imageBackFileName imageBackOriginalName " +
  "imageBackRelativePath imageBackThumbKey needsFileLink wishlist wishlistNote wishlistSourceUrl location viewHeading viewFov viewRange hasStamp " +
  "isFilled isPostmarked notes isPosted sentDate createdAt updatedAt hasFrontImage hasBackImage").split(" ");
const TYPES = ["postcard", "correspondenceCard", "letter", "photograph", "invoice"];

class Refused extends Error { constructor(code) { super(code); this.code = code; } }
const isObject = (v) => v !== null && typeof v === "object" && !Array.isArray(v);
const count = (list, test) => list.filter(test).length;
const text = (v) => typeof v === "string" && v !== "";
const tally = (values) => values.reduce((map, v) => map.set(v, (map.get(v) || 0) + 1), new Map());
const repeated = (values) => [...tally(values.filter(text)).values()].filter((n) => n > 1).reduce((a, n) => a + n, 0);

function parse(bytes) {
  if (bytes.length > MAX_BYTES) throw new Refused("tooLarge");
  let data;
  try { data = new TextDecoder("utf-8", { fatal: true }).decode(bytes); } catch { throw new Refused("encoding"); }
  try { data = JSON.parse(data); } catch { throw new Refused("invalidJson"); } // the original message quotes the file
  for (let level = [data], depth = 0; level.length; depth++) {
    if (depth > MAX_DEPTH) throw new Refused("tooDeep");
    const next = [];
    for (const v of level) if (v !== null && typeof v === "object") for (const child of Object.values(v)) if (child !== null && typeof child === "object") next.push(child);
    level = next;
  }
  return data;
}

function summarize(bytes, fieldNames = false) {
  const data = parse(bytes), wrong = {};
  const root = Array.isArray(data) ? { postcards: data } : data;
  if (!isObject(root)) throw new Refused("notACatalogue");
  // A missing value is fine; a value of another kind is counted, never read further.
  const expect = (what, value, test, empty) => {
    if (value === undefined) return empty;
    if (test(value)) return value;
    if (value !== null || empty !== undefined) wrong[what] = (wrong[what] || 0) + 1;
    return empty;
  };
  const section = (name) => expect(name, root[name], Array.isArray, []);
  const all = section("postcards"), items = all.filter(isObject), collections = section("collections");
  const places = expect("placeDictionary.items", expect("placeDictionary", root.placeDictionary, isObject, {}).items, Array.isArray, []);
  const styles = expect("tagStyles", root.tagStyles, isObject, {});
  const string = (what, v) => (v === null ? undefined : expect(what, v, (x) => typeof x === "string", undefined));

  const sides = items.flatMap((p) => ["Front", "Back"].map((s) => ({
    key: string("imageKey", p[`image${s}Key`]), path: string("relativePath", p[`image${s}RelativePath`]),
    name: string("fileName", p[`image${s}FileName`]), direct: string("image", p[`image${s}`]) })));
  const rawPages = items.flatMap((p) => expect("components", p.components, Array.isArray, []))
    .flatMap((c) => (isObject(c) ? expect("pages", c.pages, Array.isArray, []) : (expect("component", c, isObject, null), [])));
  const pages = rawPages.map((p) => expect("page", p, isObject, {})).map((p) => ({ key: string("page.imageKey", p.imageKey), name: string("page.fileName", p.fileName) }));
  const ids = items.map((p) => p.id), textIds = ids.filter((id) => typeof id === "string" && id.trim() !== "");
  const keys = [...sides.map((s) => s.key), ...pages.map((p) => p.key)];
  const paths = sides.map((s) => s.path).filter(text);
  const unknownRoot = Object.keys(root).filter((k) => !KNOWN_ROOT.includes(k));
  const unknownFields = [...new Set(items.flatMap((p) => Object.keys(p).filter((k) => !KNOWN.includes(k))))];
  const names = (list) => (fieldNames ? list : list.length);

  return {
    evidence: "declared by the catalogue only; no file and no browser database was checked",
    sizeMiB: +(bytes.length / 1048576).toFixed(2), compactCharacters: JSON.stringify(data).length, shape: Array.isArray(data) ? "bare array" : "object",
    records: items.length, notRecords: all.length - items.length,
    collections: collections.length, dictionaryPlaces: places.length, styledTags: Object.keys(styles).length,
    types: Object.fromEntries(tally(items.map((p) => (TYPES.includes(p.documentType) ? p.documentType : p.documentType === undefined ? "(missing)" : "(unknown)")))),
    ids: { missingOrBlank: count(ids, (id) => id === undefined || id === null || (typeof id === "string" && id.trim() === "")), notText: count(ids, (id) => id !== undefined && id !== null && typeof id !== "string"),
      repeated: repeated(textIds), repeatedOnlyAfterTrim: repeated(textIds.map((id) => id.trim())) - repeated(textIds), otherThanP6: count(textIds, (id) => !/^P\d{6}$/.test(id)) },
    declaredSides: {
      withRelativePath: paths.length, keyWithoutPath: count(sides, (s) => text(s.key) && !text(s.path)), keyWithoutPathOrFileName: count(sides, (s) => text(s.key) && !text(s.path) && !text(s.name)),
      embeddedData: count(sides, (s) => text(s.direct) && s.direct.startsWith("data:")),
      unsafePath: count(paths, (p) => /^[\\/]|[:\0]/.test(p) || p.split(/[\\/]/).includes("..")), repeatedPath: repeated(paths.map((p) => p.toLowerCase())),
      notNfcPath: count(paths, (p) => p !== p.normalize("NFC")) },
    declaredComponentPages: { total: pages.length, withKey: count(pages, (p) => text(p.key)), keyWithoutFileName: count(pages, (p) => text(p.key) && !text(p.name)) },
    sharedKeys: repeated(keys), draftKeys: count(keys, (k) => text(k) && /^(-image(Front|Back)|__draft__)/.test(k)),
    wishlist: count(items, (p) => p.wishlist === true), withGps: count(items, (p) => isObject(p.location) && p.location.latitude != null && p.location.longitude != null),
    withHeading: count(items, (p) => p.viewHeading != null), printedLabels: count(items, (p) => isObject(p.label)),
    unexpectedShapes: wrong, unknownRootSections: names(unknownRoot), unknownRecordFields: names(unknownFields),
  };
}

module.exports = { summarize, MAX_BYTES, MAX_DEPTH };
if (require.main === module) {
  const args = process.argv.slice(2), files = args.filter((a) => !a.startsWith("--"));
  if (files.length !== 1 || args.some((a) => a.startsWith("--") && a !== "--field-names")) { console.error("Usage: node inspect.js <export.json> [--field-names]"); process.exit(2); }
  try {
    let bytes;
    try {
      if (fs.statSync(files[0]).size > MAX_BYTES) throw new Refused("tooLarge");
      bytes = fs.readFileSync(files[0]);
    } catch (error) { throw error instanceof Refused ? error : new Refused("fileNotReadable"); }
    console.log(JSON.stringify(summarize(bytes, args.includes("--field-names")), null, 2));
  } catch (error) { console.error("REFUSED " + (error instanceof Refused ? error.code : "unexpected")); process.exit(3); }
}
