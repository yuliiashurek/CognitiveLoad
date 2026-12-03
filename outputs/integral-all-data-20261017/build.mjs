import fs from 'node:fs/promises';
import {Workbook,SpreadsheetFile} from '@oai/artifact-tool';
process.on('uncaughtException', e=>{console.error(e.message);process.exit(1);});
const dir=new URL('.', import.meta.url).pathname.replace(/^\/([A-Z]:)/, '$1');
const d=JSON.parse(await fs.readFile(dir+'analysis.json', 'utf8'));
const wb=Workbook.create();
const names=['Висновки','Залежності','Підшкали TLX','Кореляції','Параметри','Розрахунок','Усі проходження'];
const sheets=Object.fromEntries(names.map(n=>[n,wb.worksheets.add(n)]));
const C=i=>{let s='';for(i++;i;i=Math.floor((i-1)/26))s=String.fromCharCode(65+(i-1)%26)+s;return s;};
const put=(s, r, c, m)=>s.getRangeByIndexes(r-1, c-1, m.length, m[0].length).values=m;
const formulas=(s, r, c, m)=>s.getRangeByIndexes(r-1, c-1, m.length, m[0].length).formulas=m;
const header=(s, range)=>{s.getRange(range).format={fill:'#334155',font:{name:'Arial',size:11,bold:true,color:'#FFFFFF'},wrapText:true,rowHeight:38,verticalAlignment:'center'};};
for(const s of Object.values(sheets)){s.showGridLines=false;s.getRange('A1:T160').format.font={name:'Arial',size:11};s.getRange(
	'A1:T160').format.columnWidth=13;s.getRange('A1:T160').format.rowHeight=22;}
const src=sheets['Усі проходження'];
const ordered=['AnonymousCode','SessionTaskExecutionId','ExperimentId','InterfaceCondition','StartedAt','FinishedAt','ParticipantAge','ParticipantActivity','DataOrigin','SourceGroup',...d.keys,...d.targets,'IntegralIndex','IntegralIndexMetricCount'];
const cols=[...ordered,...Object.keys(d.rows[0]).filter(k=>!ordered.includes(k))];
put(src, 1, 1, [cols]);
put(src, 2, 1, d.rows.map(r=>cols.map(k=>r[k]===null||r[k]===undefined?null:k==='StartedAt'||k==='FinishedAt'?new Date(r[k]).getTime()/86400000+25569:typeof r[k]==='boolean'?Number(r[k]):r[k])));
header(src, `A1:${C(cols.length-1)}1`);src.getRange(`A1:${C(cols.length-1)}60`).format.columnWidth=22;
src.getRange('B1:C60').format.columnWidth=39;src.getRange('J1:J60').format.columnWidth=39;
src.getRange('E2:F60').setNumberFormat('dd.mm.yyyy hh:mm');src.getRange('K2:Z60').setNumberFormat('0.000');
src.freezePanes.freezeRows(1);src.freezePanes.freezeColumns(1);
src.tables.add(`A1:${C(cols.length-1)}60`, true, 'SuccessfulPassages');
put(src, 63, 1,
	[['Джерело','Експорт поточної бази CognitiveLoad, 17.10.2026. Один рядок є одним успішним виконанням завдання.']]);
put(src, 64, 1, [['Походження','SourceGroup об’єднує відоме вихідне проходження та його похідні записи.']]);
put(src, 65, 1,
	[['Одиниці','StartedAt і FinishedAt подано в UTC. TaskCompletionTime та QuadrantGazeDwellDuration збережено у мілісекундах.']]);
const par=sheets['Параметри'];
put(par, 2, 1, [['Коефіцієнти, оцінені на всьому доступному наборі']]);
put(par, 4, 1, [['j','Метрика','Перетворення 7','μ7','σ7','β7','Перетворення 8','μ8','σ8','β8']]);
const trans7=['ln(T у секундах)','E','sign(O) ln(1+|O|)','D','sign(M) ln(1+|M|)','R','1-success'];
const m7=d.results.seven.model,m8=d.results.eight.model;
put(par, 5, 1, d.labels.map(
	(label, j)=>[j+1,label,trans7[j]||'не входить',m7.mean[j]??null,m7.scale[j]??null,m7.beta[j]??null,'без перетворення',m8.mean[j],m8.scale[j],m8.beta[j]]));
