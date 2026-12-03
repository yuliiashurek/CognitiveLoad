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

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");

test("native IndexedDB outbox persists, retries stable rows, acknowledges transactionally and stays bounded",
	async () =>
{
	const bundle = await build({
		entryPoints: [path.join(root, "src", "hosted-indexeddb.ts")],
		bundle: true,
		write: false,
		format: "iife",
		globalName: "HostedDb",
		platform: "browser",
		target: "chrome102",
		logLevel: "silent"
	})
		.then(result => result.outputFiles[0].text);
	const server = createServer((_request, response) =>
	{
		response.writeHead(200, { "Content-Type": "text/html" });
		response.end("<!doctype html><title>IndexedDB test</title>");
	});
	await new Promise((resolve, reject) =>
	{
		server.once("error", reject);
		server.listen(0, "127.0.0.1", resolve);
	});
	const address = server.address();
	assert.ok(address && typeof address === "object");
	const profile = await mkdtemp(path.join(tmpdir(), "cognitive-load-indexeddb-"));
	const chrome = spawn(findChromium(), ["--headless=new", "--disable-gpu", "--remote-debugging-port=0",
		`--user-data-dir=${profile}`, "--no-first-run", "about:blank"], {
		stdio: "ignore",
		windowsHide: true
	});
	let cdp;
	try
	{
		const port = await readDebuggerPort(profile);
		const target = await fetch(`http://127.0.0.1:${port}/json/new?about%3Ablank`, { method: "PUT" }).then(
			value => value.json());
		cdp = new CdpClient(target.webSocketDebuggerUrl);
		await cdp.open();
		await cdp.send("Page.enable");
		await cdp.send("Runtime.enable");
		await cdp.send("Page.navigate", { url: `http://127.0.0.1:${address.port}/test` });
		await waitFor(cdp, "document.readyState === 'complete'");
		await evaluate(cdp, bundle);
		const result = await evaluate(cdp, `(async () => {
            const execution = 'bbbbbbbb-bbbb-4bbb-8bbb-bbbbbbbbbbbb';
            const session = 'aaaaaaaa-aaaa-4aaa-8aaa-aaaaaaaaaaaa';
            const documentId = '11111111-1111-4111-8111-111111111111';
            const captured = offset => ({ documentInstanceId:documentId, eventType:'pointer',
                clientTimestamp:{ unixTimeMs:1750000000000+offset, timeOriginMs:1750000000000, monotonicOffsetMs:offset },
                payload:{ origin:'https://localhost:7016', pageKey:'p1_abcdefghijklmnopqrstuv', clientX:offset, clientY:offset } });
            const features = Object.fromEntries(['totalDomNodes','visibleDomNodes','maxDomDepth','meanDomDepth','buttonsCount','linksCount','inputsCount','selectsCount','textareasCount','formsCount','imagesCount','interactiveElementsCount','headingsCount','listsCount','tablesCount','dialogsCount','navigationLandmarksCount','semanticLandmarksCount','visibleTextBlocksCount','viewportWidth','viewportHeight','documentWidth','documentHeight','scrollablePageRatio','interactiveElementsPerViewport','interactiveDensity','iframeElementsCount','shadowHostCount'].map(key=>[key,0]));
            const snapshot = offset => ({ documentInstanceId:documentId,
                clientTimestamp:{ unixTimeMs:1750000000000+offset,timeOriginMs:1750000000000,monotonicOffsetMs:offset },
                origin:'https://localhost:7016',pageKey:'p1_abcdefghijklmnopqrstuv',trigger:'dom-mutation',
                schemaVersion:1,extractorVersion:'rendered-dom-features/1.0.0-spike',devicePixelRatio:1,
                extractionDurationMs:2,coverage:{frameScope:'main-frame-only',domScope:'light-dom-only',iframeContentsTraversed:false,shadowDomTraversed:false,shadowHostDetection:'open-only'},features });
            const first = new HostedDb.HostedIndexedDbOutbox(execution); await first.initialize(session, execution);
            await first.enqueue(captured(1)); await first.enqueue(captured(2)); await first.enqueue(captured(3));
            await first.enqueueSnapshot(snapshot(1),'a'.repeat(64)); await first.enqueueSnapshot(snapshot(2),'b'.repeat(64));
            const batchA = await first.getBatch(2); const batchRetry = await first.getBatch(2);
            const snapshotBatchA = await first.getSnapshotBatch(2); const snapshotBatchRetry = await first.getSnapshotBatch(2);
            const recreated = new HostedDb.HostedIndexedDbOutbox(execution); const recovered = await recreated.initialize(session, execution);
            const acknowledged = await recreated.acknowledge(batchA, 2); const remaining = await recreated.getBatch(10);
            const snapshotAcknowledged = await recreated.acknowledgeSnapshots([snapshotBatchA[0]],1);
            const remainingSnapshots = await recreated.getSnapshotBatch(10);
            const reconciled = await recreated.reconcile(2,1);
            for (let index=0; index<2001; index++) await recreated.enqueue(captured(100+index));
            const bounded = await recreated.metadata();
            const database = await new Promise((resolve,reject) => { const open=indexedDB.open('cognitive-load-hosted-telemetry'); open.onsuccess=()=>resolve(open.result); open.onerror=()=>reject(open.error); });
            const serialized = await new Promise((resolve,reject) => { const tx=database.transaction(['streams','events','epochs','snapshots'],'readonly');
                const output={}; for (const name of ['streams','events','epochs','snapshots']) { const get=tx.objectStore(name).getAll(); get.onsuccess=()=>output[name]=get.result; get.onerror=()=>reject(get.error); }
                tx.oncomplete=()=>resolve(JSON.stringify(output)); tx.onerror=()=>reject(tx.error); });
            const sealed = await recreated.setSealed();
            const afterSeal = await new Promise((resolve,reject) => { const tx=database.transaction(['events','epochs','snapshots'],'readonly');
                const output={}; for (const name of ['events','epochs','snapshots']) { const get=tx.objectStore(name).getAll(); get.onsuccess=()=>output[name]=get.result; get.onerror=()=>reject(get.error); }
                tx.oncomplete=()=>resolve(output); tx.onerror=()=>reject(tx.error); });
            return { sequence:batchA.map(item=>item.sequenceNumber), stableIds:batchA.map(item=>item.id).join(',')===batchRetry.map(item=>item.id).join(','),
                recoveredCount:recovered.queuedCount, afterAckCount:acknowledged.queuedCount, remainingSequence:remaining[0].sequenceNumber,
                snapshotSequence:snapshotBatchA.map(item=>item.sequenceNumber),snapshotStableIds:snapshotBatchA.map(item=>item.id).join(',')===snapshotBatchRetry.map(item=>item.id).join(','),
                snapshotRecoveredCount:recovered.queuedSnapshotCount,snapshotAfterAck:snapshotAcknowledged.queuedSnapshotCount,
                remainingSnapshotSequence:remainingSnapshots[0].sequenceNumber,reconciledSnapshotNext:reconciled.nextSnapshotSequenceNumber,
                boundedCount:bounded.queuedCount, dropped:bounded.dropped, containsCredential:serialized.includes('session-token')||serialized.includes('raw-token'),
                sealed:sealed.sealed,afterSealEvents:afterSeal.events.length,afterSealEpochs:afterSeal.epochs.length,afterSealSnapshots:afterSeal.snapshots.length };
        })()`);
		assert.deepEqual(result.sequence, [1, 2]);
		assert.equal(result.stableIds, true);
		assert.equal(result.recoveredCount, 3);
		assert.equal(result.afterAckCount, 1);
		assert.equal(result.remainingSequence, 3);
		assert.ok(result.boundedCount <= 2000);
		assert.deepEqual(result.snapshotSequence, [1, 2]);
		assert.equal(result.snapshotStableIds, true);
		assert.equal(result.snapshotRecoveredCount, 2);
		assert.equal(result.snapshotAfterAck, 1);
		assert.equal(result.remainingSnapshotSequence, 2);
		assert.equal(result.reconciledSnapshotNext, 3);
		assert.ok(result.dropped > 0);
		assert.equal(result.containsCredential, false);
		assert.equal(result.sealed, true);
		assert.equal(result.afterSealEvents, 0);
		assert.equal(result.afterSealEpochs, 0);
		assert.equal(result.afterSealSnapshots, 0);
	}
	finally
	{
		cdp?.close();
		chrome.kill();
		await new Promise(resolve => server.close(resolve));
	}
});

