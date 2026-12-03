import test from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import vm from 'node:vm';
import { webcrypto } from 'node:crypto';

const source = readFileSync(new URL('../../wwwroot/js/participant-flow.js', import.meta.url), 'utf8');
const functions = source.slice(source.indexOf('async function completeFromRule'),
	source.indexOf('function parseObject'))
	+ source.slice(source.indexOf('async function finishInterface'), source.indexOf('function tokenHeaders'));

function controller()
{
	const calls = [], notices = [];
	const context = vm.createContext({
		session: {
			sessionId: 'session',
			isVerification: true,
			requiresPostTaskAssessment: false
		},
		selectedInterface: {
			executionId: 'execution',
			tasks: [{
				executionId: 'task',
				status: 2
			}]
		},
		autoCompleting: false,
		finishing: false,
		pollingTimer: 123,
		finishRequest: null,
		interfaceCompletionRequest: null,
		stopAcknowledged: false,
		crypto: webcrypto,
		protocolVersion: 2,
		window: {
			location: { assign(path) { calls.push('NAVIGATE:' + path); } },
			cognitiveLoadExternalGaze: {
				async stop()
				{
				},
				measurement()
				{
				},
				ready()
				{
					return true;
				}
			}
		},
		clearInterval()
		{
		},
		startPolling()
		{
		},
		renderTasks()
		{
		},
		log()
		{
		},
		setMessage(message)
		{
			notices.push(message);
		},
		async loadSession()
		{
		},
		async sendExtension(message)
		{
			calls.push(message.type);
			if (context.failStop)
			{
				throw new Error('Extension handshake timed out.');
			}
			return {
				ok: true,
				producerStreamId: 'stream',
				context: {
					sessionId: 'session',
					sessionInterfaceExecutionId: 'execution'
				}
			};
		},
		sealed: false,
		failCompletion: false,
		failStop: false,
		failServerStop: false,
		async apiFetch(path, options = {})
		{
			calls.push(path);
			if (path.endsWith('/tasks/task/complete'))
			{
				if (context.failCompletion)
				{
					throw new Error('temporary server failure');
				}
				assert.deepEqual(JSON.parse(options.body).finalState.completedStepIds, ['step']);
				return {
					...context.session,
					interfaces: [{
						executionId: 'execution',
						tasks: [{
							executionId: 'task',
							status: 3
						}]
					}]
				};
			}
			if (path.endsWith('/telemetry-stop'))
			{
				if (context.failServerStop)
				{
					throw new Error('temporary server failure');
				}
				return {};
			}
			if (path.endsWith('/telemetry-streams'))
			{
				return [{
					producerStreamId: 'stream',
					sessionInterfaceExecutionId: 'execution',
					status: context.sealed ? 'Sealed' : 'Stopping'
				}];
			}
			if (path.endsWith('/telemetry-streams/stream/credentials'))
			{
				return { producerStreamId: 'stream' };
			}
			if (path.endsWith('/interfaces/execution/complete'))
			{
				if (context.failReference)
				{
					throw Object.assign(new Error(
						'Configure significant action selectors and repeat the researcher execution before recording a reference.'),
						{ status: 409 });
				}
				return {
					...context.session,
					interfaces: [{ status: 3 }]
				};
			}
			if (path.endsWith('/sessions/session/complete'))
			{
				return {
					...context.session,
					status: 2
				};
			}
			throw new Error(`Unexpected API request: ${path}`);
		}
	});
	vm.runInContext(functions, context);
	return {
		context,
		calls,
		notices
	};
}

test('reference finish waits for delivery/seal before saving the reference and completing the session', async () =>
{
	const { context, calls, notices } = controller();
	await vm.runInContext('completeFromRule({ rule: "ReferenceFinished", completedStepIds: ["step"] })', context);
	assert.equal(context.finishing, true);
	assert.ok(calls.includes('STOP_TELEMETRY'));
	await vm.runInContext('tryCompleteInterface()', context);
	assert.ok(!calls.some(path => path.endsWith('/interfaces/execution/complete')));
	context.sealed = true;
	await vm.runInContext('tryCompleteInterface()', context);
	assert.ok(calls.includes('/api/public/sessions/session/interfaces/execution/complete'));
	assert.equal(context.session.status, 2);
	assert.equal(context.finishing, false);
	assert.match(notices.at(-1), /Еталон збережено/);
});

test('participant completion closes target only after sealing and returns to the participant page once', async () =>
{
	const { context, calls } = controller();
	context.session.isVerification = false;
	await vm.runInContext('completeFromRule({ rule: "TaskSteps", completedStepIds: ["step"] })', context);
	assert.equal(calls.includes('CLOSE_TARGET_TAB'), false);
	assert.equal(calls.includes('NAVIGATE:/'), false);
	context.sealed = true;
	await vm.runInContext('Promise.all([tryCompleteInterface(),tryCompleteInterface()])', context);
	assert.equal(calls.filter(x => x === 'CLOSE_TARGET_TAB').length, 1);
	assert.equal(calls.filter(x => x === 'NAVIGATE:/').length, 1);
	assert.ok(calls.indexOf('CLOSE_TARGET_TAB') < calls.indexOf('NAVIGATE:/'));
});

