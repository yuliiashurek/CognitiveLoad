import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { existsSync } from "node:fs";
import { createServer } from "node:http";
import { mkdtemp, readFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";
import { build } from "esbuild";
import { WebSocket } from "ws";

const clientRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const coreEntry = path.resolve(clientRoot, "..", "..", "..", "browser-tracking-core", "src", "index.ts");
const fixture = `<!doctype html><html><head><style>
body { margin: 0; min-height: 1800px; } button, input, main { display:block; width:180px; min-height:40px; }
</style></head><body>
<aside id="runner-shell"><button id="outside">Runner control</button></aside>
<main id="interface-root"><button id="inside-a">Inside A</button><button id="inside-b">Inside B</button><input></main>
</body></html>`;

test("BrowserTracker scopes interactions and DOM features to roots while default behavior remains document-wide", async () => {
    const bundle = await build({
        entryPoints: [coreEntry], bundle: true, write: false, format: "iife",
        globalName: "CognitiveLoadTracking", platform: "browser", target: "chrome102", logLevel: "silent"
    }).then(result => result.outputFiles[0].text);
    const server = createServer((_request, response) => {
        response.writeHead(200, { "Content-Type": "text/html", "Cache-Control": "no-store" });
        response.end(fixture);
    });
    await listen(server);
    const address = server.address();
    assert.ok(address && typeof address === "object");
    const profile = await mkdtemp(path.join(tmpdir(), "cognitive-load-hosted-root-"));
    const chrome = spawn(findChromium(), [
        "--headless=new", "--disable-gpu", "--disable-background-networking", "--no-first-run",
        "--no-default-browser-check", "--remote-debugging-port=0", `--user-data-dir=${profile}`,
        "--window-size=1280,720", "about:blank"
    ], { stdio: "ignore", windowsHide: true });
    let cdp;
    try {
        const port = await readDebuggerPort(profile);
        const target = await fetch(`http://127.0.0.1:${port}/json/new?about%3Ablank`, { method: "PUT" }).then(response => response.json());
        cdp = new CdpClient(target.webSocketDebuggerUrl);
        await cdp.open();
        await cdp.send("Page.enable");
        await cdp.send("Runtime.enable");
        await cdp.send("Page.navigate", { url: `http://127.0.0.1:${address.port}/prototype` });
        await waitFor(cdp, "document.readyState === 'complete'");
        await evaluate(cdp, bundle);
        await evaluate(cdp, `(async () => {
            globalThis.__events = []; globalThis.__snapshots = [];
            const root = document.querySelector('#interface-root');
            globalThis.__tracker = await CognitiveLoadTracking.BrowserTracker.create({
                onBrowserEvent: event => globalThis.__events.push(event),
                onDomFeatureSnapshot: snapshot => globalThis.__snapshots.push(snapshot)
            }, { interactionRoot: root, featureRoot: root });
            globalThis.__tracker.start('execution-start');
        })()`);
        await waitFor(cdp, "globalThis.__snapshots.length === 1", 2500);
        await evaluate(cdp, `(() => {
            document.querySelector('#outside').dispatchEvent(new MouseEvent('click', { bubbles:true, composed:true }));
            document.querySelector('#inside-a').dispatchEvent(new MouseEvent('click', { bubbles:true, composed:true }));
            document.querySelector('#outside').dispatchEvent(new PointerEvent('pointermove', { bubbles:true }));
            document.querySelector('#inside-b').dispatchEvent(new PointerEvent('pointermove', { bubbles:true }));
        })()`);
        const scoped = await evaluate(cdp, `({
            clickCount: __events.filter(event => event.eventType === 'click').length,
            pointerCount: __events.filter(event => event.eventType === 'pointer').length,
            buttons: __snapshots[0].features.buttonsCount,
            inputs: __snapshots[0].features.inputsCount,
            total: __snapshots[0].features.totalDomNodes
        })`);
        assert.deepEqual(scoped, { clickCount: 1, pointerCount: 1, buttons: 2, inputs: 1, total: 4 });

        await evaluate(cdp, `(async () => {
            __tracker.stop(); __events = [];
            __tracker = await CognitiveLoadTracking.BrowserTracker.create({
                onBrowserEvent: event => __events.push(event), onDomFeatureSnapshot: () => undefined
            });
            __tracker.start();
            document.querySelector('#outside').dispatchEvent(new MouseEvent('click', { bubbles:true, composed:true }));
        })()`);
        assert.equal(await evaluate(cdp, "__events.filter(event => event.eventType === 'click').length"), 1);
    } finally {
        cdp?.close();
        chrome.kill();
        await new Promise(resolve => server.close(resolve));
    }
});

async function evaluate(cdp, expression) {
    const result = await cdp.send("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true });
    if (result.exceptionDetails) throw new Error(result.exceptionDetails.exception?.description ?? result.exceptionDetails.text);
    return result.result.value;
}
async function waitFor(cdp, expression, timeout = 1500) {
    const deadline = Date.now() + timeout;
    while (Date.now() < deadline) {
        if (await evaluate(cdp, expression).catch(() => false)) return;
        await new Promise(resolve => setTimeout(resolve, 25));
    }
    throw new Error(`Timed out: ${expression}`);
}
function listen(server) { return new Promise((resolve, reject) => { server.once("error", reject); server.listen(0, "127.0.0.1", resolve); }); }
function findChromium() {
    const candidates = [process.env.CHROME_PATH, "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe", "C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe"].filter(Boolean);
    const found = candidates.find(existsSync);
    if (!found) throw new Error("Chrome or Edge not found.");
    return found;
}
async function readDebuggerPort(profile) {
    const file = path.join(profile, "DevToolsActivePort");
    for (let attempt = 0; attempt < 300; attempt++) {
        try { return Number((await readFile(file, "utf8")).split(/\r?\n/, 1)[0]); }
        catch { await new Promise(resolve => setTimeout(resolve, 50)); }
    }
    throw new Error("Chromium DevTools port was not created.");
}
class CdpClient {
    constructor(url) {
        this.socket = new WebSocket(url); this.id = 1; this.pending = new Map();
        this.socket.on("message", data => {
            const message = JSON.parse(data.toString()); const pending = this.pending.get(message.id);
            if (!pending) return; this.pending.delete(message.id);
            message.error ? pending.reject(new Error(message.error.message)) : pending.resolve(message.result);
        });
    }
    open() { return new Promise((resolve, reject) => { this.socket.once("open", resolve); this.socket.once("error", reject); }); }
    send(method, params = {}) {
        const id = this.id++;
        return new Promise((resolve, reject) => { this.pending.set(id, { resolve, reject }); this.socket.send(JSON.stringify({ id, method, params })); });
    }
    close() { this.socket.close(); }
}
