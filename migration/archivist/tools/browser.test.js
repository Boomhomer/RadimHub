// The rescue of images with the real browser database of the original application 1.7.0, all on synthetic data.
// Run: set ARCHIVIST_REF to a copy of the reference commit, build the CLI in Release, then: node --test browser.test.js
// Takes a new empty profile in a temporary folder and a free port, never port 8000 and never the user's browser profile.
"use strict";
const test = require("node:test"), assert = require("node:assert"), fs = require("fs"), path = require("path"), net = require("net");
const { launch, serveReference, start, until, findBrowser, png, sha256, temporary, remove } = require("./browser.js");
const REF = process.env.ARCHIVIST_REF, CLI = path.join(__dirname, "../cli/bin/Release/net10.0-windows/archivist-migration.exe");
const missing = !REF ? "ARCHIVIST_REF is not set" : !fs.existsSync(CLI) ? "CLI is not built" : !findBrowser() ? "no Edge or Chrome" : false;
const freePort = () => new Promise((r) => { const s = net.createServer().listen(0, "127.0.0.1", () => { const { port } = s.address(); s.close(() => r(port)); }); });
const last = (run) => JSON.parse(run.out.slice(run.out.indexOf("{")));

// Reads names, versions, stores, keys, sizes, types and digests without creating or upgrading anything.
const PHOTO = `(async () => {
  const out = {}, wait = (r) => new Promise((a, b) => { r.onsuccess = () => a(r.result); r.onerror = () => b(r.error); });
  for (const { name, version } of (await indexedDB.databases()).sort((a, b) => a.name < b.name ? -1 : 1)) {
    const db = await wait(indexedDB.open(name)); out[name] = { version, stores: {} };
    for (const store of db.objectStoreNames) {
      const read = (f) => wait(f(db.transaction(store, "readonly").objectStore(store))), list = [];
      for (const key of await read((s) => s.getAllKeys())) {
        const v = await read((s) => s.get(key));
        const hex = async (b) => [...new Uint8Array(await crypto.subtle.digest("SHA-256", b))].map((x) => x.toString(16).padStart(2, "0")).join("");
        list.push(v instanceof Blob ? { key, size: v.size, type: v.type, name: v.name ?? null, sha256: await hex(await v.arrayBuffer()) } : { key, json: JSON.stringify(v) });
      }
      out[name].stores[store] = list;
    }
    db.close();
  }
  return out;
})()`;