put(par, 15, 2,
	[['Вільний член',null,null,null,m7.intercept,null,null,null,m8.intercept],['λ',null,null,null,m7.lambda_,null,null,null,m8.lambda_],['Навчальні рядки',null,null,null,d.counts.seven,null,null,null,d.counts.eight]]);
put(par, 20, 1,
	[['Ваги зафіксовано для цього знімка даних. Зміна вимірів перераховує прогноз, але не перенавчає ridge-регресію.']]);
put(par, 22, 1,
	[['Метод','Nested leave-one-source-group-out. Перетворення та λ обираються заново всередині кожного зовнішнього розбиття.']]);
put(par, 24, 1, [['Кандидат','Перетворення','λ','Групова RMSE при виборі']]);
let tuning=[];for(const key of ['seven','eight'])for(const t of d.results[key].tuning)tuning.push(
	[key,t.mode,t.lambda_,t.rmse]);put(par, 25, 1, tuning);
header(par, 'A4:J4');header(par, 'A24:D24');par.getRange('B1:C70').format.columnWidth=26;par.getRange('G1:G70').format.columnWidth=25;par.getRange(
	'D5:J16').setNumberFormat('0.000000');
const calc=sheets['Розрахунок'];
const ch=['Код',...d.labels,'NASA-TLX',...Array.from({length:7}, (_, j)=>'x7_'+(j+1)),...Array.from({length:7},
	(_, j)=>'z7_'+(j+1)), 'I7 навчальний','I7 відкладений','I7 залишок','I7 CV залишок',...Array.from({length:8},
		(_, j)=>'x8_'+(j+1)),...Array.from({length:8}, (_, j)=>'z8_'+(j+1)),'I8 навчальний','I8 відкладений','I8 залишок','I8 CV залишок','|I7 CV залишок|','|I8 CV залишок|','I7 CV квадрат','I8 CV квадрат'];
put(calc, 1, 1, [ch]);header(calc, `A1:${C(ch.length-1)}1`);calc.getRange(`A1:${C(ch.length-1)}60`).format.columnWidth=19;calc.getRange(
	'B2:AZ60').setNumberFormat('0.000');calc.freezePanes.freezeRows(1);calc.freezePanes.freezeColumns(1);
const p7=new Map(d.results.seven.predictions.map(p=>[p.id,p]));const p8=new Map(d.results.eight.predictions.map(p=>[p.id,p]));
for(let i=0;i<d.rows.length;i++){
 const r=i+2,row=d.rows[i];const f=[];
 f.push(`='Усі проходження'!A${r}`);
 for(let j=0;j<8;j++) {const cell=`'Усі проходження'!${C(10+j)}${r}`;f.push(
	 `=IF(ISNUMBER(${cell}),${j===0?cell+'/1000':j===6?'1-'+cell:cell},"")`);}
 f.push(`=IF(ISNUMBER('Усі проходження'!S${r}),'Усі проходження'!S${r},"")`);
 for(let j=0;j<7;j++){const cell=`${C(j+1)}${r}`;const val=j===0?`LN(${cell})`:[2,4].includes(j)?`SIGN(${cell})*LN(1+ABS(${cell}))`:cell;f.push(
	 `=IF(ISNUMBER(${cell}),${val},"")`);}
 for(let j=0;j<7;j++) f.push(
	 `=IF(ISNUMBER(${C(j+10)}${r}),IF('Параметри'!E${j+5}=0,0,(${C(j+10)}${r}-'Параметри'!D${j+5})/'Параметри'!E${j+5}),"")`);
 f.push(`=IF(COUNT(R${r}:X${r})=7,MAX(0,MIN(100,'Параметри'!$F$15+${Array.from({length:7},
	 (_, j)=>`${C(j+17)}${r}*'Параметри'!F${j+5}`).join('+')})),"")`);
 f.push('');f.push(`=IF(AND(ISNUMBER(Y${r}),ISNUMBER(J${r})),Y${r}-J${r},"")`);f.push(
	 `=IF(AND(ISNUMBER(Z${r}),ISNUMBER(J${r})),Z${r}-J${r},"")`);
 for(let j=0;j<8;j++)f.push(`=IF(ISNUMBER(${C(j+1)}${r}),${C(j+1)}${r},"")`);
 for(let j=0;j<8;j++)f.push(
	 `=IF(ISNUMBER(${C(j+28)}${r}),IF('Параметри'!I${j+5}=0,0,(${C(j+28)}${r}-'Параметри'!H${j+5})/'Параметри'!I${j+5}),"")`);
 f.push(`=IF(COUNT(AK${r}:AR${r})=8,MAX(0,MIN(100,'Параметри'!$J$15+${Array.from({length:8},
	 (_, j)=>`${C(j+36)}${r}*'Параметри'!J${j+5}`).join('+')})),"")`);
 f.push('');f.push(`=IF(AND(ISNUMBER(AS${r}),ISNUMBER(J${r})),AS${r}-J${r},"")`);f.push(
	 `=IF(AND(ISNUMBER(AT${r}),ISNUMBER(J${r})),AT${r}-J${r},"")`);
 f.push(`=IF(ISNUMBER(AB${r}),ABS(AB${r}),"")`, `=IF(ISNUMBER(AV${r}),ABS(AV${r}),"")`,
	 `=IF(ISNUMBER(AB${r}),AB${r}^2,"")`, `=IF(ISNUMBER(AV${r}),AV${r}^2,"")`);
 formulas(calc, r, 1, [f]);if(p7.has(row.SessionTaskExecutionId)){
	put(calc, r, 26, [[p7.get(row.SessionTaskExecutionId).heldout]]);
 }if(p8.has(row.SessionTaskExecutionId)){
	put(calc, r, 46, [[p8.get(row.SessionTaskExecutionId).heldout]]);
 }
}
put(calc, 63, 1,
	[['Відкладені прогнози обчислено зовнішньою вкладеною перевіркою. Вони не змінюються при редагуванні клітинок.']]);
