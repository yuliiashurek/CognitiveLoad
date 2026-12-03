import test from 'node:test';
import assert from 'node:assert/strict';
import vm from 'node:vm';
import { build } from 'esbuild';

const bundle = build({
	entryPoints: ['src/external-gaze.ts'],
	bundle: true,
	write: false,
	format: 'iife',
	plugins: [{
		name: 'gaze-fixture',
		setup(builder)
		{
			builder.onResolve({ filter: /browser-gaze-core|gaze-calibration|gaze-adapter|hosted-api/ }, args => ({
				path: args.path,
				namespace: 'fixture'
			}));
			builder.onLoad({
				filter: /.*/,
				namespace: 'fixture'
			}, () => ({
				contents: `
            export class FrameGazeRuntime { cameraActive=true; async initialize(){ globalThis.calls.push('camera'); if(globalThis.denied)throw Error('denied'); } stop(){this.cameraActive=false;globalThis.calls.push('release');} }
            export class CalibrationController { async run(){globalThis.calls.push('calibration');if(globalThis.calibrationError)throw Error('quality');return {id:'calibration-a',clientCreatedAt:'2026-11-23T10:00:00Z',viewportWidth:1000,viewportHeight:800,devicePixelRatio:1,quality:{schemaVersion:3},model:{xCoefficients:[0,1,0],yCoefficients:[0,0,1]}};} }
            export class HostedGazeAdapter { constructor(a,b,c,d,e,callbacks){globalThis.sampleCallback=callbacks.onSample;} async prepare(){globalThis.calls.push('prepare');} start(){globalThis.calls.push('start');} async stopFlushSeal(){globalThis.calls.push('seal');} }
            export function calibrationFailureMessage(){return "specific calibration failure";}
            export function projectToScreen(point){return point;}
            export class FetchHostedTransport {}
        `,
				loader: 'js'
			}));
		}
	}]
}).then(result => result.outputFiles[0].text);
async function fixture(denied = false, calibrationError = false)
{
	const elements = new Map();
	const storage = new Map();
	const calls = [], events = [];
	const context = vm.createContext({
		calls,
		denied,
		calibrationError,
		innerWidth: 1000,
		innerHeight: 800,
		devicePixelRatio: 1,
		sessionStorage: {
			getItem: key => storage.get(key) ?? null,
			setItem: (key, value) => storage.set(key, value)
		},
		console: {
			error()
			{
			}
		},
		performance: { now: () => 1000 },
		Event: class
		{
		},
		CustomEvent: class
		{
			constructor(type, options)
			{
				this.type = type;
				this.detail = options.detail;
			}
		},
		document: {
			getElementById(id)
			{
				if (!elements.has(id))
				{
					elements.set(id, {
						hidden: false,
						disabled: false
					});
				}
				return elements.get(id);
			}
		},
		window: {
			addEventListener()
			{
			},
			dispatchEvent(event)
			{
				events.push(event);
			}
		}
	});
	vm.runInContext(await bundle, context);
	return {
		api: context.window.cognitiveLoadExternalGaze,
		elements,
		calls,
		events,
		context
	};
}
const execution = {
	executionId: 'execution',
	tasks: [{
		executionId: 'task',
		status: 1
	}]
};
const tick = () => new Promise(resolve => setImmediate(resolve));

test('debug point is relayed directly from a camera sample and hidden on stop', async () =>
{
	const { api, elements, events, context } = await fixture();
	api.configure({}, execution, 'Required', '');
	await tick();
	elements.get('external-calibrate').onclick();
	await tick();
	await api.prepare();
	api.measurement({
		active: true,
		width: 1000,
		height: 800
	});
	context.sampleCallback({}, {
		x: .3,
		y: .6
	}, 1);
	assert.equal(events.at(-1).type, 'external-gaze-point');
	assert.deepEqual(JSON.parse(JSON.stringify(events.at(-1).detail)), {
		x: .3,
		y: .6,
		visible: true
	});
	await api.stop();
	assert.equal(events.at(-1).detail.visible, false);
});
test('required camera is requested immediately; task cannot start before web calibration', async () =>
{
	const { api, calls, elements } = await fixture();
	api.configure({ sessionId: 'session' }, execution, 'Required', 'https://localhost');
	await tick();
	assert.deepEqual(calls, ['camera']);
	assert.equal(api.ready(), false);
	await assert.rejects(api.prepare());
	assert.equal(elements.get('external-skip-gaze').hidden, true);
	elements.get('external-calibrate').onclick();
	await tick();
	assert.equal(api.ready(), true);
	await api.prepare();
	api.start();
	await api.stop();
	assert.deepEqual(calls, ['camera', 'calibration', 'prepare', 'start', 'seal']);
});
test('denied required camera blocks; optional camera can be skipped; disabled does not request access', async () =>
{
	const required = await fixture(true);
	required.api.configure({}, execution, 'Required', '');
	await tick();
	assert.equal(required.api.ready(), false);
	await assert.rejects(required.api.prepare());
	const optional = await fixture(true);
	optional.api.configure({}, execution, 'Optional', '');
	await tick();
	optional.elements.get('external-skip-gaze').onclick();
	assert.equal(optional.api.ready(), true);
	await optional.api.prepare();
	assert.equal(optional.calls.includes('prepare'), false);
	const disabled = await fixture();
	disabled.api.configure({}, execution, 'Disabled', '');
	await tick();
	assert.deepEqual(disabled.calls, []);
	assert.equal(disabled.api.ready(), true);
});

test('failed calibration keeps required flow blocked and displays the specific reason', async () =>
{
	const { api, elements } = await fixture(false, true);
	api.configure({}, execution, 'Required', '');
	await tick();
	elements.get('external-calibrate').onclick();
	await tick();
	assert.equal(api.ready(), false);
	await assert.rejects(api.prepare());
	assert.equal(elements.get('external-camera-status').textContent, 'specific calibration failure');
	assert.equal(elements.get('external-calibrate').disabled, false);
});

test('the next external interface reuses this session calibration after reconnecting the camera', async () =>
{
	const { api, calls, elements } = await fixture();
	const credential = { sessionId: 'session-a' };
	api.configure(credential, execution, 'Required', '');
	await tick();
	elements.get('external-calibrate').onclick();
	await tick();
	await api.prepare();
	await api.stop();
	api.configure(credential, { ...execution, executionId: 'second-interface' }, 'Required', '');
	await tick();
	assert.equal(api.ready(), true);
	assert.equal(calls.filter(x => x === 'calibration').length, 1);
	assert.equal(elements.get('external-camera-status').textContent, 'Використовується попереднє калібрування.');
	await api.prepare();
	assert.equal(calls.filter(x => x === 'prepare').length, 2);
	api.configure({ sessionId: 'session-b' }, { ...execution, executionId: 'other-session' }, 'Required', '');
	await tick();
	assert.equal(api.ready(), false, 'another session must calibrate independently');
});

test('a changed viewport cannot reuse external calibration', async () =>
{
	const { api, elements, context } = await fixture();
	api.configure({ sessionId: 'session-a' }, execution, 'Required', '');
	await tick();
	elements.get('external-calibrate').onclick();
	await tick();
	context.innerWidth = 700;
	api.configure({ sessionId: 'session-a' }, { ...execution, executionId: 'resized' }, 'Required', '');
	await tick();
	assert.equal(api.ready(), false);
});
