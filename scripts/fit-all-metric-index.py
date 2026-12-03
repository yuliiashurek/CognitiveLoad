# -*- coding: utf-8 -*-
"""Exploratory ridge fit using an explicit real-execution allowlist only."""
import json, math, statistics, html, itertools
from pathlib import Path

folder=Path('artifacts/analysis')
rows=json.loads((folder/'real-data-current.json').read_text(encoding='utf-8-sig'))
allowed=json.loads((folder/'real-execution-allowlist.json').read_text(encoding='utf-8'))
assert {r['session_task_execution_id'] for r in rows}=={r['session_task_execution_id'] for r in allowed['executions'] if r['assessed']}
assert len(rows)==7
old=json.loads((folder/'all-metric-index.json').read_text(encoding='utf-8'))
old_scores={r['session_task_execution_id']:r['calculated_index'] for r in old['comparisons']}
names=['time','errors','overhead','inactivity','mouse','revisits','failure']
labels=['Час','Зважені помилки','Надлишкові дії','Бездіяльність','Шлях миші','Revisits','Неуспіх']
transforms=['ln(T / 1000), T у мс','E','ln(1 + max(0,O))','D','ln(max(1,M))','R','1 − success']
grid=[.1,.3,1,3,10,30,100]

def vector(r):
    return [math.log(r['task_completion_time_ms']/1000),r['weighted_error_rate'],
        math.log1p(max(0, r['interaction_overhead'])),r['inactivity_ratio'],
        math.log(max(1, r['relative_mouse_path_length'])),r['revisit_rate'],1-int(r['task_success']),
        math.log1p(r['quadrant_gaze_dwell_mean_ms'])]

def solve(a, b):
    m=[list(row)+[v] for row,v in zip(a, b)];n=len(b)
    for k in range(n):
        pivot=max(range(k, n), key=lambda i:abs(m[i][k]));m[k],m[pivot]=m[pivot],m[k]
        assert abs(m[k][k])>1e-12
        d=m[k][k];m[k]=[v/d for v in m[k]]
        for i in range(n):
            if i!=k:
                d=m[i][k];m[i]=[v-d*w for v,w in zip(m[i], m[k])]
    return [row[-1] for row in m]

def fit(data, lam, fields):
    x=[[vector(r)[j] for j in fields] for r in data]
    y=[r['assessment']['raw_score'] for r in data];p=len(fields);n=len(data)
    means=[statistics.mean(row[j] for row in x) for j in range(p)]
    scales=[math.sqrt(statistics.mean((row[j]-means[j])**2 for row in x)) for j in range(p)]
    z=[[(v-m)/s if s>1e-12 else 0 for v,m,s in zip(row, means, scales)] for row in x]
    intercept=statistics.mean(y)
    # mean squared error + lambda * squared coefficients; constant columns stay zero
    a=[[sum(row[j]*row[k] for row in z)/n+(lam if j==k else 0) for k in range(p)] for j in range(p)]
    b=[sum(row[j]*(v-intercept) for row, v in zip(z, y))/n for j in range(p)]
    beta=solve(a, b)
    return dict(fields=fields, means=means, scales=scales, beta=beta, intercept=intercept, lambda_=lam)

def predict(model, r):
    x=vector(r)
    raw=model['intercept']+sum(b*(x[j]-m)/s if s>1e-12 else 0 for j, m, s, b in zip(model['fields'], model['means'], model['scales'], model['beta']))
    return max(0, min(100, raw))

def errors(data, predictions):
    y=[r['assessment']['raw_score'] for r in data];diff=[b-a for a,b in zip(y, predictions)]
    ss=sum((v-statistics.mean(y))**2 for v in y)
    return dict(mae=statistics.mean(abs(v) for v in diff), rmse=math.sqrt(statistics.mean(v*v for v in diff)),
        bias=statistics.mean(diff), r2=1-sum(v*v for v in diff)/ss)

def choose(data, fields):
    scores=[]
    for lam in grid:
        pred=[predict(fit(data[:i]+data[i+1:], lam, fields), r) for i,r in enumerate(data)]
        scores.append((errors(data, pred)['rmse'],lam))
    return min(scores)[1]

def evaluate(fields):
    lam=choose(rows, fields);model=fit(rows, lam, fields)
    fitted=[predict(model, r) for r in rows];nested=[];outer=[]
    for i,r in enumerate(rows):
        train=rows[:i]+rows[i+1:];selected=choose(train, fields);m=fit(train, selected, fields)
        nested.append(predict(m, r));outer.append(m)
    return dict(model=model, apparent=errors(rows, fitted), nested_row_loo=errors(rows, nested), fitted=fitted,
        nested_predictions=nested, outer_models=outer)

