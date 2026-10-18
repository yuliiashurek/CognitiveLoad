import test from 'node:test';
import assert from 'node:assert/strict';
import vm from 'node:vm';
import { webcrypto } from 'node:crypto';
import { build } from 'esbuild';

const bundle = build({ entryPoints: [new URL('../src/background.ts', import.meta.url).pathname.replace(/^\/(\w:)/, '$1')],
    bundle: true, write: false, format: 'iife', platform: 'browser', logLevel: 'silent' })
    .then(result => result.outputFiles[0].text);
const task = '11111111-1111-4111-8111-111111111111';

async function worker() {
    let state = {
        context: { sessionTaskExecutionId: task, targetOrigin: 'https://example.test', trackingMode: 'verification' },
        targetTabId: 10, participantTabId: 20, activated: false,
        outbox: { items: [{ id: 'queued-checkpoint' }], snapshots: [], error: 'Invalid numeric browser payload.',
            highestCommitted: 3, highestSnapshotCommitted: 0, stopping: false, sealed: false },
        recentEvents: [], domFeatureSnapshots: []
    };
    let listener;
    const focused = [];
    const event = () => ({ addListener() {} });
    const chrome = {
        alarms: { onAlarm: event(), async create() {} },
        permissions: { onRemoved: event(), async contains() { return true; } },
        runtime: { onMessageExternal: event(), onMessage: { addListener(value) { listener = value; } } },
        tabs: { onRemoved: event(), onActivated: event(), async update(id) { focused.push(id); } },
        storage: { session: {
            async get(key) { return { [key]: structuredClone(state) }; },
            async set(value) { state = structuredClone(Object.values(value)[0]); }
        } }
    };
    vm.runInNewContext(await bundle, { chrome, crypto: webcrypto, URL, TextEncoder, Uint8Array,
        structuredClone, setInterval() {}, console });
    return {
        send(message, tabId = 10, url = 'https://example.test/task') { return new Promise(resolve => listener(message,
            { tab: { id: tabId }, url }, resolve)); },
        state: () => state, focused
    };
}

test('reference completion survives stopped capture after transport rejection without discarding the queue', async () => {
    const background = await worker();
    const result = await background.send({ type: 'COMPLETION_SIGNAL', rule: 'ReferenceFinished',
        sessionTaskExecutionId: task, url: 'https://example.test/task', completedStepIds: [] });
    assert.equal(result.accepted, true);
    assert.equal(background.state().completionSignal.rule, 'ReferenceFinished');
    assert.equal(background.state().outbox.items.length, 1);
    assert.deepEqual(background.focused, [20]);
});


test('reference completion still rejects another tab or another task', async () => {
    const background = await worker();
    const message = { type: 'COMPLETION_SIGNAL', rule: 'ReferenceFinished', sessionTaskExecutionId: task,
        url: 'https://example.test/task' };
    assert.equal((await background.send(message, 99)).accepted, false);
    assert.equal((await background.send(message, 10, 'https://other.test/task')).accepted, false);
    assert.equal((await background.send({ ...message, sessionTaskExecutionId: 'other-task' })).accepted, false);
    assert.equal(background.state().completionSignal, undefined);
});

test('repeated reference finish preserves the original signal and queued telemetry', async () => {
    const background = await worker();
    const message = { type: 'COMPLETION_SIGNAL', rule: 'ReferenceFinished', sessionTaskExecutionId: task,
        url: 'https://example.test/task', completedStepIds: [task] };
    assert.equal((await background.send(message)).accepted, true);
    const original = structuredClone(background.state().completionSignal);
    assert.equal((await background.send({ ...message, completedStepIds: [] })).accepted, true);
    assert.deepEqual(background.state().completionSignal, original);
    assert.equal(background.state().outbox.items.length, 1);
});

test('automatic completion remains rejected when capture has stopped', async () => {
    const background = await worker();
    const result = await background.send({ type: 'COMPLETION_SIGNAL', rule: 'Url',
        sessionTaskExecutionId: task, url: 'https://example.test/task' });
    assert.equal(result.accepted, false);
    assert.equal(background.state().completionSignal, undefined);
});
