(function()
{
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
		['ParticipantAge', 'Вік за анкетою', 1, false, 'both'], ['ParticipantActivity', 'Сфера діяльності', 1, true, 'both'],
		['InterfaceCondition', 'Інтерфейс', 1, true, 'both'],
		['TaskTitle', 'Завдання', 1, true, 'both'], ['ExecutionLabel', 'Проходження', 1, true, 'both'],
		['StepLabel', 'Крок завдання', 1, true, 'steps'],
		['StepDuration', 'Час кроку, с', .001, false, 'steps'],
		['StepActions', 'Кількість дій кроку', 1, false, 'steps'],
		['StepOverhead', 'Надлишкові дії кроку', 1, false, 'steps'],
		['StepMousePath', 'Відносний шлях миші кроку', 1, false, 'steps'],
		['StepRelativeTime', 'Час кроку відносно еталона', 1, false, 'steps']
	];
	function analyticRows(source, level)
	{
		return source.flatMap(row =>
		{
			const base = { ...row, ExecutionLabel: `${row.AnonymousCode || 'Проходження'} · ${row.StartedAt ? new Date(row.StartedAt).toLocaleString('uk-UA') : row.SessionTaskExecutionId}` };
			return level !== 'steps' ? [base] : (row.Steps || []).map(step => ({
				...base, StepLabel: String(step.Order), StepInstruction: step.Instruction,
				StepDuration: step.DurationMs, StepActions: step.ActualActions,
				StepOverhead: step.InteractionOverhead, StepMousePath: step.RelativeMousePath,
				StepRelativeTime: step.DurationMs !== null && step.DurationMs !== undefined && step.ReferenceActiveTimeMs > 0
					? step.DurationMs / step.ReferenceActiveTimeMs : null
			}));
		});
	}
	function interfacePanels(rows, separate)
	{
		if (!separate) return [{ name: '', rows }];
		return [...new Set(rows.map(row => row.ExperimentInterfaceId))].map(id => {
			const selected = rows.filter(row => row.ExperimentInterfaceId === id);
			return { name: selected[0].InterfaceName || selected[0].InterfaceCondition, rows: selected };
		}).sort((a, b) => String(a.rows[0].InterfaceCondition ?? a.name)
			.localeCompare(String(b.rows[0].InterfaceCondition ?? b.name), 'uk', { numeric: true }));
	}
	const colors = ['#b45309', '#0369a1', '#15803d', '#7e22ce', '#be123c', '#0f766e', '#334155', '#a16207'];
	function value(row, field)
	{
		const v = row[field[0]];
		if (v === null || v === undefined || v === '')
		{
			return null;
		}
		return field[3] ? String(v) : Number.isFinite(Number(v)) ? Number(v) * (field[2] || 1) : null;
	}
	function correlation(points)
	{
		if (points.length < 3)
		{
			return null;
		}
		const mx = points.reduce((s, p) => s + p.x, 0) / points.length;
		const my = points.reduce((s, p) => s + p.y, 0) / points.length;
		const xx = points.reduce((s, p) => s + (p.x - mx) ** 2, 0);
		const yy = points.reduce((s, p) => s + (p.y - my) ** 2, 0);
		return xx > 0 && yy > 0 ? points.reduce((s, p) => s + (p.x - mx) * (p.y - my), 0) / Math.sqrt(xx * yy) : null;
	}
	function group(points)
	{
		const groups = new Map();
		for (const p of points)
		{
			if (!groups.has(p.x))
			{
				groups.set(p.x, []);
			}
			groups.get(p.x).push(p.y);
		}
		return [...groups].map(([x, ys]) => ({
			x,
			y: ys.reduce((a, b) => a + b, 0) / ys.length,
			n: ys.length
		}));
	}
	if (typeof module !== 'undefined')
	{
		module.exports = {
			value,
			correlation,
			group,
			fields, analyticRows, interfacePanels
		};
	}
	if (typeof document === 'undefined')
	{
		return;
	}
	const number = v => v.toLocaleString('uk-UA', { maximumFractionDigits: 2 });
	const el = (tag, text, parent) =>
	{
		const n = document.createElement(tag);
		if (text)
		{
			n.textContent = text;
		}
		if (parent)
		{
			parent.append(n);
		}
		return n;
	};
	const svgEl = (tag, attrs, parent, text) =>
	{
		const n = document.createElementNS('http://www.w3.org/2000/svg', tag);
		for (const [k, v] of Object.entries(attrs))
			n.setAttribute(k, String(v));
		if (text !== undefined)
		{
			n.textContent = text;
		}
		parent.append(n);
		return n;
	};
	for (const root of document.querySelectorAll('[data-analytics]'))
	{
		const sourceRows = JSON.parse(root.querySelector('[data-analytics-data]').textContent);
		const level = root.querySelector('[data-analytics-level]') || { value: 'tasks', addEventListener() {} };
		const available = f => f && ((f[4] || 'tasks') === level.value || f[4] === 'both');
		const xSelect = root.querySelector('[data-analytics-x]');
		const ySelect = root.querySelector('[data-analytics-y]');
		const kindSelect = root.querySelector('[data-analytics-kind]');
		const groupSelect = root.querySelector('[data-analytics-group]');
		for (const [axis, container] of [['x', xSelect], ['y', ySelect]])
		{
			for (const f of fields.filter(f => axis === 'x' || !f[3]))
			{
				const label = el('label', null, container);
				const input = el('input', null, label);
				input.type = 'checkbox';
				input.value = f[0];
				input.disabled = !available(f);
				el('span', f[1], label);
			}
			const search = root.querySelector(`[data-analytics-search="${axis}"]`);
			const empty = el('p', 'Показників не знайдено.', container);
			empty.hidden = true;
			search.addEventListener('input', () =>
			{
				let visible = 0;
				for (const label of container.querySelectorAll('label'))
				{
					const input = label.querySelector('input');
					input.disabled = !available(fields.find(f => f[0] === input.value));
					label.hidden = input.disabled || !label.textContent.toLocaleLowerCase('uk').includes(
						search.value.trim().toLocaleLowerCase('uk'));
					if (!label.hidden)
					{
						visible++;
					}
				}
				empty.hidden = visible > 0;
			});
			container.addEventListener('change', updateCounts);
		}
		function updateCounts()
		{
			for (const [axis, container] of [['x', xSelect], ['y', ySelect]])
			{
				root.querySelector(`[data-analytics-count="${axis}"]`).textContent = `Вибрано ${container.querySelectorAll(
					'input:checked:not(:disabled)').length}`;
			}
		}
		function reset()
		{
			for (const input of xSelect.querySelectorAll('input'))
				input.checked = input.value === (level.value === 'steps' ? 'StepLabel' : 'RawNasaTlxScore');
			for (const input of ySelect.querySelectorAll('input'))
				input.checked = (level.value === 'steps' ? ['StepDuration'] : ['IntegralIndex', 'TaskCompletionTime']).includes(input.value);
			kindSelect.value = level.value === 'steps' ? 'bar' : 'scatter';
			groupSelect.value = 'InterfaceCondition';
			const stepGrouping = groupSelect.querySelector('option[value="StepLabel"]');
			if (stepGrouping) stepGrouping.disabled = level.value !== 'steps';
			root.querySelector('[data-analytics-separate]').checked = true;
			root.querySelector('[data-analytics-normalize]').checked = false;
			const interfaceToggle = root.querySelector('[data-analytics-interfaces]');
			if (interfaceToggle) interfaceToggle.checked = level.value === 'steps';
			for (const search of root.querySelectorAll('[data-analytics-search]'))
			{
				search.value = '';
				search.dispatchEvent(new Event('input'));
			}
			xSelect.scrollTop = 0;
			ySelect.scrollTop = 0;
			updateCounts();
			render();
		}
		function render()
		{
			const xFields = [...xSelect.querySelectorAll('input:checked:not(:disabled)')].map(o => fields.find(f => f[0] === o.value));
			const ys = [...ySelect.querySelectorAll('input:checked:not(:disabled)')].map(o => fields.find(f => f[0] === o.value));
			const rows = analyticRows(sourceRows, level.value);
			const separate = root.querySelector('[data-analytics-separate]').checked;
			const normalize = root.querySelector('[data-analytics-normalize]').checked;
			const host = root.querySelector('[data-analytics-charts]');
			host.replaceChildren();
			root.querySelector('[data-analytics-summary]').textContent = `${level.value === 'steps' ? 'Вимірювань кроків' : 'Проходжень'}: ${rows.length}. Наведіть на точку чи стовпчик для деталей.`;
			if (level.value === 'steps' && !rows.length)
			{
				el('p', 'Для цих проходжень немає вимірювань окремих кроків.', host);
				return;
			}
			if (!ys.length || !xFields.length)
			{
				el('p', 'Виберіть хоча б один показник по кожній осі.', host);
				return;
			}
			for (const xField of xFields)
			{
				for (const yFields of separate ? ys.map(y => [y]) : [ys])
				{
					for (const facet of interfacePanels(rows, root.querySelector('[data-analytics-interfaces]')?.checked))
					{
					const chartRows = facet.rows;
					const panel = el('article', null, host);
					panel.className = 'analytics-chart';
					el('h3', (facet.name ? facet.name + ' · ' : '') + yFields.map(y => y[1]).join(' · ') + ' / ' + xField[1], panel);
					const groupKey = groupSelect.value;
					const groupName = row => groupKey ? String(row[groupKey] ?? 'Не вказано') : 'Усі проходження';
					const groups = [...new Set(chartRows.map(groupName))].sort((a, b) => a.localeCompare(b, 'uk', { numeric: true }));
					const series = yFields.flatMap((f, index) =>
					{
						let points = chartRows.map(r => ({
							x: value(r, xField),
							y: value(r, f),
							code: r.AnonymousCode,
							group: groupName(r)
						})).filter(p => p.x !== null && p.y !== null);
						if (normalize && points.length)
						{
							const values = rows.map(row => value(row, f)).filter(v => v !== null);
							const m = values.reduce((a, b) => a + b, 0) / values.length;
							const sd = Math.sqrt(values.reduce((a, b) => a + (b - m) ** 2, 0) / values.length);
							points = points.map(p => ({
								...p,
								y: sd > 0 ? (p.y - m) / sd : 0
							}));
						}
						return groups.map((name, gi) =>
						{
							const subset = points.filter(p => p.group === name);
							if (!subset.length)
							{
								return null;
							}
							const r = xField[3] ? null : correlation(subset);
							const color = colors[(index * groups.length + gi) % colors.length];
							const label = groupKey ? `${f[1]} · ${name}` : f[1];
							const total = chartRows.filter(row => groupName(row) === name).length;
							const legend = el('p',
								`${label} · n=${subset.length} · пропущено ${total - subset.length}` + (xField[3] ? '' : ` · r=${r === null ? 'не визначено' : number(
									r)}`), panel);
							legend.style.color = color;
							return {
								f,
								points: subset,
								color,
								label
							};
						}).filter(Boolean);
					});
					const all = series.flatMap(s => s.points);
					if (!all.length)
					{
						el('p', 'Немає пар значень для побудови.', panel);
						continue;
					}
					const domain = yFields.flatMap(f => {
						const values = rows.map(r => value(r, f)).filter(v => v !== null);
						const mean = values.reduce((a, b) => a + b, 0) / (values.length || 1);
						const sd = Math.sqrt(values.reduce((a, b) => a + (b - mean) ** 2, 0) / (values.length || 1));
						return rows.map(r => ({ x: value(r, xField), y: value(r, f) })).filter(p => p.x !== null && p.y !== null)
							.map(p => ({ ...p, y: normalize ? (sd > 0 ? (p.y - mean) / sd : 0) : p.y }));
					});
					const categoryValues = xField[0] === 'StepLabel'
						? chartRows.map(row => value(row, xField)).filter(x => x !== null) : domain.map(p => p.x);
					const categories = xField[3] ? [...new Set(categoryValues)].sort((a, b) => a.localeCompare(b, 'uk', { numeric: true })) : null;
					const kind = kindSelect.value;
					const width = 600, height = 360, left = 75, right = 30, top = 25, bottom = 85;
					const svg = svgEl('svg', {
						viewBox: `0 0 ${width} ${height}`,
						role: 'img',
						'aria-label': `${xField[1]} та ${yFields.map(f => f[1]).join(', ')}`
					}, panel);
					const xs = categories ? categories.map((_, index) => index) : domain.map(p => p.x), yy = domain.map(p => p.y);
					let xmin = Math.min(...xs), xmax = Math.max(...xs), ymin = Math.min(...yy), ymax = Math.max(...yy);
					if (kind === 'bar')
					{
						ymin = Math.min(0, ymin);
						ymax = Math.max(0, ymax);
					}
					if (xmin === xmax)
					{
						xmin -= 0.5;
						xmax += 0.5;
					}
					else
					{
						const p = (xmax - xmin) * 0.06;
						xmin -= p;
						xmax += p;
					}
					if (ymin === ymax)
					{
						ymin -= 0.5;
						ymax += 0.5;
					}
					else
					{
						const p = (ymax - ymin) * 0.06;
						ymin -= p;
						ymax += p;
					}
					if (kind === 'bar' && yy.every(v => v >= 0))
					{
						ymin = 0;
						ymax = Math.max(1, ymax);
					}
					const px = x => left + ((categories ? categories.indexOf(x) : x) - xmin) / (xmax - xmin) * (width - left - right);
					const py = y => height - bottom - (y - ymin) / (ymax - ymin) * (height - top - bottom);
					for (let i = 0; i <= 5; i++)
					{
						const v = ymin + (ymax - ymin) * i / 5;
						svgEl('line', {
							x1: left,
							x2: width - right,
							y1: py(v),
							y2: py(v),
							stroke: '#e7e5e4'
						}, svg);
						svgEl('text', {
							x: left - 10,
							y: py(v) + 4,
							'text-anchor': 'end'
						}, svg, number(v));
					}
					const ticks = categories || Array.from({ length: 6 }, (_, i) => xmin + (xmax - xmin) * i / 5);
					for (const t of ticks)
						svgEl('text', {
							x: px(t),
							y: height - bottom + 23,
							'data-analytics-x-tick': '',
							'text-anchor': 'middle'
						}, svg, categories ? String(t).slice(0, 24) : number(t));
					svgEl('text', {
						x: width / 2,
						y: height - 18,
						'text-anchor': 'middle'
					}, svg, xField[1]);
					svgEl('text', {
						transform: `translate(20 ${height / 2}) rotate(-90)`,
						'text-anchor': 'middle'
					}, svg, normalize ? 'Y у стандартних відхиленнях' : 'Значення Y');
					series.forEach((s, si) =>
					{
						const points = kind === 'scatter' ? s.points : group(s.points).sort(
							(a, b) => categories ? categories.indexOf(a.x) - categories.indexOf(b.x) : a.x - b.x);
						if (kind === 'line' && (!categories || xField[0] === 'StepLabel'))
						{
							svgEl('polyline', {
								points: points.map(p => `${px(p.x)},${py(p.y)}`).join(' '),
								fill: 'none',
								stroke: s.color,
								'stroke-width': 2
							}, svg);
						}
						const bw = Math.min(28,
							(width - left - right) / Math.max(1, new Set(all.map(p => p.x)).size) / series.length * 0.6);
						for (const p of points)
						{
							const mark = kind === 'bar'
								? svgEl('rect', {
									x: px(p.x) + (si - (series.length - 1) / 2) * bw - bw / 2,
									y: Math.min(py(p.y), py(0)),
									width: bw,
									height: Math.max(1, Math.abs(py(p.y) - py(0))),
									fill: s.color,
									opacity: 0.8
								}, svg)
								: svgEl('circle', {
									cx: px(p.x),
									cy: py(p.y),
									r: 4.5,
									fill: s.color,
									opacity: 0.65
								}, svg);
							const instruction = xField[0] === 'StepLabel' ? [...new Set(chartRows
								.filter(row => value(row, xField) === p.x).map(row => row.StepInstruction).filter(Boolean))].join('; ') : '';
							svgEl('title', {}, mark,
								`${p.code || 'Середнє'} · ${xField[1]} ${p.x}${instruction ? ': ' + instruction : ''} · ${s.label} ${number(p.y)}${p.n ? ' · n=' + p.n : ''}`);
							if (kind === 'bar' && p.y === 0)
								svgEl('text', { x: px(p.x) + (si - (series.length - 1) / 2) * bw, y: py(0) - 7,
									'text-anchor': 'middle', 'data-analytics-zero': '' }, svg, '0');
						}
						if (categories && kind === 'bar')
						{
							for (const category of categories.filter(x => !points.some(p => p.x === x)))
							{
								const missing = svgEl('text', { x: px(category) + (si - (series.length - 1) / 2) * bw,
									y: py(0) - 7, 'text-anchor': 'middle', fill: '#78716c', 'data-analytics-missing': '' }, svg, '-');
								svgEl('title', {}, missing, `${xField[1]} ${category} · ${s.label}: немає даних`);
							}
						}
					});
					if (categories && kind === 'line' && xField[0] !== 'StepLabel')
					{
						el('p', 'Категорії не мають числового порядку, тому середні показано окремими точками.', panel);
					}
					if (!separate && !normalize && ys.length > 1)
					{
						el('p', 'Показники можуть мати різні одиниці. Увімкніть стандартизацію або окремі графіки.',
							panel);
					}
				}
			}
		}
		}
		level.addEventListener('change', reset);
		root.querySelector('[data-analytics-build]').addEventListener('click', render);
		root.querySelector('[data-analytics-reset]')?.addEventListener('click', reset);
		reset();
	}
})();
