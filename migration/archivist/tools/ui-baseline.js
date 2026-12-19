// Records how the real user interface of 1.7.0 behaves on synthetic data: gallery, detail, Wishlist, map, printing, components.
// Usage: node ui-baseline.js <reference folder> <facts.json> [<folder for pictures>] (port 8017, new empty browser profile)
// The map library comes from unpkg.com, as in the original application. Map tiles are not loaded.
"use strict";
const fs = require("fs"), path = require("path");
const { launch, serveReference, png, temporary, remove } = require("./browser.js");
const [ref, out, shots] = process.argv.slice(2);
if (!ref || !out) { console.error("Usage: node ui-baseline.js <reference folder> <facts.json> [<folder for pictures>]"); process.exit(2); }
const PORT = 8017, fixture = JSON.parse(fs.readFileSync(path.join(__dirname, "../fixtures/typical.json"), "utf8"));
const text = `const text = (e) => (e ? e.textContent.replace(/\\s+/g, " ").trim() : null), all = (s, r = document) => [...r.querySelectorAll(s)];`;

async function main() {
  const profile = temporary("archivist-ui-"), facts = { application: "PostcardCollector 1.7.0 fd444d55", data: "fixtures/typical.json" };
  let browser, server;
  try {
    server = await serveReference(ref, PORT);
    browser = await launch(profile, { allow: ["unpkg.com"] });
    const errors = [];
    browser.on((m) => { if (m.method === "Runtime.exceptionThrown") errors.push(m.params.exceptionDetails.exception?.description?.split("\n")[0]); });
    const app = await browser.page(`http://localhost:${PORT}/`);
    await app.send("Emulation.setTimezoneOverride", { timezoneId: "Europe/Prague" });
    const get = (body) => app.run(`(async () => { ${text} ${body} })()`);
    const shot = (name) => shots && app.shot(path.join(shots, name + ".png"));
    const view = async (name, ready) => { await get(`document.querySelector('[data-view="${name}"]').click();`); await app.until(ready); };
    await app.until(`typeof importPostcardsFromJson === "function" && document.querySelector('[data-view="gallery"]')`);

    const keys = fixture.postcards.flatMap((p) => [p.imageFrontKey, p.imageFrontThumbKey, p.imageBackKey, p.imageBackThumbKey, ...(p.components || []).flatMap((c) => c.pages.flatMap((g) => [g.imageKey, g.imageThumbKey]))]).filter(Boolean);
    for (const [i, key] of keys.entries()) {
      const data = png(i % 2 ? 400 : 600, i % 2 ? 600 : 400, [(i * 70) % 256, (i * 130) % 256, 60]).toString("base64");
      await get(`await saveImageToDb(${JSON.stringify(key)}, await (await fetch("data:image/png;base64,${data}")).blob());`);
    }
    const importFile = (value) => get(`await importPostcardsFromJson(new File([${JSON.stringify(JSON.stringify(value))}], "synthetic.json"));`);
    await importFile(fixture);
    const cards = `document.querySelectorAll("#gallery .postcard-card").length`;
    await app.until(`${cards} === ${fixture.postcards.length}`);

    const order = () => get(`return all("#gallery .postcard-card").map((c) => c.dataset.id);`);
    facts.gallery = { cards: await get(`return all("#gallery .postcard-card").map((c) => ({ id: c.dataset.id, title: text(c.querySelector(".postcard-card-title")), category: text(c.querySelector(".postcard-badge")),
      rows: all(".card-meta-row", c).map((r) => text(r.querySelector(".card-meta-text"))), tags: all(".tag-badge", c).map(text), wishlist: !!c.querySelector(".wishlist-card-badge"), map: !!c.querySelector(".postcard-geo-badge"),
      heading: !!c.querySelector(".postcard-heading-badge"), flip: !!c.querySelector(".postcard-flip-ear") }));`) };
    await app.until(`[...document.querySelectorAll("#gallery img.postcard-thumb")].filter((i) => i.src.startsWith("blob:")).length >= 4`);
    await shot("gallery");
    const filtered = async (set) => { await get(set + ` renderGallery(applyFilters());`); await new Promise((r) => setTimeout(r, 400)); return order(); };
    facts.gallery.filters = {
      "search without diacritics: namesti": await filtered(`searchTerm = "namesti";`), "type letter": await filtered(`searchTerm = ""; documentTypeFilter = "letter";`),
      "Wishlist only": await filtered(`documentTypeFilter = ""; wishlistFilter = "wanted";`), "has GPS": await filtered(`wishlistFilter = "all"; geoGpsFilter = "has";`),
      "back image": await filtered(`geoGpsFilter = "all"; imageBackFilter = "has";`),
      "all": await filtered(`imageBackFilter = "all";`) };

    facts.detail = {};
    for (const p of fixture.postcards) {
      await get(`openPostcardDetail(${JSON.stringify(p.id)}); setPostcardModalTab("overview");`);
      await new Promise((r) => setTimeout(r, 400));
      await shot("detail-" + p.documentType + "-" + p.id);
      facts.detail[p.id] = await get(`const o = document.getElementById("pc-tab-overview"), e = document.getElementById("pc-tab-edit");
        return { type: ${JSON.stringify(p.documentType)}, sections: all(".detail-card-header", o).map(text),
          components: all(".overview-document-primary, .overview-attachment-item", o).map((c) => ({ title: text(c.querySelector(".overview-document-block-title, .overview-attachment-heading")), pages: all(".document-overview-page", c).map((g) => ({ label: text(g.querySelector(".document-overview-page-title")), opens: g.dataset.fullImageKey, shown: g.querySelector("img").src.startsWith("blob:") })) })),
          editFields: [...new Set(all("input[name], select[name], textarea[name]", e).map((i) => i.name))], detailFields: all("[data-document-detail-field], [data-detail-field], [name^='documentDetails']", e).map((i) => i.name || Object.values(i.dataset)[0]),
          uploads: all("[data-role=component-page-upload]", e).map((i) => i.dataset.componentId + "/" + i.dataset.pageId) };`);
      await get(`setPostcardModalTab("edit");`);
      if (p.documentType === "letter") await shot("edit-letter");
    }
    await get(`closePostcardModal();`);

    await view("wishlist", `document.querySelector(".wishlist-results")`);
    const wishlist = () => get(`return all(".wishlist-item-card").map((c) => ({ id: c.dataset.id, title: text(c.querySelector(".wishlist-item-title")), place: text(c.querySelector(".wishlist-item-place")), note: text(c.querySelector(".wishlist-item-note")), link: c.querySelector(".wishlist-item-source")?.href ?? null }));`);
    facts.wishlist = { items: await wishlist() };
    await shot("wishlist");
    await get(`document.querySelector("[data-wishlist-acquired]").click();`);
    facts.wishlist.afterAcquired = { items: await wishlist(), emptyState: await get(`return text(document.querySelector(".wishlist-empty-state h3"));`),
      stillInCollections: await get(`return state.collections.filter((c) => c.postcardIds.includes("P000007")).map((c) => c.code);`) };

    await view("map", `typeof L !== "undefined" && typeof postcardMap !== "undefined" && postcardMap && postcardMapMarkers.length > 0`);
    await new Promise((r) => setTimeout(r, 1000));
    facts.map = await get(`return { markers: postcardMapMarkers.map((m) => ({ id: m.postcardId, latitude: m.getLatLng().lat, longitude: m.getLatLng().lng, popup: text(new DOMParser().parseFromString(m.getPopup().getContent(), "text/html").body), picture: m.getPopup().getContent().includes("map-thumb") })) };`);
    await shot("map");
    // The compass on a card opens the map at that record with its view cone.
    await get(`document.querySelector('[data-view="gallery"]').click();`);
    await app.until(`document.querySelector(".postcard-heading-badge")`);
    await get(`document.querySelector(".postcard-heading-badge").click();`);
    await app.until(`currentView === "map" && wedgeLayer && wedgeLayer.getLayers().length === 1`);
    await new Promise((r) => setTimeout(r, 800));
    facts.map.viewCone = await get(`const c = wedgeLayer.getLayers()[0], p = c.getLatLngs()[0], distances = p.map((x) => Math.round(p[0].distanceTo(x)));
      return { record: "P000001", points: p.length, reachMetres: Math.max(...distances), tooltip: text(new DOMParser().parseFromString(c.getTooltip().getContent(), "text/html").body), dimmedOthers: postcardMapMarkers.map((m) => [m.postcardId, m.options.opacity]), clearButton: !document.getElementById("mapClearFocusBtn").classList.contains("is-hidden") };`);
    await shot("map-cone");

    // Printing opens a window of the application; only the final system dialog is replaced.
    await get(`const real = window.open; window.open = (...a) => { const w = real.apply(window, a); window.printed = { w, done: false }; w.print = () => { window.printed.done = true; }; return w; };`);
    await view("labels", `document.querySelector(".labels-row")`);
    facts.labels = { rows: await get(`return all(".labels-row").map((r) => all(".labels-cell", r).slice(1, 5).map(text));`), settings: await get(`return getLabelGridMetrics(getNormalizedPrintSettings());`) };
    await get(`document.querySelector('[data-action="labels-select-all"]').click();`);
    await new Promise((r) => setTimeout(r, 300));
    await shot("labels");
    await get(`document.getElementById("labelsPrintBtn").click();`);
    await app.until(`window.printed?.done`);
    facts.labels.print = await get(`const d = printed.w.document, p = d.querySelector(".labels-page").getBoundingClientRect(), l = d.querySelector(".label").getBoundingClientRect(), mm = (v) => +(v * 25.4 / 96).toFixed(1);
      return { pages: all(".labels-page", d).length, pageMm: [mm(p.width), mm(p.height)], labelMm: [mm(l.width), mm(l.height)], firstLabelAtMm: [mm(l.left - p.left), mm(l.top - p.top)], labels: all(".label", d).map((e) => [...e.children].map(text).filter(Boolean)).filter((e) => e.length), cropLines: all(".crop-line", d).length, dotted: all(".label--dotted", d).length };`);
    const popup = async (name) => { if (!shots) return; const t = (await browser.targets()).find((x) => x.url === "about:blank" && x.openerId); if (t) { const p = await browser.attach(t.targetId); await p.shot(path.join(shots, name + ".png")); await browser.closePage(p); } };
    await popup("labels-print");
    await get(`window.printed = null; await handlePostcardPrint("P000001");`);
    await app.until(`window.printed?.done`);
    facts.postcardPrint = await get(`const d = printed.w.document; return { lines: all(".postcard-meta-line", d).map(text), pictures: all(".postcard-image img", d).length, placeholders: all(".postcard-placeholder", d).map(text) };`);
    await popup("postcard-print");

    await get(`document.querySelector('[data-view="gallery"]').click();`);
    const many = Array.from({ length: 650 }, (_, i) => ({ id: "P" + String(i + 1).padStart(6, "0"), title: "Záznam " + (i + 1), documentType: "postcard", createdAt: new Date(Date.UTC(2024, 0, 1) + i * 60000).toISOString() }));
    await importFile(many);
    await app.until(`state.postcards.length === 650 && ${cards} === 300`);
    facts.paging = { records: 650, firstPage: await get(`return all("#gallery .postcard-card").length;`), controls: await get(`return text(document.getElementById("galleryPagination"));`) };
    for (const mode of ["createdAt_desc", "createdAt_asc", "id_asc"]) facts.paging["first three, " + mode] = (await filtered(`state.gallerySortMode = "${mode}";`)).slice(0, 3);
    facts.unhandledErrors = errors;
    fs.writeFileSync(out, JSON.stringify(facts, null, 2) + "\n");
  } finally { await browser?.close(); await server?.stop(); await remove(profile); }
}
main().catch((error) => { console.error(error); process.exit(1); });
