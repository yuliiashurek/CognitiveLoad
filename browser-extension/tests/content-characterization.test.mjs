import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { existsSync } from "node:fs";
import { createServer } from "node:http";
import { mkdtemp, readFile, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";
import { build } from "esbuild";
import { WebSocket } from "ws";

const extensionRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const fixtureHtml = `<!doctype html>
<html><head><style>
  body { margin: 0; min-height: 2400px; }
  main { display: block; }
  button, a, input { display: block; width: 160px; height: 40px; margin: 8px; }
  .hidden { display: none; }
</style></head><body>
  <main><h1>Fixture</h1>
    <button id="sensitive-button" role="button">Private label</button>
    <button id="second-button">Second</button>
    <a href="/not-collected?secret=yes">Link</a>
    <input value="private value">
    <div class="hidden"><button>Hidden</button></div>
  </main>
</body></html>`;

const chromeMock = `(() => {
  globalThis.__clMessages = [];
  globalThis.__clAttachAttempts = 0;
  globalThis.__clErrors = [];
  addEventListener("error", event => globalThis.__clErrors.push(String(event.error?.stack || event.message)));
  addEventListener("unhandledrejection", event => globalThis.__clErrors.push(String(event.reason?.stack || event.reason)));
  globalThis.__clContentListeners = [];
  globalThis.__clRemovedListenerTypes = [];
  globalThis.__clMutationDisconnects = 0;
  globalThis.__clClearedTimeouts = 0;
  globalThis.__clClearedIntervals = 0;
  const nativeRemoveEventListener = EventTarget.prototype.removeEventListener;
  EventTarget.prototype.removeEventListener = function(type, listener, options) {
    globalThis.__clRemovedListenerTypes.push(type);
    return nativeRemoveEventListener.call(this, type, listener, options);
  };
  const NativeMutationObserver = globalThis.MutationObserver;
  globalThis.MutationObserver = class extends NativeMutationObserver {
    disconnect() { globalThis.__clMutationDisconnects++; return super.disconnect(); }
  };
  const nativeClearTimeout = globalThis.clearTimeout.bind(globalThis);
  globalThis.clearTimeout = id => { globalThis.__clClearedTimeouts++; return nativeClearTimeout(id); };
  const nativeClearInterval = globalThis.clearInterval.bind(globalThis);
  globalThis.clearInterval = id => { globalThis.__clClearedIntervals++; return nativeClearInterval(id); };
  globalThis.chrome = {
    runtime: {
      onMessage: { addListener(listener) { globalThis.__clContentListeners.push(listener); } },
      async sendMessage(message) {
        globalThis.__clMessages.push(structuredClone(message));
        if (message?.type === "CONTENT_ATTACH") {
          const path = location.pathname;
          globalThis.__clAttachAttempts++;
          if (path === "/auto-steps" && !globalThis.__automaticRule) return { accepted: false };
          if (path === "/activation-retry" && globalThis.__clAttachAttempts <= 3)
            return { accepted: false };
          const completionRule = path === "/second"
            ? { type: "ElementClick", configuration: { selector: "#second-button" } }
            : { type: "Manual", configuration: {} };
          return { accepted: true, initialDomFeatureTrigger: "execution-start",
            trackingMode: path === "/first" || path === "/auto-steps" ? "participant" : path === "/reference-steps" ? "verification" : "researcher",
            experimentTaskId: "bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb",
            sessionTaskExecutionId: "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa",
            completionRule,
            significantActions: path === "/configured-actions" ? [{selector:"#second-button",action:"configured-action"}] : [],
            errorDefinitions: path === "/error-states" ? [{selector:"#validation-error",severity:"Major",trigger:"visible"}] : [],
            taskSteps: path === "/auto-steps" ? [{ id: "11111111-1111-4111-8111-111111111111", order: 1,
              instruction: "Open attachments", isRequired: true, completionSignatureJson: JSON.stringify(globalThis.__automaticRule) }] : path === "/reference-steps" ? [
              { id: "11111111-1111-4111-8111-111111111111", order: 1, instruction: "Перший пункт", isRequired: true },
              { id: "22222222-2222-4222-8222-222222222222", order: 2, instruction: "Другий пункт", isRequired: true }
            ] : [] };
        }
        if (message?.type === "CLOCK_PROBE") return { ok: false };
        return { ok: true };
      }
    }
  };
  globalThis.__clStopCapture = () => {
    for (const listener of globalThis.__clContentListeners) listener({ type: "STOP_CAPTURE" });
  };
})();`;

test("content script characterization remains stable across core extraction", async t =>
{
	const bundle = await build({
		entryPoints: [path.join(extensionRoot, "src", "content.ts")],
		bundle: true,
		write: false,
		format: "iife",
		platform: "browser",
		target: "chrome102",
		logLevel: "silent"
	}).then(result => result.outputFiles[0].text);
	const verificationBundle = await build({
		entryPoints: [path.join(extensionRoot, "src", "result-verification.ts")],
		bundle: true,
		write: false,
		format: "iife",
		globalName: "verification",
		platform: "browser",
		target: "chrome102"
	}).then(result => result.outputFiles[0].text);
	const automaticBundle = await build({
		entryPoints: [path.join(extensionRoot, "src", "automatic-result.ts")],
		bundle: true,
		write: false,
		format: "iife",
		globalName: "automatic",
		platform: "browser",
		target: "chrome102"
	}).then(result => result.outputFiles[0].text);

	const fixtureServer = createServer((request, response) =>
	{
		if (request.url?.startsWith('/pixel.svg'))
		{
			response.writeHead(200, {
				"Content-Type": "image/svg+xml",
				"Cache-Control": "no-store"
			});
			response.end(
				'<svg xmlns="http://www.w3.org/2000/svg" width="20" height="20"><rect width="20" height="20"/></svg>');
			return;
		}
		response.writeHead(200, {
			"Content-Type": "text/html; charset=utf-8",
			"Cache-Control": "no-store"
		});
		response.end(fixtureHtml.replace("Fixture", request.url?.startsWith("/second") ? "Second document" : "Fixture"));
	});
	await listen(fixtureServer);
	const fixtureAddress = fixtureServer.address();
	assert.ok(fixtureAddress && typeof fixtureAddress === "object");
	const fixtureOrigin = `http://127.0.0.1:${fixtureAddress.port}`;

	const profile = await mkdtemp(path.join(tmpdir(), "cognitive-load-content-characterization-"));
	const chrome = spawn(findChromium(), [
		"--headless=new", "--disable-gpu", "--disable-background-networking", "--no-first-run",
		"--no-default-browser-check", "--remote-debugging-port=0", `--user-data-dir=${profile}`,
		"--window-size=1280,720", "about:blank"
	], {
		stdio: "ignore",
		windowsHide: true
	});

	let cdp;
	try
	{
		const debuggerPort = await readDebuggerPort(profile);
		const target = await fetch(`http://127.0.0.1:${debuggerPort}/json/new?about%3Ablank`, { method: "PUT" })
			.then(assertResponse).then(response => response.json());
		cdp = new CdpClient(target.webSocketDebuggerUrl);
		await cdp.open();
		await cdp.send("DOM.enable");
		await cdp.send("Page.enable");
		await cdp.send("Runtime.enable");
		await cdp.send("Page.addScriptToEvaluateOnNewDocument", { source: chromeMock });
		await cdp.send("Page.addScriptToEvaluateOnNewDocument", {
			source: `(() => {
          if (location.pathname !== "/second") return;
          const removeEarlyOverlay = new MutationObserver(() => {
            const overlay = document.querySelector('[data-cognitive-load-overlay]');
            if (!overlay) return;
            overlay.remove();
            removeEarlyOverlay.disconnect();
          });
          removeEarlyOverlay.observe(document.documentElement, { childList: true });
        })();` });
		await cdp.send("Page.addScriptToEvaluateOnNewDocument", { source: bundle });
		await cdp.send("Page.addScriptToEvaluateOnNewDocument", { source: verificationBundle });
		await navigate(cdp, `${fixtureOrigin}/first?private=query#private-fragment`);
		await waitFor(cdp,
			`globalThis.__clMessages.some(message => message.type === "CAPTURE_EVENT" && message.eventType === "document-ready")`);
		await waitFor(cdp, `globalThis.__clMessages.some(message => message.type === "DOM_FEATURE_SNAPSHOT")`, 2500);

		await t.test("participant mode does not render the researcher overlay", async () =>
		{
			assert.equal(await evaluate(cdp, `document.querySelector('[data-cognitive-load-overlay]') === null`), true);
		});

		await t.test("click payload and element identity are privacy-safe and document-local", async () =>
		{
			await evaluate(cdp, `(() => {
                const first = document.querySelector("#sensitive-button");
                const second = document.querySelector("#second-button");
                first.dispatchEvent(new MouseEvent("click", { bubbles: true, composed: true, clientX: 31, clientY: 47 }));
                first.dispatchEvent(new MouseEvent("click", { bubbles: true, composed: true, clientX: 32, clientY: 48 }));
                second.dispatchEvent(new MouseEvent("click", { bubbles: true, composed: true, clientX: 51, clientY: 67 }));
            })()`);
			const clicks = await messages(cdp, "CAPTURE_EVENT", "click");
			assert.equal(clicks.length, 3);
			assert.equal(clicks[0].payload.clientX, 31);
			assert.equal(clicks[0].payload.clientY, 47);
			assert.equal(clicks[0].payload.element.elementInstanceId, clicks[1].payload.element.elementInstanceId);
			assert.notEqual(clicks[0].payload.element.elementInstanceId, clicks[2].payload.element.elementInstanceId);
			assert.equal(clicks[0].payload.element.tag, "button");
			assert.equal(clicks[0].payload.element.role, "button");
			const serialized = JSON.stringify(clicks);
			for (const forbidden of ["sensitive-button", "Private label", "private value", "not-collected", "secret=yes"])
				assert.equal(serialized.includes(forbidden), false, forbidden);
		});

		await t.test("generated clicks without coordinates do not serialize normalized coordinates as null",
			async () =>
		{
			await evaluate(cdp,
				`document.querySelector("#sensitive-button").dispatchEvent(new Event("click", { bubbles: true, composed: true }))`);
			const clicks = await messages(cdp, "CAPTURE_EVENT", "click");
			const payload = JSON.parse(JSON.stringify(clicks.at(-1).payload));
			assert.equal(Object.hasOwn(payload, "normalizedX"), false);
			assert.equal(Object.hasOwn(payload, "normalizedY"), false);
			assert.equal(payload.element.tag, "button");
		});

		await t.test("background div and svg clicks are raw clicks, not meaningful actions", async () =>
		{
			const before = (await messages(cdp, "CAPTURE_EVENT", "meaningful-interaction")).length;
			await evaluate(cdp, `(() => {
                const control = document.createElement("div");
                control.innerHTML = '<svg></svg>';
                document.body.append(control);
                control.click();
                control.firstElementChild.dispatchEvent(new MouseEvent("click", { bubbles: true, composed: true }));
                control.remove();
            })()`);
			await delay(100);
			const actions = (await messages(cdp, "CAPTURE_EVENT", "meaningful-interaction")).slice(before);
			assert.equal(actions.length, 0);
			assert.ok(actions.every(x => x.payload.action === "control-click"));
		});

		await t.test("scroll reports absolute, previous and delta positions", async () =>
		{
			await evaluate(cdp, `scrollTo(0, 320)`);
			await waitFor(cdp,
				`globalThis.__clMessages.some(message => message.type === "CAPTURE_EVENT" && message.eventType === "scroll" && message.payload.scrollY === 320)`);
			await evaluate(cdp, `scrollTo(0, 610)`);
			await waitFor(cdp,
				`globalThis.__clMessages.some(message => message.type === "CAPTURE_EVENT" && message.eventType === "scroll" && message.payload.scrollY === 610)`);
			const scrolls = await messages(cdp, "CAPTURE_EVENT", "scroll");
			const first = scrolls.find(event => event.payload.scrollY === 320);
			const second = scrolls.find(event => event.payload.scrollY === 610);
			assert.equal(first.payload.previousScrollY, 0);
			assert.equal(first.payload.deltaY, 320);
			assert.equal(second.payload.previousScrollY, 320);
			assert.equal(second.payload.deltaY, 290);
		});

		await t.test("pointer sampling captures at most one point per 33 ms", async () =>
		{
			await evaluate(cdp,
				`document.dispatchEvent(new PointerEvent("pointermove", { bubbles: true, clientX: 10, clientY: 20 }));
				document.dispatchEvent(new PointerEvent("pointermove", { bubbles: true, clientX: 11, clientY: 21 }))`);
			await delay(110);
			await evaluate(cdp,
				`document.dispatchEvent(new PointerEvent("pointermove", { bubbles: true, clientX: 12, clientY: 22 }))`);
			const pointers = await messages(cdp, "CAPTURE_EVENT", "pointer");
			assert.equal(pointers.length, 2);
			assert.deepEqual(pointers.map(event => event.payload.clientX), [10, 12]);
		});

		let firstDocumentId;
		await t.test("privacy context and SPA navigation retain the document id", async () =>
		{
			const started = (await messages(cdp, "CAPTURE_EVENT", "document-start"))[0];
			firstDocumentId = started.documentInstanceId;
			assert.match(firstDocumentId, /^[0-9a-f-]{36}$/i);
			assert.equal(started.payload.origin, fixtureOrigin);
			assert.match(started.payload.pageKey, /^p1_[A-Za-z0-9_-]{22}$/);
			assert.doesNotMatch(JSON.stringify(started), /private=query|private-fragment/);

			await evaluate(cdp, `history.pushState({}, "", "/spa/changed?new-secret=yes#hidden")`);
			await waitFor(cdp,
				`globalThis.__clMessages.some(message => message.type === "CAPTURE_EVENT" && message.eventType === "page-navigation")`,
				1800);
			const navigation = (await messages(cdp, "CAPTURE_EVENT", "page-navigation")).at(-1);
			assert.equal(navigation.documentInstanceId, firstDocumentId);
			assert.notEqual(navigation.payload.pageKey, started.payload.pageKey);
			assert.doesNotMatch(JSON.stringify(navigation), /spa\/changed|new-secret|hidden/);
			await waitFor(cdp,
				`globalThis.__clMessages.filter(message => message.type === "DOM_FEATURE_SNAPSHOT").length === 2`, 1800);
			const spaSnapshot = (await messages(cdp, "DOM_FEATURE_SNAPSHOT"))[1];
			assert.equal(spaSnapshot.snapshot.trigger, "spa-navigation");
			assert.equal(spaSnapshot.snapshot.documentInstanceId, firstDocumentId);
		});

		await t.test("snapshot scheduling preserves forced initial, debounce and trigger priority", async () =>
		{
			const initial = await messages(cdp, "DOM_FEATURE_SNAPSHOT");
			assert.equal(initial.length, 2);
			assert.equal(initial[0].snapshot.trigger, "execution-start");
			assert.equal(initial[0].snapshot.documentInstanceId, firstDocumentId);
			assert.equal(initial[0].snapshot.schemaVersion, 1);
			assert.equal(initial[0].snapshot.extractorVersion, "rendered-dom-features/1.0.0-spike");
			assert.equal(initial[0].snapshot.features.buttonsCount, 2);
			assert.equal(initial[0].snapshot.features.inputsCount, 1);
			assert.equal(initial[0].snapshot.features.linksCount, 1);

			await evaluate(cdp, `(() => {
                for (let index = 0; index < 4; index++) {
                    const button = document.createElement("button");
                    button.textContent = "dynamic";
                    document.querySelector("main").append(button);
                }
            })()`);
			await delay(350);
			assert.equal((await messages(cdp, "DOM_FEATURE_SNAPSHOT")).length, 2);
			await waitFor(cdp,
				`globalThis.__clMessages.filter(message => message.type === "DOM_FEATURE_SNAPSHOT").length === 3`, 1800);
			const mutation = (await messages(cdp, "DOM_FEATURE_SNAPSHOT"))[2];
			assert.equal(mutation.snapshot.trigger, "dom-mutation");
			assert.equal(mutation.snapshot.features.buttonsCount, 6);

			await evaluate(cdp, `(() => {
                const node = document.createElement("section");
                node.style.height = "20px";
                document.querySelector("main").append(node);
                history.pushState({}, "", "/spa/priority");
            })()`);
			await waitFor(cdp,
				`globalThis.__clMessages.filter(message => message.type === "DOM_FEATURE_SNAPSHOT").length === 4`, 2200);
			const prioritized = (await messages(cdp, "DOM_FEATURE_SNAPSHOT"))[3];
			assert.equal(prioritized.snapshot.trigger, "spa-navigation");
		});

		await t.test("full-page navigation creates a new document id", async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/second?another-secret=yes#private`);
			try
			{
				await waitFor(cdp,
					`globalThis.__clMessages.some(message => message.type === "CAPTURE_EVENT" && message.eventType === "document-start")`);
			}
			catch (error)
			{
				throw new Error(`${error.message}; diagnostics=${JSON.stringify(await evaluate(cdp,
					`({ errors: globalThis.__clErrors, messages: globalThis.__clMessages, path: location.pathname })`))}`);
			}
			const secondStart = (await messages(cdp, "CAPTURE_EVENT", "document-start"))[0];
			assert.notEqual(secondStart.documentInstanceId, firstDocumentId);
			assert.doesNotMatch(JSON.stringify(secondStart), /another-secret|private/);
			await waitFor(cdp, `document.querySelector('[data-cognitive-load-overlay]') !== null`, 3000);
			assert.equal(await evaluate(cdp,
				`document.readyState === "complete" && document.querySelector('[data-cognitive-load-overlay]') !== null`),
				true);
			await evaluate(cdp, `document.querySelector('[data-cognitive-load-overlay]').remove()`);
			await waitFor(cdp, `document.querySelector('[data-cognitive-load-overlay]') !== null`, 3000);
			await evaluate(cdp, `document.querySelector('#second-button').click()`);
			await waitFor(cdp, `globalThis.__clMessages.some(message => message.type === "COMPLETION_SIGNAL")`);
			const signals = await messages(cdp, "COMPLETION_SIGNAL");
			assert.equal(signals.length, 1);
			assert.equal(signals[0].rule, "ElementClick");
			assert.equal(signals[0].sessionTaskExecutionId, "aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa");
			await evaluate(cdp, `globalThis.__clContentListeners.forEach(listener => listener({
                type: "UPDATE_GAZE_POINT", x: 0.25, y: 0.75, visible: true }))`);
			assert.equal(await evaluate(cdp, `document.querySelector('[data-cognitive-load-overlay]') !== null`), true);
		});

		await t.test("manual researcher overlay can signal task completion", async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/manual-researcher`);
			await waitFor(cdp, `document.querySelector('[data-cognitive-load-overlay]') !== null`, 3000);
			const documentNode = await cdp.send("DOM.getDocument", {
				depth: -1,
				pierce: true
			});
			const finishNode = findNodeByAttribute(documentNode.root, "data-complete-task");
			assert.ok(finishNode, "manual completion button was not rendered in the researcher overlay");
			const resolved = await cdp.send("DOM.resolveNode", { nodeId: finishNode.nodeId });
			await cdp.send("Runtime.callFunctionOn", {
				objectId: resolved.object.objectId,
				functionDeclaration: "function () { this.click(); }"
			});
			await waitFor(cdp, `globalThis.__clMessages.some(message => message.type === "COMPLETION_SIGNAL")`);
			const signals = await messages(cdp, "COMPLETION_SIGNAL");
			assert.equal(signals.length, 1);
			assert.equal(signals[0].rule, "ReferenceFinished");
			assert.equal(await evaluate(cdp, `document.querySelector('[data-cognitive-load-overlay]') === null`), true);
			assert.equal((await messages(cdp, "CAPTURE_EVENT", "click")).length, 0);
			assert.equal((await messages(cdp, "CAPTURE_EVENT", "meaningful-interaction")).length, 0);
		});

		await t.test("semantic result identity survives sorting and generated IDs but rejects a different row",
			async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/verification-fixture`);
			const result = await evaluate(cdp, `(async () => {
                const area = document.createElement('div');
                area.innerHTML = '<table><tbody><tr aria-selected="false" id="first"><td>File A</td></tr><tr aria-selected="false" id="other"><td>File B</td></tr></tbody></table>';
                document.body.append(area);
                const before = await verification.captureVerificationState();
                area.querySelector('#first').setAttribute('aria-selected','true');
                const after = await verification.captureVerificationState();
                const selected = verification.proposeResults(before, after).filter(x => x.property === 'selected').map(({label,...x}) => x);
                const rule = JSON.stringify({version:2,origin:location.origin,pageIdentity:after.pageIdentity,reviewed:true,assertions:selected});
                const row = area.querySelector('#first'); row.id='random-id-99'; row.parentNode.append(row);
                const correct = verification.evaluateResult(await verification.captureVerificationState(),rule);
                row.setAttribute('aria-selected','false'); area.querySelector('#other').setAttribute('aria-selected','true');
                const wrong = verification.evaluateResult(await verification.captureVerificationState(),rule);
                const serialized = JSON.stringify(after);
                return {correct, wrong, count:selected.length, leaks:serialized.includes('File A')};
            })()`);
			assert.deepEqual(result, {
				correct: 'matched',
				wrong: 'not-matched',
				count: 1,
				leaks: false
			});
		});

		await t.test("images require loaded content and resource identity; duplicate controls are inconclusive",
			async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/verification-images`);
			const result = await evaluate(cdp, `(async () => {
                const before = await verification.captureVerificationState();
                const img = document.createElement('img'); img.alt='Report preview'; document.body.append(img);
                async function load(src) { await new Promise(resolve => { img.onload=resolve; img.onerror=resolve; img.src=src; }); }
                await load('/pixel.svg?PHPSESSID=first');
                const after = await verification.captureVerificationState();
                const choices = verification.proposeResults(before,after);
                const image = choices.find(x => x.property==='loaded');
                const {label,...assertion} = image;
                const rule = JSON.stringify({version:2,origin:location.origin,pageIdentity:after.pageIdentity,reviewed:true,assertions:[assertion]});
                const placeholderOffered = choices.some(x => x.key===image.key && x.property==='visible');
                await load('/pixel.svg?PHPSESSID=second');
                const rotated = verification.evaluateResult(await verification.captureVerificationState(),rule);
                await load('/broken-image.svg');
                const broken = verification.evaluateResult(await verification.captureVerificationState(),rule);
                const brokenLoaded = (await verification.captureVerificationState()).observations.filter(x => x.property==='loaded').map(x => x.value);
                const clone = document.querySelector('#second-button').cloneNode(true); document.body.append(clone);
                const duplicate = await verification.captureVerificationState();
                const visible = duplicate.observations.filter(x => x.property==='visible');
                const repeated = visible.find(x => visible.filter(y => y.key===x.key).length > 1);
                const duplicateResult = verification.evaluateResult(duplicate,JSON.stringify({version:2,origin:location.origin,pageIdentity:duplicate.pageIdentity,reviewed:true,assertions:[repeated]}));
                return {placeholderOffered,rotated,broken,brokenLoaded,duplicateResult};
            })()`);
			assert.equal(result.placeholderOffered, false);
			assert.equal(result.rotated, 'matched');
			assert.notEqual(result.broken, 'matched');
			assert.deepEqual(result.brokenLoaded, [false]);
			assert.equal(result.duplicateResult, 'inconclusive');
		});

		await t.test("custom div screens, dates, row choice, shadow DOM and same-origin frames are recognized",
			async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/custom-dom`);
			await evaluate(cdp, automaticBundle);
			const result = await evaluate(cdp, `(async () => {
                const main = document.querySelector('main');
                main.innerHTML = '<div>Orders overview</div><div>Customer records</div><div>Updated 12.10.2026 21:05:17</div>';
                const before = await automatic.captureScreen(document);
                main.innerHTML = '<div>Attachments</div><div>Document preview</div><div>Download report42.pdf</div><div>Updated 12.10.2026 21:05:17</div>';
                const after = await automatic.captureScreen(document);
                const rule = {version:3,origin:location.origin,before,after,actions:[]};
                main.lastChild.textContent = 'Updated 13.10.2026 22:09:52';
                const rotated = automatic.evaluateAutomatic(rule,location.origin,await automatic.captureScreen(document));
                main.innerHTML = '<div>Orders overview</div><div>Customer records</div><div>Updated 13.10.2026 22:09:52</div>';
                const unchanged = automatic.evaluateAutomatic(rule,location.origin,await automatic.captureScreen(document));
                main.innerHTML = '<div class="row">Report A</div><div class="row">Report B</div>';
                const table = await automatic.captureScreen(document);
                main.firstChild.className = 'row selected';
                const selected = await automatic.captureScreen(document);
                main.firstChild.className = 'row'; main.lastChild.className = 'row selected';
                const wrong = automatic.evaluateAutomatic({version:3,origin:location.origin,before:table,after:selected,actions:[]},location.origin,await automatic.captureScreen(document));
                main.innerHTML = '<div id="host"></div><iframe></iframe>';
                main.firstChild.attachShadow({mode:'open'}).innerHTML='<div>Shadow preview document</div>';
                main.lastChild.contentDocument.body.innerHTML='<div>Frame attachment</div>';
                const nested = await automatic.captureScreen(document);
                const privateTextStored = JSON.stringify(nested).includes('attachment');
                return {rotated,unchanged,wrong,nestedText:nested.text.length,privateTextStored};
            })()`);
			assert.equal(result.rotated.outcome, "matched");
			assert.notEqual(result.unchanged.outcome, "matched");
			assert.notEqual(result.wrong.outcome, "matched");
			assert.ok(result.nestedText > 4);
			assert.equal(result.privateTextStored, false);
		});

		await t.test("participant stays on a recognized result until explicitly finishing the step", async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/auto-steps`);
			await evaluate(cdp, automaticBundle);
			await new Promise(resolve => setTimeout(resolve, 600));
			await evaluate(cdp, `(async () => {
                const main=document.querySelector('main');
                const initial='<div>Orders overview</div><div>Customer records</div>';
                main.innerHTML=initial; const before=await automatic.captureScreen(document);
                main.innerHTML='<div>Attachments</div><div>Preview document</div><div>Download report42.pdf</div>';
                const after=await automatic.captureScreen(document);
                globalThis.__automaticRule={version:3,origin:location.origin,before,after,actions:[]};
                main.innerHTML=initial;
                globalThis.__clContentListeners.forEach(listener=>listener({type:'ACTIVATE_CAPTURE'}));
            })()`);
			await waitFor(cdp, `document.querySelector('[data-cognitive-load-overlay]') !== null`);
			await new Promise(resolve => setTimeout(resolve, 2000));
			assert.equal((await messages(cdp, "COMPLETION_SIGNAL")).length, 0);
			await evaluate(cdp,
				`document.querySelector('main').innerHTML='<div>Attachments</div><div>Preview document</div><div>Download report42.pdf</div>'`);
			await new Promise(resolve => setTimeout(resolve, 1800));
			assert.equal((await messages(cdp, "COMPLETION_SIGNAL")).length, 0);
			assert.equal((await messages(cdp, "CAPTURE_EVENT", "result-confirmed")).length, 0);
			const tree = await cdp.send("DOM.getDocument", {
				depth: -1,
				pierce: true
			});
			const button = findNodeByAttribute(tree.root, "data-reference-checkpoint");
			const resolved = await cdp.send("DOM.resolveNode", { nodeId: button.nodeId });
			const participantPanel = await cdp.send("Runtime.callFunctionOn", {
				objectId: resolved.object.objectId,
				returnByValue: true,
				functionDeclaration: `function(){
                    const root=this.getRootNode(), panel=root.querySelector('.participant-panel');
                    const menu=root.querySelector('.developer-menu'), boxes=menu.querySelectorAll('input');
                    const collapsed=!menu.open, eventsHidden=menu.querySelector('ol').hidden;
                    globalThis.__clContentListeners.forEach(l=>l({type:'UPDATE_GAZE_POINT',x:.3,y:.4,visible:true}));
                    boxes[0].click(); boxes[1].click();
                    const marker=[...root.children].find(n=>n.style?.position==='fixed');
                    const gazeVisible=marker.style.display==='block';boxes[0].click();
                    return {collapsed, eventsHidden, gazeVisible, gazeHidden:marker.style.display==='none',
                        eventsVisible:!menu.querySelector('ol').hidden, grips:root.querySelectorAll('[data-resize-corner]').length,
                        instructionHeight:root.querySelector('.overview').getBoundingClientRect().height,
                        handleCursor:root.querySelector('strong').style.cursor,
                        bottomGap:panel.getBoundingClientRect().bottom-root.querySelector('.actions').getBoundingClientRect().bottom};
                }`
			});
			assert.deepEqual(Object.fromEntries(Object.entries(participantPanel.result.value).filter(
				([key]) => !['instructionHeight', 'bottomGap'].includes(key))), {
					collapsed: true,
					eventsHidden: true,
					gazeVisible: true,
					gazeHidden: true,
					eventsVisible: true,
					grips: 8,
					handleCursor: 'move'
				});
			assert.ok(participantPanel.result.value.instructionHeight > 100);
			assert.ok(participantPanel.result.value.bottomGap < 25);
			await cdp.send("Runtime.callFunctionOn", {
				objectId: resolved.object.objectId,
				functionDeclaration: "function(){this.click();this.click();this.click();}"
			});
			await waitFor(cdp, `globalThis.__clMessages.some(m=>m.type==='COMPLETION_SIGNAL')`, 6000);
			const finalPanel = await cdp.send("Runtime.callFunctionOn", {
				objectId: resolved.object.objectId, returnByValue: true,
				functionDeclaration: "function(){return this.getRootNode().querySelector('.meta').textContent;}"
			});
			assert.match(finalPanel.result.value, /1 із 1/);
			assert.equal((await messages(cdp, "COMPLETION_SIGNAL")).length, 1);
			const completed = (await messages(cdp, "CAPTURE_EVENT", "state-changed")).filter(
				x => x.payload.kind === 'participant-step-completed');
			assert.equal((await messages(cdp, "CAPTURE_EVENT", "result-confirmed")).length, 1);
			assert.equal(completed.length, 1);
			assert.equal(completed[0].payload.verificationMethod, "changed-screen-content");
			assert.ok(completed[0].payload.verificationScore >= .9);
			assert.deepEqual(await evaluate(cdp, `globalThis.__clErrors`), []);
		});

		await t.test("verified actions reject ambiguous or disabled controls and retain labelled context", async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/action-identity`);
			await evaluate(cdp, automaticBundle);
			const result = await evaluate(cdp, `(async()=>{
                const b=document.querySelector('#second-button');
                const original=await automatic.verifiedActivationFingerprint(b);
                const clone=b.cloneNode(true); clone.id='other'; b.parentNode.append(clone);
                const duplicate=await automatic.verifiedActivationFingerprint(b); clone.remove();
                b.disabled=true; const disabled=await automatic.verifiedActivationFingerprint(b); b.disabled=false;
                const section=document.createElement('section');section.setAttribute('aria-label','Other document');
                b.parentNode.append(section);section.append(b);
                const contextual=await automatic.verifiedActivationFingerprint(b);
                const custom=document.createElement('div');custom.title='Print';custom.style.cssText='cursor:pointer;width:80px;height:30px';section.append(custom);
                return {original:!!original,duplicate,disabled,different:original!==contextual,custom:!!await automatic.verifiedActivationFingerprint(custom)};
            })()`);
			assert.deepEqual(result, {
				original: true,
				duplicate: null,
				disabled: null,
				different: true,
				custom: true
			});
		});

		await t.test("action mode records a real activation and hides result controls", async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/reference-steps`);
			await waitFor(cdp, `document.querySelector('[data-cognitive-load-overlay]') !== null`, 3000);
			const position = await evaluate(cdp,
				`(()=>{const r=document.querySelector('#second-button').getBoundingClientRect();return {x:r.x+r.width/2,y:r.y+r.height/2};})()`);
			await cdp.send("Input.dispatchMouseEvent", {
				type: "mouseMoved",
				...position
			});
			await cdp.send("Input.dispatchMouseEvent", {
				type: "mousePressed",
				...position,
				button: "left",
				clickCount: 1
			});
			await cdp.send("Input.dispatchMouseEvent", {
				type: "mouseReleased",
				...position,
				button: "left",
				clickCount: 1
			});
			await delay(150);
			async function run(attribute, functionDeclaration)
			{
				const tree = await cdp.send("DOM.getDocument", {
					depth: -1,
					pierce: true
				});
				const node = findNodeByAttribute(tree.root, attribute);
				assert.ok(node, attribute);
				const resolved = await cdp.send("DOM.resolveNode", { nodeId: node.nodeId });
				return cdp.send("Runtime.callFunctionOn", {
					objectId: resolved.object.objectId,
					functionDeclaration,
					returnByValue: true
				});
			}
			await run("data-undo-reference", "function(){this.click();}");
			await delay(150);
			const progress = await messages(cdp, "UPDATE_TASK_STEP_PROGRESS");
			assert.deepEqual(progress.at(-1).automaticActions, []);
			await cdp.send("Input.dispatchMouseEvent", {
				type: "mouseMoved",
				...position
			});
			await cdp.send("Input.dispatchMouseEvent", {
				type: "mousePressed",
				...position,
				button: "left",
				clickCount: 1
			});
			await cdp.send("Input.dispatchMouseEvent", {
				type: "mouseReleased",
				...position,
				button: "left",
				clickCount: 1
			});
			await delay(150);
			await run("data-reference-checkpoint", "function(){this.click();}");
			await delay(1800);
			await run("data-completion-mode",
				`function(){this.closest('fieldset').querySelector('[value=action]').click();}`);
			const selected = await run("data-action-condition", `function(){
                if(this.options.length<2)return false;
                this.selectedIndex=1;this.dispatchEvent(new Event('change'));
                return this.parentNode.hidden===false && this.parentNode.nextElementSibling.hidden===true;
            }`);
			assert.equal(selected.result.value, true);
			await run("data-confirm-result", "function(){this.click();}");
			await waitFor(cdp, `globalThis.__clMessages.some(m=>m.payload?.kind==='reference-step-checkpoint')`);
			const checkpoints = (await messages(cdp, "CAPTURE_EVENT", "state-changed")).filter(
				x => x.payload.kind === 'reference-step-checkpoint');
			assert.equal(checkpoints[0].payload.detectedSignature.rule.mode, "action");
			assert.equal(checkpoints[0].payload.detectedSignature.rule.actions.length, 1);
			assert.deepEqual(checkpoints[0].payload.detectedSignature.rule.assertions, []);
		});

		await t.test("table comparison editor saves a changing timestamp as not-empty and validates length", async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/reference-steps`);
			await waitFor(cdp, `document.querySelector('[data-cognitive-load-overlay]') !== null`, 3000);
			await evaluate(cdp, `document.body.insertAdjacentHTML('beforeend','<table><thead><tr><th>Time</th></tr></thead><tbody><tr><td id="clock-cell">12:30:00</td></tr></tbody></table>')`);
			async function run(attribute, functionDeclaration)
			{
				const tree = await cdp.send("DOM.getDocument", { depth: -1, pierce: true });
				const node = findNodeByAttribute(tree.root, attribute);
				assert.ok(node, attribute);
				const resolved = await cdp.send("DOM.resolveNode", { nodeId: node.nodeId });
				const result = await cdp.send("Runtime.callFunctionOn", { objectId: resolved.object.objectId,
					functionDeclaration, returnByValue: true, awaitPromise: true });
				assert.equal(result.exceptionDetails, undefined);
				return result.result.value;
			}
			await run("data-reference-checkpoint", "function(){this.click();}");
			await delay(1500);
			await run("data-table-picker", "function(){this.click();}");
			await evaluate(cdp, `document.querySelector('#clock-cell').click()`);
			await delay(100);
			await evaluate(cdp, `window.dispatchEvent(new KeyboardEvent('keydown',{key:'Escape'}))`);
			assert.equal(await run("data-table-comparison", "function(){return this.options.length;}"), 6);
			const layout = await run("data-table-comparison", `function(){
				const row=this.closest('.table-condition-row'), input=row.querySelector('input'), remove=row.querySelector('button');
				const s=this.getBoundingClientRect(), i=input.getBoundingClientRect(), r=row.getBoundingClientRect();
				return {height:s.height, inputHeight:i.height, aligned:Math.abs(s.top-i.top)<1,
					fits:s.left>=r.left && remove.getBoundingClientRect().right<=r.right+1, background:getComputedStyle(this).backgroundColor};
			}`);
			assert.equal(layout.height, 36);
			assert.equal(layout.inputHeight, 36);
			assert.equal(layout.aligned, true);
			assert.equal(layout.fits, true);
			await run("data-table-comparison", "function(){this.closest('.table-condition-row').scrollIntoView({block:'center'});}");
			const preview = await cdp.send('Page.captureScreenshot', {format:'png'});
			await writeFile(path.join(extensionRoot, '../artifacts/development/table-comparison-preview.png'), Buffer.from(preview.data, 'base64'));
			await run("data-table-comparison", "function(){this.value='length-equals';this.dispatchEvent(new Event('change'));}");
			await delay(100);
			assert.deepEqual(await run("data-table-operand", "function(){return {type:this.type,value:this.value};}"), { type: "number", value: "8" });
			await run("data-table-operand", "function(){this.value='-1';this.dispatchEvent(new Event('input'));}");
			await delay(100);
			assert.equal(await run("data-confirm-result", "function(){return this.disabled;}"), true);
			await run("data-table-operand", "function(){this.value='5';this.dispatchEvent(new Event('input'));}");
			await delay(100);
			assert.equal(await run("data-confirm-result", "function(){return this.disabled;}"), false);
			await run("data-table-comparison", "function(){this.value='not-empty';this.dispatchEvent(new Event('change'));}");
			await delay(100);
			assert.equal(await run("data-table-operand", "function(){return this.hidden;}"), true);
			await evaluate(cdp, `document.querySelector('#clock-cell').textContent='16:42:19'`);
			await run("data-confirm-result", "function(){this.click();}");
			await waitFor(cdp, `globalThis.__clMessages.some(m=>m.payload?.kind==='reference-step-checkpoint')`);
			const checkpoints = (await messages(cdp, "CAPTURE_EVENT", "state-changed")).filter(x => x.payload.kind === "reference-step-checkpoint");
			const rule = checkpoints[0].payload.detectedSignature.rule;
			assert.equal(checkpoints[0].payload.timingPolicy, "active-reference-v2");
			assert.ok(checkpoints[0].payload.durationMs >= 0);
			assert.equal(rule.tables[0].rows[0][0].operator, "not-empty");
			assert.match(rule.tables[0].rows[0][0].value, /^[a-f0-9]{64}$/);
			assert.equal(JSON.stringify(rule).includes("12:30:00"), false);
			assert.equal(JSON.stringify(rule).includes("16:42:19"), false);
		});

		await t.test("step reference requires explicit finish and preserves both checkpoints", async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/reference-steps`);
			await waitFor(cdp, `document.querySelector('[data-cognitive-load-overlay]') !== null`, 3000);
			async function click(attribute)
			{
				const documentNode = await cdp.send("DOM.getDocument", {
					depth: -1,
					pierce: true
				});
				const node = findNodeByAttribute(documentNode.root, attribute);
				assert.ok(node, attribute);
				const resolved = await cdp.send("DOM.resolveNode", { nodeId: node.nodeId });
				return cdp.send("Runtime.callFunctionOn", {
					objectId: resolved.object.objectId,
					functionDeclaration: "function () { this.click(); }"
				});
			}
			await click("data-pause-reference");
			const clicksBeforePause = (await messages(cdp, "CAPTURE_EVENT", "click")).length;
			await evaluate(cdp, `document.querySelector('#second-button').click()`);
			await delay(150);
			assert.equal((await messages(cdp, "CAPTURE_EVENT", "click")).length, clicksBeforePause);
			await click("data-pause-reference");
			await evaluate(cdp, `document.querySelector('#second-button').click()`);
			await delay(150);
			assert.ok((await messages(cdp, "CAPTURE_EVENT", "click")).length > clicksBeforePause);
			assert.equal((await messages(cdp, "COMPLETION_SIGNAL")).length, 0);
			await evaluate(cdp, `document.querySelector('#second-button').setAttribute('aria-expanded','true')`);
			await click("data-reference-checkpoint");
			await delay(1000);
			assert.equal((await messages(cdp, "CAPTURE_EVENT", "state-changed")).filter(
				x => x.payload.kind === "reference-step-checkpoint").length, 0);
			await click("data-all-result-conditions");
			const searchTree = await cdp.send("DOM.getDocument", {
				depth: -1,
				pierce: true
			});
			const searchNode = findNodeByAttribute(searchTree.root, "data-result-search");
			assert.ok(searchNode);
			const searchObject = await cdp.send("DOM.resolveNode", { nodeId: searchNode.nodeId });
			const searchResult = await cdp.send("Runtime.callFunctionOn", {
				objectId: searchObject.object.objectId,
				returnByValue: true,
				functionDeclaration: `function () {
                    this.value='no-such-element-987654'; this.dispatchEvent(new Event('input'));
                    const empty=Array.from(this.parentNode.querySelectorAll('label')).every(x=>x.style.display==='none');
                    this.value=''; this.dispatchEvent(new Event('input'));
                    return {empty, restored:Array.from(this.parentNode.querySelectorAll('label')).some(x=>x.style.display==='block')};
                }`
			});
			assert.deepEqual(searchResult.result.value, {
				empty: true,
				restored: true
			});
			await click("data-result-condition");
			const tabTree = await cdp.send("DOM.getDocument", {
				depth: -1,
				pierce: true
			});
			const tabNode = findNodeByAttribute(tabTree.root, "data-completion-mode");
			const tabObject = await cdp.send("DOM.resolveNode", { nodeId: tabNode.nodeId });
			const layoutCheck = await cdp.send("Runtime.callFunctionOn", {
				objectId: tabObject.object.objectId,
				returnByValue: true,
				functionDeclaration: `function(){
                    this.click();this.dispatchEvent(new KeyboardEvent('keydown',{key:'ArrowRight',bubbles:true}));
                    const root=this.getRootNode();
                    const resultTab=root.querySelector('[role=tab][value=result]');
                    const tools=root.querySelector('.result-tools');const scroll=root.querySelector('.result-scroll');
                    const filler=document.createElement('div');filler.style.height='2000px';scroll.append(filler);
                    const before=tools.getBoundingClientRect().top;scroll.scrollTop=500;
                    const stable=before===tools.getBoundingClientRect().top && scroll.scrollTop>0;
                    filler.remove();scroll.scrollTop=0;
                    return {stable,tab:resultTab.getAttribute('aria-selected'),focus:root.activeElement===resultTab};
                }`
			});
			assert.deepEqual(layoutCheck.result.value, {
				stable: true,
				tab: 'true',
				focus: true
			});
			if (process.env.PANEL_SCREENSHOT)
			{
				await click("data-all-result-conditions");
				const screenshot = await cdp.send("Page.captureScreenshot", { format: "png" });
				await writeFile(process.env.PANEL_SCREENSHOT, Buffer.from(screenshot.data, "base64"));
			}
			await click("data-confirm-result");
			await waitFor(cdp, `globalThis.__clMessages.some(m => m.payload?.kind === 'reference-step-checkpoint')`);
			const checkpoint = (await messages(cdp, "CAPTURE_EVENT", "state-changed")).find(
				x => x.payload.kind === "reference-step-checkpoint");
			assert.equal(checkpoint.payload.detectedSignature.rule.version, 2);
			assert.equal(checkpoint.payload.detectedSignature.rule.reviewed, true);
			assert.ok(checkpoint.payload.detectedSignature.rule.assertions.length > 0);
			await click("data-next-reference-step");
			await waitFor(cdp,
				`globalThis.__clMessages.some(m => m.type === "UPDATE_TASK_STEP_PROGRESS" && m.currentStepIndex === 1)`);
			await click("data-reference-checkpoint");
			await delay(1000);
			await click("data-all-result-conditions");
			await click("data-result-condition");
			await click("data-confirm-result");
			await waitFor(cdp,
				`globalThis.__clMessages.filter(m => m.payload?.kind === "reference-step-checkpoint").length === 2`);
			assert.equal((await messages(cdp, "COMPLETION_SIGNAL")).length, 0);
			await click("data-finish-reference");
			await waitFor(cdp, `globalThis.__clMessages.some(m => m.type === "COMPLETION_SIGNAL")`);
			const signals = await messages(cdp, "COMPLETION_SIGNAL");
			assert.equal(signals.length, 1);
			assert.equal(signals[0].rule, "ReferenceFinished");
			assert.deepEqual(signals[0].completedStepIds, [
				"11111111-1111-4111-8111-111111111111", "22222222-2222-4222-8222-222222222222"
			]);
			assert.equal(await evaluate(cdp, `document.querySelector('[data-cognitive-load-overlay]') === null`), true);
		});

		await t.test("field commits and form activation count once and typing remains private", async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/first`);
			await waitFor(cdp, `globalThis.__clMessages.some(m => m.eventType === "document-start")`);
			const before = (await messages(cdp, "CAPTURE_EVENT", "meaningful-interaction")).length;
			await evaluate(cdp, `(() => {
                const form = document.createElement('form');
                form.innerHTML = '<input name="title"><button type="submit">Submit</button>';
                form.addEventListener('submit', e => e.preventDefault()); document.body.append(form);
                const field = form.querySelector('input'); field.focus(); field.click();
                field.value = 'private draft'; field.dispatchEvent(new Event('input',{bubbles:true}));
                field.value = 'private final'; field.dispatchEvent(new Event('input',{bubbles:true}));
                field.dispatchEvent(new Event('change',{bubbles:true}));
                field.dispatchEvent(new Event('change',{bubbles:true}));
                form.querySelector('button').click();
            })()`);
			await delay(150);
			const actions = (await messages(cdp, "CAPTURE_EVENT", "meaningful-interaction")).slice(before);
			assert.deepEqual(actions.map(x => x.payload.action), ["field-change", "control-click"]);
			const input = await messages(cdp, "CAPTURE_EVENT", "input-activity");
			assert.ok(input.length > 0);
			assert.equal(JSON.stringify([...input, ...actions]).includes('private'), false);
		});

		await t.test("configured action overrides automatic action without a duplicate", async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/configured-actions`);
			await waitFor(cdp, `globalThis.__clMessages.some(m => m.eventType === "document-start")`);
			await evaluate(cdp, `document.querySelector('#second-button').click()`);
			await delay(150);
			const actions = await messages(cdp, "CAPTURE_EVENT", "meaningful-interaction");
			assert.deepEqual(actions.map(x => x.payload.action), ["configured-action"]);
		});
		await t.test("visible error rules emit one event per episode with configured severity", async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/error-states`);
			await waitFor(cdp, `globalThis.__clMessages.some(m => m.eventType === "document-start")`);
			await evaluate(cdp,
				`document.body.insertAdjacentHTML('beforeend','<p id="validation-error">Validation error</p>')`);
			await waitFor(cdp, `globalThis.__clMessages.filter(m => m.eventType === "error").length === 1`);
			await delay(800);
			assert.equal((await messages(cdp, "CAPTURE_EVENT", "error")).length, 1);
			await evaluate(cdp, `document.querySelector('#validation-error').hidden = true`);
			await delay(350);
			await evaluate(cdp, `document.querySelector('#validation-error').hidden = false`);
			await waitFor(cdp, `globalThis.__clMessages.filter(m => m.eventType === "error").length === 2`);
			assert.ok((await messages(cdp, "CAPTURE_EVENT", "error")).every(x => x.payload.severity === "Major"));
		});

		await t.test("activation retries a content script rejected before its tab became active", async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/activation-retry`);
			await waitFor(cdp, `globalThis.__clAttachAttempts >= 3`, 3000);
			assert.equal(await evaluate(cdp, `document.querySelector('[data-cognitive-load-overlay]') === null`), true);
			await evaluate(cdp,
				`globalThis.__clContentListeners.forEach(listener => listener({ type: "ACTIVATE_CAPTURE" }))`);
			await waitFor(cdp, `document.querySelector('[data-cognitive-load-overlay]') !== null`, 3000);
			await waitFor(cdp,
				`globalThis.__clMessages.some(message => message.type === "CAPTURE_EVENT" && message.eventType === "document-start")`);
		});

		await t.test("STOP_CAPTURE suppresses events and pending snapshots", async () =>
		{
			await waitFor(cdp, `globalThis.__clMessages.some(message => message.type === "DOM_FEATURE_SNAPSHOT")`, 4000);
			const before = await evaluate(cdp, `globalThis.__clMessages.length`);
			await evaluate(cdp, `(() => {
                const mutation = document.createElement("button");
                document.body.append(mutation);
                globalThis.__clStopCapture();
                document.querySelector("#sensitive-button").dispatchEvent(new MouseEvent("click", { bubbles: true, composed: true }));
                document.dispatchEvent(new PointerEvent("pointermove", { bubbles: true, clientX: 99, clientY: 99 }));
                dispatchEvent(new Event("resize"));
                history.pushState({}, "", "/after-stop");
            })()`);
			await delay(3400);
			assert.equal(await evaluate(cdp, `globalThis.__clMessages.length`), before);
			const cleanup = await evaluate(cdp, `({
                removed: globalThis.__clRemovedListenerTypes,
                mutationDisconnects: globalThis.__clMutationDisconnects,
                clearedTimeouts: globalThis.__clClearedTimeouts,
                clearedIntervals: globalThis.__clClearedIntervals
            })`);
			for (const eventType of ["click", "scroll", "pointermove", "resize", "popstate", "hashchange", "pagehide"])
				assert.ok(cleanup.removed.includes(eventType), `${eventType} listener was not removed`);
			assert.ok(cleanup.mutationDisconnects >= 1);
			assert.ok(cleanup.clearedTimeouts >= 2);
			assert.ok(cleanup.clearedIntervals >= 2);
		});
		await t.test("native validation counts one confirmed error per trusted submit, not per field", async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/first`);
			await waitFor(cdp, `__clMessages.some(m=>m.type==='CAPTURE_EVENT' && m.eventType==='document-ready')`);
			await evaluate(cdp, `(() => {
                const form = document.createElement('form'); form.id = 'error-test-form';
                form.innerHTML = '<input required><input required><button type="submit">Submit</button>';
                document.body.prepend(form);
                form.checkValidity();
            })()`);
			assert.equal((await messages(cdp, "CAPTURE_EVENT", "error")).length, 0);
			const position = await evaluate(cdp,
				`(() => { const r=document.querySelector('#error-test-form button').getBoundingClientRect(); return {x:r.x+r.width/2,y:r.y+r.height/2}; })()`);
			for (let attempt = 1; attempt <= 2; attempt++)
			{
				await cdp.send("Input.dispatchMouseEvent", {
					type: "mousePressed",
					...position,
					button: "left",
					clickCount: 1
				});
				await cdp.send("Input.dispatchMouseEvent", {
					type: "mouseReleased",
					...position,
					button: "left",
					clickCount: 1
				});
				await waitFor(cdp,
					`__clMessages.filter(m=>m.type==='CAPTURE_EVENT' && m.eventType==='error').length === ${attempt}`);
				const errors = await messages(cdp, "CAPTURE_EVENT", "error");
				assert.equal(errors.length, attempt);
				assert.equal(errors.at(-1).payload.errorType, "form-validation");
				assert.equal(errors.at(-1).payload.severity, "Minor");
			}
			await navigate(cdp, `${fixtureOrigin}/first?private=query#private-fragment`);
			await waitFor(cdp, `__clMessages.some(m=>m.type==='CAPTURE_EVENT' && m.eventType==='document-ready')`);
		});

		await t.test("reviewed completion mismatch counts once while missing evidence remains inconclusive",
			async () =>
		{
			await navigate(cdp, `${fixtureOrigin}/auto-steps`);
			await delay(600);
			await evaluate(cdp, `(async () => {
                document.querySelector('main').innerHTML='<input id="reviewed-check" type="checkbox" checked>';
                const state=await verification.captureVerificationState(document,true);
                const assertion=state.observations.find(x=>x.property==='checked');
                if(!assertion) throw new Error('missing checkbox assertion');
                globalThis.__automaticRule={version:2,origin:location.origin,pageIdentity:state.pageIdentity,reviewed:true,assertions:[assertion]};
                document.querySelector('#reviewed-check').checked=false;
                globalThis.__clContentListeners.forEach(listener=>listener({type:'ACTIVATE_CAPTURE'}));
            })()`);
			await waitFor(cdp, `document.querySelector('[data-cognitive-load-overlay]') !== null`);
			const finish = async () =>
			{
				const tree = await cdp.send('DOM.getDocument', {
					depth: -1,
					pierce: true
				});
				const button = findNodeByAttribute(tree.root, 'data-reference-checkpoint');
				const resolved = await cdp.send('DOM.resolveNode', { nodeId: button.nodeId });
				await cdp.send('Runtime.callFunctionOn', {
					objectId: resolved.object.objectId,
					functionDeclaration: 'function(){this.click();}'
				});
			};
			await finish();
			await waitFor(cdp, `__clMessages.filter(m=>m.eventType==='error').length===1`);
			const [failure] = await messages(cdp, 'CAPTURE_EVENT', 'error');
			assert.equal(failure.payload.kind, 'failed-completion-attempt');
			assert.equal(failure.payload.severity, 'Minor');
			assert.equal((await messages(cdp, 'COMPLETION_SIGNAL')).length, 0);
			await evaluate(cdp, `document.querySelector('#reviewed-check').remove()`);
			await finish();
			await waitFor(cdp, `__clMessages.some(m=>m.payload?.kind==='verification-unconfirmed')`);
			assert.equal((await messages(cdp, 'CAPTURE_EVENT', 'error')).length, 1);
		});

		await t.test("definition tabs share one template, retain values, validate hidden tabs and remove the first tab", async () =>
		{
			await navigate(cdp,'about:blank');
			await evaluate(cdp, `document.body.innerHTML='<form id="definition-editor" class="definition-editor"><input type="hidden" name="__RequestVerificationToken" value="test"><p data-editor-message></p><div data-definition-fields></div><button data-save-definition type="submit">Save</button></form><dialog id="definition-confirmation"><div data-change-summary></div><fieldset data-text-decision hidden><input type="radio" name="text-change-mode" value="wording"><input type="radio" name="text-change-mode" value="plan"></fieldset><label data-destructive-accept hidden><input type="checkbox"></label><button data-cancel-changes>Cancel</button><button data-apply-changes>Apply</button></dialog>';
                globalThis.fetch=async(path,options)=>{if(options.method==='GET')return {ok:true,json:async()=>[]};globalThis.savedDefinition=JSON.parse(options.body);return new Promise(()=>{});};`);
			const css=await readFile(path.join(extensionRoot,'../src/CognitiveLoad.AdminWeb/wwwroot/css/site.css'),'utf8');
			await evaluate(cdp,`document.body.style.fontFamily='system-ui';document.head.append(Object.assign(document.createElement('style'),{textContent:${JSON.stringify(css)}}))`);
			await evaluate(cdp,await readFile(path.join(extensionRoot,'../src/CognitiveLoad.AdminWeb/wwwroot/js/comparison-editor.js'),'utf8'));
			await waitFor(cdp,`document.querySelectorAll('[role=tabpanel]').length===1`);
			assert.equal(await evaluate(cdp,`[...document.querySelectorAll('input[type=text],input[type=url],textarea')].every(x=>x.value==='')`),true);
			await evaluate(cdp,`for(let i=0;i<4;i++)document.querySelector('[aria-label="Додати інтерфейс"]').click()`);
			assert.equal(await evaluate(cdp,`document.querySelector('[aria-label="Додати інтерфейс"]').disabled`),true);
			assert.deepEqual(await evaluate(cdp,`[...document.querySelectorAll('[role=tabpanel]')].map(x=>[...x.querySelectorAll('[data-field]')].map(f=>f.dataset.field).join(','))`),Array(5).fill('name,startUrl,instructionMode,instructions'));
			await evaluate(cdp,`function fill(input,value){input.value=value;input.dispatchEvent(new Event('input'));}fill(document.querySelector('[data-field=title]'),'Experiment');
                [...document.querySelectorAll('[role=tabpanel]')].forEach((card,i)=>{fill(card.querySelector('[data-field=name]'),'Site '+i);fill(card.querySelector('[data-field=startUrl]'),'https://example'+i+'.test');fill(card.querySelector('.task-step-row input'),'Complete '+i);});`);
			assert.equal(await evaluate(cdp,`document.querySelector('#definition-editor').checkValidity()`),true);
			await evaluate(cdp,`document.querySelector('[role=tabpanel] .task-step-row input').value=''`);
			assert.equal(await evaluate(cdp,`document.querySelector('#definition-editor').checkValidity()`),false);
			assert.equal(await evaluate(cdp,`document.querySelector('[role=tabpanel]:not([hidden])').id`),'interface-settings-0');
			await evaluate(cdp,`document.querySelector('[aria-label="Видалити інтерфейс 1"]').click()`);
			assert.equal(await evaluate(cdp,`document.querySelectorAll('[role=tabpanel]').length`),4);
			assert.equal(await evaluate(cdp,`document.querySelector('[role=tabpanel] [data-field=name]').value`),'Site 1');
			assert.equal(await evaluate(cdp,`document.querySelector('#definition-editor').checkValidity()`),true);
			await evaluate(cdp,`document.querySelector('#definition-editor').requestSubmit()`);
			await waitFor(cdp,`!!globalThis.savedDefinition`);
			assert.equal(await evaluate(cdp,`savedDefinition.definition.interfaces.length`),4);
			assert.equal(await evaluate(cdp,`savedDefinition.definition.interfaces[0].name`),'Site 1');
			const preview=await cdp.send('Page.captureScreenshot',{format:'png'});
			await writeFile(path.join(extensionRoot,'../artifacts/development/definition-editor-preview.png'),Buffer.from(preview.data,'base64'));
		});
		await t.test("published definition edits require a text decision and explicit destructive confirmation", async () =>
		{
			await navigate(cdp,'about:blank');
			await evaluate(cdp,`document.body.innerHTML='<form id="definition-editor" class="definition-editor" data-experiment-id="existing"><input type="hidden" name="__RequestVerificationToken" value="test"><p data-editor-message></p><div data-definition-fields></div><button type="submit" data-save-definition>Save</button></form><dialog id="definition-confirmation"><div data-change-summary></div><fieldset data-text-decision hidden><input type="radio" name="text-change-mode" value="wording"><input type="radio" name="text-change-mode" value="plan"></fieldset><label data-destructive-accept hidden><input type="checkbox"></label><button data-cancel-changes>Cancel</button><button data-apply-changes>Apply</button></dialog>';
				globalThis.fetch=async(path,options)=>{
					let data;
					if(path.endsWith('hosted-templates'))data=[];
					else if(options.method==='GET')data={title:'Published experiment',status:2,gazeTrackingPolicy:2,requiresPostTaskAssessment:false,isPublic:false,allowRepeatParticipation:false,interfaces:[{id:'face',name:'Site',deliveryMode:1,startUrl:'https://example.test/',hostedTemplateKey:null,tasks:[{id:'task',title:'Task',instructions:'',instructionMode:1,steps:[{id:'step',instruction:'Complete',isRequired:true}]}]}]};
					else if(path.endsWith('/preview')){const body=JSON.parse(options.body);data={warnings:['Changed text'],requiresTextDecision:!body.textChangeMode,destructive:body.textChangeMode==='plan',deletedInterfaceExecutions:2,deletedReferences:1,confirmationToken:body.textChangeMode||'undecided'};}
					else {globalThis.savedEdit=JSON.parse(options.body);return new Promise(()=>{});}
					return {ok:true,json:async()=>data};
				};`);
			await evaluate(cdp,await readFile(path.join(extensionRoot,'../src/CognitiveLoad.AdminWeb/wwwroot/js/comparison-editor.js'),'utf8'));
			await waitFor(cdp,`!!document.querySelector('.task-step-row input')`);
			assert.equal(await evaluate(cdp,`document.querySelector('[data-field=title]').value`),'Published experiment');
			await evaluate(cdp,`const input=document.querySelector('.task-step-row input');input.value='Clarified task';input.dispatchEvent(new Event('input'));document.querySelector('form').requestSubmit()`);
			await waitFor(cdp,`document.querySelector('dialog').open`);
			assert.equal(await evaluate(cdp,`document.querySelector('[data-apply-changes]').disabled`),true);
			await evaluate(cdp,`document.querySelector('[value=wording]').click()`);
			await waitFor(cdp,`!document.querySelector('[data-apply-changes]').disabled`);
			assert.equal(await evaluate(cdp,`document.querySelector('[data-destructive-accept]').hidden`),true);
			await evaluate(cdp,`document.querySelector('[value=plan]').click()`);
			await waitFor(cdp,`!document.querySelector('[data-destructive-accept]').hidden`);
			assert.equal(await evaluate(cdp,`document.querySelector('[data-apply-changes]').disabled`),true);
			await evaluate(cdp,`document.querySelector('[data-destructive-accept] input').click();document.querySelector('[data-apply-changes]').click()`);
			await waitFor(cdp,`!!globalThis.savedEdit`);
			assert.equal(await evaluate(cdp,`savedEdit.definition.textChangeMode`),'plan');
			assert.equal(await evaluate(cdp,`savedEdit.confirmationToken`),'plan');
		});

		await t.test("confirmation fits a short viewport and hidden deletion consent stays hidden", async () =>
		{
			await navigate(cdp,'about:blank');
			const partial=await readFile(path.join(extensionRoot,'../src/CognitiveLoad.AdminWeb/Pages/_ExperimentDefinitionEditor.cshtml'),'utf8');
			const dialogHtml=partial.slice(partial.indexOf('<dialog'));
			const css=(await Promise.all(['../src/CognitiveLoad.AdminWeb/wwwroot/css/site.css','../src/CognitiveLoad.AdminWeb/wwwroot/css/admin-dashboard.css','../src/Shared/accounts.css'].map(file=>readFile(path.join(extensionRoot,file),'utf8')))).join('\n');
			await cdp.send('Emulation.setDeviceMetricsOverride',{width:720,height:540,deviceScaleFactor:1,mobile:false});
			await evaluate(cdp,`document.body.innerHTML=${JSON.stringify(dialogHtml)};document.head.append(Object.assign(document.createElement('style'),{textContent:${JSON.stringify(css)}}));document.querySelector('[data-text-decision]').hidden=false;document.querySelector('[data-change-summary]').textContent='Змінюється лише формулювання. Проходження й еталони зберігаються.';document.querySelector('dialog').showModal()`);
			const layout=await evaluate(cdp,`(()=>{const dialog=document.querySelector('dialog'),rect=dialog.getBoundingClientRect(),choice=dialog.querySelector('.change-choice'),input=choice.querySelector('input');return {fits:rect.top>=0&&rect.bottom<=innerHeight,overflow:dialog.scrollWidth>dialog.clientWidth+1,padding:parseFloat(getComputedStyle(dialog).paddingLeft),radioWidth:input.getBoundingClientRect().width,hiddenConsent:getComputedStyle(document.querySelector('[data-destructive-accept]')).display==='none'};})()`);
			assert.deepEqual(layout,{fits:true,overflow:false,padding:16,radioWidth:17,hiddenConsent:true});
			const shot=await cdp.send('Page.captureScreenshot',{format:'png'});await writeFile(path.join(extensionRoot,'../artifacts/development/confirmation-fixed.png'),Buffer.from(shot.data,'base64'));
			await cdp.send('Emulation.clearDeviceMetricsOverride');
		});

		await t.test("experiment deletion requires its exact name and cancellation sends nothing", async () =>
		{
			await navigate(cdp,'about:blank');
			await evaluate(cdp,`document.body.innerHTML='<form data-delete-experiment data-experiment-title="Research title" data-experiment-id="existing" data-experiment-status="1"><button>Delete</button></form>';globalThis.submissions=0;`);
			await evaluate(cdp,await readFile(path.join(extensionRoot,'../src/CognitiveLoad.AdminWeb/wwwroot/js/experiment-deletion.js'),'utf8'));
			await evaluate(cdp,`document.querySelector('form').addEventListener('submit',e=>{e.preventDefault();submissions++;});document.querySelector('form').requestSubmit()`);
			assert.equal(await evaluate(cdp,`document.querySelector('dialog').open`),true);
			assert.equal(await evaluate(cdp,`document.querySelector('dialog .btn-primary').disabled`),true);
			await evaluate(cdp,`document.querySelector('dialog .btn-secondary').click()`);
			assert.equal(await evaluate(cdp,`submissions`),1);
			await evaluate(cdp,`document.querySelector('form').requestSubmit();const input=document.querySelector('dialog input');input.value='Research title';input.dispatchEvent(new Event('input'));document.querySelector('dialog .btn-primary').click()`);
			assert.equal(await evaluate(cdp,`submissions`),3);
		});

		await t.test("participant groups can be created, edited and removed from the admin screen", async () =>
		{
			await navigate(cdp, 'about:blank');
			await evaluate(cdp, `document.body.style.fontFamily='system-ui';document.body.innerHTML='<main class="admin-content"><section class="account-panel participants-page" data-app-mode="Administrator"><h1>Учасники</h1><p id="account-message"></p><div id="account-content"></div></section></main>';
				globalThis.groups=[]; globalThis.calls=[]; window.confirm=()=>true;
				globalThis.groupApi=async(path,body)=>{
					calls.push({path,body});
					if(path==='admin/participants') return {participants:[{id:'p1',name:'Anna',email:'anna@example.test'},{id:'p2',name:'Ivan',email:'ivan@example.test'},...Array.from({length:80},(_,i)=>({id:'extra'+i,name:'Person '+i,email:'person'+i+'@example.test'}))],invitations:[]};
					if(path==='admin/participant-groups' && !body) return structuredClone(groups);
					if(path==='admin/participant-groups') groups.push({id:'g1',...body});
					else if(path==='admin/participant-groups/g1') groups=[{id:'g1',...body}];
					else if(path==='admin/participant-groups/g1/remove') groups=[];
					else throw new Error('Unexpected request: '+path);
					return {message:'Saved'};
				};`);
			await evaluate(cdp, await readFile(path.join(extensionRoot, '../src/Shared/participants.js'), 'utf8'));
			const groupsCss = (await Promise.all(['../src/CognitiveLoad.AdminWeb/wwwroot/css/site.css','../src/CognitiveLoad.AdminWeb/wwwroot/css/admin-dashboard.css','../src/Shared/accounts.css'].map(file=>readFile(path.join(extensionRoot,file),'utf8')))).join('\n');
			await evaluate(cdp, `document.head.append(Object.assign(document.createElement('style'),{textContent:${JSON.stringify(groupsCss)}}))`);
			await evaluate(cdp, `window.renderParticipants({api:groupApi,content:document.querySelector('#account-content'),message:document.querySelector('#account-message')})`);
			const listLayout=await evaluate(cdp,`(()=>{const panel=document.querySelector('.participants-page'),scroll=document.querySelector('.participants-table-scroll');return {fits:panel.getBoundingClientRect().bottom<=innerHeight+1,scrolls:scroll.scrollHeight>scroll.clientHeight,positive:scroll.clientHeight>50};})()`);
			assert.deepEqual(listLayout,{fits:true,scrolls:true,positive:true});
			await evaluate(cdp, `document.querySelectorAll('[role=tab]')[2].click()`);
			await waitFor(cdp, `!!document.querySelector('.group-editor')`);
			assert.equal(await evaluate(cdp,`document.querySelector('.participant-group-dialog').open`),false);
			await evaluate(cdp,`document.querySelector('.groups-heading button').click()`);
			await evaluate(cdp, `document.querySelector('.group-editor input').value='First group';document.querySelector('.group-member input').click();document.querySelector('.group-editor').requestSubmit()`);
			await waitFor(cdp, `document.querySelector('.groups-table tbody tr td')?.textContent==='First group'`);
			assert.deepEqual(await evaluate(cdp, `groups[0].participantIds`), ['p1']);
			await evaluate(cdp, `document.querySelector('.group-edit-button').click();document.querySelector('.group-editor input').value='Updated group';document.querySelectorAll('.group-member input')[1].click();document.querySelector('.group-editor').requestSubmit()`);
			await waitFor(cdp, `document.querySelector('.groups-table tbody tr td')?.textContent==='Updated group'`);
			assert.deepEqual(await evaluate(cdp, `groups[0].participantIds`), ['p1', 'p2']);
			const preview = await cdp.send('Page.captureScreenshot', {format:'png'});
			await writeFile(path.join(extensionRoot, '../artifacts/development/participant-groups-preview.png'), Buffer.from(preview.data, 'base64'));
			await evaluate(cdp, `document.querySelector('.group-edit-button').click();document.querySelector('.group-actions .danger').click()`);
			await waitFor(cdp, `groups.length===0 && !document.querySelector('.group-edit-button')`);
			assert.equal(await evaluate(cdp, `document.querySelector('[role=tab][aria-selected=true]').textContent`), 'Групи');
			await evaluate(cdp, `groups=[{id:'a',name:'A',description:'C',participantIds:['p1','p2']},{id:'b',name:'B',description:'A',participantIds:[]},{id:'c',name:'C',description:'B',participantIds:['p1']}];document.querySelectorAll('[role=tab]')[2].click()`);
			await waitFor(cdp, `document.querySelectorAll('.groups-table tbody tr').length===3`);
			assert.equal(await evaluate(cdp, `document.querySelector('.participant-group-dialog').open`),false);
			await evaluate(cdp, `document.querySelectorAll('.groups-table th button')[2].click()`);
			assert.deepEqual(await evaluate(cdp, `[...document.querySelectorAll('.groups-table tbody tr')].map(r=>r.dataset.groupId)`),['b','c','a']);
			await evaluate(cdp, `document.querySelectorAll('.groups-table th button')[1].click()`);
			assert.deepEqual(await evaluate(cdp, `[...document.querySelectorAll('.groups-table tbody tr')].map(r=>r.dataset.groupId)`),['b','c','a']);
			await evaluate(cdp, `document.querySelector('.groups-table th button').click()`);
			assert.deepEqual(await evaluate(cdp, `[...document.querySelectorAll('.groups-table tbody tr')].map(r=>r.dataset.groupId)`),['a','b','c']);
		});

		await t.test("admin sorting preserves selection and orders numbers, dates and missing values", async () =>
		{
			await navigate(cdp, 'about:blank');
			await evaluate(cdp,
				`document.body.innerHTML = '<table data-sortable-executions><thead><tr><th data-sort-skip><input type="checkbox"></th><th>Код</th><th data-sort-type="number">Бал</th><th data-sort-type="number">Дата</th></tr></thead><tbody>' +
                [['a','P-10','10.05','300'],['b','P-2','-2.3','100'],['c','P-1','','200'],['d','P-3','0','400']].map(([id,code,value,date]) =>
                '<tr id="'+id+'"><td><input type="checkbox" '+(id==='a'?'checked':'')+'></td><td>'+code+'</td><td data-sort-value="'+value+'">'+(value||'-')+'<small>8 показників</small></td><td data-sort-value="'+date+'">дата</td></tr>').join('')+'</tbody></table>';
                document.querySelector('#a').classList.add('selected');
                window.sortClicked=0;document.querySelector('#a').onclick=()=>window.sortClicked++;`);
			await evaluate(cdp, await readFile(path.join(extensionRoot, '../src/CognitiveLoad.AdminWeb/wwwroot/js/execution-sorting.js'), 'utf8'));
			const state = await evaluate(cdp, `(() => {
                const headers=[...document.querySelectorAll('th')];
                const order=()=>[...document.querySelectorAll('tbody tr')].map(r=>r.id).join('');
                headers[2].querySelector('button').click();const asc=order();
                headers[2].querySelector('button').click();const desc=order();
                const direction=headers[2].getAttribute('aria-sort');
                headers[3].querySelector('button').click();const dates=order();
                headers[1].querySelector('button').click();const codes=order();
                document.querySelector('#a').click();
                return {asc,desc,dates,codes,direction,reset:headers[2].getAttribute('aria-sort'),
                    checked:document.querySelector('#a input').checked,selected:document.querySelector('#a').classList.contains('selected'),
                    clicked:window.sortClicked,buttons:document.querySelectorAll('th button').length};
            })()`);
			assert.deepEqual(state, {
				asc: 'bdac',
				desc: 'adbc',
				dates: 'bcad',
				codes: 'cbda',
				direction: 'descending',
				reset: 'none',
				checked: true,
				selected: true,
				clicked: 1,
				buttons: 3
			});
		});
	}
	finally
	{
		cdp?.close();
		chrome.kill();
		await close(fixtureServer);
	}
});

