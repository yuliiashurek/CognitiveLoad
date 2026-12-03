const { chromium } = require(
	'C:/Users/Yuliia/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright');
const fs = require('node:fs'); const assert = require('node:assert/strict');
(async () =>
{
	const browser = await chromium.launch({
		channel: 'msedge',
		headless: true
	});
	try
	{
		const page = await browser.newPage({
			viewport: {
				width: 1366,
				height: 1000
			}
		});
		const source = fs.readFileSync('src/CognitiveLoad.ParticipantWeb/Pages/Join.cshtml', 'utf8');
		const html = source.slice(source.indexOf('<div id="participant-flow"'),
			source.indexOf('<link rel="stylesheet"'));
		await page.setContent('<meta charset="utf-8"><div style="padding:24px">' + html + '</div>');
		for (const file of ['site.css', 'accounts.css', 'external-gaze.css', 'preparation.css'])
			await page.addStyleTag({ path: 'src/CognitiveLoad.ParticipantWeb/wwwroot/css/' + file });
		await page.evaluate(() =>
		{
			for (const id of ['session-section', 'external-gaze-offer', 'extension-section'])
				document.getElementById(id).hidden = false;
			document.getElementById('experiment-title').textContent = 'Експеримент 2 · Основне тестування';
			document.getElementById('experiment-description').textContent = 'Дослідження взаємодії з інтерфейсом ERP';
			document.getElementById('interface-name').textContent = 'Завдання 1 · ERP';
			document.getElementById('task-list').innerHTML = '<li>Відкрийте розділ звітів. Створіть звіт і додайте вказані дослідником поля.</li>';
			document.getElementById('external-gaze-description').textContent = 'Для цього експерименту камера необов’язкова.';
			document.getElementById('external-skip-gaze').hidden = false;
		});
		assert.equal(await page.locator('#open-interface').count(), 1);
		assert.equal(await page.locator('#open-interface').isDisabled(), true);
		assert.equal(await page.locator('#external-calibrate').isDisabled(), true);
		const ids = await page.locator('[id]').evaluateAll(nodes => nodes.map(n => n.id));
		assert.equal(ids.length, new Set(ids).size);
		for (const width of [1366, 1024, 768, 390, 320])
		{
			await page.setViewportSize({
				width,
				height: 900
			});
			assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth),
				`Overflow at ${width}`);
		}
		await page.screenshot({
			path: 'artifacts/analysis/preparation-mobile.png',
			fullPage: true
		});
		await page.setViewportSize({
			width: 1366,
			height: 1000
		});
		await page.screenshot({
			path: 'artifacts/analysis/preparation-desktop.png',
			fullPage: true
		});
		await page.locator('#external-gaze-offer').evaluate(el => el.hidden = true);
		assert.ok(await page.locator('#open-interface').isVisible());
		await page.locator('#extension-section').evaluate(el => el.hidden = true);
		assert.equal(await page.locator('#open-interface').isVisible(), false);
		await page.locator('#hosted-section').evaluate(el => el.hidden = false);
		assert.ok(await page.locator('#open-hosted-interface').isVisible());
		console.log(
			'Passed responsive layout, unique IDs, initial guards, camera-disabled and hosted visibility checks');
	}
	finally
	{
		await browser.close();
	}
})().catch(e =>
{
	console.error(e);
	process.exit(1)
});
