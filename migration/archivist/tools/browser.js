// Drives an isolated Edge or Chrome for the tests: a new empty profile in a temporary folder, never the user's own one.
// Only local addresses resolve, optionally also the public host of the map library that 1.7.0 itself loads.
"use strict";
const fs = require("fs"), os = require("os"), path = require("path"), zlib = require("zlib"), crypto = require("crypto");
const { spawn } = require("child_process");
const pause = (ms) => new Promise((r) => setTimeout(r, ms));

async function until(what, test, ms = 20000) {
  for (const end = Date.now() + ms; Date.now() < end; await pause(50)) { const value = await test(); if (value) return value; }
  throw new Error("Timed out: " + what);
}
const findBrowser = () => [process.env.ARCHIVIST_BROWSER, "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe", "C:/Program Files/Google/Chrome/Application/chrome.exe"].find((f) => f && fs.existsSync(f));

// A program of this test only; stop() ends exactly this process.
function start(file, args, options = {}) {
  const child = spawn(file, args, { stdio: ["ignore", "pipe", "pipe"], windowsHide: true, ...options });
  const run = { child, out: "", err: "", code: null };
  child.stdout.on("data", (d) => (run.out += d)); child.stderr.on("data", (d) => (run.err += d));
  run.done = new Promise((r) => child.on("close", (code) => r((run.code = code))));
  run.stop = async () => { if (run.code === null) child.kill(); await run.done; };
  return run;
}

class Page {
  constructor(socket, session) { this.socket = socket; this.session = session; }
  send(method, params = {}) { return this.socket.call(method, params, this.session); }
  async run(expression) {
    const r = await this.send("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true, userGesture: true });
    if (r.exceptionDetails) throw new Error(r.exceptionDetails.exception?.description || r.exceptionDetails.text);
    return r.result.value;
  }
  until(expression, ms) { return until(expression, () => this.run(expression).catch(() => false), ms); }
  async go(url) { await this.send("Page.navigate", { url }); await this.until(`location.href.startsWith(${JSON.stringify(url)}) && document.readyState === "complete"`); }
  async files(selector, files) {
    const { root } = await this.send("DOM.getDocument");
    const { nodeId } = await this.send("DOM.querySelector", { nodeId: root.nodeId, selector });
    if (!nodeId) throw new Error("No element: " + selector);
    await this.send("DOM.setFileInputFiles", { nodeId, files });
  }
  async shot(file) { fs.mkdirSync(path.dirname(file), { recursive: true }); fs.writeFileSync(file, Buffer.from((await this.send("Page.captureScreenshot", { format: "png" })).data, "base64")); }
}

async function launch(profile, { allow = [] } = {}) {
  const rules = ["MAP * ~NOTFOUND", "EXCLUDE localhost", "EXCLUDE 127.0.0.1", ...allow.map((h) => "EXCLUDE " + h)].join(" , ");
  const browser = start(findBrowser(), ["--headless=new", "--remote-debugging-port=0", "--user-data-dir=" + profile, "--no-first-run", "--no-default-browser-check", "--disable-extensions", "--disable-sync",
    "--disable-background-networking", "--disable-component-update", "--disable-popup-blocking", "--window-size=1440,1000", "--host-resolver-rules=" + rules, "about:blank"]);
  const portFile = path.join(profile, "DevToolsActivePort");
  const [port, route] = (await until("browser start", () => fs.existsSync(portFile) && /\n\S/.test(fs.readFileSync(portFile, "utf8")) && fs.readFileSync(portFile, "utf8"))).trim().split("\n");
  const ws = new WebSocket(`ws://127.0.0.1:${port}${route}`);
  await new Promise((resolve, reject) => { ws.onopen = resolve; ws.onerror = reject; });
  let last = 0; const waiting = new Map(), listeners = [];
  ws.onmessage = ({ data }) => {
    const m = JSON.parse(data);
    if (!m.id) { listeners.forEach((l) => l(m)); return; }
    const { resolve, reject } = waiting.get(m.id); waiting.delete(m.id);
    if (m.error) reject(new Error(m.error.message)); else resolve(m.result);
  };
  const socket = { call: (method, params, sessionId) => new Promise((resolve, reject) => { waiting.set(++last, { resolve, reject }); ws.send(JSON.stringify({ id: last, method, params, sessionId })); }) };
  const attach = async (targetId) => {
    const page = new Page(socket, (await socket.call("Target.attachToTarget", { targetId, flatten: true })).sessionId);
    page.targetId = targetId;
    await page.send("Page.enable"); await page.send("Runtime.enable");
    return page;
  };
  return {
    on: (listener) => listeners.push(listener),
    attach, targets: async () => (await socket.call("Target.getTargets", {})).targetInfos.filter((t) => t.type === "page"),
    page: async (url = "about:blank") => { const page = await attach((await socket.call("Target.createTarget", { url: "about:blank" })).targetId); if (url !== "about:blank") await page.go(url); return page; },
    closePage: (page) => socket.call("Target.closeTarget", { targetId: page.targetId }),
    close: async () => { await socket.call("Browser.close", {}).catch(() => {}); ws.close(); await Promise.race([browser.done, pause(5000)]); await browser.stop(); },
  };
}

// The original application under its own server, from a read-only copy of its sources.
async function serveReference(ref, port) {
  const server = start(process.execPath, [path.join(ref, "serve-local.js"), String(port)], { cwd: ref });
  await until("reference server", () => { if (server.code !== null) throw new Error("Port " + port + " is in use."); return server.out.includes("running"); });
  return server;
}

// A small valid picture; the same numbers give the same bytes.
function png(width, height, [r, g, b], note = "") {
  const chunk = (type, data) => { const body = Buffer.concat([Buffer.from(type, "latin1"), data]), out = Buffer.alloc(body.length + 8); out.writeUInt32BE(data.length, 0); body.copy(out, 4); out.writeUInt32BE(zlib.crc32(body), body.length + 4); return out; };
  const head = Buffer.alloc(13); head.writeUInt32BE(width, 0); head.writeUInt32BE(height, 4); head[8] = 8; head[9] = 2;
  const row = Buffer.alloc(1 + width * 3); for (let x = 0; x < width; x++) row.set([r, g, (b + x) & 255], 1 + x * 3);
  return Buffer.concat([Buffer.from([137, 80, 78, 71, 13, 10, 26, 10]), chunk("IHDR", head), ...(note ? [chunk("tEXt", Buffer.from("Comment\0" + note, "latin1"))] : []),
    chunk("IDAT", zlib.deflateSync(Buffer.concat(Array(height).fill(row)))), chunk("IEND", Buffer.alloc(0))]);
}
const sha256 = (bytes) => crypto.createHash("sha256").update(bytes).digest("hex");
const temporary = (name) => fs.mkdtempSync(path.join(os.tmpdir(), name));
const remove = async (dir) => { for (let i = 0; ; i++) try { return fs.rmSync(dir, { recursive: true, force: true }); } catch (e) { if (i > 20) throw e; await pause(250); } };

module.exports = { launch, serveReference, start, until, pause, findBrowser, png, sha256, temporary, remove };
