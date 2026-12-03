const {chromium}=require('C:/Users/Yuliia/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright');
const assert=require('node:assert/strict');
(async()=>{
 const browser=await chromium.launch({channel:'msedge',headless:true});
 try{
  const page=await browser.newPage({viewport:{width:1600,height:1000}});
  await page.setContent('<div class="admin-page focused-experiment-page" style="height:850px"><div class="focused-panels"><section class="admin-card dashboard-panel experiment-overview">Налаштування і завдання</section><section class="admin-card dashboard-panel experiment-results">Огляд проходжень</section></div></div>');
  for(const name of ['site.css','admin-dashboard.css','accounts.css'])await page.addStyleTag({path:'src/CognitiveLoad.AdminWeb/wwwroot/css/'+name});
  const boxes=await page.locator('.focused-panels>.admin-card').evaluateAll(nodes=>nodes.map(n=>{const r=n.getBoundingClientRect();return {x:r.x,y:r.y,w:r.width,h:r.height}}));
  assert.ok(boxes[1].x>boxes[0].x+boxes[0].w);
  assert.ok(Math.abs(boxes[0].y-boxes[1].y)<1);
  assert.ok(Math.abs(boxes[0].h-boxes[1].h)<1);
  await page.setViewportSize({width:800,height:1000});
  const mobile=await page.locator('.focused-panels>.admin-card').evaluateAll(nodes=>nodes.map(n=>n.getBoundingClientRect().x));
  assert.ok(Math.abs(mobile[0]-mobile[1])<1);
  console.log('Verified side-by-side full-height desktop panels and stacked mobile layout.');
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