function chart(sheet, title, x, y, a, b){const c=sheet.charts.add('scatter', [x,y]);c.title=title;c.hasLegend=false;c.titleTextStyle.fontSize=13;c.titleTextStyle.typeface='Arial';c.xAxis={numberFormatCode:'0.##',numberFormatSourceLinked:false,textStyle:{fontSize:11,typeface:'Arial'}};c.yAxis={numberFormatCode:'0',numberFormatSourceLinked:false,textStyle:{fontSize:11,typeface:'Arial'}};c.setPosition(
	a, b);return c;}
const plots=sheets['Залежності'];put(plots, 2, 1,
	[['Кожна точка є проходженням. Y є Raw NASA-TLX. Порожні пари не показано.']]);
put(plots, 95, 1, [[...d.labels,'NASA-TLX']]);
formulas(plots, 96, 1, d.rows.map((_, i)=>Array.from({length:9}, (_, j)=>`=IF(ISNUMBER('Розрахунок'!${C(j+1)}${i+2}),'Розрахунок'!${C(j+1)}${i+2},"")`)));
for(let j=0;j<8;j++){const top=5+Math.floor(j/2)*22,left=j%2===0?'A':'K',right=j%2===0?'I':'S';const c=chart(plots,
	`${d.labels[j]} та NASA-TLX`, plots.getRange(`${C(j)}95:${C(j)}154`), plots.getRange('I95:I154'), `${left}${top}`,
	`${right}${top+19}`);c.xAxis.title.text=d.labels[j];c.yAxis.title.text='NASA-TLX';}
header(plots, 'A95:I95');
const sub=sheets['Підшкали TLX'];put(sub, 2, 1, [['Шість відповідей NASA-TLX проти вибраної метрики']]);put(sub, 3, 1,
	[['Метрика',d.labels[0]]]);sub.getRange('B3').format.columnWidth=25;sub.getRange('B3').dataValidation={rule:{type:'list',formula1:"'Параметри'!$B$5:$B$12"}};
put(sub, 77, 1,
	[[d.labels[0],'Розумові вимоги','Фізичні вимоги','Часові вимоги','Незадоволеність результатом','Зусилля','Фрустрація']]);formulas(
		sub, 77, 1, [['=B3']]);
