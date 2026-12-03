const { chromium } = require('C:/Users/Yuliia/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright');
const fs = require('node:fs');
const assert = require('node:assert/strict');
(async () => {
  const rows = JSON.parse(fs.readFileSync('artifacts/analysis/demo-step-analytics.json', 'utf8'));
  assert.equal(rows.length, 12);
  assert.equal(rows.reduce((sum, row) => sum + row.Steps.length, 0), 36);
  for (const row of rows) {
    assert.equal(row.Steps.reduce((sum, step) => sum + step.DurationMs, 0), row.TaskCompletionTime);
    assert.ok(row.IntegralIndex !== null);
  }
  const firstInterface = rows[0].ExperimentInterfaceId;
  for (const row of rows.filter(row => row.ExperimentInterfaceId !== firstInterface))
    for (const step of row.Steps) step.Instruction += ' — інший текст того самого кроку';
  const browser = await chromium.launch({ channel: 'msedge', headless: true });
  try {
    const page = await browser.newPage({ viewport: { width: 1400, height: 1000 } });
    const errors = [];
    page.on('pageerror', error => errors.push(error.message));
    const partial = fs.readFileSync('src/CognitiveLoad.AdminWeb/Pages/_ExperimentAnalytics.cshtml', 'utf8');
    const body = partial.slice(partial.indexOf('<div')).replace(/@Html.Raw\([\s\S]*?\)<\/script>/, JSON.stringify(rows) + '</script>');
    await page.setContent('<meta charset="utf-8">' + body);
    await page.addStyleTag({ path: 'src/CognitiveLoad.AdminWeb/wwwroot/css/site.css' });
    await page.addScriptTag({ path: 'src/CognitiveLoad.AdminWeb/wwwroot/js/experiment-analytics.js' });
    assert.equal(await page.locator('[data-analytics-charts] svg').count(), 2);
    await page.locator('[data-analytics-level]').selectOption('steps');
    assert.equal(await page.locator('[data-analytics-charts] svg').count(), 2);
    assert.equal(await page.locator('[data-analytics-charts] rect').count(), 6);
    const headings = await page.locator('[data-analytics-charts] h3').allTextContents();
    for (const chart of await page.locator('[data-analytics-charts] svg').all())
      assert.deepEqual(await chart.locator('[data-analytics-x-tick]').allTextContents(), ['1', '2', '3'],
        'wording differences between interfaces must not create duplicate step categories');
    assert.ok((await page.locator('[data-analytics-charts] rect title').allTextContents())
      .some(text => text.includes('інший текст того самого кроку')), 'full instructions remain available in tooltips');
    assert.ok(headings.some(x => x.includes('у вкладках')));
    assert.ok(headings.some(x => x.includes('у двох колонках')));
    const scales = await page.locator('[data-analytics-charts] svg').evaluateAll(svgs => svgs.map(svg =>
      [...svg.querySelectorAll('text[text-anchor="end"]')].map(node => node.textContent)));
    assert.deepEqual(scales[0], scales[1], 'interface charts must use the same Y scale');
    await page.locator('[data-analytics-group]').selectOption('ExecutionLabel');
    await page.locator('[data-analytics-build]').click();
    assert.equal(await page.locator('[data-analytics-charts] rect').count(), 36, 'every passage has three measured steps');
    await page.locator('[data-analytics-group]').selectOption('InterfaceCondition');
    await page.locator('[data-analytics-kind]').selectOption('line');
    await page.locator('[data-analytics-build]').click();
    assert.equal(await page.locator('[data-analytics-charts] polyline').count(), 2);
    await page.locator('[data-analytics-interfaces]').uncheck();
    await page.locator('[data-analytics-build]').click();
    assert.equal(await page.locator('[data-analytics-charts] svg').count(), 1);
    assert.equal(await page.locator('[data-analytics-charts] polyline').count(), 2);
    await page.locator('[data-analytics-level]').selectOption('tasks');
    await page.locator('[data-analytics-interfaces]').check();
    await page.locator('[data-analytics-build]').click();
    assert.equal(await page.locator('[data-analytics-charts] svg').count(), 4);
    await page.locator('[data-analytics-level]').selectOption('steps');
    for (const width of [1400, 768, 390]) {
      await page.setViewportSize({ width, height: 1000 });
      assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), `Overflow at ${width}`);
    }
    assert.deepEqual(errors, []);
    const missingRows = JSON.parse(JSON.stringify(rows));
    for (const row of missingRows.filter(row => row.ExperimentInterfaceId === firstInterface)) {
      row.Steps.find(step => step.Order === 2).DurationMs = null;
      row.Steps.find(step => step.Order === 3).DurationMs = 0;
    }
    for (const row of missingRows.filter(row => row.ExperimentInterfaceId !== firstInterface))
      row.Steps.push({ Order: 4, Instruction: 'Додатковий крок лише цього інтерфейсу', DurationMs: 1000 });
    const missingBody = partial.slice(partial.indexOf('<div')).replace(/@Html.Raw\([\s\S]*?\)<\/script>/, JSON.stringify(missingRows) + '</script>');
    await page.setContent('<meta charset="utf-8">' + missingBody);
    await page.addScriptTag({ path: 'src/CognitiveLoad.AdminWeb/wwwroot/js/experiment-analytics.js' });
    await page.locator('[data-analytics-level]').selectOption('steps');
    assert.equal(await page.locator('[data-analytics-missing]').count(), 1, 'missing duration is shown as a dash');
    assert.equal(await page.locator('[data-analytics-zero]').count(), 1, 'a measured zero remains a distinct zero');
    const ownInterfaceName = rows.find(row => row.ExperimentInterfaceId === firstInterface).InterfaceName;
    const ownChart = page.locator('.analytics-chart').filter({ has: page.locator('h3', { hasText: ownInterfaceName }) });
    assert.deepEqual(await ownChart.locator('[data-analytics-x-tick]').allTextContents(), ['1', '2', '3'],
      'an extra step of another interface must not create an empty category here');
    assert.deepEqual(errors, []);
    console.log('Passed task/step switching, interface facets, shared scales, ordered step lines, data consistency and responsive layout.');
  } finally { await browser.close(); }
})().catch(error => { console.error(error); process.exitCode = 1; });
