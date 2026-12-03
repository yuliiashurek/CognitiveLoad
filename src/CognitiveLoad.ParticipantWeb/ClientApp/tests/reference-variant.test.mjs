import test from 'node:test';
import assert from 'node:assert/strict';
import {readFileSync} from 'node:fs';
import vm from 'node:vm';

const source = readFileSync(new URL('../../wwwroot/js/participant-flow.js', import.meta.url), 'utf8');
const selection = source.slice(source.indexOf('const launchParameters'), source.indexOf('const sessionStorageKey'));
const start = source.slice(source.indexOf('async function startSession()'), source.indexOf('async function loadSession('));

for (const [query, expected] of [
	['?mode=reference&interfaceId=second', ['second']],
	['?mode=participant&interfaceId=second', null],
	['?mode=reference', null]
]) {
	test(`session launch preserves variant selection: ${query}`, async () => {
		let sent;
		const context = vm.createContext({
			window: {location: {search: query}}, URLSearchParams,
			byId: () => ({}), setMessage() {}, tokenHeaders: () => ({}),
			async apiFetch(path, options) {
				assert.equal(path, '/api/public/sessions');
				sent = JSON.parse(options.body);
				return {sessionId: 'new-session', sessionAccessToken: 'token'};
			},
			sessionCredential: null, rawToken: 'access', sessionStorageKey: 'session', accessTokenStorageKey: 'access',
			sessionStorage: {setItem() {}, removeItem() {}}, async loadSession() {}
		});
		vm.runInContext(selection + start, context);
		await vm.runInContext('startSession()', context);
		assert.deepEqual(sent.interfacePresentationOrder, expected);
	});
}
