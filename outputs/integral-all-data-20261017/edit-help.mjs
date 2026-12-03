import fs from 'node:fs/promises';
import {Workbook,FileBlob,SpreadsheetFile} from '@oai/artifact-tool';
const wb=await SpreadsheetFile.importXlsx(await FileBlob.load(new URL('integral-all-successful.xlsx', import.meta.url).pathname.replace(/^\/([A-Z]:)/, '$1')));
console.log((await wb.inspect({kind:'sheet',include:'id,name',maxChars:1500})).ndjson);
console.log(wb.help('range.delete', {include:'index,examples,notes',maxChars:2000}).ndjson);
console.log(wb.help('worksheet.position', {include:'index,examples,notes',maxChars:2000}).ndjson);