for(let i=0;i<d.rows.length;i++){const r=i+2,ar=i+78;formulas(sub, ar, 1,
	[[`=IF(COUNT('Розрахунок'!B${r}:I${r})>=7,IF(INDEX('Розрахунок'!B${r}:I${r},1,MATCH($B$3,'Залежності'!$A$95:$H$95,0))="","",INDEX('Розрахунок'!B${r}:I${r},1,MATCH($B$3,'Залежності'!$A$95:$H$95,0))),"")`,...Array.from(
		{length:6}, (_, j)=>`=IF(ISNUMBER('Усі проходження'!${C(j+19)}${r}),'Усі проходження'!${C(j+19)}${r},"")`)]]);}
for(let j=0;j<6;j++){const top=6+Math.floor(j/2)*23;const c=chart(sub,
	['Розумові вимоги','Фізичні вимоги','Часові вимоги','Незадоволеність результатом','Зусилля','Фрустрація'][j],
	sub.getRange('A77:A136'), sub.getRange(`${C(j+1)}77:${C(j+1)}136`), `${j%2?'K':'A'}${top}`,
	`${j%2?'S':'I'}${top+20}`);c.xAxis.title.text='Вибрана метрика';c.yAxis.title.text='Оцінка 0-100';}
const cor=sheets['Кореляції'];put(cor, 2, 1, [['Парні зв’язки, без причинної інтерпретації']]);put(cor, 4, 1,
	[['Метрика','Pearson TLX','Spearman TLX','n','Mental','Physical','Temporal','Performance','Effort','Frustration']]);
put(cor, 5, 1, d.correlations.map(c=>[c.label,c.pearson[0],c.spearman,c.n[0],...c.pearson.slice(1)]));header(cor,
	'A4:J4');cor.getRange('A1:A26').format.columnWidth=29;cor.getRange('B5:J12').setNumberFormat('0.000');cor.getRange(
		'D5:D12').setNumberFormat('0');
cor.getRange('B5:C12').conditionalFormats.add('colorScale',
	{colors:['#DBEAFE','#FFFFFF','#FED7AA'],thresholds:[-1,0,1]});
put(cor, 16, 1, [['Залежності між метриками',...d.labels]]);put(cor, 17, 1,
	d.redundancy.map((a, i)=>[d.labels[i],...a]));header(cor, 'A16:I16');cor.getRange('B17:I24').setNumberFormat(
		'0.000');cor.getRange('B17:I24').conditionalFormats.add('colorScale',
			{colors:['#DBEAFE','#FFFFFF','#FED7AA'],thresholds:[-1,0,1]});
put(cor, 27, 1, [['Порожня кореляція означає відсутність варіації або недостатню кількість пар.']]);
const sum=sheets['Висновки'];put(sum, 2, 1, [['Інтегральний показник на всіх успішних проходженнях']]);sum.getRange(
	'A2').format.font={name:'Arial',size:16,bold:true};
put(sum, 4, 1, [['Успішних',d.counts.success,'З NASA-TLX',d.counts.seven,'З поглядом',d.counts.eight]]);
put(sum, 6, 1, [['Модель','n','Навчальна MAE','Відкладена MAE','Відкладена RMSE','Відкладений R²']]);header(sum,
	'A6:F6');
const order=['seven','eight','seven_paired','time'];const descriptions=['7 метрик, усі','8 метрик','7 на тих самих 56','Лише час'];
put(sum, 7, 1, order.map(
	(k, i)=>[descriptions[i],d.results[k].nested.n,d.results[k].apparent.mae,d.results[k].nested.mae,d.results[k].nested.rmse,d.results[k].nested.r2]));
formulas(sum, 7, 4, [["=AVERAGE('Розрахунок'!AW2:AW60)","=SQRT(AVERAGE('Розрахунок'!AY2:AY60))"]]);formulas(sum, 8, 4,
	[["=AVERAGE('Розрахунок'!AX2:AX60)","=SQRT(AVERAGE('Розрахунок'!AZ2:AZ60))"]]);
sum.getRange('A1:A12').format.columnWidth=28;sum.getRange('B6:F10').format.columnWidth=19;sum.getRange('C7:F10').setNumberFormat(
	'0.00');
put(sum, 13, 1, [['Висновок','Повний набір метрик кращий за модель лише часу у груповій діагностичній перевірці.']]);
put(sum, 15, 1, [['Погляд','На тих самих 56 рядках додавання погляду не поліпшило відкладену похибку.']]);
put(sum, 17, 1,
	[['Межа висновків','43 записи є додатковими записами. Групування джерел зменшує залежність, але не замінює незалежної перевірки на нових людях.']]);
