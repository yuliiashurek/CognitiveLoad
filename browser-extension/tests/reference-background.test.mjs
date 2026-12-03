import test from 'node:test';
import assert from 'node:assert/strict';
import vm from 'node:vm';
import { webcrypto } from 'node:crypto';
import { build } from 'esbuild';

const bundle = build({
	entryPoints: [new URL('../src/background.ts', import.meta.url).pathname.replace(/^\/(\w:)/, '$1')],
	bundle: true,
	write: false,
	format: 'iife',
	platform: 'browser',
	logLevel: 'silent'
})
	.then(result => result.outputFiles[0].text);
const task = '11111111-1111-4111-8111-111111111111';

async function worker(transport)
{
	let state = {
		context: {
			sessionTaskExecutionId: task,
			targetOrigin: 'https://example.test',
			trackingMode: 'verification'
		},
		targetTabId: 10,
		participantTabId: 20,
		activated: false,
		outbox: {
			items: [{ id: 'queued-checkpoint' }],
			snapshots: [],
			error: 'Invalid numeric browser payload.',
			highestCommitted: 3,
			highestSnapshotCommitted: 0,
			stopping: false,
			sealed: false
		},
		recentEvents: [],
		domFeatureSnapshots: []
	};
	if (transport) {
		state.outbox.items = [];
		state.outbox.stopping = true;
		state.outbox.retryAt = 0;
		state.outbox.failures = 0;
		state.outbox.error = 'Telemetry HTTP 409 Stop and flush all batches before sealing.';
		state.connection = { producerStreamId: task, rawToken: 'test' };
	}
	let listener, externalListener, interval;
	const focused = [];
	const removed = [];
	const event = () => ({
		addListener()
		{
		}
	});
	const chrome = {
		alarms: {
			onAlarm: event(),
			async create()
			{
			}
		},
		permissions: {
			onRemoved: event(),
			async contains()
			{
				return true;
			}
		},
		runtime: {
			onMessageExternal: { addListener(value) { externalListener = value; } },
			onMessage: {
				addListener(value)
				{
					listener = value;
				}
			}
		},
		tabs: {
			async sendMessage() {},
			onRemoved: event(),
			onActivated: event(),
			async remove(id) { removed.push(id); },
			async update(id)
			{
				focused.push(id);
			}
		},
		scripting: { async getRegisteredContentScripts() { return []; } },
		storage: {
			session: {
				async get(key)
				{
					return { [key]: structuredClone(state) };
				},
				async set(value)
				{
					state = structuredClone(Object.values(value)[0]);
				}
			}
		}
	};
	vm.runInNewContext(await bundle, {
		chrome,
		crypto: webcrypto,
		URL,
		TextEncoder,
		Uint8Array,
		structuredClone,
		AbortSignal,
		fetch: transport?.fetch,
		setInterval(callback)
		{
			interval = callback;
		},
		console
	});
	return {
		async flush() {
			await new Promise(setImmediate);
			interval();
			await new Promise(setImmediate);
		},
		send(message, tabId = 10, url = 'https://example.test/task')
		{
			return new Promise(resolve => listener(message, {
					tab: { id: tabId },
					url
				}, resolve));
		},
		state: () => state,
		sendExternal(type, tabId = 20) {
			return new Promise(resolve => externalListener({type, requestId: task, protocolVersion: 2},
				{tab: {id: tabId}, url: 'https://localhost:7016/join'}, resolve));
		},
		focused,
		removed
	};
}

test('finish waits for server stop and retries seal conflicts without losing the recording', async () => {
	let status = 'Active', seals = 0;
	const background = await worker({ async fetch(url) {
		if (url.endsWith('/heartbeat')) return { ok: true, async json() { return {status, directive: status === 'Stopping' ? 'stop' : 'continue'}; } };
		assert.ok(url.endsWith('/seal'));
		seals++;
		return { ok: seals > 1, status: 409, async json() { return {detail: 'Stop and flush all batches before sealing.'}; } };
	} });
	await background.flush();
	assert.equal(seals, 0);
	assert.equal(background.state().outbox.error, undefined);
	status = 'Stopping';
	await background.flush();
	assert.equal(seals, 1);
	assert.equal(background.state().outbox.sealed, false);
	assert.equal(background.state().outbox.error, undefined);
	background.state().outbox.retryAt = 0;
	await background.flush();
	assert.equal(seals, 2);
	assert.equal(background.state().outbox.sealed, true);
});

