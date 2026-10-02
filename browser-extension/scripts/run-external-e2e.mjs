import { spawn } from "node:child_process";
import { existsSync } from "node:fs";
import { request as httpsRequest } from "node:https";
import { mkdtemp, readFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { WebSocket } from "ws";

const extensionRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const api = "https://localhost:7234";
const participantOrigin = "https://localhost:7016";
const targetUrl = "https://localhost:7016/external-demo.html";

async function main() {
    const experiment = await request("POST", "/api/admin/experiments", {
        title: `External DOM persistence E2E ${crypto.randomUUID()}`
    });
    const definitionView = await request("POST", `/api/admin/experiments/${experiment.id}/interfaces`, {
        name: "External extension target", deliveryMode: "External", startUrl: targetUrl,
        hostedTemplateKey: null, versionLabel: "external-dom-v1", defaultPresentationOrder: 1
    });
    const definition = definitionView.interfaces.find(item => item.name === "External extension target");
    await request("POST", `/api/admin/experiments/${experiment.id}/interfaces/${definition.id}/tasks`, {
        title: "External telemetry", instructions: "Interact with the instrumented page.",
        defaultPresentationOrder: 1, completionMode: 2, completionRuleType: "ElementClick",
        completionRuleJson: JSON.stringify({ selector: "#complete-task" }),
        significantActionsJson: JSON.stringify([{ selector: "#complete-task", action: "complete-order", logicalStateId: "completed" }]),
        errorDefinitionsJson: JSON.stringify([{ selector: "#error-option", severity: "Minor", description: "unavailable-option" }])
    });
    await request("POST", `/api/admin/experiments/${experiment.id}/publish`);
    const link = await request("POST", `/api/admin/experiments/${experiment.id}/access-links`, { expiresAt: null, isVerification: true });
    const started = await request("POST", "/api/public/sessions", { interfacePresentationOrder: null }, {
        "X-Experiment-Access-Token": link.rawToken
    });
    const sessionHeaders = { Authorization: `Bearer ${started.sessionAccessToken}` };
    const plan = await request("GET", `/api/public/sessions/${started.sessionId}`, undefined, sessionHeaders);
    const execution = plan.interfaces[0];

    const profile = await mkdtemp(path.join(tmpdir(), "cognitive-load-external-dom-"));
    const headless = process.env.EXTERNAL_E2E_HEADLESS === "1";
    const chrome = spawn(findChromium(), [
        ...(headless ? ["--headless=new"] : []),
        "--ignore-certificate-errors", "--disable-gpu", "--no-first-run",
        "--no-default-browser-check", "--disable-sync", "--no-service-autorun", "--edge-skip-first-run",
        "--remote-debugging-port=0", `--user-data-dir=${profile}`,
        `--disable-extensions-except=${extensionRoot}`, `--load-extension=${extensionRoot}`,
        "--window-size=1280,800", "about:blank"
    ], { stdio: "ignore", windowsHide: headless });
    let participant;
    let permission;
    let target;
    try {
        const port = await readDebuggerPort(profile);
        const extensionId = await findExtensionId(port);
        const startupTargets = await fetch(`http://127.0.0.1:${port}/json/list`).then(value => value.json());
        for (const startupTarget of startupTargets.filter(item => item.url === "edge://sync-confirmation-dialog/")) {
            await fetch(`http://127.0.0.1:${port}/json/close/${startupTarget.id}`);
        }
        const participantTarget = await newTarget(port, participantOrigin);
        participant = await connect(participantTarget);
        await participant.send("Page.navigate", { url: participantOrigin });
        await waitFor(participant, "document.readyState === 'complete'", 15000);
        await waitFor(participant, `location.origin === ${JSON.stringify(participantOrigin)}`, 15000);
        const chromeRuntime = await evaluate(participant, "typeof globalThis.chrome?.runtime?.sendMessage");
        const send = message => sendExternal(participant, extensionId, message);
        const hello = await send({ type: "HELLO", requestId: crypto.randomUUID(), supportedProtocolVersions: [2] });
        if (!hello.ok || !hello.compatible) throw new Error("Extension handshake failed.");
        const context = {
            sessionId: started.sessionId,
            sessionInterfaceExecutionId: execution.executionId,
            sessionTaskExecutionId: execution.tasks[0].executionId,
            experimentId: plan.experimentId,
            experimentInterfaceId: execution.experimentInterfaceId,
            experimentTaskId: execution.tasks[0].experimentTaskId,
            conditionVariant: execution.interfaceCondition ?? null,
            trackingMode: "verification",
            completionRule: { type: execution.tasks[0].completionRuleType ?? "Manual",
                configuration: JSON.parse(execution.tasks[0].completionRuleJson || "{}") },
            significantActions: JSON.parse(execution.tasks[0].significantActionsJson || "[]"),
            errorDefinitions: JSON.parse(execution.tasks[0].errorDefinitionsJson || "[]"),
            targetUrl,
            targetOrigin: new URL(targetUrl).origin
        };
        const prepared = await send({ type: "PREPARE_SESSION_CONTEXT", requestId: crypto.randomUUID(), protocolVersion: 2, context });
        const connection = await request("POST",
            `/api/public/sessions/${started.sessionId}/interfaces/${execution.executionId}/telemetry-streams`, {
                producerStreamId: prepared.producerStreamId, producerType: "Browser", producerVersion: hello.extensionVersion
            }, sessionHeaders);
        await send({ type: "CONNECT_PRODUCER", requestId: crypto.randomUUID(), protocolVersion: 2,
            connection, highestAcceptedSequence: 0, highestAcceptedDomSnapshotSequence: 0 });

        await send({ type: "OPEN_PERMISSION_UI", requestId: crypto.randomUUID(), protocolVersion: 2 });
        const permissionTarget = await waitForTarget(port, item => item.url.startsWith(`chrome-extension://${extensionId}/permission.html`));
        permission = await connect(permissionTarget);
        await waitFor(permission, "document.querySelector('#grant-button')?.disabled === false", 15000);
        await click(permission, "#grant-button");
        try {
            await waitFor(permission, "document.querySelector('#status')?.textContent?.includes('Access granted')",
                headless ? 15000 : 60000);
        } catch (error) {
            const diagnostic = await evaluate(permission, `({
                status: document.querySelector('#status')?.textContent,
                origin: document.querySelector('#target-origin')?.textContent,
                buttonDisabled: document.querySelector('#grant-button')?.disabled
            })`);
            diagnostic.targets = (await fetch(`http://127.0.0.1:${port}/json/list`).then(value => value.json()))
                .map(item => ({ type: item.type, url: item.url, title: item.title }));
            throw new Error(`${error.message}\n${JSON.stringify(diagnostic, null, 2)}`);
        }
        const grantedState = await send({ type: "GET_STATE", requestId: crypto.randomUUID(), protocolVersion: 2 });
        if (!grantedState.permissionGranted) throw new Error("Runtime target permission was not granted.");

        await request("POST", `/api/public/sessions/${started.sessionId}/interfaces/${execution.executionId}/start`, undefined, sessionHeaders);
        const task = execution.tasks[0];
        await request("POST", `/api/public/sessions/${started.sessionId}/interfaces/${execution.executionId}/tasks/${task.executionId}/start`, undefined, sessionHeaders);
        await send({ type: "ACTIVATE_AND_OPEN", requestId: crypto.randomUUID(), protocolVersion: 2 });
        const targetDescriptor = await waitForTarget(port, item => item.url.startsWith(targetUrl));
        target = await connect(targetDescriptor);
        await waitFor(target, "document.readyState === 'complete'", 15000);
        await waitFor(target, "document.querySelector('[data-cognitive-load-overlay]') !== null", 15000);
        await waitForState(send, state => state.highestCommittedDomFeatureSnapshotSequence >= 1, 20000);

        await move(target, 200, 250); await delay(120); await move(target, 500, 400);
        await click(target, "#error-option");
        await evaluate(target, `(() => { const node=document.createElement('section'); node.style.minHeight='2000px'; node.innerHTML='<button type="button">Safe dynamic control</button>'; document.body.append(node); })()`);
        await evaluate(target, "scrollTo(0, 600)");
        await waitForRecentEvent(send, "scroll", 15000);
        await evaluate(target, "scrollTo(0, 0)");
        await click(target, "#complete-task");
        const completionState = await waitForState(send, state => state.completionSignal?.rule === "ElementClick", 15000);
        await waitForState(send, state => state.highestCommittedDomFeatureSnapshotSequence >= 2, 20000);
        await evaluate(target, "history.pushState({}, '', '/join/external-e2e-spa')");
        await waitForState(send, state => state.highestCommittedDomFeatureSnapshotSequence >= 3, 20000);
        const beforeStop = await send({ type: "GET_STATE", requestId: crypto.randomUUID(), protocolVersion: 2 });
        const replay = await send({ type: "REPLAY_LAST_DOM_FEATURE_BATCH", requestId: crypto.randomUUID(), protocolVersion: 2 });

        await request("POST", `/api/public/sessions/${started.sessionId}/interfaces/${execution.executionId}/tasks/${task.executionId}/complete`, undefined, sessionHeaders);
        await request("POST", `/api/public/sessions/${started.sessionId}/interfaces/${execution.executionId}/telemetry-stop`, undefined, sessionHeaders);
        await send({ type: "STOP_TELEMETRY", requestId: crypto.randomUUID(), protocolVersion: 2 });
        const sealed = await waitForState(send, state => state.sealed === true, 30000);
        await request("POST", `/api/public/sessions/${started.sessionId}/interfaces/${execution.executionId}/complete`, undefined, sessionHeaders);
        const recordedReference = await request("POST",
            `/api/admin/tasks/${task.experimentTaskId}/reference/from-execution/${task.executionId}`);
        const confirmedReference = await request("POST",
            `/api/admin/tasks/${task.experimentTaskId}/reference/${recordedReference.referenceExecutionId}/confirm`);

        process.stdout.write(JSON.stringify({
            experimentId: experiment.id,
            sessionId: started.sessionId,
            externalExecutionId: execution.executionId,
            producerStreamId: connection.producerStreamId,
            extensionId,
            chromeRuntime,
            runtimeOriginPermission: grantedState.permissionGranted,
            taskCompletionRule: completionState.completionSignal.rule,
            researcherOverlay: true,
            externalReferenceReady: confirmedReference.ready,
            highestAcceptedSequence: sealed.highestCommitted,
            highestAcceptedDomSnapshotSequence: sealed.highestCommittedDomFeatureSnapshotSequence,
            snapshotSequenceIndependent: beforeStop.nextDomFeatureSnapshotSequence !== beforeStop.nextSequenceNumber,
            snapshotRetryDuplicates: replay.acknowledgement.duplicateCount,
            droppedEvents: sealed.dropped,
            droppedSnapshots: sealed.droppedDomFeatureSnapshots,
            sealed: sealed.sealed
        }, null, 2) + "\n");
    } finally {
        target?.close(); permission?.close(); participant?.close(); chrome.kill();
    }
}

async function sendExternal(client, extensionId, message) {
    return evaluate(client, `new Promise((resolve,reject)=>chrome.runtime.sendMessage(${JSON.stringify(extensionId)},${JSON.stringify(message)},response=>chrome.runtime.lastError?reject(new Error(chrome.runtime.lastError.message)):resolve(response)))`);
}
async function waitForState(send, predicate, timeout) {
    const deadline = Date.now() + timeout;
    let lastState;
    while (Date.now() < deadline) {
        const state = await send({ type: "GET_STATE", requestId: crypto.randomUUID(), protocolVersion: 2 });
        lastState = state;
        if (predicate(state)) return state;
        await delay(100);
    }
    throw new Error(`Extension state did not reach the expected condition.\n${JSON.stringify(lastState, null, 2)}`);
}
async function waitForRecentEvent(send, eventType, timeout) {
    const deadline = Date.now() + timeout;
    while (Date.now() < deadline) {
        const recent = await send({ type: "GET_RECENT_EVENTS", requestId: crypto.randomUUID(), protocolVersion: 2 });
        if (recent.events?.some(item => item.eventType === eventType)) return;
        await delay(100);
    }
    throw new Error(`Extension did not capture a ${eventType} event.`);
}
async function request(method, pathName, body, headers = {}) {
    const payload = body === undefined ? undefined : JSON.stringify(body);
    return new Promise((resolve, reject) => {
        const operation = httpsRequest(new URL(api + pathName), { method, rejectUnauthorized: false,
            headers: { ...(payload === undefined ? {} : { "Content-Type": "application/json", "Content-Length": Buffer.byteLength(payload) }), ...headers }
        }, response => {
            const chunks = []; response.on("data", chunk => chunks.push(chunk)); response.on("end", () => {
                const text = Buffer.concat(chunks).toString("utf8");
                if ((response.statusCode ?? 500) >= 400) reject(new Error(`${method} ${pathName}: HTTP ${response.statusCode} ${text}`));
                else resolve(text ? JSON.parse(text) : undefined);
            });
        });
        operation.on("error", reject); if (payload !== undefined) operation.write(payload); operation.end();
    });
}
async function findExtensionId(port) {
    const target = await waitForTarget(port, item => item.type === "service_worker"
        && item.url.startsWith("chrome-extension://")
        && item.url.endsWith("/dist/background.js"));
    return new URL(target.url).host;
}
async function waitForTarget(port, predicate, timeout = 15000) {
    const deadline = Date.now() + timeout;
    while (Date.now() < deadline) {
        const targets = await fetch(`http://127.0.0.1:${port}/json/list`).then(value => value.json());
        const match = targets.find(predicate); if (match) return match; await delay(100);
    }
    throw new Error("Chrome target was not created.");
}
async function newTarget(port, url) { return fetch(`http://127.0.0.1:${port}/json/new?${encodeURIComponent(url)}`, { method: "PUT" }).then(value => value.json()); }
async function connect(target) { const client = new CdpClient(target.webSocketDebuggerUrl); await client.open(); await client.send("Page.enable"); await client.send("Runtime.enable"); return client; }
async function click(client, selector) { const point = await evaluate(client, `(() => { const r=document.querySelector(${JSON.stringify(selector)}).getBoundingClientRect(); return {x:r.x+r.width/2,y:r.y+r.height/2}; })()`); await move(client, point.x, point.y); await client.send("Input.dispatchMouseEvent", {type:"mousePressed",x:point.x,y:point.y,button:"left",clickCount:1}); await client.send("Input.dispatchMouseEvent", {type:"mouseReleased",x:point.x,y:point.y,button:"left",clickCount:1}); }
async function move(client, x, y) { await client.send("Input.dispatchMouseEvent", {type:"mouseMoved",x,y}); }
async function evaluate(client, expression) { const result = await client.send("Runtime.evaluate", {expression,awaitPromise:true,returnByValue:true}); if(result.exceptionDetails)throw new Error(result.exceptionDetails.exception?.description??result.exceptionDetails.text); return result.result.value; }
async function waitFor(client, expression, timeout) { const deadline=Date.now()+timeout; while(Date.now()<deadline){if(await evaluate(client,expression).catch(()=>false))return;await delay(50);}throw new Error(`Timed out: ${expression}`); }
function delay(ms) { return new Promise(resolve => setTimeout(resolve, ms)); }
function findChromium() { const candidates=[process.env.CHROME_PATH,"C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe","C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe"].filter(Boolean); const found=candidates.find(existsSync); if(!found)throw new Error("Chrome or Edge not found."); return found; }
async function readDebuggerPort(profile) { const file=path.join(profile,"DevToolsActivePort"); for(let i=0;i<300;i++){try{return Number((await readFile(file,"utf8")).split(/\r?\n/,1)[0]);}catch{await delay(50);}}throw new Error("Chromium debugger unavailable."); }
class CdpClient { constructor(url){this.socket=new WebSocket(url);this.id=1;this.pending=new Map();this.socket.on("message",data=>{const message=JSON.parse(data.toString());const pending=this.pending.get(message.id);if(!pending)return;this.pending.delete(message.id);message.error?pending.reject(new Error(message.error.message)):pending.resolve(message.result);});} open(){return new Promise((resolve,reject)=>{this.socket.once("open",resolve);this.socket.once("error",reject);});} send(method,params={}){const id=this.id++;return new Promise((resolve,reject)=>{this.pending.set(id,{resolve,reject});this.socket.send(JSON.stringify({id,method,params}));});} close(){this.socket.close();} }

await main();
