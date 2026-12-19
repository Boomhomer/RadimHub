// Run: node --test migration/archivist/tools/inspect.test.js
"use strict";
const test = require("node:test"), assert = require("node:assert"), fs = require("fs"), path = require("path"), os = require("os");
const { spawnSync } = require("child_process");
const { summarize, MAX_BYTES, MAX_DEPTH } = require("./inspect.js");
const of = (value, names) => summarize(Buffer.from(typeof value === "string" ? value : JSON.stringify(value)), names);
const refused = (value, code) => assert.throws(() => (Buffer.isBuffer(value) ? summarize(value) : of(value)), (e) => e.code === code && e.message === code);
const fixture = (name) => fs.readFileSync(path.join(__dirname, "../fixtures", name));

test("fixtures", () => {
  const typical = summarize(fixture("typical.json")), edge = summarize(fixture("edge-cases.json"));
  assert.equal(Object.keys(typical.types).length, 5);
  assert.deepEqual(typical.unexpectedShapes, {});
  assert.equal(edge.records, 18);
  assert.ok(edge.ids.repeated >= 2 && edge.ids.notText >= 1 && edge.sharedKeys >= 2);
  assert.equal(summarize(fixture("legacy-array.json")).shape, "bare array");
  assert.match(typical.evidence, /declared/);
});

test("every field with every wrong type", () => {
  const values = [null, true, 0, 1.5, "", "text", [], [null], [1], ["a"], {}, { a: null }, [[]], [{}], { items: 5 }, { items: [null, 1] }];
  for (const v of values) {
    of(v !== null && typeof v === "object" ? v : { postcards: v });
    for (const name of ["postcards", "collections", "tagStyles", "meta", "projectSettings", "printSettings", "placeDictionary"]) of({ [name]: v });
    for (const name of ["id", "documentType", "components", "label", "location", "imageFront", "imageFrontKey", "imageFrontFileName", "imageFrontRelativePath", "viewHeading", "wishlist"]) of([{ [name]: v }]);
    for (const name of ["pages", "type"]) of([{ components: [{ [name]: v }] }]);
    for (const name of ["imageKey", "fileName"]) of([{ components: [{ pages: [{ [name]: v }] }] }]);
    of([{ components: [v] }]); of([{ components: [{ pages: [v] }] }]);
  }
});

test("wrong shapes are counted, not skipped in silence", () => {
  const r = of({ postcards: [null, 5, "x", { id: 7, components: [null, { pages: [null, 3, { imageKey: 9 }] }, { pages: "x" }], imageFrontRelativePath: 12 }], collections: {}, tagStyles: [] });
  assert.equal(r.notRecords, 3);
  assert.equal(r.ids.notText, 1);
  assert.deepEqual(r.unexpectedShapes, { collections: 1, tagStyles: 1, relativePath: 1, component: 1, pages: 1, page: 2, "page.imageKey": 1 });
});

test("identifiers are not trimmed together", () => {
  const r = of([{ id: "A" }, { id: " A" }, { id: "B" }, { id: "B" }, { id: " " }, {}]);
  assert.deepEqual(r.ids, { missingOrBlank: 2, notText: 0, repeated: 2, repeatedOnlyAfterTrim: 2, otherThanP6: 4 });
});

test("refusals", () => {
  for (const v of ["", "{", "{\"a\":1,}", "NaN"]) refused(v, "invalidJson");
  for (const v of ["5", "null", "\"x\""]) refused(v, "notACatalogue");
  refused(Buffer.from([0x7b, 0xff, 0x7d]), "encoding");
  refused(Buffer.from("\ufeff{}", "utf16le"), "encoding");
  assert.equal(of("\ufeff[]").records, 0);
  refused("[".repeat(100000) + "]".repeat(100000), "tooDeep");
  of("[".repeat(MAX_DEPTH) + "]".repeat(MAX_DEPTH));
});

test("output and errors give nothing away", (t) => {
  const dir = fs.mkdtempSync(path.join(os.tmpdir(), "archivist-inspect-"));
  t.after(() => fs.rmSync(dir, { recursive: true, force: true }));
  const run = (content, ...more) => { const file = path.join(dir, "SECRET-name.json"); fs.writeFileSync(file, content); return spawnSync(process.execPath, [path.join(__dirname, "inspect.js"), file, ...more], { encoding: "utf8" }); };
  const full = run(JSON.stringify({ SECRETroot: 1, postcards: [{ id: "SECRET", title: "SECRET", SECRETfield: 1, documentType: "SECRET", imageFrontRelativePath: "C:\\SECRET\\a.jpg" }] }));
  assert.equal(full.status, 0);
  assert.doesNotMatch(full.stdout + full.stderr, /SECRET/);
  assert.match(run(JSON.stringify([{ SECRETfield: 1 }]), "--field-names").stdout, /SECRETfield/);
  const broken = run("{\"title\": SECRET}");
  assert.equal(broken.status, 3);
  assert.equal(broken.stdout + broken.stderr, "REFUSED invalidJson\n");
  const missing = spawnSync(process.execPath, [path.join(__dirname, "inspect.js"), path.join(dir, "SECRET-missing.json")], { encoding: "utf8" });
  assert.equal(missing.stdout + missing.stderr, "REFUSED fileNotReadable\n");
  const huge = path.join(dir, "huge.json"); fs.writeFileSync(huge, ""); fs.truncateSync(huge, MAX_BYTES + 1);
  assert.equal(spawnSync(process.execPath, [path.join(__dirname, "inspect.js"), huge], { encoding: "utf8" }).stderr, "REFUSED tooLarge\n");
});