async function messages(cdp, type, eventType)
{
	return evaluate(cdp,
		`globalThis.__clMessages.filter(message => message.type === ${JSON.stringify(type)}${eventType ? ` && message.eventType === ${JSON.stringify(
			eventType)}` : ""})`);
}

async function navigate(cdp, url)
{
	await cdp.send("Page.navigate", { url });
	await waitFor(cdp, `location.href === ${JSON.stringify(url)}`, 5000);
	await waitFor(cdp, `document.readyState === "complete"`);
}

async function evaluate(cdp, expression)
{
	const result = await cdp.send("Runtime.evaluate", {
		expression,
		awaitPromise: true,
		returnByValue: true
	});
	if (result.exceptionDetails)
	{
		throw new Error(
			result.exceptionDetails.exception?.description ?? result.exceptionDetails.text ?? "Evaluation failed");
	}
	return result.result.value;
}

async function waitFor(cdp, expression, timeoutMs = 1200)
{
	const deadline = Date.now() + timeoutMs;
	while (Date.now() < deadline)
	{
		if (await evaluate(cdp, expression).catch(() => false))
		{
			return;
		}
		await delay(5);
	}
	throw new Error(`Timed out waiting for: ${expression}`);
}

function findChromium()
{
	const candidates = [
		process.env.CHROME_PATH,
		"C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe",
		"C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe",
		"/usr/bin/google-chrome",
		"/usr/bin/chromium",
		"/Applications/Google Chrome.app/Contents/MacOS/Google Chrome"
	].filter(Boolean);
	for (const candidate of candidates)
	{
		if (existsSync(candidate))
		{
			return candidate;
		}
	}
	throw new Error("Chrome or Edge was not found. Set CHROME_PATH to run browser characterization tests.");
}

