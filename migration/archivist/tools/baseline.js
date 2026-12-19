// AR-01: runs the real PostcardCollector 1.7.0 import -> export on a JSON file, without a browser.
// Usage: node baseline.js <reference checkout> <input.json> [output.json]
// The reference sources are only read. Browser storage, DOM and images are stubs; the clock and the random IDs are fixed.
"use strict";
const fs = require("fs");
const path = require("path");
const vm = require("vm");

const [root, input, output] = process.argv.slice(2);
const scripts = ["src/core/state.js", "src/core/utils.js", "src/core/normalize.js", "src/runtime/cache.js", "src/services/storage.js",
  "src/services/files/image-store.js", "src/services/files/image-pipeline.js", "src/services/files/relative-path.js",
  "src/features/gallery/export.js", "src/features/detail/document-type-schema.js", "src/features/places/dictionary.js",
  "src/features/collections/utils.js", "src/app/init.js"];

const warnings = [];
const storage = new Map();
const blobs = new Map();
let uuid = 0;
const FIXED = Date.parse("2026-01-01T00:00:00.000Z");
class FixedDate extends Date {
  constructor(...args) { super(...(args.length ? args : [FIXED])); }
  static now() { return FIXED; }
}
const none = () => {};
const sandbox = {
  console: { log: none, info: none, debug: none, error: (...a) => warnings.push(["error", ...a.map(String)]), warn: (...a) => warnings.push(["warn", ...a.map((x) => (Array.isArray(x) ? x.join(",") : String(x)))]) },
  Date: FixedDate, setTimeout: none, clearTimeout: none, requestAnimationFrame: none, URL, Intl,
  crypto: { randomUUID: () => `fixture-${++uuid}` },
  localStorage: { getItem: (k) => storage.get(k) ?? null, setItem: (k, v) => storage.set(k, String(v)), removeItem: (k) => storage.delete(k) },
  document: { addEventListener: none, getElementById: () => null, querySelector: () => null, querySelectorAll: () => [], body: null, documentElement: {} },
  navigator: {}
};
sandbox.window = sandbox;
vm.createContext(sandbox);
// One script: the reference relies on a shared global lexical scope of its <script> elements.
const source = scripts.map((s) => fs.readFileSync(path.join(root, s), "utf8")).join("\n;\n") + `
;// State that the reference declares in app.js next to its DOM bindings.
var pendingGeneratedIds = new Set(), postcardCounter = 0, placeholderImage = "placeholder", currentCollectionId = null;
saveImageWithThumbnail = async (pc, field, value) => { const key = buildPostcardImageKey(pc, field, pc[field + "Key"] || ""); __blob(key, value); pc[field + "Key"] = key; pc[field + "ThumbKey"] = key + "-thumb"; pc[field] = ""; };
getImageBlobFromDb = async () => null; createThumbnailBlob = async () => null;
saveToLocalStorage = () => {}; loadPlaceDictionaryIgnored = () => {}; refreshPlaceDictionaryWarnings = () => {};
var updateActiveFileIndicator = () => {}; var refreshCollectionsViewIfNeeded = () => {};
globalThis.__run = async (parsed) => { await applyImportedCollection(parsed, { reason: "fixture" }); return JSON.stringify(buildCollectionExport(), null, 2); };
`;
sandbox.__blob = (key, value) => blobs.set(key, value.length);
vm.runInContext(source, sandbox, { filename: "reference-1.7.0" });

const parsed = JSON.parse(fs.readFileSync(input, "utf8"));
sandbox.__run(parsed).then((json) => {
  if (output) fs.writeFileSync(output, json + "\n"); else process.stdout.write(json + "\n");
  for (const w of warnings) process.stderr.write(w.join(" ") + "\n");
  if (blobs.size) process.stderr.write("moved to IndexedDB: " + [...blobs.keys()].join(", ") + "\n");
}).catch((error) => { console.error(error); process.exitCode = 1; });