put(sum, 19, 1,
	[['Успішність','Неуспіх дорівнює 0 в усіх рядках. Його вага дорівнює 0, її неможливо оцінити з цієї вибірки.']]);
put(sum, 21, 1,
	[['Як читати','Залежності містять 8 діаграм. На аркуші Підшкали TLX змініть метрику в B3, щоб отримати шість інших графіків.']]);
put(sum, 23, 1, [['Перенавчання','Нові коефіцієнти обчислено для звіту. Чинна формула застосунку збережена.']]);
for(const r of [13,15,17,19,21,23]){sum.getRange(`B${r}:J${r+1}`).merge();sum.getRange(`B${r}:J${r+1}`).format.wrapText=true;sum.getRange(
	`B${r}:J${r+1}`).format.font={name:'Arial',size:11};}
put(sum, 74, 1, [['NASA-TLX','I7 відкладений','I8 відкладений']]);formulas(sum, 75, 1, d.rows.map((_, i)=>['J','Z','AT'].map(c=>`=IF(ISNUMBER('Розрахунок'!${c}${i+2}),'Розрахунок'!${c}${i+2},"")`)));
chart(sum, 'Прогноз I7 для відкладеної групи', sum.getRange('A74:A133'), sum.getRange('B74:B133'), 'A27', 'J47');
chart(sum, 'Прогноз I8 для відкладеної групи', sum.getRange('A74:A133'), sum.getRange('C74:C133'), 'A50', 'J70');
wb.recalculate();
await fs.writeFile(dir+'chart-formulas.json', JSON.stringify([
 {sheet:'Висновки',range:'A75:C133',formulas:sum.getRange('A75:C133').formulas},
 {sheet:'Залежності',range:'A96:I154',formulas:plots.getRange('A96:I154').formulas},
 {sheet:'Підшкали TLX',range:'A78:G136',formulas:sub.getRange('A78:G136').formulas}
]));
console.log((await wb.inspect(
	{kind:'table',range:'Висновки!A6:F10',include:'values,formulas',tableMaxRows:5,tableMaxCols:6,maxChars:2200})).ndjson);
console.log((await wb.inspect(
	{kind:'match',searchTerm:'#REF!|#DIV/0!|#VALUE!|#NAME\\?|#NUM!|#SPILL!',options:{useRegex:true,maxResults:15},maxChars:1500})).ndjson);
await fs.writeFile(dir+'formula-values.json', JSON.stringify({seven:calc.getRange('Y2:Y60').values,eight:calc.getRange('AS2:AS60').values,summary:sum.getRange('D7:E8').values}));
const original=calc.getRange('Y2').values[0][0];const originalTime=src.getRange('K2').values[0][0];
put(src, 2, 11, [[originalTime*1.2]]);wb.recalculate();if(calc.getRange('Y2').values[0][0]===original){
	throw new Error('Prediction did not recalculate');
}
put(src, 2, 11, [[originalTime]]);put(sub, 3, 2, [[d.labels[7]]]);wb.recalculate();if(Math.abs(
	sub.getRange('A78').values[0][0]-d.rows[0].QuadrantGazeDwellDuration)>1e-8){
	throw new Error('Chart selector did not recalculate');
}
put(sub, 3, 2, [[d.labels[0]]]);wb.recalculate();if(Math.abs(calc.getRange('Y2').values[0][0]-original)>1e-8){
	throw new Error('Input restoration failed');
}
const output=await SpreadsheetFile.exportXlsx(wb);await output.save(dir+'integral-all-successful.xlsx');
for(const [sheet,range,file] of [['Висновки','A1:J24','summary'],['Залежності','A4:S24','relationships'],['Підшкали TLX','A1:S26','subscales'],['Кореляції','A1:J24','correlations'],['Параметри','A1:J18','parameters'],['Розрахунок','A1:J12','calculations'],['Усі проходження','A1:H12','data']]){
 try{const image=await wb.render({sheetName:sheet,range,scale:1,format:'png'});await fs.writeFile(dir+file+'.png',
	 new Uint8Array(await image.arrayBuffer()));}catch(e){console.log('RENDER', sheet, e.message);}
}
console.log('Workbook exported with 16 native charts.');
