import test from 'node:test';
import assert from 'node:assert/strict';
import vm from 'node:vm';
import { readFileSync } from 'node:fs';
import { webcrypto } from 'node:crypto';

const source = readFileSync(new URL('../../wwwroot/js/participant-flow.js', import.meta.url), 'utf8');
const relay = source.slice(source.indexOf('async function relayLatestGaze()'), source.indexOf('function renderTasks('));
function fixture(overrides = {})
{
	const messages = [];
	const context = vm.createContext({
		session: {
			sessionId: 'session',
			isVerification: false
		},
		selectedInterface: {
			executionId: 'execution',
			deliveryMode: 'External',
			tasks: [{
				executionId: 'task',
				status: 2
			}]
		},
		sessionCredential: { token: 'test' },
		apiBaseUrl: '',
		protocolVersion: 2,
		crypto: webcrypto,
		lastDirectGazeAt: -Infinity,
		performance: { now: () => 10000 },
		async fetch()
		{
			return {
				ok: true,
				status: 200,
				async json()
				{
					return {
						screenXNormalized: .4,
						screenYNormalized: .6,
						sessionTaskExecutionId: 'task',
						clientWallClockAt: new Date().toISOString(),
						...overrides
					};
				}
			};
		},
		async sendExtension(message)
		{
			messages.push(message);
		}
	});
	vm.runInContext(relay, context);
	return {
		context,
		messages,
		run: () => vm.runInContext('relayLatestGaze()', context)
	};
}
test('participant receives a fresh database point when direct relay is absent', async () =>
{
	const f = fixture();
	await f.run();
	assert.equal(f.messages[0].visible, true);
	assert.equal(f.messages[0].x, .4);
});
test('stale, unrelated and far outside points are hidden', async () =>
{
	for (const value of [{ clientWallClockAt: new Date(Date.now() - 15000).toISOString() },
	{ sessionTaskExecutionId: 'other' }, { screenXNormalized: 1.8 }])
	{
		const f = fixture(value);
		await f.run();
		assert.equal(f.messages[0].visible, false);
	}
});
test('slight overshoot uses the same edge projection policy as the camera', async () =>
{
	const f = fixture({ screenXNormalized: 1.05 });
	await f.run();
	assert.equal(f.messages[0].visible, true);
	assert.equal(f.messages[0].x, 1);
});
test('live direct relay takes precedence over fallback', async () =>
{
	const f = fixture();
	f.context.lastDirectGazeAt = 9900;
	await f.run();
	assert.equal(f.messages.length, 0);
});
test('direct sample arriving during fallback request is not overwritten', async () =>
{
	const f = fixture();
	f.context.fetch = async () =>
	{
		f.context.lastDirectGazeAt = 9999;
		return { status: 204 };
	};
	await f.run();
	assert.equal(f.messages.length, 0);
});