result=evaluate(list(range(7)))
gaze_result=evaluate(list(range(8)))
time=evaluate([0])
baseline=[statistics.mean(r['assessment']['raw_score'] for j, r in enumerate(rows) if j!=i) for i in range(len(rows))]
assert result['model']['beta'][-1]==0 and result['model']['scales'][-1]==0
# Unknown repeated respondent: diagnostic range over every possible duplicate pair.
pair_errors=[]
for pair in itertools.combinations(range(7), 2):
    groups=[list(pair)]+[[i] for i in range(7) if i not in pair]
    predictions=[None]*7
    for held in groups:
        train=[r for i,r in enumerate(rows) if i not in held]
        inner_groups=[[j for j,i in enumerate([i for i in range(7) if i not in held]) if i in g] for g in groups if g!=held]
        candidates=[]
        for lam in grid:
            inner_pred=[None]*len(train)
            for ig in inner_groups:
                m=fit([r for j,r in enumerate(train) if j not in ig], lam, list(range(7)))
                for j in ig:inner_pred[j]=predict(m, train[j])
            candidates.append((errors(train, inner_pred)['rmse'],lam))
        model=fit(train, min(candidates)[1], list(range(7)))
        for i in held:predictions[i]=predict(model, rows[i])
    pair_errors.append(errors(rows, predictions)['mae'])

comparisons=[dict(participant=r['participant'], task_id=r['session_task_execution_id'],
    tlx=r['assessment']['raw_score'], previous=old_scores[r['session_task_execution_id']], fitted=result['fitted'][i],
    held_out=result['nested_predictions'][i]) for i,r in enumerate(rows)]
output=dict(status='exploratory_poor_revisit_quality_not_validated',
    objective='mean squared residual + lambda * sum(beta^2)', lambda_grid=grid, model=result, time_only=time,
    mean_baseline=errors(rows, baseline), comparisons=comparisons,
    duplicate_pair_nested_group_mae_range=[min(pair_errors),max(pair_errors)],
    optional_gaze=dict(status='exploratory_low_quality_training_signal', model=gaze_result,
        quality_eligible_training_count=sum(r['inputs_json'].get('GazeEligibleForAnalysis') is True for r in rows)),
    failure=dict(coefficient=0, status='not_estimable_constant_success_in_training'),
    sources=['https://scikit-learn.org/stable/auto_examples/model_selection/plot_nested_cross_validation_iris.html','https://www.nasa.gov/human-systems-integration-division/nasa-task-load-index-tlx/'])
(folder/'fitted-all-metric-index.json').write_text(json.dumps(output, ensure_ascii=False, indent=2), encoding='utf-8')

def table(headers, body):
    return '<table><thead><tr>'+''.join('<th>'+html.escape(str(v))+'</th>' for v in headers)+'</tr></thead><tbody>'+''.join(
        '<tr>'+''.join('<td>'+html.escape(str(v))+'</td>' for v in row)+'</tr>' for row in body)+'</tbody></table>'
model=result['model']
formula='clip₀₋₁₀₀('+f"{model['intercept']:.6f}"+''.join(f" {b:+.6f}·z_{names[j]}" for j, b in zip(model['fields'], model['beta']))+')'
report='''<!doctype html><html lang="uk"><meta charset="utf-8"><title>Ваги, підібрані за реальними проходженнями</title><style>body{font:16px/1.65 system-ui;max-width:1200px;margin:32px auto;padding:0 24px;color:#24221f}table{border-collapse:collapse;width:100%;margin:20px 0;font-size:14px}td,th{padding:10px;border-bottom:1px solid #ddd;text-align:left}th,code{background:#f3efe9}code{display:block;padding:18px;overflow:auto}.notice{background:#fff1d6;padding:18px}a{color:#754a29}</style>
<h1>Ваги за сімома реальними проходженнями</h1><p class="notice">Це дослідницька модель. Шість змінних поведінкових метрик включено одночасно. Revisits у всіх записах має непідтверджену якість. Внесок неуспіху не визначається, бо всі сім виконань успішні. Для погляду немає жодного придатного реального запису. Додаткові записи не використані.</p>
<h2>Чому 75 перетворилося на 41,74</h2><p>Попередня сума використовувала задані вручну ваги без калібрування до NASA-TLX. Для P-71B14ABF11F9 внески становили: час 9,65; помилки 2,82; надлишкові дії 15,00; бездіяльність 2,71; шлях миші 11,57; revisits 0; неуспіх 0. Разом 41,74. Сам факт шкали 0–100 не робить її зіставною з TLX. Нуль спостережених revisits при поганому покритті також не доводить відсутності повернень.</p>
<h2>Нова формула</h2><p>Регуляризована лінійна регресія: мінімізується середній квадрат похибки плюс λ·Σβ². Вільний член не штрафується. Коефіцієнти можуть бути від’ємними; це умовні асоціації цієї вибірки, не причинні ефекти. Це коефіцієнти в балах TLX, а не відсотки важливості.</p>'''
report+='<code>'+formula+'</code><p>zⱼ = (hⱼ(x) − μⱼ) / σⱼ. Для постійної ознаки z=0. Фінальний λ='+str(
    model['lambda_'])+'. Повна точність чисел збережена у JSON.</p>'