test('required assessment is opened after target closure before completing the participant session', async () =>
{
	const { context, calls } = controller();
	context.session.isVerification = false;
	context.session.requiresPostTaskAssessment = true;
	context.sessionCredential = { sessionId: 'session', token: 'test', expiresAt: 'later' };
	context.fetch = async () => ({ ok: true });
	context.selectedInterface.tasks[0].status = 3;
	context.sealed = true;
	await vm.runInContext('tryCompleteInterface()', context);
	assert.ok(calls.includes('CLOSE_TARGET_TAB'));
	assert.ok(calls.includes('NAVIGATE:/assessment/task'));
	assert.equal(calls.some(x => x.endsWith('/sessions/session/complete')), false);
});

test('failed task completion can be retried without stopping capture or showing success', async () =>
{
	const { context, calls, notices } = controller();
	context.failCompletion = true;
	await vm.runInContext('completeFromRule({ rule: "ReferenceFinished", completedStepIds: ["step"] })', context);
	assert.equal(context.autoCompleting, false);
	assert.ok(!calls.includes('STOP_TELEMETRY'));
	assert.match(notices.at(-1), /temporary server failure/);
	context.failCompletion = false;
	await vm.runInContext('completeFromRule({ rule: "ReferenceFinished", completedStepIds: ["step"] })', context);
	assert.equal(context.finishing, true);
});

for (const failure of ['failStop', 'failServerStop'])
{
	test(`finishing retries ${failure} after the task has already completed`, async () =>
	{
		const { context, calls, notices } = controller();
		context[failure] = true;
		await vm.runInContext('completeFromRule({ rule: "ReferenceFinished", completedStepIds: ["step"] })', context);
		assert.equal(context.selectedInterface.tasks[0].status, 3);
		assert.equal(context.finishing, true);
		assert.equal(context.stopAcknowledged, false);
		assert.equal(context.finishRequest, null);
		context[failure] = false;
		await vm.runInContext('finishInterface()', context);
		assert.equal(context.stopAcknowledged, true);
		context.sealed = true;
		await vm.runInContext('tryCompleteInterface()', context);
		assert.equal(context.session.status, 2);
		assert.equal(calls.filter(path => path.endsWith('/tasks/task/complete')).length, 1);
		assert.match(notices.at(-1), /Еталон збережено/);
	});
}

test('concurrent finish attempts share one stop request', async () =>
{
	const { context, calls } = controller();
	context.selectedInterface.tasks[0].status = 3;
	await vm.runInContext('Promise.all([finishInterface(), finishInterface()])', context);
	assert.equal(calls.filter(value => value === 'STOP_TELEMETRY').length, 1);
	await vm.runInContext('finishInterface()', context);
	assert.equal(calls.filter(value => value === 'STOP_TELEMETRY').length, 1);
});

test('reference validation rejection stops automatic retries without claiming success', async () =>
{
	const { context, notices } = controller();
	context.selectedInterface.tasks[0].status = 3;
	context.sealed = true;
	context.failReference = true;
	await vm.runInContext('finishInterface()', context);
	await assert.rejects(vm.runInContext('tryCompleteInterface()', context), /Configure significant/);
	assert.equal(context.finishing, false);
	assert.equal(context.autoCompleting, true);
	assert.ok(!notices.some(message => message.includes('Еталон збережено')));
});

test('reconnecting with completed tasks resumes saving without preparing a new task', async () =>
{
	const { context, calls } = controller();
	context.selectedInterface.tasks[0].status = 3;
	Object.assign(context, {
		extensionId: 'a'.repeat(32),
		extensionIdStorageKey: 'extension',
		sessionStorage: {
			setItem()
			{
			}
		},
		byId: () => ({ value: 'a'.repeat(32) }),
		setText()
		{
		},
		updateExtensionState()
		{
		},
		URL,
	});
	context.selectedInterface.externalStartUrl = 'https://example.test/task';
	const originalSend = context.sendExtension;
	context.sendExtension = async message => message.type === 'HELLO'
		? {
			ok: true,
			compatible: true
		} : {
			...await originalSend(message),
			transportError: 'Telemetry HTTP 400'
		};
	vm.runInContext(source.slice(source.indexOf('async function connectExtension'),
		source.indexOf('function offerPreviousRecordingFinish')), context);
	await vm.runInContext('connectExtension()', context);
	assert.equal(context.finishing, true);
	assert.equal(context.stopAcknowledged, true);
	assert.ok(calls.includes('STOP_TELEMETRY'));
	assert.ok(!calls.includes('PREPARE_SESSION_CONTEXT'));
	assert.ok(calls.includes('CONNECT_PRODUCER'));
});
