import test from 'node:test';
import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import vm from 'node:vm';
test('installation discovery only responds to the same window and origin', async () =>
{
	const source = await readFile(new URL('../dist/discovery.js', import.meta.url), 'utf8');
	let listener;
	const messages = [];
	const window = {
		addEventListener: (_, value) => listener = value,
		postMessage: (value, origin) => messages.push({
			value,
			origin
		})
	};
	vm.runInNewContext(source, {
		window,
		location: { origin: 'https://localhost:7016' },
		chrome: { runtime: { id: 'a'.repeat(32) } }
	});
	const event = {
		source: window,
		origin: 'https://localhost:7016',
		data: { type: 'COGNITIVELOAD_DISCOVER' }
	};
	listener({
		...event,
		source: {}
	});
	listener({
		...event,
		origin: 'https://untrusted.test'
	});
	assert.equal(messages.length, 0);
	listener(event);
	assert.equal(messages.length, 1);
	assert.equal(messages[0].value.extensionId, 'a'.repeat(32));
	assert.equal(messages[0].origin, 'https://localhost:7016');
	assert.deepEqual(Object.keys(messages[0].value).sort(), ['extensionId', 'type']);
});
