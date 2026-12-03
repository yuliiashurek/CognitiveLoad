import fs from 'node:fs/promises';
import {SpreadsheetFile,FileBlob} from '@oai/artifact-tool';
const dir=new URL('.', import.meta.url).pathname.replace(/^\/([A-Z]:)/, '$1');
const wb=await SpreadsheetFile.importXlsx(await FileBlob.load(dir+'integral-all-successful-ordered.xlsx'));
wb.recalculate();
console.log((await wb.inspect(
	{kind:'table',range:'Висновки!A6:F10',include:'values',tableMaxRows:5,tableMaxCols:6,maxChars:2000})).ndjson);
console.log((await wb.inspect(
	{kind:'match',searchTerm:'#REF!|#VALUE!|#DIV/0!|#NAME\\?',options:{useRegex:true,maxResults:8},maxChars:1200})).ndjson);
const d=JSON.parse(await fs.readFile(dir+'analysis.json', 'utf8'));
const calc=wb.worksheets.getItem('Розрахунок');
const headers=calc.getRange('A1:AU1').values[0];
for(const [key,label] of [['seven','I7 навчальний'],['eight','I8 навчальний']]){
 const ix=headers.indexOf(label);if(ix<0){
	throw Error(label);
 }
 const v=calc.getRangeByIndexes(1, ix, 59, 1).values;
 for(const pred of d.results[key].predictions){let i=d.rows.findIndex(r=>r.SessionTaskExecutionId===pred.id);if(Math.abs(
	 v[i][0]-pred.fitted)>1e-7){
	throw Error(key+' mismatch '+i);
 }}
}
for(const [sheet,range] of [['Дані','A1:F8'],['Залежності','A4:S24'],['Підшкали TLX','A1:S26'],['Кореляції','A1:J24'],['Масштаби та ваги','A1:J17'],['Розрахунок','A1:I8'],['Висновки','A1:J24'],['Походження','A1:D8']]){
 const im=await wb.render({sheetName:sheet,range,scale:1,format:'png'});await fs.writeFile(dir+'ordered-'+sheet+'.png',
	 new Uint8Array(await im.arrayBuffer()));
}
console.log('All fitted values matched after recalculation. Eight sheet previews rendered.');