test("rescue from the real database of 1.7.0", { skip: missing, timeout: 180000 }, async (t) => {
  const dir = temporary("archivist-browser-"), at = (...p) => path.join(dir, ...p), port = await freePort();
  const address = `http://localhost:${port}/`;
  for (const d of ["profile", "empty", "in", "disk/album"]) fs.mkdirSync(at(d), { recursive: true });
  const pictures = { front: png(900, 600, [200, 30, 30], "front"), back: png(900, 600, [30, 200, 30], "back"), page: png(700, 1000, [30, 30, 200], "page"), envelope: png(800, 400, [200, 200, 30], "envelope"), disk: png(640, 480, [90, 90, 90], "disk") };
  for (const [name, bytes] of Object.entries(pictures)) fs.writeFileSync(at("in", name + ".png"), bytes);
  fs.writeFileSync(at("disk/album/front.png"), pictures.front);
  fs.writeFileSync(at("disk/album/only-disk.png"), pictures.disk);
  fs.writeFileSync(at("disk/album/orphan.png"), png(10, 10, [1, 2, 3]));

  const catalogue = { postcards: [
    { id: "P000001", title: "Obě strany", documentType: "postcard", imageFrontKey: "P000001_front", imageFrontRelativePath: "album/front.png", imageBackKey: "P000001_back" },
    { id: "P000002", title: "Dopis s obálkou", documentType: "letter", components: [{ id: "main-document", componentType: "mainDocument", pages: [{ id: "page-1" }, { id: "page-2" }, { id: "page-3", pageLabel: "Strana 3" }] }, { id: "envelope-1", componentType: "envelope", pages: [{ id: "front" }, { id: "back" }] }] },
    { id: "P000003", title: "Jen na disku", documentType: "photograph", imageFrontRelativePath: "album/only-disk.png" },
    { id: "P000004", title: "Sdílený klíč", documentType: "postcard", imageFrontKey: "P000001_front" },
    { id: "P000005", title: "Ztracený", documentType: "postcard", imageFrontKey: "P000005_front", imageFrontRelativePath: "album/gone.png" },
  ], collections: [], meta: { postalStatusMigrated: true } };

  let browser, reference;
  t.after(async () => { await browser?.close(); await reference?.stop(); await remove(dir); });
  reference = await serveReference(REF, port);
  browser = await launch(at("profile"));
  const app = await browser.page(address);
  await app.until(`typeof applyImportedCollection === "function" && document.querySelector("[data-view=gallery]")`);
  await app.run(`applyImportedCollection(${JSON.stringify(catalogue)}).then(() => { setView("gallery"); return true; })`);

  // Pictures go in through the form of the application, exactly as a user adds them.
  const open = (id) => app.run(`openPostcardDetail("${id}"); setPostcardModalTab("edit"); true`);
  const upload = async (selector, file, done) => {
    await app.files(selector, [at("in", file)]);
    // Without a connected folder the application first warns that the picture will live in the browser only.
    await app.until(`(async () => { const b = document.getElementById("imageLinkWarningContinueBtn"); if (b.offsetParent) b.click(); return ${done}; })()`);
  };
  const key = (k) => `imageKeyExists(${JSON.stringify(k)})`;
  await open("P000001");
  await upload("#pc-tab-edit [name=imageFrontUpload]", "front.png", key("P000001_front-thumb"));
  await app.until(`findPostcardById("P000001").imageFrontThumbKey`);
  await app.run(`new Promise((r) => setTimeout(r, 500))`); // the form is drawn again after an upload
  await open("P000001");
  await upload("#pc-tab-edit [name=imageBackUpload]", "back.png", key("P000001_back-thumb"));
  await open("P000002");
  const uploads = await app.run(`[...document.querySelectorAll("[data-role=component-page-upload]")].map((i) => [i.dataset.componentId, i.dataset.pageId])`);
  const letterPage = uploads.find(([c]) => c === "main-document"), envelope = uploads.find(([c]) => c === "envelope-1");
  assert.ok(letterPage && envelope, JSON.stringify(uploads));
  for (const [[c, p], file] of [[letterPage, "page.png"], [envelope, "envelope.png"]])
    await upload(`[data-component-id="${c}"][data-page-id="${p}"]`, file, key(`P000002_${c}_${p}-thumb`));
  await app.run(`savePostcardFromForm(document.querySelector("#postcard-modal form")).then(() => true)`);
  // A leftover that no record mentions, stored by the application's own function.
  await app.run(`saveImageToDb("P000099_front", new Blob([new Uint8Array([1, 2, 3])], { type: "image/jpeg" })).then(() => true)`);
  // The application links a file only after a folder was picked in a system dialog, which a test cannot do.
  await app.run(`findPostcardById("P000001").imageFrontRelativePath = "album/front.png"`);
  const exported = await app.run(`JSON.stringify(buildCollectionExport(), null, 2)`);
  fs.writeFileSync(at("catalogue.json"), exported);
  const before = await app.run(PHOTO);
  await browser.closePage(app);
  await reference.stop();
  const images = before["postcard-images"].stores.images;
  assert.equal(before["postcard-images"].version, 1);

  const exporter = async (target, action) => {
    const run = start(CLI, ["browser-export", "--target", at(target), "--port", String(port)]);
    t.after(run.stop);
    const url = (await until("exporter address", () => { if (run.code !== null) throw new Error(run.err); return /http:\S+/.exec(run.out); }))[0];
    const page = await browser.page(url);
    await action(page, run);
    return run;
  };
  const cli = async (...args) => { const run = start(CLI, args); await run.done; return run; };

  await t.test("copies the exact bytes and changes nothing", async () => {
    const run = await exporter("rescued", async (page, r) => {
      await page.run(`document.getElementById("start").click()`);
      await page.until(`document.body.dataset.result`);
      assert.equal(await page.run(`document.body.dataset.result`), "complete");
      await r.done;
      await page.shot(path.join(dir, "exporter.png"));
      if (process.env.ARCHIVIST_SHOTS) fs.copyFileSync(path.join(dir, "exporter.png"), path.join(process.env.ARCHIVIST_SHOTS, "exporter.png"));
      await browser.closePage(page);
    });
    assert.equal(run.code, 0, run.err);
    const manifest = JSON.parse(fs.readFileSync(at("rescued/manifest.json")));
    const byKey = new Map(manifest.entries.map((e) => [e.key, e]));
    assert.equal(manifest.entries.length, images.length);
    for (const stored of images) {
      const e = byKey.get(stored.key), bytes = fs.readFileSync(at("rescued/blobs", e.file));
      assert.deepEqual([e.bytes, e.sha256, e.type, sha256(bytes)], [stored.size, stored.sha256, stored.type, stored.sha256]);
    }
    assert.equal(byKey.get("P000001_front").sha256, sha256(pictures.front));
    assert.equal(byKey.get("P000001_back").sha256, sha256(pictures.back));
    assert.equal(byKey.get(`P000002_${letterPage.join("_")}`).sha256, sha256(pictures.page));
    assert.equal(byKey.get(`P000002_${envelope.join("_")}`).sha256, sha256(pictures.envelope));
    assert.equal((await cli("browser-verify", at("rescued"))).code, 0);
  });

  await t.test("an interrupted copy leaves no result", async () => {
    const run = await exporter("interrupted", async (page, r) => {
      await page.run(`(() => { const real = window.fetch; let n = 0; window.fetch = (...a) => ++n > 4 ? Promise.reject(new TypeError("cut")) : real(...a); document.getElementById("start").click(); })()`);
      await page.until(`document.body.dataset.result`);
      assert.equal(await page.run(`document.body.dataset.result`), "failed");
      await r.stop();
      await browser.closePage(page);
    });
    assert.notEqual(run.code, 0);
    assert.equal(fs.existsSync(at("interrupted")), false);
  });

  // RV-03: the old application left open in another tab. Every change happens after the first image was already copied.
  const changes = {
    "a value replaced under the same key": { change: `s.put(new Blob([new Uint8Array([9, 9, 9])], { type: "image/jpeg" }), "P000001_front")`, reason: "valueChangedMeanwhile" },
    "a value replaced by one of the same size": { change: `s.put(new Blob([new Uint8Array([3, 2, 1])], { type: "image/jpeg" }), "P000099_front")`, reason: "valueChangedMeanwhile" },
    "a key added": { change: `s.put(new Blob(["x"]), "P000777_front")`, reason: "keysChangedMeanwhile" },
    "a key deleted": { change: `s.delete("P000099_front")`, reason: "keysChangedMeanwhile" },
    "one key exchanged for another": { change: `(s.delete("P000099_front"), s.put(new Blob(["x"]), "P000098_front"))`, reason: "keysChangedMeanwhile" },
  };
  const original = `new Blob([new Uint8Array([1, 2, 3])], { type: "image/jpeg" })`;
  const write = (action) => `new Promise((ok, no) => { const r = indexedDB.open("postcard-images"); r.onerror = no; r.onsuccess = () => { const db = r.result, tx = db.transaction("images", "readwrite"), s = tx.objectStore("images"); ${action}; tx.oncomplete = () => { db.close(); ok(true); }; tx.onabort = no; }; })`;
  let n = 0;
  for (const [name, { change, reason }] of Object.entries(changes)) await t.test("a database in use is never a complete export: " + name, async () => {
    const target = "changed-" + ++n, saved = `window.__front`;
    const run = await exporter(target, async (page, r) => {
      await page.run(`new Promise((ok) => { const q = indexedDB.open("postcard-images"); q.onsuccess = () => { const g = q.result.transaction("images", "readonly").objectStore("images").get("P000001_front"); g.onsuccess = () => { ${saved} = g.result; q.result.close(); ok(true); }; }; })`);
      await page.run(`(() => { const real = window.fetch; let blobs = 0; window.fetch = async (url, o) => { if (String(url).includes("/blob") && ++blobs === images_total) await ${write(change)}; return real(url, o); }; var images_total = ${images.length}; document.getElementById("start").click(); })()`);
      await page.until(`document.body.dataset.result`);
      const result = await page.run(`document.body.dataset.result`);
      await page.run(write(`s.put(${saved}, "P000001_front"); s.put(${original}, "P000099_front"); s.delete("P000777_front"); s.delete("P000098_front")`));
      assert.equal(result, "incomplete");
      await r.done;
      await browser.closePage(page);
    });
    assert.equal(run.code, 9, run.err);
    const manifest = JSON.parse(fs.readFileSync(at(target, "manifest.json")));
    assert.equal(manifest.complete, false);
    assert.ok(manifest.problems.some((p) => p.reason === reason), JSON.stringify(manifest.problems));
    // What was copied is still the one moment at the start, not a mixture.
    for (const e of manifest.entries) assert.equal(e.sha256, images.find((i) => i.key === e.key).sha256, e.key);
    assert.equal((await cli("browser-verify", at(target))).code, 9);
  });

  await t.test("an aborted reading transaction publishes nothing", async () => {
    await exporter("aborted", async (page, r) => {
      await page.run(`(() => { const real = IDBDatabase.prototype.transaction; let n = 0; IDBDatabase.prototype.transaction = function (...a) { const tx = real.apply(this, a); if (++n === 2) tx.abort(); return tx; }; document.getElementById("start").click(); })()`);
      await page.until(`document.body.dataset.result`);
      assert.equal(await page.run(`document.body.dataset.result`), "failed");
      await r.done;
      assert.notEqual(r.code, 0);
      await browser.closePage(page);
    });
    assert.equal(fs.existsSync(at("aborted")), false);
  });

  await t.test("the database is the same before and after", async () => {
    reference = await serveReference(REF, port);
    const probe = await browser.page(address + "style.css"); // the origin without starting the application
    assert.deepEqual(await probe.run(PHOTO), before);
    await browser.closePage(probe);
    await reference.stop();
  });

  await t.test("concordance joins the catalogue, the disk and the browser", async () => {
    const source = sha256(fs.readFileSync(at("catalogue.json")));
    assert.equal((await cli("disk", at("disk"), "--out", at("disk.json"))).code, 0);
    const run = await cli("concordance", at("catalogue.json"), "--disk", at("disk.json"), "--browser", at("rescued"), "--out", at("concordance.json"));
    assert.equal(run.code, 0, run.err);
    const details = JSON.parse(fs.readFileSync(at("concordance.json"))), summary = last(run);
    const of = (record, part) => details.media.find((s) => s.record === record && JSON.stringify(s).includes(part)).status;
    assert.equal(of("P000001", "P000001_front"), "bothMatch");
    assert.equal(of("P000001", "P000001_back"), "browserOnly");
    assert.equal(of("P000002", `P000002_${letterPage.join("_")}`), "browserOnly");
    assert.equal(of("P000002", `P000002_${envelope.join("_")}`), "browserOnly");
    assert.equal(of("P000003", "only-disk.png"), "diskOnly");
    assert.equal(of("P000004", "P000001_front"), "browserOnly");
    assert.equal(of("P000005", "gone.png"), "missing");
    assert.doesNotMatch(run.out, /P0000|album|png/);
    assert.equal(sha256(fs.readFileSync(at("catalogue.json"))), source);
  });

  await t.test("a profile without the database stays unknown and stays empty", async () => {
    await browser.close();
    browser = await launch(at("empty"));
    const run = await exporter("unknown", async (page, r) => {
      await page.run(`document.getElementById("start").click()`);
      await page.until(`document.body.dataset.result`);
      assert.equal(await page.run(`document.body.dataset.result`), "unknown");
      assert.deepEqual(await page.run(`indexedDB.databases()`), []);
      await r.done;
    });
    assert.equal(run.code, 9);
    assert.equal(last(run).state, "UNKNOWN");
    assert.equal(fs.existsSync(at("unknown")), false);
  });
});