report+=table(['Показник','h(x)','μ','σ','Коефіцієнт'],
    [[labels[j],transforms[j],f'{m:.9f}',f'{s:.9f}',f'{b:+.6f}'] for j,m,s,b in zip(model['fields'], model['means'],
        model['scales'], model['beta'])])
report+='<h2>Порівняння</h2>'+table(
    ['Проходження','Raw NASA-TLX','Стара формула','Нова: навчання на всіх 7','Нова: рядок виключено'],
    [[r['participant']]+[f"{r[k]:.2f}" for k in ['tlx','previous','fitted','held_out']] for r in comparisons])
report+='<h2>Перевірка точності</h2>'+table(['Варіант','MAE','RMSE','R²'],
    [[label]+[f"{v[k]:.2f}" for k in ['mae','rmse','r2']] for label,v in [('Нова формула: навчальна відповідність',result['apparent']),('Нова формула: вкладена row-LOO',result['nested_row_loo']),('Лише час: вкладена row-LOO',time['nested_row_loo']),('Середнє навчальних TLX: row-LOO',errors(
        rows, baseline))]])
report+='<p>На кожному зовнішньому кроці виключався один рядок. На решті шести внутрішня LOO обирала λ за RMSE з фіксованого набору 0,1; 0,3; 1; 3; 10; 30; 100. Середні та масштаби завжди обчислювалися заново лише на навчальних рядках. Це обмежує витік між кроками, але не усуває попереднього вибору метрик за цими самими сімома записами чи залежності між людьми.</p>'
report+=f'<p>Якщо рівно два рядки належать одній людині, перебір усіх 21 можливих пар із вкладеною груповою перевіркою дає MAE від {min(pair_errors):.2f} до {max(pair_errors):.2f}. Це аналіз чутливості, а не довірчий інтервал. Особистий стиль оцінювання зараз не відокремлюється від навантаження; довільно виправляти високі TLX не слід.</p>'
report+='''<h2>Опціональний погляд і неуспіх</h2><p>Структура повної моделі: I₀ = clip(a₀ + Σβⱼzⱼ + βF·F); I₁ = clip(a₁ + Σγⱼzⱼ + γF·F + γG·zG). Гілка I₁ застосовується лише після навчання на реальних придатних записах з поглядом. Зараз гілка I₁ не навчена, а βF не ідентифікується; його нуль у ridge є наслідком постійної ознаки, не доказом відсутності впливу. Камера відсутня або сигнал непридатний — використовується I₀. Підставляти вигадану вагу погляду під назвою навченої неправильно.</p><p>Для нових записів відсутня обов’язкова метрика не замінюється нулем. Поза діапазоном цієї вибірки та для неуспішного виконання модель потребує окремої перевірки. Цей звіт не змінює виробничі метрики чи відповіді учасників.</p><p>Наступний крок: зафіксувати ці перетворення та процедуру до збору нових даних; зберігати анонімний ID людини, перевіряти на відкладених людях і порівнювати з часовою моделлю. Гілку з поглядом перевіряти на тих самих людях, що й гілку без нього.</p>
<h2>Джерела</h2><p><a href="https://scikit-learn.org/stable/auto_examples/model_selection/plot_nested_cross_validation_iris.html">Вкладена перевірка</a> пояснює відокремлення добору параметрів від оцінювання. <a href="https://www.nasa.gov/human-systems-integration-division/nasa-task-load-index-tlx/">NASA TLX</a> описує суб’єктивну природу цільового показника. Числові ваги вище отримані з локальних даних, не з цих джерел.</p></html>'''
start=report.index('<h2>Опціональний погляд і неуспіх</h2>')
end=report.index('<h2>Джерела</h2>', start)
gmodel=gaze_result['model']
gformula='clip₀₋₁₀₀('+f"{gmodel['intercept']:.6f}"+''.join(f" {b:+.6f}·z_{(names+['gaze'])[j]}" for j, b in zip(gmodel['fields'], gmodel['beta']))+')'
gsection='<h2>Варіант із 8 показниками, включно з поглядом</h2><code>'+gformula+'</code>'
gsection+=f'<p>z_gaze = (ln(1 + G) − {gmodel["means"][-1]:.9f}) / {gmodel["scales"][-1]:.9f}, G — середня тривалість перебування погляду у квадранті в мілісекундах. Масштаби інших ознак ті самі. λ={gmodel["lambda_"]}. Це повторно навчена модель з поглядом, а не додавання довільного бонусу до попередньої суми.</p>'
gsection+='<p class="notice">Для цієї попередньої гілки використано наявні числові значення погляду семи реальних проходжень попри непідтверджену якість сигналу. Це зміна дослідницького припущення, а не виправлення якості даних. Для обох гілок вплив неуспіху не ідентифікується: його коефіцієнт 0 через відсутність неуспішних прикладів. Позначка «7/8 показників» означає склад вхідних ознак, а не сім/вісім доведених незалежних впливів.</p>'
gsection+=table(['Проходження','NASA-TLX','7 показників','8 показників','8: без цього запису'],
    [[r['participant'],f'{r["tlx"]:.2f}',f'{r["fitted"]:.2f}',f'{gaze_result["fitted"][i]:.2f}',f'{gaze_result["nested_predictions"][i]:.2f}'] for i,r in enumerate(
        comparisons)])
