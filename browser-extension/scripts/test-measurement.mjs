import { build } from "esbuild";
import { spawn } from "node:child_process";
import { createServer } from "node:http";
import { mkdtemp, readFile, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { existsSync } from "node:fs";
import WebSocket from "ws";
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
const bundle = await build({
	entryPoints: ["src/screen-visits.ts"],
	bundle: true,
	write: false,
	format: "iife",
	globalName: "visits"
});
const camera = await build({
	entryPoints: ["../browser-gaze-core/src/frame-runtime.ts"],
	bundle: true,
	write: false,
	format: "iife",
	globalName: "camera"
});
const server = createServer(async (req, res) =>
{
	try
	{
		if (req.url === "/" || req.url === "/other")
		{
			return res.end(
				'<!doctype html><h1>A</h1><button role="tab" aria-selected="true">Section A</button><input><table><tr><td>one</td></tr></table><video muted autoplay></video>');
		}
		const file = req.url.startsWith('/browser-gaze-models/') ? path.join(
			'../src/CognitiveLoad.TrackingAgent/models', path.basename(req.url))
			: path.join('../src/CognitiveLoad.ParticipantWeb/wwwroot', req.url);
		res.setHeader('Content-Type',
			file.endsWith('.js') || file.endsWith('.mjs') ? 'text/javascript' : file.endsWith('.wasm') ? 'application/wasm' : 'application/octet-stream');
		res.end(await readFile(file));
	}
	catch
	{
		res.statusCode = 404;
		res.end();
	}
});
await new Promise(r => server.listen(0, '127.0.0.1', r));
const profile = await mkdtemp(path.join(tmpdir(), 'cognitive-measure-test-'));
const exe = ['C:/Program Files/Google/Chrome/Application/chrome.exe', 'C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe'].find(
	existsSync);
const url = `http://127.0.0.1:${server.address().port}`;
const child = spawn(exe,
	['--headless=new', '--no-first-run', '--use-fake-device-for-media-stream', '--use-fake-ui-for-media-stream', '--remote-debugging-port=0', `--user-data-dir=${profile}`, url],
	{
	windowsHide: true,
	stdio: 'ignore'
});
let client;
try
{
	let port;
	for (let i = 0; i < 100; i++)
	{
		try
		{
			port = Number((await readFile(path.join(profile, 'DevToolsActivePort'), 'utf8')).split('\n')[0]);
			break;
		}
		catch
		{
			await new Promise(r => setTimeout(r, 100));
		}
	}
	const targets = await (await fetch(`http://127.0.0.1:${port}/json`)).json();
	client = new CdpClient(targets.find(t => t.type === 'page').webSocketDebuggerUrl);
	await client.open();
	async function run(expression)
	{
		const r = await client.send('Runtime.evaluate', {
			expression,
			awaitPromise: true,
			returnByValue: true
		});
		if (r.exceptionDetails)
		{
			throw Error(JSON.stringify(r.exceptionDetails));
		}
		return r.result.value;
	}
	for (let i = 0; i < 100; i++)
	{
		if (await run(
			"location.protocol==='http:' && document.readyState==='complete' && !!document.querySelector('[role=tab]')"))
		{
			break;
		}
		await new Promise(r => setTimeout(r, 50));
	}
	await run(bundle.outputFiles[0].text);
	await run(
		`globalThis.events=[];globalThis.stopVisits=visits.observeScreenVisits(document,'test',x=>events.push(x));`);
	await new Promise(r => setTimeout(r, 800));
	await run(
		`document.querySelector('input').value='private';document.querySelector('td').textContent='updated';document.querySelector('h1').textContent='Changed heading';document.body.insertAdjacentHTML('beforeend','<div role=dialog><h2>Dialog</h2></div>');`);
	await new Promise(r => setTimeout(r, 600));
	await run(`document.querySelector('[role=tab]').textContent='Section B'`);
	await new Promise(r => setTimeout(r, 800));
	await run(`document.querySelector('[role=tab]').textContent='Section A'`);
	await new Promise(r => setTimeout(r, 800));
	const states = await run(`stopVisits();events.filter(x=>x.kind==='screen-visit').map(x=>x.logicalStateId)`);
	if (states.length !== 3 || states[0] !== states[2] || states[0] === states[1])
	{
		throw Error('A-B-A revisit or form invariance failed: ' + JSON.stringify(states));
	}
	console.log('DOM visits: A-B-A = 3 visits, 2 unique; form/table/heading/dialog changes ignored');
	if (process.env.NAV_ONLY === '1')
	{
		process.exitCode = 0;
	}
	await run(camera.outputFiles[0].text);
	await run(
		`(async()=>{globalThis.samples=[];globalThis.runtime=new camera.FrameGazeRuntime(document.querySelector('video'),{faceModelUrl:'/browser-gaze-models/face_detection_yunet_2023mar.onnx',gazeModelUrl:'/browser-gaze-models/mobileone_s0_gaze.onnx',wasmPaths:'/js/ort/',samplesPerSecond:8});await runtime.initialize();runtime.start(x=>samples.push(x));})()`);
	await client.send('Target.createTarget', {
		url: url + '/other',
		background: false
	});
	await new Promise(r => setTimeout(r, 12000));
	const report = await run(
		`(()=>{runtime.stop();const gaps=samples.slice(1).map((x,i)=>x.capturedAtEpochMs-samples[i].capturedAtEpochMs).sort((a,b)=>a-b);return {visibility:document.visibilityState,count:samples.length,median:gaps[Math.floor(gaps.length/2)],p90:gaps[Math.ceil(gaps.length*.9)-1],valid:samples.filter(x=>x.valid).length};})()`);
	console.log('Hidden camera + real ONNX face model, generated device:', report);
	if (report.visibility !== 'hidden' || report.count < 60 || report.p90 > 250)
	{
		throw Error('Hidden camera acquisition below required rate');
	}
}
finally
{
	client?.close();
	child.kill();
	server.close();
	await new Promise(r => setTimeout(r, 500));
	await rm(profile, {
		recursive: true,
		force: true
	}).catch(() =>
	{
	});
}
