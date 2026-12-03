import fs from 'node:fs/promises';
import {SpreadsheetFile,FileBlob} from '@oai/artifact-tool';
process.on('uncaughtException', e=>{console.error(e.message);process.exit(1)});
const dir=new URL('.', import.meta.url).pathname.replace(/^\/([A-Z]:)/, '$1');
const wb=await SpreadsheetFile.importXlsx(await FileBlob.load(dir+'integral-all-successful-selectable.xlsx'));
const sheet=wb.worksheets.getItem('Підшкали TLX'),params=wb.worksheets.getItem('Масштаби та ваги'),calc=wb.worksheets.getItem(
	'Розрахунок');
const choices=params.getRange('B5:B11').values;
for(let j=0;j<7;j++){
 sheet.getRange('B3').values=[choices[j]];wb.recalculate();
 const actual=sheet.getRange('A78:A136').values,expected=calc.getRangeByIndexes(1, j+1, 59, 1).values;
 for(let i=0;i<59;i++){if(typeof expected[i][0]==='number' && typeof actual[i][0]==='number' && Math.abs(
	 actual[i][0]-expected[i][0])>1e-7){
	throw Error('Mismatch');
 }}
}
sheet.getRange('B3').values=[choices[0]];wb.recalculate();
const im=await wb.render({sheetName:'Підшкали TLX',range:'A1:S26',scale:1,format:'png'});
await fs.writeFile(dir+'selector-preview.png', new Uint8Array(await im.arrayBuffer()));
console.log('All seven choices recalculate chart inputs correctly.');