gsection+=f'<p>MAE 8-показникової моделі: на навчанні {gaze_result["apparent"]["mae"]:.2f}; вкладена перевірка {gaze_result["nested_row_loo"]["mae"]:.2f}. Для 7-показникової перевірка дає {result["nested_row_loo"]["mae"]:.2f}. Перевагу погляду наразі не встановлено.</p>'
gsection+='''<h2>Метод виведення та межі наукового висновку</h2><p>Робоча гіпотеза: умовне середнє суб’єктивного TLX наближено лінійне за перетвореними поведінковими ознаками: y = a + zᵀβ + ε. Логарифми часу, надлишкових дій, шляху та погляду задають нелінійність у початкових одиницях. Лінійність і вибір перетворень є припущеннями, які належить перевірити.</p><code>J(a,β) = (1/n)·Σ(yᵢ − a − zᵢᵀβ)² + λ·βᵀβ<br>∂J/∂β = 0 ⇒ (ZᵀZ/n + λI)β = Zᵀ(y − ȳ)/n<br>a = ȳ, оскільки навчальні стовпці Z центровані</code><p>λ &gt; 0 забезпечує єдиний розв’язок і зменшує нестійкість при пов’язаних ознаках. Це математичне виведення оцінювача за обраним критерієм, а не доказ істинності моделі людського навантаження. Еквівалентне байєсівське тлумачення — нормальний апріорний розподіл коефіцієнтів навколо нуля за нормальною моделлю похибки. Регуляризація не створює інформації про незмінний неуспіх чи якість вимірювань.</p><p>Параметр λ обрано внутрішньою перевіркою; зовнішня оцінює всю процедуру. Вибір перетворень і показників уже спирався на ці дані, тому навіть вкладена перевірка не є незалежним підтвердженням. Потрібні нові люди, стабільні анонімні ID, різна складність завдань, придатний погляд, однакове адміністрування TLX і перевірка калібрування та похибки на відкладених людях.</p><h2>Правила роботи в системі</h2><ul><li>Камера вимкнена: 7 показників, навіть якщо залишився запис погляду.</li><li>Камера необов’язкова: 8 після калібрування; без калібрування — 7.</li><li>Камера обов’язкова: 8; без калібрування або погляду бал відсутній із поясненням.</li><li>Немає обов’язкових метрик, виконання не завершено або є технічний збій: число не вигадується.</li><li>Різниця = індекс − NASA-TLX; без анкети індекс доступний, різниця відсутня. TLX ніколи не є входом прогнозу.</li><li>Коефіцієнти зафіксовані версією ridge-real7-2026-10-17-v1. Нові проходження автоматично не перенавчають формулу.</li></ul><p>Пов’язані сесії придатні для перевірки обчислення, маршрутизації гілок і сценаріїв пропусків. Вони не були використані для навчання цих коефіцієнтів і не можуть незалежно підтвердити залежності для людей.</p>'''
report=report[:start]+gsection+report[end:]
(folder/'fitted-all-metric-index.html').write_text(report, encoding='utf-8')
print(json.dumps(dict(model=model, comparisons=comparisons, apparent=result['apparent'], nested=result['nested_row_loo'],
        time_nested=time['nested_row_loo'], duplicate_pair_mae=output['duplicate_pair_nested_group_mae_range']), ensure_ascii=False, indent=2))
