from pathlib import Path
p = Path('src/CognitiveLoad.AdminWeb/wwwroot/js/experiment-analytics.js')
s = p.read_text(encoding='utf-8-sig')
def replace(a,b):
    global s
    assert a in s, a[:100]
    s = s.replace(a,b)
replace("['ParticipantAge', 'Вік за анкетою'], ['ParticipantActivity', 'Сфера діяльності', 1, true],\n\t\t['InterfaceCondition', 'Інтерфейс', 1, true]", """['ParticipantAge', 'Вік за анкетою', 1, false, 'both'], ['ParticipantActivity', 'Сфера діяльності', 1, true, 'both'],
		['InterfaceCondition', 'Інтерфейс', 1, true, 'both'],
		['TaskTitle', 'Завдання', 1, true, 'both'], ['ExecutionLabel', 'Проходження', 1, true, 'both'],
		['StepLabel', 'Крок завдання', 1, true, 'steps'],
		['StepDuration', 'Час кроку, с', .001, false, 'steps'],
		['StepActions', 'Кількість дій кроку', 1, false, 'steps'],
		['StepOverhead', 'Надлишкові дії кроку', 1, false, 'steps'],
		['StepMousePath', 'Відносний шлях миші кроку', 1, false, 'steps'],
		['StepRelativeTime', 'Час кроку відносно еталона', 1, false, 'steps']""")
replace("\tconst colors =", """	function analyticRows(source, level)
	{
		return source.flatMap(row =>
		{
			const base = { ...row, ExecutionLabel: `${row.AnonymousCode || 'Проходження'} · ${row.StartedAt ? new Date(row.StartedAt).toLocaleString('uk-UA') : row.SessionTaskExecutionId}` };
			return level !== 'steps' ? [base] : (row.Steps || []).map(step => ({
				...base, StepLabel: `${step.Order}. ${step.Instruction}`,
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
		});
	}
	const colors =""")
replace("\t\t\tfields\n", "\t\t\tfields, analyticRows, interfacePanels\n")
replace("const rows = JSON.parse(root.querySelector('[data-analytics-data]').textContent);", "const sourceRows = JSON.parse(root.querySelector('[data-analytics-data]').textContent);\n\t\tconst level = root.querySelector('[data-analytics-level]');\n\t\tconst available = f => f && ((f[4] || 'tasks') === level.value || f[4] === 'both');")
replace("input.value = f[0];", "input.value = f[0];\n\t\t\t\tinput.disabled = !available(f);")
replace("label.hidden = !label.textContent.toLocaleLowerCase('uk').includes(", "const input = label.querySelector('input');\n\t\t\t\t\tinput.disabled = !available(fields.find(f => f[0] === input.value));\n\t\t\t\t\tlabel.hidden = input.disabled || !label.textContent.toLocaleLowerCase('uk').includes(")
replace("'input:checked').length}", "'input:checked:not(:disabled)').length}")
replace("input.checked = input.value === 'RawNasaTlxScore';", "input.checked = input.value === (level.value === 'steps' ? 'StepLabel' : 'RawNasaTlxScore');")
replace("input.checked = ['IntegralIndex', 'TaskCompletionTime'].includes(input.value);", "input.checked = (level.value === 'steps' ? ['StepDuration'] : ['IntegralIndex', 'TaskCompletionTime']).includes(input.value);")
replace("kindSelect.value = 'scatter';", "kindSelect.value = level.value === 'steps' ? 'bar' : 'scatter';")
replace("root.querySelector('[data-analytics-normalize]').checked = false;", "root.querySelector('[data-analytics-normalize]').checked = false;\n\t\t\troot.querySelector('[data-analytics-interfaces]').checked = level.value === 'steps';")
replace("querySelectorAll('input:checked')", "querySelectorAll('input:checked:not(:disabled)')")
replace("\t\t\tconst separate = root.querySelector('[data-analytics-separate]').checked;", "\t\t\tconst rows = analyticRows(sourceRows, level.value);\n\t\t\tconst separate = root.querySelector('[data-analytics-separate]').checked;")
replace("`Проходжень ${rows.length}. Наведіть на точку чи стовпчик для деталей. Кореляція описує зв’язок, а не причинний вплив.`", "`${level.value === 'steps' ? 'Вимірювань кроків' : 'Проходжень'}: ${rows.length}. Наведіть на точку чи стовпчик для деталей.`")
replace("\t\t\t\t\tconst panel = el('article', null, host);", "\t\t\t\t\tfor (const facet of interfacePanels(rows, root.querySelector('[data-analytics-interfaces]').checked))\n\t\t\t\t\t{\n\t\t\t\t\tconst chartRows = facet.rows;\n\t\t\t\t\tconst panel = el('article', null, host);")
replace("el('h3', yFields.map(y => y[1]).join(' · ') + ' / ' + xField[1], panel);", "el('h3', (facet.name ? facet.name + ' · ' : '') + yFields.map(y => y[1]).join(' · ') + ' / ' + xField[1], panel);")
replace("new Set(rows.map(groupName))", "new Set(chartRows.map(groupName))")
replace("let points = rows.map(r => ({", "let points = chartRows.map(r => ({")
replace("const m = points.reduce((s, p) => s + p.y, 0) / points.length;\n\t\t\t\t\t\t\tconst sd = Math.sqrt(points.reduce((s, p) => s + (p.y - m) ** 2, 0) / points.length);", "const values = rows.map(row => value(row, f)).filter(v => v !== null);\n\t\t\t\t\t\t\tconst m = values.reduce((a, b) => a + b, 0) / values.length;\n\t\t\t\t\t\t\tconst sd = Math.sqrt(values.reduce((a, b) => a + (b - m) ** 2, 0) / values.length);")
replace("const total = rows.filter(row => groupName(row) === name).length;", "const total = chartRows.filter(row => groupName(row) === name).length;")
replace("const categories = xField[3] ? [...new Set(all.map(p => p.x))].sort() : null;", """const domain = yFields.flatMap(f => {
						const values = rows.map(r => value(r, f)).filter(v => v !== null);
						const mean = values.reduce((a, b) => a + b, 0) / (values.length || 1);
						const sd = Math.sqrt(values.reduce((a, b) => a + (b - mean) ** 2, 0) / (values.length || 1));
						return rows.map(r => ({ x: value(r, xField), y: value(r, f) })).filter(p => p.x !== null && p.y !== null)
							.map(p => ({ ...p, y: normalize ? (sd > 0 ? (p.y - mean) / sd : 0) : p.y }));
					});
					const categories = xField[3] ? [...new Set(domain.map(p => p.x))].sort((a, b) => a.localeCompare(b, 'uk', { numeric: true })) : null;""")
replace("const xs = all.map(p => categories ? categories.indexOf(p.x) : p.x), yy = all.map(p => p.y);", "const xs = domain.map(p => categories ? categories.indexOf(p.x) : p.x), yy = domain.map(p => p.y);")
replace("if (kind === 'line' && !categories)", "if (kind === 'line' && (!categories || xField[0] === 'StepLabel'))")
replace("if (categories && kind === 'line')", "if (categories && kind === 'line' && xField[0] !== 'StepLabel')")
replace("\t\troot.querySelector('[data-analytics-build]').addEventListener('click', render);", "\t\t}\n\t\tlevel.addEventListener('change', reset);\n\t\troot.querySelector('[data-analytics-build]').addEventListener('click', render);")
p.write_text(s,encoding='utf-8')