test('reference completion survives stopped capture after transport rejection without discarding the queue',
	async () =>
{
	const background = await worker();
	const result = await background.send({
		type: 'COMPLETION_SIGNAL',
		rule: 'ReferenceFinished',
		sessionTaskExecutionId: task,
		url: 'https://example.test/task',
		completedStepIds: []
	});
	assert.equal(result.accepted, true);
	assert.equal(background.state().completionSignal.rule, 'ReferenceFinished');
	assert.equal(background.state().outbox.items.length, 1);
	assert.deepEqual(background.focused, [20]);
});


test('reference completion still rejects another tab or another task', async () =>
{
	const background = await worker();
	const message = {
		type: 'COMPLETION_SIGNAL',
		rule: 'ReferenceFinished',
		sessionTaskExecutionId: task,
		url: 'https://example.test/task'
	};
	assert.equal((await background.send(message, 99)).accepted, false);
	assert.equal((await background.send(message, 10, 'https://other.test/task')).accepted, false);
	assert.equal((await background.send({
		...message,
		sessionTaskExecutionId: 'other-task'
	})).accepted, false);
	assert.equal(background.state().completionSignal, undefined);
});

test('repeated reference finish preserves the original signal and queued telemetry', async () =>
{
	const background = await worker();
	const message = {
		type: 'COMPLETION_SIGNAL',
		rule: 'ReferenceFinished',
		sessionTaskExecutionId: task,
		url: 'https://example.test/task',
		completedStepIds: [task]
	};
	assert.equal((await background.send(message)).accepted, true);
	const original = structuredClone(background.state().completionSignal);
	assert.equal((await background.send({
		...message,
		completedStepIds: []
	})).accepted, true);
	assert.deepEqual(background.state().completionSignal, original);
	assert.equal(background.state().outbox.items.length, 1);
});

test('automatic completion remains rejected when capture has stopped', async () =>
{
	const background = await worker();
	const result = await background.send({
		type: 'COMPLETION_SIGNAL',
		rule: 'Url',
		sessionTaskExecutionId: task,
		url: 'https://example.test/task'
	});
	assert.equal(result.accepted, false);
	assert.equal(background.state().completionSignal, undefined);
});

test('participant completion immediately focuses its controller', async () =>
{
	const background = await worker();
	background.state().activated = true;
	background.state().context.trackingMode = 'participant';
	const result = await background.send({type: 'COMPLETION_SIGNAL', rule: 'TaskSteps',
		sessionTaskExecutionId: task, url: 'https://example.test/task', completedStepIds: [task]});
	assert.equal(result.accepted, true);
	assert.deepEqual(background.focused, [20]);
});

test('only the participant controller can close the target after telemetry is sealed', async () =>
{
	const background = await worker();
	assert.equal((await background.sendExternal('CLOSE_TARGET_TAB')).ok, false);
	assert.deepEqual(background.removed, []);
	background.state().outbox.sealed = true;
	assert.equal((await background.sendExternal('CLOSE_TARGET_TAB', 99)).ok, false);
	assert.deepEqual(background.removed, []);
	assert.equal((await background.sendExternal('CLOSE_TARGET_TAB')).ok, true);
	assert.deepEqual(background.removed, [10]);
	assert.equal(background.state().targetTabId, undefined);
	assert.deepEqual(background.focused, [20]);
	assert.equal((await background.sendExternal('CLOSE_TARGET_TAB')).ok, true);
	assert.deepEqual(background.removed, [10]);
});
