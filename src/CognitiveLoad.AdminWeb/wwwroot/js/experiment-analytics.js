(function () {
    'use strict';
    const fields = [
        ['RawNasaTlxScore', 'NASA-TLX'], ['IntegralIndex', 'Інтегральний показник'],
        ['TaskCompletionTime', 'Час виконання, с', 0.001], ['WeightedErrorRate', 'Зважені помилки'],
        ['InteractionOverhead', 'Надлишкові дії'], ['InactivityRatio', 'Частка бездіяльності'],
        ['RelativeMousePathLength', 'Відносний шлях миші'], ['RevisitRate', 'Частка повернень'],
        ['TaskSuccess', 'Успішність'], ['QuadrantGazeDwellDuration', 'Тривалість погляду, мс'],
        ['NasaMentalDemand', 'TLX розумові вимоги'], ['NasaPhysicalDemand', 'TLX фізичні вимоги'],
        ['NasaTemporalDemand', 'TLX часові вимоги'], ['NasaPerformance', 'TLX незадоволеність результатом'],
        ['NasaEffort', 'TLX зусилля'], ['NasaFrustration', 'TLX фрустрація'],
        ['ParticipantAge', 'Вік за анкетою'], ['ParticipantActivity', 'Сфера діяльності', 1, true],
        ['InterfaceCondition', 'Інтерфейс', 1, true]
    ];
    const colors = ['#b45309', '#0369a1', '#15803d', '#7e22ce', '#be123c', '#0f766e', '#334155', '#a16207'];
    function value(row, field) {
        const v = row[field[0]];
        if (v === null || v === undefined || v === '') return null;
        return field[3] ? String(v) : Number.isFinite(Number(v)) ? Number(v) * (field[2] || 1) : null;
    }
    function correlation(points) {
        if (points.length < 3) return null;
        const mx = points.reduce((s,p) => s+p.x, 0)/points.length;
        const my = points.reduce((s,p) => s+p.y, 0)/points.length;
        const xx = points.reduce((s,p) => s+(p.x-mx)**2, 0);
        const yy = points.reduce((s,p) => s+(p.y-my)**2, 0);
        return xx > 0 && yy > 0 ? points.reduce((s,p) => s+(p.x-mx)*(p.y-my), 0)/Math.sqrt(xx*yy) : null;
    }
    function group(points) {
        const groups = new Map();
        for (const p of points) {
            if (!groups.has(p.x)) groups.set(p.x, []);
            groups.get(p.x).push(p.y);
        }
        return [...groups].map(([x, ys]) => ({ x, y: ys.reduce((a,b) => a+b,0)/ys.length, n: ys.length }));
    }
    if (typeof module !== 'undefined') module.exports = { value, correlation, group, fields };
    if (typeof document === 'undefined') return;
    const number = v => v.toLocaleString('uk-UA', { maximumFractionDigits: 2 });
    const el = (tag, text, parent) => { const n = document.createElement(tag); if (text) n.textContent=text; if(parent)parent.append(n); return n; };
    const svgEl = (tag, attrs, parent, text) => {
        const n = document.createElementNS('http://www.w3.org/2000/svg', tag);
        for (const [k,v] of Object.entries(attrs)) n.setAttribute(k,String(v));
        if (text !== undefined) n.textContent=text;
        parent.append(n); return n;
    };
    for (const root of document.querySelectorAll('[data-analytics]')) {
        const rows = JSON.parse(root.querySelector('[data-analytics-data]').textContent);
        const xSelect = root.querySelector('[data-analytics-x]');
        const ySelect = root.querySelector('[data-analytics-y]');
        const kindSelect = root.querySelector('[data-analytics-kind]');
        const groupSelect = root.querySelector('[data-analytics-group]');
        for (const [axis, container] of [['x', xSelect], ['y', ySelect]]) {
            for (const f of fields.filter(f => axis === 'x' || !f[3])) {
                const label = el('label', null, container);
                const input = el('input', null, label);
                input.type = 'checkbox'; input.value = f[0];
                el('span', f[1], label);
            }
            const search = root.querySelector(`[data-analytics-search="${axis}"]`);
            const empty = el('p', 'Показників не знайдено.', container); empty.hidden = true;
            search.addEventListener('input', () => {
                let visible = 0;
                for (const label of container.querySelectorAll('label')) {
                    label.hidden = !label.textContent.toLocaleLowerCase('uk').includes(search.value.trim().toLocaleLowerCase('uk'));
                    if (!label.hidden) visible++;
                }
                empty.hidden = visible > 0;
            });
            container.addEventListener('change', updateCounts);
        }
        function updateCounts() {
            for (const [axis, container] of [['x', xSelect], ['y', ySelect]]) {
                root.querySelector(`[data-analytics-count="${axis}"]`).textContent = `Вибрано ${container.querySelectorAll('input:checked').length}`;
            }
        }
        function reset() {
            for (const input of xSelect.querySelectorAll('input')) input.checked = input.value === 'RawNasaTlxScore';
            for (const input of ySelect.querySelectorAll('input')) input.checked = ['IntegralIndex', 'TaskCompletionTime'].includes(input.value);
            kindSelect.value = 'scatter'; groupSelect.value = 'InterfaceCondition';
            root.querySelector('[data-analytics-separate]').checked = true;
            root.querySelector('[data-analytics-normalize]').checked = false;
            for (const search of root.querySelectorAll('[data-analytics-search]')) {
                search.value = ''; search.dispatchEvent(new Event('input'));
            }
            xSelect.scrollTop = 0; ySelect.scrollTop = 0;
            updateCounts(); render();
        }
        function render() {
            const xFields = [...xSelect.querySelectorAll('input:checked')].map(o => fields.find(f => f[0] === o.value));
            const ys = [...ySelect.querySelectorAll('input:checked')].map(o => fields.find(f => f[0] === o.value));
            const separate = root.querySelector('[data-analytics-separate]').checked;
            const normalize = root.querySelector('[data-analytics-normalize]').checked;
            const host = root.querySelector('[data-analytics-charts]'); host.replaceChildren();
            root.querySelector('[data-analytics-summary]').textContent = `Проходжень ${rows.length}. Наведіть на точку чи стовпчик для деталей. Кореляція описує зв’язок, а не причинний вплив.`;
            if (!ys.length || !xFields.length) { el('p', 'Виберіть хоча б один показник по кожній осі.', host); return; }
            for (const xField of xFields) {
            for (const yFields of separate ? ys.map(y=>[y]) : [ys]) {
                const panel = el('article', null, host); panel.className='analytics-chart';
                el('h3', yFields.map(y=>y[1]).join(' · ') + ' / ' + xField[1], panel);
                const groupKey = groupSelect.value;
                const groupName = row => groupKey ? String(row[groupKey] ?? 'Не вказано') : 'Усі проходження';
                const groups = [...new Set(rows.map(groupName))].sort((a,b) => a.localeCompare(b, 'uk', {numeric:true}));
                const series = yFields.flatMap((f,index) => {
                    let points = rows.map(r=>({x:value(r,xField),y:value(r,f),code:r.AnonymousCode,group:groupName(r)})).filter(p=>p.x!==null&&p.y!==null);
                    if (normalize && points.length) {
                        const m=points.reduce((s,p)=>s+p.y,0)/points.length;
                        const sd=Math.sqrt(points.reduce((s,p)=>s+(p.y-m)**2,0)/points.length);
                        points=points.map(p=>({...p,y:sd>0?(p.y-m)/sd:0}));
                    }
                    return groups.map((name, gi) => {
                        const subset = points.filter(p => p.group === name);
                        if (!subset.length) return null;
                        const r = xField[3] ? null : correlation(subset);
                        const color = colors[(index * groups.length + gi) % colors.length];
                        const label = groupKey ? `${f[1]} · ${name}` : f[1];
                        const total = rows.filter(row => groupName(row) === name).length;
                        const legend=el('p', `${label} · n=${subset.length} · пропущено ${total-subset.length}` + (xField[3] ? '' : ` · r=${r===null?'не визначено':number(r)}`),panel);
                        legend.style.color=color;
                        return {f, points:subset, color, label};
                    }).filter(Boolean);
                });
                const all=series.flatMap(s=>s.points);
                if (!all.length) { el('p','Немає пар значень для побудови.',panel); continue; }
                const categories=xField[3]?[...new Set(all.map(p=>p.x))].sort():null;
                const kind=kindSelect.value;
                const width=600,height=360,left=75,right=30,top=25,bottom=85;
                const svg=svgEl('svg',{viewBox:`0 0 ${width} ${height}`,role:'img','aria-label':`${xField[1]} та ${yFields.map(f=>f[1]).join(', ')}`},panel);
                const xs=all.map(p=>categories?categories.indexOf(p.x):p.x), yy=all.map(p=>p.y);
                let xmin=Math.min(...xs),xmax=Math.max(...xs),ymin=Math.min(...yy),ymax=Math.max(...yy);
                if(kind==='bar'){ymin=Math.min(0,ymin);ymax=Math.max(0,ymax);}
                if(xmin===xmax){xmin-=0.5;xmax+=0.5;}else{const p=(xmax-xmin)*0.06;xmin-=p;xmax+=p;}
                if(ymin===ymax){ymin-=0.5;ymax+=0.5;}else{const p=(ymax-ymin)*0.06;ymin-=p;ymax+=p;}
                const px=x=>left+((categories?categories.indexOf(x):x)-xmin)/(xmax-xmin)*(width-left-right);
                const py=y=>height-bottom-(y-ymin)/(ymax-ymin)*(height-top-bottom);
                for(let i=0;i<=5;i++) {
                    const v=ymin+(ymax-ymin)*i/5;
                    svgEl('line',{x1:left,x2:width-right,y1:py(v),y2:py(v),stroke:'#e7e5e4'},svg);
                    svgEl('text',{x:left-10,y:py(v)+4,'text-anchor':'end'},svg,number(v));
                }
                const ticks=categories||Array.from({length:6},(_,i)=>xmin+(xmax-xmin)*i/5);
                for(const t of ticks) svgEl('text',{x:px(t),y:height-bottom+23,'text-anchor':'middle'},svg,categories?String(t).slice(0,24):number(t));
                svgEl('text',{x:width/2,y:height-18,'text-anchor':'middle'},svg,xField[1]);
                svgEl('text',{transform:`translate(20 ${height/2}) rotate(-90)`,'text-anchor':'middle'},svg,normalize?'Y у стандартних відхиленнях':'Значення Y');
                series.forEach((s,si)=>{
                    const points=kind==='scatter'?s.points:group(s.points).sort((a,b)=>categories?categories.indexOf(a.x)-categories.indexOf(b.x):a.x-b.x);
                    if(kind==='line'&&!categories)svgEl('polyline',{points:points.map(p=>`${px(p.x)},${py(p.y)}`).join(' '),fill:'none',stroke:s.color,'stroke-width':2},svg);
                    const bw=Math.min(28,(width-left-right)/Math.max(1,new Set(all.map(p=>p.x)).size)/series.length*0.6);
                    for(const p of points) {
                        const mark=kind==='bar'
                            ?svgEl('rect',{x:px(p.x)+(si-(series.length-1)/2)*bw-bw/2,y:Math.min(py(p.y),py(0)),width:bw,height:Math.max(1,Math.abs(py(p.y)-py(0))),fill:s.color,opacity:0.8},svg)
                            :svgEl('circle',{cx:px(p.x),cy:py(p.y),r:4.5,fill:s.color,opacity:0.65},svg);
                        svgEl('title',{},mark,`${p.code||'Середнє'} · ${xField[1]} ${p.x} · ${s.label} ${number(p.y)}${p.n?' · n='+p.n:''}`);
                    }
                });
                if(categories&&kind==='line')el('p','Категорії не мають числового порядку, тому середні показано окремими точками.',panel);
                if(!separate&&!normalize&&ys.length>1)el('p','Показники можуть мати різні одиниці. Увімкніть стандартизацію або окремі графіки.',panel);
            }
            }
        }
        root.querySelector('[data-analytics-build]').addEventListener('click', render);
        root.querySelector('[data-analytics-reset]').addEventListener('click', reset);
        reset();
    }
})();
