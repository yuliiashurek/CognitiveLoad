import { spawn } from "node:child_process";
import { existsSync } from "node:fs";
import { request as httpsRequest } from "node:https";
import { mkdtemp, readFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { WebSocket } from "ws";

const api = "https://localhost:7234";
const participantOrigin = "https://localhost:7016";

async function main() {
    const experiment = await request("POST", "/api/admin/experiments", {
        title: `Hosted v1 E2E ${crypto.randomUUID()}`,
        description: "Hosted v1 reload and mixed-flow verification"
    });
    const hostedDefinition = await addInterface(experiment.id, {
        name: "Hosted first", deliveryMode: "Hosted", startUrl: null,
        hostedTemplateKey: "cognitive-load-demo-v1", versionLabel: "hosted-v1", defaultPresentationOrder: 1
    });
    const externalDefinition = await addInterface(experiment.id, {
        name: "External second", deliveryMode: "External", startUrl: "https://example.test/demo",
        hostedTemplateKey: null, versionLabel: "external-v1", defaultPresentationOrder: 2
    });
    await addTask(experiment.id, hostedDefinition.id, "Use the Hosted demo");
    await addTask(experiment.id, externalDefinition.id, "Use the External demo");
    await request("POST", `/api/admin/experiments/${experiment.id}/publish`);
    const link = await request("POST", `/api/admin/experiments/${experiment.id}/access-links`, { expiresAt: null });
    const started = await request("POST", "/api/public/sessions", { interfacePresentationOrder: null }, {
        "X-Experiment-Access-Token": link.rawToken
    });
    const sessionHeaders = { Authorization: `Bearer ${started.sessionAccessToken}` };
    const plan = await request("GET", `/api/public/sessions/${started.sessionId}`, undefined, sessionHeaders);
    const hosted = plan.interfaces.find(item => item.deliveryMode === "Hosted");
    const external = plan.interfaces.find(item => item.deliveryMode === "External");
    const foreignStarted = await request("POST", "/api/public/sessions", { interfacePresentationOrder: null }, {
        "X-Experiment-Access-Token": link.rawToken
    });
    const foreignPlan = await request("GET", `/api/public/sessions/${foreignStarted.sessionId}`, undefined, {
        Authorization: `Bearer ${foreignStarted.sessionAccessToken}`
    });
    const foreignHosted = foreignPlan.interfaces.find(item => item.deliveryMode === "Hosted");

    const profile = await mkdtemp(path.join(tmpdir(), "cognitive-load-hosted-v1-"));
    const chrome = spawn(findChromium(), [
        "--headless=new", "--ignore-certificate-errors", "--disable-gpu", "--disable-background-networking",
        "--no-first-run", "--no-default-browser-check", "--remote-debugging-port=0",
        `--user-data-dir=${profile}`, "--window-size=1280,800", "about:blank"
    ], { stdio: "ignore", windowsHide: true });
    let cdp;
    let duplicateCdp;
    try {
        const port = await readDebuggerPort(profile);
        const target = await newTarget(port);
        cdp = new CdpClient(target.webSocketDebuggerUrl);
        await cdp.open();
        await cdp.send("Page.enable");
        await cdp.send("Runtime.enable");
        await navigate(cdp, participantOrigin);

        const unauthenticatedStatus = await evaluate(cdp,
            `fetch('/run/${hosted.executionId}', { cache:'no-store' }).then(response => response.status)`);
        const bootstrapStatus = await evaluate(cdp, `fetch('/api/hosted/access', {
            method:'POST', credentials:'same-origin', headers:{'Content-Type':'application/json'},
            body:JSON.stringify(${JSON.stringify({ sessionId: started.sessionId, sessionAccessToken: started.sessionAccessToken, expiresAt: started.expiresAt })})
        }).then(response => response.status)`);
        if (bootstrapStatus !== 204) throw new Error(`Hosted bootstrap returned ${bootstrapStatus}.`);

        const wrongExecutionStatus = await evaluate(cdp,
            `fetch('/run/${crypto.randomUUID()}', { cache:'no-store' }).then(response => response.status)`);
        const malformedExecutionStatus = await evaluate(cdp,
            `fetch('/run/not-a-guid', { cache:'no-store' }).then(response => response.status)`);
        const foreignSessionStatus = await evaluate(cdp,
            `fetch('/run/${foreignHosted.executionId}', { cache:'no-store' }).then(response => response.status)`);
        const externalRouteStatus = await evaluate(cdp,
            `fetch('/run/${external.executionId}', { cache:'no-store' }).then(response => response.status)`);
        await navigate(cdp, `${participantOrigin}${hosted.hostedRunPath}`);
        await waitFor(cdp, `document.querySelector('#hosted-status')?.textContent?.startsWith('capturing')`, 15000);
        const chromeRuntime = await evaluate(cdp, `typeof globalThis.chrome?.runtime`);

        const duplicateTarget = await newTarget(port, `${participantOrigin}${hosted.hostedRunPath}`);
        duplicateCdp = new CdpClient(duplicateTarget.webSocketDebuggerUrl);
        await duplicateCdp.open();
        await duplicateCdp.send("Page.enable");
        await duplicateCdp.send("Runtime.enable");
        await waitFor(duplicateCdp,
            `document.querySelector('#hosted-message')?.textContent?.includes('already active')`, 15000);
        const duplicateRunnerBlocked = await evaluate(duplicateCdp,
            `document.querySelector('#hosted-message')?.textContent?.includes('already active')`);
        duplicateCdp.close(); duplicateCdp = null;
        await fetch(`http://127.0.0.1:${port}/json/close/${duplicateTarget.id}`);

        await waitFor(cdp, `document.querySelector('#hosted-status')?.textContent?.match(/snapshots committed: 1/)`, 15000);
        await interact(cdp);
        await evaluate(cdp, `(() => {
            const root = document.querySelector('#interface-root');
            const fixture = document.createElement('section');
            fixture.id = 'secret-customer-id';
            fixture.className = 'secret-account-class';
            fixture.dataset.privateReference = 'PRIVATE-DATA-ATTRIBUTE';
            fixture.textContent = 'Confidential customer name';
            const input = document.createElement('input');
            input.value = 'very-secret-input-value';
            const link = document.createElement('a');
            link.href = '/account?token=SECRET-QUERY#private-fragment';
            link.textContent = 'Private account link';
            fixture.append(input, link);
            root.append(fixture);
        })()`);
        await waitFor(cdp, committedExpression(), 15000);
        try {
            await waitFor(cdp, `document.querySelector('#hosted-status')?.textContent?.match(/snapshots committed: [2-9]/)`, 15000);
        } catch (error) {
            const diagnostic = await evaluate(cdp, `({
                status: document.querySelector('#hosted-status')?.textContent,
                message: document.querySelector('#hosted-message')?.textContent,
                features: document.querySelector('#hosted-features')?.textContent
            })`);
            diagnostic.outbox = await indexedDbMetadata(cdp, hosted.executionId);
            throw new Error(`${error.message}\n${JSON.stringify(diagnostic, null, 2)}`);
        }
        const beforeShellInteraction = await indexedDbMetadata(cdp, hosted.executionId);
        await click(cdp, "#runner-shell strong");
        await delay(300);
        const afterShellInteraction = await indexedDbMetadata(cdp, hosted.executionId);
        const rootLeakageCount = afterShellInteraction.nextSequenceNumber - beforeShellInteraction.nextSequenceNumber;
        await evaluate(cdp, `document.querySelector('#runner-shell').append(document.createElement('aside'))`);
        await delay(3500);
        const afterShellMutation = await indexedDbMetadata(cdp, hosted.executionId);
        const shellSnapshotLeakageCount = afterShellMutation.nextSnapshotSequenceNumber
            - afterShellInteraction.nextSnapshotSequenceNumber;
        const beforeReload = await indexedDbMetadata(cdp, hosted.executionId);
        const firstDocumentId = beforeReload.lastSnapshotBatch.at(-1)?.documentInstanceId;

        await cdp.send("Page.reload", { ignoreCache: true });
        await waitFor(cdp, `document.readyState === 'complete'`, 15000);
        await waitFor(cdp, `document.querySelector('#hosted-status')?.textContent?.startsWith('capturing')`, 15000);
        await interact(cdp);
        await waitFor(cdp, `(() => {
            const match = document.querySelector('#hosted-status')?.textContent?.match(/events committed: (\\d+)/);
            return match && Number(match[1]) >= ${beforeReload.highestCommitted + 1};
        })()`, 15000);
        await waitFor(cdp, `(() => {
            const match = document.querySelector('#hosted-status')?.textContent?.match(/snapshots committed: (\\d+)/);
            return match && Number(match[1]) >= ${beforeReload.highestSnapshotCommitted + 1};
        })()`, 15000);
        const afterReload = await indexedDbMetadata(cdp, hosted.executionId);
        const secondDocumentId = afterReload.lastSnapshotBatch.at(-1)?.documentInstanceId;

        await click(cdp, "#replay-hosted-batch");
        await waitFor(cdp, `document.querySelector('#hosted-message')?.textContent?.includes('Retry verified')`, 15000);
        const replayMessage = await evaluate(cdp, "document.querySelector('#hosted-message').textContent");
        await click(cdp, "#finish-hosted-run");
        await waitFor(cdp, `location.pathname === '/join'`, 20000);
        await waitFor(cdp, `document.querySelector('#extension-section')?.hidden === false`, 15000);
        const mixedFlowBranchedToExternal = await evaluate(cdp,
            `document.querySelector('#extension-section')?.hidden === false && document.querySelector('#hosted-section')?.hidden === true`);
        const completedRouteStatus = await evaluate(cdp,
            `fetch('/run/${hosted.executionId}', { cache:'no-store' }).then(response => response.status)`);

        const streams = await request("GET", `/api/public/sessions/${started.sessionId}/telemetry-streams`, undefined, sessionHeaders);
        const completedPlan = await request("GET", `/api/public/sessions/${started.sessionId}`, undefined, sessionHeaders);
        const browser = streams.find(item => item.sessionInterfaceExecutionId === hosted.executionId && item.producerType === "Browser");
        process.stdout.write(JSON.stringify({
            experimentId: experiment.id,
            sessionId: started.sessionId,
            hostedExecutionId: hosted.executionId,
            externalExecutionId: external.executionId,
            producerStreamId: browser?.producerStreamId,
            sameStreamAfterReload: beforeReload.producerStreamId === afterReload.producerStreamId,
            sequenceContinuedAfterReload: afterReload.nextSequenceNumber > beforeReload.nextSequenceNumber,
            snapshotSequenceContinuedAfterReload: afterReload.nextSnapshotSequenceNumber > beforeReload.nextSnapshotSequenceNumber,
            newDocumentAfterReload: Boolean(firstDocumentId && secondDocumentId && firstDocumentId !== secondDocumentId),
            firstDocumentId,
            secondDocumentId,
            highestAcceptedSequence: browser?.highestAcceptedSequence,
            highestAcceptedDomSnapshotSequence: browser?.highestAcceptedDomSnapshotSequence,
            domSnapshotsIncomplete: browser?.domSnapshotsIncomplete,
            streamStatus: browser?.status,
            hostedExecutionStatus: completedPlan.interfaces.find(item => item.executionId === hosted.executionId)?.status,
            externalExecutionStatus: completedPlan.interfaces.find(item => item.executionId === external.executionId)?.status,
            unauthenticatedRouteStatus: unauthenticatedStatus,
            wrongExecutionStatus,
            malformedExecutionStatus,
            foreignSessionStatus,
            externalRouteStatus,
            completedRouteStatus,
            duplicateRunnerBlocked,
            mixedFlowBranchedToExternal,
            rootLeakageCount,
            shellSnapshotLeakageCount,
            chromeRuntime,
            replayMessage
        }, null, 2) + "\n");
    } finally {
        duplicateCdp?.close();
        cdp?.close();
        chrome.kill();
    }
}

async function addInterface(experimentId, body) {
    const result = await request("POST", `/api/admin/experiments/${experimentId}/interfaces`, body);
    return result.interfaces.find(item => item.name === body.name);
}
async function addTask(experimentId, interfaceId, title) {
    await request("POST", `/api/admin/experiments/${experimentId}/interfaces/${interfaceId}/tasks`, {
        title, instructions: "Interact, then finish.", defaultPresentationOrder: 1, completionMode: 1
    });
}
async function interact(client) {
    await click(client, "#interface-root .demo-options button");
    await move(client, 300, 420); await delay(130); await move(client, 510, 530);
    await evaluate(client, "document.querySelector('#demo-add-item').scrollIntoView({ block: 'center' })");
    await click(client, "#demo-add-item");
    await evaluate(client, "scrollTo(0, 700)");
}
function committedExpression() {
    return `document.querySelector('#hosted-status')?.textContent?.match(/events committed: [1-9]/)`;
}
async function indexedDbMetadata(client, executionId) {
    return evaluate(client, `new Promise((resolve, reject) => {
        const open = indexedDB.open('cognitive-load-hosted-telemetry');
        open.onerror = () => reject(open.error);
        open.onsuccess = () => {
            const tx = open.result.transaction('streams', 'readonly');
            const get = tx.objectStore('streams').get(${JSON.stringify(executionId)});
            get.onsuccess = () => resolve(get.result); get.onerror = () => reject(get.error);
        };
    })`);
}
async function request(method, pathName, body, headers = {}) {
    const payload = body === undefined ? undefined : JSON.stringify(body);
    return new Promise((resolve, reject) => {
        const operation = httpsRequest(new URL(api + pathName), { method, rejectUnauthorized: false,
            headers: { ...(payload === undefined ? {} : { "Content-Type": "application/json", "Content-Length": Buffer.byteLength(payload) }), ...headers }
        }, response => {
            const chunks = [];
            response.on("data", chunk => chunks.push(chunk));
            response.on("end", () => {
                const text = Buffer.concat(chunks).toString("utf8");
                if ((response.statusCode ?? 500) >= 400) reject(new Error(`${method} ${pathName}: HTTP ${response.statusCode} ${text}`));
                else resolve(text ? JSON.parse(text) : undefined);
            });
        });
        operation.on("error", reject); if (payload !== undefined) operation.write(payload); operation.end();
    });
}
async function newTarget(port, url = "about:blank") {
    return fetch(`http://127.0.0.1:${port}/json/new?${encodeURIComponent(url)}`, { method: "PUT" }).then(value => value.json());
}
async function navigate(client, url) { await client.send("Page.navigate", { url }); await waitFor(client, "document.readyState === 'complete'", 15000); }
async function click(client, selector) {
    const point = await evaluate(client, `(() => { const rect = document.querySelector(${JSON.stringify(selector)})?.getBoundingClientRect(); if (!rect) throw new Error('missing'); return { x: rect.x + rect.width / 2, y: rect.y + rect.height / 2 }; })()`);
    await move(client, point.x, point.y);
    await client.send("Input.dispatchMouseEvent", { type: "mousePressed", x: point.x, y: point.y, button: "left", clickCount: 1 });
    await client.send("Input.dispatchMouseEvent", { type: "mouseReleased", x: point.x, y: point.y, button: "left", clickCount: 1 });
}
async function move(client, x, y) { await client.send("Input.dispatchMouseEvent", { type: "mouseMoved", x, y }); }
async function evaluate(client, expression) {
    const result = await client.send("Runtime.evaluate", { expression, awaitPromise: true, returnByValue: true });
    if (result.exceptionDetails) throw new Error(result.exceptionDetails.exception?.description ?? result.exceptionDetails.text);
    return result.result.value;
}
async function waitFor(client, expression, timeout) {
    const deadline = Date.now() + timeout;
    while (Date.now() < deadline) { if (await evaluate(client, expression).catch(() => false)) return; await delay(50); }
    throw new Error(`Timed out: ${expression}`);
}
function delay(milliseconds) { return new Promise(resolve => setTimeout(resolve, milliseconds)); }
function findChromium() {
    const candidates = [process.env.CHROME_PATH, "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe", "C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe"].filter(Boolean);
    const found = candidates.find(existsSync); if (!found) throw new Error("Chrome or Edge not found."); return found;
}
async function readDebuggerPort(profile) {
    const file = path.join(profile, "DevToolsActivePort");
    for (let attempt = 0; attempt < 300; attempt++) { try { return Number((await readFile(file, "utf8")).split(/\r?\n/, 1)[0]); } catch { await delay(50); } }
    throw new Error("Chromium DevTools port was not created.");
}
class CdpClient {
    constructor(url) { this.socket = new WebSocket(url); this.id = 1; this.pending = new Map(); this.socket.on("message", data => {
        const message = JSON.parse(data.toString()); const pending = this.pending.get(message.id); if (!pending) return;
        this.pending.delete(message.id); message.error ? pending.reject(new Error(message.error.message)) : pending.resolve(message.result);
    }); }
    open() { return new Promise((resolve, reject) => { this.socket.once("open", resolve); this.socket.once("error", reject); }); }
    send(method, params = {}) { const id = this.id++; return new Promise((resolve, reject) => {
        this.pending.set(id, { resolve, reject }); this.socket.send(JSON.stringify({ id, method, params }));
    }); }
    close() { this.socket.close(); }
}

await main();
