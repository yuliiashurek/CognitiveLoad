const fs=require('node:fs');
const assert=require('node:assert/strict');
const {chromium}=require('C:/Users/Yuliia/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright');
(async()=>{
 const source=fs.readFileSync('browser-extension/src/content.ts','utf8');
 const start=source.indexOf('style.textContent = `:host{all:initial}section');
 const end=source.indexOf('const collapse =',start);
 const css=[...source.slice(start,end).matchAll(/style\.textContent\s*(?:\+?=)\s*`([^`]+)`/g)].map(x=>x[1]).join('\n');
 const browser=await chromium.launch({channel:'msedge',headless:true});
 try{
 const page=await browser.newPage({viewport:{width:1200,height:900}});
 await page.setContent('<section class="reference-panel"><strong>Reference recording</strong><div class="overview"><div class="meta">Step 1 of 3</div><div class="instruction">Complete the task</div><ol class="all"><li>Open menu</li><li>Configure report</li><li>Save report</li></ol></div><div class="actions"><button>Complete step</button></div><div class="status">Record the expected result.</div><div data-result-review></div></section>');
 await page.addStyleTag({content:css});
 const initial=await page.locator('section').evaluate(n=>n.getBoundingClientRect().height);
 assert.ok(initial<350,'Empty review must not reserve panel height');
 await page.locator('[data-result-review]').evaluate(n=>{n.classList.add('editing');n.innerHTML='<div class="tabs"><button>Result</button></div><div class="result-pane"><div class="result-scroll">Reference settings</div></div><div class="review-footer"><button>Confirm</button></div>'});
 const expanded=await page.locator('section').evaluate(n=>n.getBoundingClientRect().height);
 assert.ok(expanded>initial+100,'Settings must expand panel');
 await page.locator('[data-result-review]').evaluate(n=>n.replaceChildren());
 const collapsed=await page.locator('section').evaluate(n=>n.getBoundingClientRect().height);
 assert.ok(Math.abs(initial-collapsed)<1,'Panel must shrink again');
 assert.ok(!source.includes('Інші дії запису'));
 assert.ok(!source.includes('panel.append(debug)'));
 console.log(JSON.stringify({initial,expanded,collapsed}));
 }finally{await browser.close()}
})().catch(e=>{console.error(e);process.exitCode=1});
