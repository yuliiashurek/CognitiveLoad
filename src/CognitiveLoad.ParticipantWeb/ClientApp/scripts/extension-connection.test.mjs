import test from 'node:test';
import assert from 'node:assert/strict';
import vm from 'node:vm';
import { readFile } from 'node:fs/promises';

test('concurrent discovery shares one handshake and a busy extension stays installed', async () =>
{
	const nodes = new Map();
	const node = id =>
	{
		if (!nodes.has(id))
		{
			nodes.set(id, {
				value: 'a'.repeat(32),
				textContent: '',
				dataset: {
					apiBaseUrl: 'https://localhost:7234',
					extensionId: 'a'.repeat(32)
				},
				addEventListener()
				{
				},
				append()
				{
				},
				after()
				{
				},
				children: []
			});
		}
		return nodes.get(id);
	};
	const messages = [];
	const source = (await readFile(new URL('../../wwwroot/js/participant-flow.js', import.meta.url), 'utf8'))
		.replace('void validateAccess();', `globalThis.connectionTest = {checkExtension, setSession: () => {
            session = {sessionId:'session'};
            selectedInterface = {externalStartUrl:'https://example.test/', executionId:'interface', tasks:[{status:1,executionId:'task'}]};
        }};`);
	const window = {
		location: {
			hash: '',
			pathname: '/join',
			search: ''
		},
		setInterval()
		{
			return 1;
		},
		clearInterval()
		{
		},
		addEventListener()
		{
		},
		postMessage()
		{
		},
		setTimeout,
		clearTimeout
	};
	const context = {
		window,
		location: { origin: 'https://localhost:7016' },
		document: {
			querySelector: () => node('root'),
			getElementById: id => id === 'finish-previous-recording' ? null : node(id),
			createElement: () => ({
				addEventListener()
				{
				}
			})
		},
		sessionStorage: {
			getItem: () => null,
			setItem()
			{
			}
		},
		URL,
		URLSearchParams,
		crypto: { randomUUID: () => 'request' },
		setTimeout,
		clearTimeout,
		chrome: {
			runtime: {
				sendMessage(id, message, callback)
				{
					messages.push(message.type);
					setTimeout(() => callback(message.type === 'HELLO' ? {
						ok: true,
						compatible: true,
						extensionVersion: 'test'
					} : {
						ok: false,
						error: 'seal-current-stream-first'
					}), 5);
				}
			}
		}
	};
	vm.runInNewContext(source, context);
	context.connectionTest.setSession();
	await Promise.all([context.connectionTest.checkExtension(), context.connectionTest.checkExtension()]);
	assert.deepEqual(messages, ['HELLO', 'PREPARE_SESSION_CONTEXT']);
	assert.equal(node('extension-installed').textContent, 'Installed');
	assert.match(node('flow-message-text').textContent, /попереднє проходження/);
});

