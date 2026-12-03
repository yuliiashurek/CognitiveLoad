const {chromium} = require('C:/Users/Yuliia/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright');
const fs = require('node:fs');
const assert = require('node:assert/strict');
(async () => {
 const browser = await chromium.launch({channel:'msedge',headless:true});
 try {
  const page = await browser.newPage({viewport:{width:1000,height:700}});
  const source = fs.readFileSync('src/CognitiveLoad.AdminWeb/Pages/WorkloadModels.cshtml','utf8');
  assert.ok(!source.includes('Перша модель навчається після'));
  assert.ok(!source.includes('Для першої моделі достатньо'));
  const prefix = source.slice(source.indexOf('<div'),source.indexOf('    @foreach'));
  await page.setContent(prefix+'<section data-workload-panel="7" id="workload-panel-7">Модель без погляду</section><section data-workload-panel="8" id="workload-panel-8" hidden>Модель з поглядом</section></section></div>');
  await page.addScriptTag({path:'src/CognitiveLoad.AdminWeb/wwwroot/js/workload-models.js'});
  assert.ok(await page.locator('[data-workload-panel="7"]').isVisible());
  await page.locator('[data-workload-tab="8"]').click();
  assert.ok(await page.locator('[data-workload-panel="8"]').isVisible());
  assert.ok(await page.locator('[data-workload-panel="7"]').isHidden());
  assert.equal(await page.locator('[data-workload-tab="8"]').getAttribute('aria-selected'),'true');
  await page.locator('[data-workload-tab="8"]').press('ArrowLeft');
  assert.ok(await page.locator('[data-workload-panel="7"]').isVisible());
  const resultSource = fs.readFileSync('src/CognitiveLoad.AdminWeb/Pages/_ExperimentResults.cshtml','utf8');
  const summarySource = resultSource.slice(resultSource.indexOf('summary-strip'),resultSource.indexOf('<div class="result-tabs"'));
  assert.ok(!summarySource.includes('n='));
  assert.ok(summarySource.includes('workload-square @result.Category'));
  await page.setContent('<div class="experiment-results"><div class="summary-strip compact-summary">'+
   [['8','учасники'],['14','завершено'],['52,78','середній NASA-TLX'],['53,00','середній інтегральний']].map(([value,label])=>`<div class="summary-tile"><strong>${value}</strong><span>${label}</span></div>`).join('')+
   '<div class="summary-tile classification-summary"><strong>Класифікація</strong><div class="classification-squares"><span class="workload-square typical" title="Інтерфейс 1: Помірне навантаження"></span><span class="workload-square higher" title="Інтерфейс 2: Високе навантаження"></span></div></div></div></div>');
  for(const css of ['site.css','admin-dashboard.css','accounts.css']) await page.addStyleTag({path:'src/CognitiveLoad.AdminWeb/wwwroot/css/'+css});
  const heights = await page.locator('.summary-tile').evaluateAll(nodes=>nodes.map(node=>node.getBoundingClientRect().height));
  assert.ok(heights.every(height=>height===68),JSON.stringify(heights));
  assert.deepEqual(await page.locator('.workload-square').evaluateAll(nodes=>nodes.map(node=>getComputedStyle(node).backgroundColor)),['rgb(250, 204, 21)','rgb(239, 68, 68)']);
  console.log('Verified tab switching, keyboard navigation, compact cards and classification colors. Heights: '+heights.join(', '));
 } finally {await browser.close();}
})().catch(error=>{console.error(error);process.exitCode=1;});