async function evaluate(cdp, expression)
{
	const result = await cdp.send("Runtime.evaluate", {
		expression,
		awaitPromise: true,
		returnByValue: true
	});
	if (result.exceptionDetails)
	{
		throw new Error(result.exceptionDetails.exception?.description ?? result.exceptionDetails.text);
	}
	return result.result.value;
}
async function waitFor(cdp, expression, timeout = 3000)
{
	const deadline = Date.now() + timeout;
	while (Date.now() < deadline)
	{
		if (await evaluate(cdp, expression).catch(() => false))
		{
			return;
		}
		await new Promise(r => setTimeout(r, 25));
	}
	throw new Error(`Timed out: ${expression}`);
}
function findChromium()
{
	const candidates = [process.env.CHROME_PATH, "C:\\Program Files\\Google\\Chrome\\Application\\chrome.exe", "C:\\Program Files (x86)\\Microsoft\\Edge\\Application\\msedge.exe"].filter(
		Boolean);
	const found = candidates.find(existsSync);
	if (!found)
	{
		throw new Error("Chrome or Edge not found.");
	}
	return found;
}
async function readDebuggerPort(profile)
{
	const file = path.join(profile, "DevToolsActivePort");
	for (let i = 0; i < 300; i++)
	{
		try
		{
			return Number((await readFile(file, "utf8")).split(/\r?\n/, 1)[0]);
		}
		catch
		{
			await new Promise(r => setTimeout(r, 50));
		}
	}
	throw new Error("Chromium debugger unavailable.");
}
class CdpClient
{
	constructor(url)
	{
		this.socket = new WebSocket(url);
		this.id = 1;
		this.pending = new Map();
		this.socket.on("message", data =>
		{
			const message = JSON.parse(data.toString());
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
		const id = this.id++;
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
