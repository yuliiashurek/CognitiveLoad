import { build } from "esbuild";
import { spawn } from "node:child_process";
import { createServer } from "node:http";
import { mkdtemp, readFile, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { existsSync } from "node:fs";
import WebSocket from "ws";
class CdpClient
{
	constructor(url)
	{
		this.socket = new WebSocket(url);
		this.id = 1;
		this.pending = new Map();
		this.socket.on("message", data =>
		{
			const message = JSON.parse(data.toString());
			const pending = this.pending.get(message.id);
			if (!pending)
			{
				return;
			}
			this.pending.delete(message.id);
			message.error ? pending.reject(new Error(message.error.message)) : pending.resolve(message.result);
		});
	}
	open()
	{
		return new Promise((resolve, reject) =>
		{
			this.socket.once("open", resolve);
			this.socket.once("error", reject);
		});
	}
	send(method, params = {})
	{
		const id = this.id++;
		return new Promise((resolve, reject) =>
		{
			this.pending.set(id, {
				resolve,
				reject
			});
			this.socket.send(JSON.stringify({
				id,
				method,
				params
			}));
		});
	}
	close()
	{
		this.socket.close();
	}
}
const bundle = await build({
	entryPoints: ["src/result-verification.ts"],
	bundle: true,
	write: false,
	format: "iife",
	globalName: "verification"
});
const server = createServer((req, res) => res.end("<!doctype html><html><body></body></html>"));
await new Promise(r => server.listen(0, "127.0.0.1", r));
const profile = await mkdtemp(path.join(tmpdir(), "cognitive-result-test-"));
const exe = [process.env.CHROME_PATH, "C:/Program Files/Google/Chrome/Application/chrome.exe", "C:/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"].find(
	x => x && existsSync(x));
const child = spawn(exe,
	["--headless=new", "--no-first-run", "--remote-debugging-port=0", `--user-data-dir=${profile}`, `http://127.0.0.1:${server.address().port}`],
	{
	windowsHide: true,
	stdio: "ignore"
});
let client;
try
{
	let port;
	for (let i = 0; i < 100; i++)
	{
		try
		{
			port = Number((await readFile(path.join(profile, "DevToolsActivePort"), "utf8")).split("\n")[0]);
			break;
		}
		catch
		{
			await new Promise(r => setTimeout(r, 100));
		}
	}
	const targets = await (await fetch(`http://127.0.0.1:${port}/json`)).json();
	client = new CdpClient(targets.find(t => t.type === "page").webSocketDebuggerUrl);
	await client.open();
	for (let i = 0; i < 100; i++)
	{
		const r = await client.send("Runtime.evaluate", {
			expression: "location.protocol === 'http:' && document.readyState === 'complete' && !!crypto.subtle",
			returnByValue: true
		});
		if (r.result.value)
		{
			break;
		}
		await new Promise(r => setTimeout(r, 50));
	}
	await client.send("Runtime.evaluate", { expression: bundle.outputFiles[0].text });
	const result = await client.send("Runtime.evaluate", {
		awaitPromise: true,
		returnByValue: true,
		expression: `(async()=>{
 const {captureVerificationState:capture,elementCandidates:pick,evaluateResult:evaluate}=verification;
 function check(ok,message){if(!ok)throw new Error(message);}
 document.body.innerHTML='<svg style="display:none">'+Array.from({length:1200},(_,i)=>'<symbol id="icon'+i+'"></symbol>').join('')+'</svg><div title="Orders" class="tab-header active-header" control-id="random-A">Orders</div><div class="grid-view-container" id="random-A"><div class="column-caption">Code</div><div class="column-caption">Date</div><div class="rows">1 Today</div></div>';
 let state=await capture();check(state.ready&&!state.truncated,'SVG library blocks capture');
 const tab=await pick(document.querySelector('[title]'),state);
 const grid=await pick(document.querySelector('.grid-view-container'),state);
 const selected=tab.find(x=>x.property==='selected'&&x.value===true);
 const shown=grid.find(x=>x.property==='visible'&&x.value===true);
 check(selected&&shown,'custom tab or grid missing');
 const rule={version:2,origin:state.origin,pageIdentity:state.pageIdentity,reviewed:true,assertions:[selected,shown].map(({key,property,value})=>({key,property,value}))};
 const json=JSON.stringify(rule);check(evaluate(state,json)==='matched','positive result');
 document.querySelector('.rows').textContent='2 Tomorrow';
 document.querySelector('[title]').setAttribute('control-id','random-B');document.querySelector('.grid-view-container').id='random-B';
 check(evaluate(await capture(),json)==='matched','rows or regenerated IDs break rule');
 document.querySelector('[title]').classList.remove('active-header');
 check(evaluate(await capture(),json)!=='matched','inactive tab passes');
 document.querySelector('[title]').classList.add('active-header');
 document.querySelector('.grid-view-container').style.display='none';
 check(evaluate(await capture(),json)!=='matched','hidden grid passes');
 document.body.innerHTML=Array.from({length:700},(_,i)=>'<button>Action '+i+'</button>').join('')+'<h1>Article heading</h1><h2>History</h2><table><tr><th>Year</th></tr><tr><td>2026</td></tr></table>';
 state=await capture();check(!state.truncated,'large real page blocked');
 check((await pick(document.querySelector('h1'),state)).some(x=>x.property==='visible'),'article heading missing');
 document.body.insertAdjacentHTML('beforeend','<h1>Article heading</h1>');
 check(!(await pick(document.querySelector('h1'),await capture())).length,'ambiguous duplicate accepted');
 document.body.innerHTML='<table><tr><th>Name</th><th>Created</th></tr><tr><td><span>TEST</span></td><td>10:20</td></tr></table>';
 state=await capture();
 const cell=await pick(document.querySelector('td span'),state);
 check(cell.length===2 && cell.every(x=>x.label.includes('TEST')&&!x.label.includes('10:20')),'picker expanded cell into row');
 const cellRule=JSON.stringify({version:2,origin:state.origin,pageIdentity:state.pageIdentity,reviewed:true,assertions:cell.map(({key,property,value})=>({key,property,value}))});
 document.querySelectorAll('td')[1].textContent='17:45';
 check(evaluate(await capture(),cellRule)==='matched','neighbor timestamp affects cell');
 document.querySelector('td span').textContent='WRONG';
 check(evaluate(await capture(),cellRule)!=='matched','changed cell passes');
 document.body.innerHTML='<div class="grid-view-container"><div class="column-caption">Name</div><div class="column-caption">Created</div><div class="row"><div column-index="0"><span>TEST</span></div><div column-index="1">10:20</div></div></div>';
 state=await capture();const customCell=await pick(document.querySelector('[column-index="0"] span'),state);
 check(customCell.length===2,'custom grid cell not isolated');
 const customRule=JSON.stringify({version:2,origin:state.origin,pageIdentity:state.pageIdentity,reviewed:true,assertions:customCell.map(({key,property,value})=>({key,property,value}))});
 document.querySelector('[column-index="1"]').textContent='17:45';
 check(evaluate(await capture(),customRule)==='matched','custom cell depends on row');
 document.querySelector('.row').insertAdjacentHTML('afterend',document.querySelector('.row').outerHTML);
 check((await pick(document.querySelector('[column-index="0"] span'),await capture())).length===0,'ambiguous cell falls back to row');
 document.body.innerHTML='<table><tr><th>ID</th><th>Num</th><th>Created</th></tr><tr><td>NAME</td><td>2</td><td>10:20</td></tr><tr><td>CODE</td><td>1</td><td>10:20</td></tr></table>';
 const cells=await Promise.all([...document.querySelectorAll('tr:nth-child(2) td')].slice(0,2).map(x=>verification.pickTableCell(x)));
 check(cells.every(Boolean),'table cell picker failed');
 const tableRule=JSON.stringify({version:2,origin:location.origin,pageIdentity:(await capture()).pageIdentity,reviewed:true,assertions:[],tables:verification.tableRules(cells)});
 check(evaluate(await capture(),tableRule)==='matched','table rule does not match source');
 document.querySelector('tr:nth-child(2) td:nth-child(3)').textContent='different time';
 const nameRow=document.querySelector('tr:nth-child(2)'), codeRow=document.querySelector('tr:nth-child(3)');
 nameRow.parentElement.append(nameRow);
 check(evaluate(await capture(),tableRule)==='matched','row order or unselected timestamp affects matching');
 nameRow.children[1].textContent='1';
 codeRow.children[1].textContent='2';
 check(evaluate(await capture(),tableRule)!=='matched','cross-row values falsely match');
 document.body.innerHTML='<div class="grid-view-container"><div class="column-caption">ID</div><div class="column-caption">Num</div><div class="grid-row"><div column-index="0">NAME</div><div column-index="1">2</div></div></div>';
 const customPicked=await Promise.all([...document.querySelectorAll('[column-index]')].map(x=>verification.pickTableCell(x)));
 check(customPicked.every(Boolean),'custom grid selection failed');
 const customTableRule=JSON.stringify({version:2,origin:location.origin,pageIdentity:(await capture()).pageIdentity,reviewed:true,assertions:[],tables:verification.tableRules(customPicked)});
 check(evaluate(await capture(),customTableRule)==='matched','custom table conditions failed');
 document.body.innerHTML='<div title="Orders" control-id="fresh-grid">Orders</div><section id="fresh-grid"><input data-testid="flag" type="checkbox"><table><tr><th>Name</th><th>Count</th></tr><tr><td>Original</td><td>1</td></tr></table></section>';
 const originalCapture=capture();
 document.querySelector('th').textContent='Renamed';
 document.querySelector('td').textContent='Updated';
 document.querySelector('[title]').title='Invoices';
 document.querySelector('input').checked=true;
 const [originalState,updatedState]=await Promise.all([originalCapture,capture()]);
 check(originalState.tables[0].key!==updatedState.tables[0].key,'table schema/owner was cached across captures');
 check(originalState.tables[0].rows[0][0].column!==updatedState.tables[0].rows[0][0].column,'column header was cached across captures');
 check(originalState.tables[0].rows[0][0].value!==updatedState.tables[0].rows[0][0].value,'cell value was cached across captures');
 check(originalState.observations.find(x=>x.property==='checked').value===false&&updatedState.observations.find(x=>x.property==='checked').value===true,'capture spans DOM changes');
 check(!Object.keys(updatedState).includes('tables'),'full table evidence leaked into serialized capture');
 const freshRule=JSON.stringify({version:2,origin:updatedState.origin,pageIdentity:updatedState.pageIdentity,reviewed:true,assertions:[],tables:updatedState.tables});
 check(evaluate(updatedState,freshRule)==='matched','updated table cannot be verified');
 document.querySelector('section').setAttribute('aria-busy','true');
 check(!(await capture()).ready,'busy state was cached');
 document.querySelector('section').removeAttribute('aria-busy');
 for(const attribute of ['inert','aria-hidden','style']){
  document.querySelector('section').setAttribute(attribute,attribute==='style'?'opacity:0':'true');
  check(evaluate(await capture(),freshRule)!=='matched','hidden ancestor reused visible evidence: '+attribute);
  document.querySelector('section').removeAttribute(attribute);
 }
 check(evaluate(await capture(),freshRule)==='matched','visibility cache survives a fresh capture');
 document.querySelectorAll('th')[1].textContent='Renamed';
 const duplicateHeaders=await capture();
 const duplicatePicked=await verification.pickTableCell(document.querySelector('td'));
 check(duplicatePicked.column===duplicateHeaders.tables[0].rows[0][0].column,'picker and capture disagree on duplicate column names');
 check(duplicateHeaders.tables[0].rows[0][0].column!==updatedState.tables[0].rows[0][0].column,'duplicate column name did not fall back to its index');
 document.body.innerHTML='<table><thead><tr><th>Code</th><th>Time</th></tr></thead><tbody><tr><td>DOC45</td><td>12:30:00</td></tr></tbody></table>';
 const tableState=await capture();
 const codeCell=document.querySelector('td'),timeCell=document.querySelectorAll('td')[1];
 async function comparisonRule(element,operator,operand){
  const cell=await verification.pickTableCell(element);
  await verification.configureTableCell(cell,operator,operand);
  return JSON.stringify({version:2,origin:tableState.origin,pageIdentity:tableState.pageIdentity,reviewed:true,assertions:[],tables:verification.tableRules([cell])});
 }
 async function matches(json){return evaluate(await capture(document,true,json),json)==='matched';}
 const exactTime=await comparisonRule(timeCell,'equals','12:30:00');
 const filledTime=await comparisonRule(timeCell,'not-empty','');
 timeCell.textContent='15:42:19';
 check(!(await matches(exactTime))&&await matches(filledTime),'changing timestamp did not respect comparison operator');
 timeCell.textContent=' \\n  ';
 check(!(await matches(filledTime)),'whitespace matched not-empty');
 check(await matches(await comparisonRule(timeCell,'empty','')),'empty cell did not match');
 for(const [operator,operand] of [['starts-with','DOC'],['ends-with','45'],['length-equals','5'],['equals','DOC45']]){
  const json=await comparisonRule(codeCell,operator,operand);
  check(await matches(json),'comparison failed: '+operator);
  codeCell.textContent='WRONG!';
  check(!(await matches(json)),'wrong content passed: '+operator);
  codeCell.textContent='DOC45';
  check(!json.includes('DOC')&&!json.includes('12:30'),'raw operand leaked');
 }
 codeCell.textContent='A😀Б12';
 check(await matches(await comparisonRule(codeCell,'length-equals','5')),'Unicode length counts UTF-16 units');
 const prefix=await comparisonRule(codeCell,'starts-with','A😀');
 const suffix=await comparisonRule(codeCell,'ends-with','Б12');
 const alternatives=JSON.stringify({version:2,alternatives:[JSON.parse(prefix),JSON.parse(suffix)]});
 check(await matches(alternatives),'alternative rules did not collect comparison evidence');
 const privateCapture=await capture(document,true,prefix);
 check(!JSON.stringify(privateCapture).includes('A😀'),'raw text leaked through capture');
 const blank=await comparisonRule(timeCell,'length-equals','0');
 check(await matches(blank),'zero length did not match empty text');
 for(const [operator,operand] of [['starts-with',''],['ends-with',''],['length-equals','-1'],['length-equals','1.5'],['length-equals','4097']]){
  let rejected=false;
  try{await comparisonRule(codeCell,operator,operand);}catch{rejected=true;}
  check(rejected,'invalid comparison accepted: '+operator+' '+operand);
 }
 document.body.innerHTML='<div title="Orders" control-id="large-grid">Orders</div><div class="grid-view-container" id="large-grid">'
  +Array.from({length:8},(_,c)=>'<div class="column-caption" column-index="'+c+'">Column '+c+'</div>').join('')
  +Array.from({length:300},(_,r)=>'<div class="grid-row">'+Array.from({length:8},(_,c)=>'<div class="grid-cell" column-index="'+c+'">Value '+r+'-'+c+'</div>').join('')+'</div>').join('')+'</div>';
 const gridRoot=document.querySelector('#large-grid');
 const nativeQuery=Element.prototype.querySelectorAll, nativeDocumentQuery=Document.prototype.querySelectorAll;
 let gridScans=0,ownerScans=0;
 Element.prototype.querySelectorAll=function(selector){if(this===gridRoot)gridScans++;return nativeQuery.call(this,selector);};
 Document.prototype.querySelectorAll=function(selector){if(selector==='[title],[aria-label],[role=tab]')ownerScans++;return nativeDocumentQuery.call(this,selector);};
 const started=performance.now();
 try { state=await capture(); }
 finally { Element.prototype.querySelectorAll=nativeQuery;Document.prototype.querySelectorAll=nativeDocumentQuery; }
 const captureMs=performance.now()-started;
 const candidateStarted=performance.now();
 verification.resultCandidates(state);verification.recommendResults(state,state);
 const candidatesMs=performance.now()-candidateStarted;
 check(state.tables.length===1&&state.tables[0].rows.length===300,'large grid evidence incomplete');
 check(gridScans<=4&&ownerScans<=1,'table metadata rescanned per cell: '+JSON.stringify({gridScans,ownerScans}));
 globalThis.__referencePerformance={captureMs,candidatesMs,gridScans,ownerScans};
 return 'PASS: SVG library, custom tabs, scoped grid, changing rows/IDs, wrong state, hidden grid, large article, ambiguous labels, fresh captures, large-grid scan budget';
})()`
	});
	if (result.exceptionDetails)
	{
		throw new Error(JSON.stringify(result.exceptionDetails));
	}
	console.log(result.result.value);
	console.log('Reference performance (300 rows x 8 columns):', (await client.send('Runtime.evaluate', {
		expression: '__referencePerformance',
		returnByValue: true
	})).result.value);
	for (const file of process.argv.slice(2))
	{
		const html = await readFile(file, "utf8");
		const sample = await client.send("Runtime.evaluate", {
			awaitPromise: true,
			returnByValue: true,
			expression: `(async()=>{
   const parsed=new DOMParser().parseFromString(${JSON.stringify(html)},"text/html");
   parsed.querySelectorAll('script,link,iframe,img,source,style').forEach(x=>x.remove());
   document.body.replaceChildren(...parsed.body.childNodes);
   const state=await verification.captureVerificationState();
   if(state.truncated)throw new Error('Supplied page is truncated');
   const grid=document.querySelector('.grid-view-container');
   const tab=document.querySelector('.active-header[title]');
   if(grid && !(await verification.elementCandidates(grid,state)).some(x=>x.property==='visible'&&x.value))throw new Error('Supplied grid not selectable: '+JSON.stringify({items:await verification.elementCandidates(grid,state),rect:grid.getBoundingClientRect().toJSON()}));
   if(grid && tab && !(await verification.elementCandidates(tab,state)).some(x=>x.property==='selected'&&x.value))throw new Error('Supplied active tab not selectable: '+JSON.stringify({html:tab.outerHTML,items:await verification.elementCandidates(tab,state)}));
   let tableSelection=false;
   const sampleCell=grid?.querySelector('.row-data [column-index]');
   if(sampleCell){
    const picked=await verification.pickTableCell(sampleCell);
    if(!picked)throw new Error('Supplied grid cell has no row/column');
    const rule={version:2,origin:state.origin,pageIdentity:state.pageIdentity,reviewed:true,assertions:[],tables:verification.tableRules([picked])};
    if(verification.evaluateResult(state,JSON.stringify(rule))!=='matched')throw new Error('Supplied cell rule does not match');
    tableSelection=true;
   }
   return {tableSelection,observations:state.observations.length,grid:!!grid,activeTab:!!tab,truncated:state.truncated};
  })()`
		});
		if (sample.exceptionDetails)
		{
			throw new Error(JSON.stringify(sample.exceptionDetails));
		}
		console.log('Supplied DOM:', sample.result.value);
	}

}
finally
{
	client?.close();
	child.kill();
	server.close();
	await new Promise(r => setTimeout(r, 500));
	await rm(profile, {
		recursive: true,
		force: true
	}).catch(() =>
	{
	});
}
