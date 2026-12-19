// Anonymous summary of a catalogue export: counts and field names only, never values, IDs, names or paths.
// Runs locally and only reads. Usage: node inspect.js <export.json>
"use strict";
const fs = require("fs");
const bytes = fs.readFileSync(process.argv[2]);
const data = JSON.parse(bytes.toString("utf8").replace(/^\uFEFF/, ""));
const root = Array.isArray(data) ? { postcards: data } : data;
const all = Array.isArray(root.postcards) ? root.postcards : [];
const items = all.filter((p) => p && typeof p === "object");
const KNOWN_ROOT = ["postcards", "collections", "tagStyles", "meta", "projectSettings", "printSettings", "placeDictionary"];
const KNOWN = ("id title city germanName country year category documentType documentDetails components tags label imageFront imageFrontKey " +
  "imageFrontFileName imageFrontOriginalName imageFrontRelativePath imageFrontThumbKey imageBack imageBackKey imageBackFileName imageBackOriginalName " +
  "imageBackRelativePath imageBackThumbKey needsFileLink wishlist wishlistNote wishlistSourceUrl location viewHeading viewFov viewRange hasStamp " +
  "isFilled isPostmarked notes isPosted sentDate createdAt updatedAt hasFrontImage hasBackImage").split(" ");
const TYPES = ["postcard", "correspondenceCard", "letter", "photograph", "invoice"];

const count = (list, test) => list.filter(test).length;
const groups = (values) => values.reduce((map, v) => map.set(v, (map.get(v) || 0) + 1), new Map());
const repeated = (values) => [...groups(values.filter(Boolean)).values()].filter((n) => n > 1).reduce((a, n) => a + n, 0);
const sides = items.flatMap((p) => ["Front", "Back"].map((s) => ({
  key: p[`image${s}Key`], path: p[`image${s}RelativePath`], name: p[`image${s}FileName`], direct: p[`image${s}`] })));
const pages = items.flatMap((p) => (Array.isArray(p.components) ? p.components : []).flatMap((c) => (c && Array.isArray(c.pages) ? c.pages : [])));
const ids = items.map((p) => (typeof p.id === "string" ? p.id.trim() : ""));
const keys = [...sides.map((s) => s.key), ...pages.map((p) => p.imageKey)];

console.log(JSON.stringify({
  sizeMiB: +(bytes.length / 1048576).toFixed(2), compactCharacters: JSON.stringify(data).length, shape: Array.isArray(data) ? "bare array" : "object",
  records: items.length, notRecords: all.length - items.length,
  collections: (root.collections || []).length, dictionaryPlaces: (root.placeDictionary?.items || []).length, styledTags: Object.keys(root.tagStyles || {}).length,
  types: Object.fromEntries([...groups(items.map((p) => (TYPES.includes(p.documentType) ? p.documentType : p.documentType === undefined ? "(missing)" : "(unknown)")))]),
  ids: { missingOrNumeric: count(ids, (id) => !id), repeated: repeated(ids), otherThanP6: count(ids, (id) => id && !/^P\d{6}$/.test(id)) },
  sides: {
    withRelativePath: count(sides, (s) => s.path), browserOnlyKey: count(sides, (s) => s.key && !s.path), browserOnlyWithoutFileName: count(sides, (s) => s.key && !s.path && !s.name),
    embeddedData: count(sides, (s) => typeof s.direct === "string" && s.direct.startsWith("data:")),
    unsafePath: count(sides, (s) => s.path && (/^[\\/]|:/.test(s.path) || s.path.split(/[\\/]/).includes(".."))), repeatedPath: repeated(sides.map((s) => s.path && s.path.toLowerCase())),
    notNfcPath: count(sides, (s) => s.path && s.path !== s.path.normalize("NFC")) },
  componentPages: { total: pages.length, browserOnlyKey: count(pages, (p) => p && p.imageKey), browserOnlyWithoutFileName: count(pages, (p) => p && p.imageKey && !p.fileName) },
  sharedKeys: repeated(keys), draftKeys: count(keys, (k) => k && /^(-image(Front|Back)|__draft__)/.test(k)),
  wishlist: count(items, (p) => p.wishlist), withGps: count(items, (p) => p.location && p.location.latitude != null && p.location.longitude != null), withHeading: count(items, (p) => p.viewHeading != null), printedLabels: count(items, (p) => p.label),
  unknownRootSections: Object.keys(root).filter((k) => !KNOWN_ROOT.includes(k)), unknownRecordFields: [...new Set(items.flatMap((p) => Object.keys(p).filter((k) => !KNOWN.includes(k))))]
}, null, 2));
