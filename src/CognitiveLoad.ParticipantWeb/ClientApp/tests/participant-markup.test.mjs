import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import path from "node:path";
import test from "node:test";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const run = await readFile(path.join(root, "..", "Pages", "Run.cshtml"), "utf8");
const join = await readFile(path.join(root, "..", "Pages", "Join.cshtml"), "utf8");
const reference = await readFile(path.join(root, "..", "Pages", "Reference.cshtml"), "utf8");

test("diagnostics and gaze overlays stay outside the tracked interface root", () =>
{
	assert.ok(run.indexOf('id="hosted-diagnostics"') > run.indexOf('</main>'));
	assert.ok(run.indexOf('id="gaze-debug-dot"') > run.indexOf('</main>'));
	assert.equal(run.includes('id="interface-root"'), false,
		"interface-root belongs only to the hosted template partial");
});

test("participant journey exposes welcome, preparation, task and final states", () =>
{
	for (const id of ["access-section", "session-section", "gaze-intro", "final-section", "flow-message"])
		assert.ok(join.includes(`id="${id}"`));
	assert.match(join, /Продовжити/);
	assert.match(join, /Почати завдання/);
	assert.match(join, /Проходження експерименту завершено/);
});

test("finish dialog and development gaze controls are present", () =>
{
	assert.match(run, /Завершити завдання\?/);
	assert.ok(run.includes('id="toggle-gaze-dot"'));
	assert.ok(run.includes('id="toggle-debug-overlay"'));
});

test("task instruction is shown before the explicit measured-task start and outside interface-root", () =>
{
	assert.ok(run.includes('id="task-intro"'));
	assert.ok(run.includes('id="start-measured-task"'));
	assert.ok(run.includes('@Model.TaskInstructions'));
	assert.ok(run.indexOf('id="task-intro"') < run.indexOf('id="hosted-runner"'));
});

test("metric verification template is offline, deterministic, and exposes stable logical states", async () =>
{
	const template = await readFile(path.join(root, "..", "Pages", "HostedTemplates", "_MetricVerificationV1.cshtml"),
		"utf8");
	const behavior = await readFile(path.join(root, "src", "metric-verification.ts"), "utf8");
	for (const state of ["RequestList", "RequestEdit", "TaskCompleted"])
		assert.ok(behavior.includes(state));
	assert.ok(behavior.includes("meaningful-interaction"));
	assert.match(behavior, /severity:\s*"Minor"/);
	assert.match(behavior, /severity:\s*"Major"/);
	assert.equal(/https?:\/\//.test(template), false);
	assert.equal(template.includes("<script>"), false,
		"Hosted template must not depend on CSP-blocked inline JavaScript");
});

test("A/B conditions share the same controls and use CSP-compatible bundled behavior", async () =>
{
	const a = await readFile(path.join(root, "..", "Pages", "HostedTemplates", "_RequestProcessingAV1.cshtml"), "utf8");
	const b = await readFile(path.join(root, "..", "Pages", "HostedTemplates", "_RequestProcessingBV1.cshtml"), "utf8");
	for (const control of ['"A-104"', 'data-request="@request"', 'id="request-priority"', 'id="request-category"',
		'id="request-review"', 'id="request-comment"', 'id="request-save"'])
	{
		assert.ok(a.includes(control), `A lacks ${control}`);
		assert.ok(b.includes(control), `B lacks ${control}`);
	}
	assert.ok(b.includes('data-variant="B"'));
	assert.ok(b.includes('data-request-tab="Category"'));
	assert.equal(b.includes("<script>"), false);
});

test("post-task assessment asks all six raw NASA-TLX scales with explicit Performance anchors", async () =>
{
	const page = await readFile(path.join(root, "..", "Pages", "Assessment.cshtml"), "utf8");
	for (const name of ["MentalDemand", "PhysicalDemand", "TemporalDemand", "Performance", "Effort", "Frustration"])
		assert.ok(page.includes(`Answers.${name}`), `missing ${name}`);
	assert.match(page, /менше значення означає кращий результат/);
	assert.equal((page.match(/class="assessment-item"/g) ?? []).length, 6);
	assert.equal((page.match(/<strong>10<\/strong>/g) ?? []).length, 6);
	assert.equal((page.match(/<strong>50<\/strong>/g) ?? []).length, 6);
	assert.equal((page.match(/<strong>90<\/strong>/g) ?? []).length, 6);
	assert.ok(!page.includes("GroundTruth"));
});

test("Hosted runner activates the parent interface before starting its task", async () =>
{
	const source = await readFile(path.join(root, "src", "hosted-runner.ts"), "utf8");
	const interfaceStart = source.indexOf("await adapter.start();");
	const taskStart = source.indexOf(
		'await transport.transitionTask(credential, execution.executionId, activeTask.executionId, "start");');
	assert.ok(interfaceStart >= 0, "Hosted adapter start must be present");
	assert.ok(taskStart > interfaceStart, "task start must follow activation of its parent interface execution");
});

test("reference flow uses the task instruction and exposes an explicit next step", () =>
{
	assert.ok(reference.includes("@Model.Setup?.TaskInstructions"));
	assert.ok(reference.includes('id="reference-next"'));
	assert.ok(reference.includes("ReferenceProtocolVersion"));
});