async function readDebuggerPort(profile)
{
	const activePortFile = path.join(profile, "DevToolsActivePort");
	const deadline = Date.now() + 15000;
	while (Date.now() < deadline)
	{
		try
		{
			const contents = await readFile(activePortFile, "utf8");
			return Number(contents.split(/\r?\n/, 1)[0]);
		}
		catch
		{
			await delay(50);
		}
	}
	throw new Error("Chromium DevTools port was not created.");
}

function listen(server)
{
	return new Promise((resolve, reject) =>
	{
		server.once("error", reject);
		server.listen(0, "127.0.0.1", resolve);
	});
}

function close(server)
{
	return new Promise(resolve => server.close(resolve));
}

function assertResponse(response)
{
	if (!response.ok)
	{
		throw new Error(`HTTP ${response.status}`);
	}
	return response;
}

function delay(milliseconds)
{
	return new Promise(resolve => setTimeout(resolve, milliseconds));
}

function findNodeByAttribute(node, attributeName)
{
	const attributes = node.attributes ?? [];
	for (let index = 0; index < attributes.length; index += 2)
		if (attributes[index] === attributeName)
		{
			return node;
		}
	for (const child of [...(node.children ?? []), ...(node.shadowRoots ?? [])])
	{
		const match = findNodeByAttribute(child, attributeName);
		if (match)
		{
			return match;
		}
	}
	return undefined;
}

class CdpClient
{
	constructor(url)
	{
		this.socket = new WebSocket(url);
		this.nextId = 1;
		this.pending = new Map();
		this.socket.on("message", data =>
		{
			const message = JSON.parse(data.toString());
			if (!message.id)
			{
				return;
			}
			const pending = this.pending.get(message.id);
			if (!pending)
			{
				return;
			}
			this.pending.delete(message.id);
			message.error ? pending.reject(new Error(message.error.message)) : pending.resolve(message.result);
		});
	}
	open()
	{
		return new Promise((resolve, reject) =>
		{
			this.socket.once("open", resolve);
			this.socket.once("error", reject);
		});
	}
	send(method, params = {})
	{
		const id = this.nextId++;
		return new Promise((resolve, reject) =>
		{
			this.pending.set(id, {
				resolve,
				reject
			});
			this.socket.send(JSON.stringify({
				id,
				method,
				params
			}));
		});
	}
	close()
	{
		this.socket.close();
	}
}
