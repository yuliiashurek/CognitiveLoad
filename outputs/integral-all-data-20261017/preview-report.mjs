import {chromium} from 'playwright';
const browser=await chromium.launch({channel:'msedge',headless:true});
try{
 const page=await browser.newPage({viewport:{width:1400,height:1100}});
 await page.goto(new URL('derivation.html', import.meta.url).href);
 if(await page.locator('mfrac').count()!==24){
	throw new Error('Missing fractions');
 }
 await page.locator('.step').nth(6).screenshot({path:new URL('fractions.png', import.meta.url).pathname.replace(/^\/([A-Z]:)/, '$1')});
 await page.locator('.step').nth(9).screenshot({path:new URL('final-formulas.png', import.meta.url).pathname.replace(/^\/([A-Z]:)/, '$1')});
 console.log('Scientific and simple explanations rendered with 24 fractions.');
}finally{await browser.close();}
