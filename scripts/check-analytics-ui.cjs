const { chromium } = require('C:/Users/Yuliia/.cache/codex-runtimes/codex-primary-runtime/dependencies/node/node_modules/playwright');
const fs=require('node:fs');
const assert=require('node:assert/strict');
(async()=>{
    const browser=await chromium.launch({channel:'msedge',headless:true});
    try {
        const page=await browser.newPage({viewport:{width:1200,height:950}});
        const errors=[];page.on('pageerror',e=>errors.push(e.message));
        const rows=JSON.parse(fs.readFileSync('artifacts/analysis/current-index-dataset.json','utf8')).filter(r=>!r.IsVerification&&r.TaskResult==='Success');
        const partial=fs.readFileSync('src/CognitiveLoad.AdminWeb/Pages/_ExperimentAnalytics.cshtml','utf8');
        const body=partial.slice(partial.indexOf('<div')).replace(/@Html.Raw\([\s\S]*?\)<\/script>/,JSON.stringify(rows)+'</script>');
        await page.setContent('<meta charset="utf-8"><style>body{font:16px system-ui;margin:30px}</style>'+body);
        await page.addStyleTag({path:'src/CognitiveLoad.AdminWeb/wwwroot/css/site.css'});
        await page.addScriptTag({path:'src/CognitiveLoad.AdminWeb/wwwroot/js/experiment-analytics.js'});
        assert.equal(await page.locator('[data-analytics-charts] svg').count(),2);
        const build = () => page.locator('[data-analytics-build]').click();
        async function select(axis, values) {
            for (const input of await page.locator(`[data-analytics-${axis}] input`).all()) {
                await input.setChecked(values.includes(await input.inputValue()));
            }
        }
        await page.locator('[data-analytics-search="y"]').fill('розумові');
        assert.equal(await page.locator('[data-analytics-y] label:visible').count(),1);
        assert.match(await page.locator('[data-analytics-count="y"]').innerText(), /2/);
        await page.locator('[data-analytics-search="y"]').fill('немає-такого');
        assert.equal(await page.locator('[data-analytics-y] p:visible').count(),1);
        await page.locator('[data-analytics-search="y"]').fill('');
        await select('y',['NasaMentalDemand','NasaEffort']);
        await select('x',['TaskCompletionTime','WeightedErrorRate']);
        await build();
        assert.equal(await page.locator('[data-analytics-charts] svg').count(),4);
        await page.uncheck('[data-analytics-separate]');
        await page.check('[data-analytics-normalize]');
        await page.selectOption('[data-analytics-group]','');
        await select('x',['ParticipantActivity']);
        await page.selectOption('[data-analytics-kind]','bar');
        await build();
        assert.equal(await page.locator('[data-analytics-charts] svg').count(),1);
        assert.ok(await page.locator('svg rect').count() >= 2);
        await select('x',['ParticipantAge']);
        await page.selectOption('[data-analytics-kind]','line');
        await build();
        assert.equal(await page.locator('polyline').count(),2);
        await select('y',[]); await build();
        assert.equal(await page.locator('[data-analytics-charts] svg').count(),0);
        await page.locator('[data-analytics-reset]').click();
        assert.equal(await page.locator('[data-analytics-charts] svg').count(),2);
        assert.equal(await page.locator('[data-analytics-group]').inputValue(),'InterfaceCondition');
        for (const width of [1440,1024,768,390,320]) {
            await page.setViewportSize({width,height:900});
            assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth), `Overflow at ${width}px`);
            for (const svg of await page.locator('[data-analytics-charts] svg').all()) {
                const box=await svg.boundingBox(); assert.ok(box.x >= 0 && box.x+box.width <= width);
            }
        }
        await page.screenshot({path:'artifacts/analysis/analytics-mobile-check.png',fullPage:true});
        await page.setViewportSize({width:1440,height:1000});
        await page.screenshot({path:'artifacts/analysis/analytics-ui-check.png',fullPage:true});
        await page.addStyleTag({path:'src/CognitiveLoad.AdminWeb/wwwroot/css/admin-dashboard.css'});
        await page.evaluate(() => {
            const root=document.querySelector('[data-analytics]');
            const panel=document.createElement('div'); panel.className='result-panel'; panel.dataset.resultPanel='analytics';
            const body=document.createElement('div'); body.className='results-panel-body';
            const shell=document.createElement('section'); shell.className='dashboard-panel';
            shell.style.cssText='height:500px;width:450px;max-width:100%;';
            root.replaceWith(shell); shell.append(body); body.append(panel); panel.append(root);
        });
        const panel=page.locator('[data-result-panel="analytics"]');
        assert.ok(await panel.evaluate(el => el.scrollHeight > el.clientHeight));
        assert.ok(await panel.evaluate(el => el.scrollWidth <= el.clientWidth));
        await panel.evaluate(el => el.scrollTop=el.scrollHeight);
        assert.ok(await panel.evaluate(el => el.scrollTop > 0));
        assert.deepEqual(errors,[]);
        console.log('Passed browser checks for missing values, multiple plots, categories, ages, normalization and responsive scrollable panel layout.');
    } finally {await browser.close();}
})().catch(e=>{console.error(e);process.exit(1);});
