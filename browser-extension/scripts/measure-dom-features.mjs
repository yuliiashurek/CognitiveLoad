import { spawn } from "node:child_process";
import { createHash, randomUUID } from "node:crypto";
import { mkdir, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { build } from "esbuild";
import { WebSocket } from "ws";

const chromePath = "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe";
const port = 9337;
const profile = path.join(tmpdir(), `cognitive-load-dom-spike-${randomUUID()}`);
const outputDirectory = path.resolve("..", "artifacts", "dom-feature-spike");
const queryMarker = "private-do-not-store";
const fragmentMarker = "fragment-do-not-store";
const pages = [
    { label: "simple-static", url: `https://example.com/?probe=${queryMarker}#${fragmentMarker}` },
    { label: "documentation-content", url: "https://developer.mozilla.org/en-US/docs/Web/API/Document_Object_Model" },
    { label: "dynamic-spa", url: "https://todomvc.com/examples/react/dist/", dynamic: true }
];

let extractorBundle = "";

async function main() {
    const bundleResult = await build({
        entryPoints: ["../browser-tracking-core/src/dom-features.ts"], bundle: true, write: false, format: "iife",
        globalName: "CognitiveLoadDomFeatureExtractor", platform: "browser", target: "chrome120",
        minify: false, logLevel: "silent"
    });
    extractorBundle = bundleResult.outputFiles[0].text;
    const chrome = spawn(chromePath, [
        "--headless=new", "--disable-gpu", "--disable-background-networking", "--no-first-run",
        "--no-default-browser-check", `--remote-debugging-port=${port}`, `--user-data-dir=${profile}`,
        "--window-size=1365,768", "about:blank"
    ], { stdio: "ignore", windowsHide: true });
    try {
        await waitForDebugger();
        const measurements = [];
        for (const page of pages) measurements.push(await measurePage(page));
        const report = {
            reportType: "cognitive-load-rendered-dom-feature-spike",
            generatedAt: new Date().toISOString(),
            browser: "Google Chrome headless",
            viewport: { width: 1365, height: 768, deviceScaleFactor: 1 },
            measurements
        };
        assertPrivacySafe(report);
        await mkdir(outputDirectory, { recursive: true });
        const outputPath = path.join(outputDirectory, `dom-feature-measurements-${Date.now()}.json`);
        await writeFile(outputPath, JSON.stringify(report, null, 2), "utf8");
        process.stdout.write(`${JSON.stringify(report, null, 2)}\nREPORT_PATH=${outputPath}\n`);
    } finally {
        chrome.kill();
    }
}

async function measurePage(page) {
    const target = await fetch(`http://127.0.0.1:${port}/json/new?about%3Ablank`, { method: "PUT" }).then(assertResponse).then(x => x.json());
    const cdp = new CdpClient(target.webSocketDebuggerUrl);
    const documentInstanceId = randomUUID();
    await cdp.open();
    try {
        await cdp.send("Page.enable");
        await cdp.send("Runtime.enable");
        await cdp.send("Emulation.setDeviceMetricsOverride", { width: 1365, height: 768, deviceScaleFactor: 1, mobile: false });
        await cdp.send("Page.navigate", { url: page.url });
        await waitForReady(cdp);
        await delay(2500);

        const before = await extract(cdp, documentInstanceId, "document-ready");
        const auditBefore = await audit(cdp);
        const result = { label: page.label, before, auditBefore };
        if (page.label === "documentation-content") {
            await evaluate(cdp, "scrollTo(0, Math.floor(document.documentElement.scrollHeight / 2))");
            await delay(100);
            const afterScroll = await extract(cdp, documentInstanceId, "document-ready");
            result.scrollGeometryCheck = {
                totalBefore: before.features.totalDomNodes,
                totalAfter: afterScroll.features.totalDomNodes,
                visibleBefore: before.features.visibleDomNodes,
                visibleAfter: afterScroll.features.visibleDomNodes,
                unchanged: before.features.totalDomNodes === afterScroll.features.totalDomNodes
                    && before.features.visibleDomNodes === afterScroll.features.visibleDomNodes
            };
            await evaluate(cdp, "scrollTo(0, 0)");
        }
        if (page.dynamic) {
            result.dynamicMutation = await applyMeaningfulDynamicChange(cdp);
            await delay(1000);
            result.after = await extract(cdp, documentInstanceId, "dom-mutation");
            result.auditAfter = await audit(cdp);
            result.changedFeatureKeys = Object.keys(before.features)
                .filter(key => before.features[key] !== result.after.features[key]);
        }
        return result;
    } finally {
        cdp.close();
        await fetch(`http://127.0.0.1:${port}/json/close/${target.id}`).catch(() => undefined);
    }
}

async function extract(cdp, documentInstanceId, trigger) {
    const page = await evaluate(cdp, "({ origin: location.origin, pathname: location.pathname })");
    const context = { origin: page.origin, pageKey: pageKey(page.pathname) };
    const expression = `(() => { ${extractorBundle}\nreturn CognitiveLoadDomFeatureExtractor.extractDomFeatureSnapshot(${JSON.stringify(documentInstanceId)}, ${JSON.stringify(context)}, ${JSON.stringify(trigger)}); })()`;
    return evaluate(cdp, expression);
}

async function audit(cdp) {
    return evaluate(cdp, `(() => {
        const visible = element => {
            const style = getComputedStyle(element);
            return style.display !== "none" && style.visibility !== "hidden" && style.visibility !== "collapse"
                && Number.parseFloat(style.opacity || "1") !== 0
                && Array.from(element.getClientRects()).some(rect => Number.isFinite(rect.x) && Number.isFinite(rect.y) && rect.width > 0 && rect.height > 0);
        };
        const count = selector => Array.from(document.querySelectorAll(selector)).filter(visible).length;
        return {
            nativeButtons: count("button"), nativeInputs: count("input:not([type=hidden])"),
            nativeLinks: count("a[href],area[href]"), nativeSelects: count("select"),
            nativeTextareas: count("textarea"), nativeForms: count("form"), nativeImages: count("img")
        };
    })()`);
}

async function applyMeaningfulDynamicChange(cdp) {
    const prepared = await evaluate(cdp, `(() => {
        const input = document.querySelector(".new-todo");
        if (input instanceof HTMLInputElement) {
            const setter = Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")?.set;
            setter?.call(input, "local spike item");
            input.dispatchEvent(new Event("input", { bubbles: true }));
            input.focus();
            return true;
        }
        return false;
    })()`);
    if (prepared) {
        await cdp.send("Input.dispatchKeyEvent", { type: "keyDown", key: "Enter", code: "Enter", windowsVirtualKeyCode: 13, nativeVirtualKeyCode: 13 });
        await cdp.send("Input.dispatchKeyEvent", { type: "keyUp", key: "Enter", code: "Enter", windowsVirtualKeyCode: 13, nativeVirtualKeyCode: 13 });
        await delay(250);
        if (await evaluate(cdp, "Boolean(document.querySelector('.todo-list li'))")) return "native TodoMVC interaction";
    }
    return evaluate(cdp, `(() => {
        const region = document.createElement("section");
        region.style.cssText = "position:fixed;left:20px;top:20px;width:360px;height:80px;z-index:2147483647";
        const button = document.createElement("button"); button.style.cssText = "width:100px;height:40px";
        const field = document.createElement("input"); field.style.cssText = "width:100px;height:40px";
        const link = document.createElement("a"); link.setAttribute("href", "/"); link.style.cssText = "display:inline-block;width:100px;height:40px";
        region.append(button, field, link); document.body.append(region);
        return "controlled rendered DOM mutation fallback";
    })()`);
}

async function waitForReady(cdp) {
    const deadline = Date.now() + 30000;
    while (Date.now() < deadline) {
        const state = await evaluate(cdp, "document.readyState").catch(() => "loading");
        if (state === "complete") return;
        await delay(200);
    }
    throw new Error("Page load timed out.");
}

async function evaluate(cdp, expression) {
    const result = await cdp.send("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true });
    if (result.exceptionDetails) throw new Error(result.exceptionDetails.text ?? "Evaluation failed.");
    return result.result.value;
}

function pageKey(pathname) {
    const normalized = (pathname || "/").normalize("NFC").replace(/\/{2,}/g, "/");
    const finalPath = normalized.length > 1 ? normalized.replace(/\/+$/, "") : normalized;
    return `p1_${createHash("sha256").update(finalPath).digest().subarray(0, 16).toString("base64url")}`;
}

function assertPrivacySafe(report) {
    const forbiddenKeys = new Set(["textContent", "innerHTML", "outerHTML", "value", "password", "id", "class", "className", "href", "src", "query", "fragment", "url"]);
    const visit = value => {
        if (!value || typeof value !== "object") return;
        for (const [key, child] of Object.entries(value)) {
            if (forbiddenKeys.has(key)) throw new Error(`Forbidden report key: ${key}`);
            visit(child);
        }
    };
    visit(report);
    const serialized = JSON.stringify(report);
    if (serialized.includes(queryMarker) || serialized.includes(fragmentMarker)) throw new Error("URL query or fragment leaked into report.");
}

async function waitForDebugger() {
    const deadline = Date.now() + 15000;
    while (Date.now() < deadline) {
        try {
            const response = await fetch(`http://127.0.0.1:${port}/json/version`);
            if (response.ok) return;
        } catch { /* Chrome is still starting. */ }
        await delay(200);
    }
    throw new Error("Chrome DevTools endpoint did not start.");
}

function assertResponse(response) {
    if (!response.ok) throw new Error(`Chrome DevTools HTTP ${response.status}`);
    return response;
}

function delay(milliseconds) {
    return new Promise(resolve => setTimeout(resolve, milliseconds));
}

class CdpClient {
    constructor(url) {
        this.socket = new WebSocket(url);
        this.nextId = 1;
        this.pending = new Map();
        this.socket.on("message", data => {
            const message = JSON.parse(data.toString());
            if (!message.id) return;
            const pending = this.pending.get(message.id);
            if (!pending) return;
            this.pending.delete(message.id);
            message.error ? pending.reject(new Error(message.error.message)) : pending.resolve(message.result);
        });
    }
    open() {
        return new Promise((resolve, reject) => {
            this.socket.once("open", resolve);
            this.socket.once("error", reject);
        });
    }
    send(method, params = {}) {
        const id = this.nextId++;
        return new Promise((resolve, reject) => {
            this.pending.set(id, { resolve, reject });
            this.socket.send(JSON.stringify({ id, method, params }));
        });
    }
    close() {
        this.socket.close();
    }
}

await main();
