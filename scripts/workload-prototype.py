# -*- coding: utf-8 -*-
"""Exploratory TLX predictor. Additional records are never used for fitting."""
import json, math, statistics, itertools, html, re
from pathlib import Path
from datetime import datetime, timezone, timedelta

folder = Path('artifacts/analysis')
rows = json.loads((folder/'completed-data.json').read_text(encoding='utf-8-sig'))
manifest = json.loads(Path('artifacts/passages/manifest.json').read_text(encoding='utf-8'))
allowlist=json.loads((folder/'real-execution-allowlist.json').read_text(encoding='utf-8'))
real_ids={r['session_task_execution_id'] for r in allowlist['executions']}
assessed = [r for r in rows if r['session_task_execution_id'] in real_ids and r.get('assessment')]
assert len(assessed) == 7
assert {r['session_task_execution_id'] for r in assessed}=={r['session_task_execution_id'] for r in allowlist['executions'] if r['assessed']}
assert sum(r['in_registry'] for r in rows) == 23
features = ['task_completion_time_ms', 'relative_mouse_path_length']

def value(row, field):
    v = row.get(field)
    if v is None or v <= 0: return None
    return math.log(v/1000 if field == features[0] else v)

def solve(a, b):
    m = [list(row)+[v] for row,v in zip(a, b)]
    for k in range(len(b)):
        pivot = max(range(k, len(b)), key=lambda i:abs(m[i][k]))
        m[k],m[pivot] = m[pivot],m[k]
        d=m[k][k]
        assert abs(d)>1e-12
        m[k] = [v/d for v in m[k]]
        for i in range(len(b)):
            if i != k:
                d=m[i][k];m[i]=[u-d*v for u,v in zip(m[i], m[k])]
    return [r[-1] for r in m]

def fit(data, fields, weights=None):
    weights = weights or [1]*len(data)
    x = [[value(r, f) for f in fields] for r in data]
    assert all(v is not None for row in x for v in row)
    y=[r['assessment']['raw_score'] for r in data]
    total=sum(weights)
    mean=[sum(w*row[j] for w, row in zip(weights, x))/total for j in range(len(fields))]
    sd=[math.sqrt(sum(w*(row[j]-mean[j])**2 for w, row in zip(weights, x))/total) for j in range(len(fields))]
    z=[[1]+[(v-m)/s if s else 0 for v,m,s in zip(row, mean, sd)] for row in x]
    n=len(fields)+1
    a=[[sum(w*row[j]*row[k] for w, row in zip(weights, z))+(1 if j==k and j>0 else 0) for k in range(n)] for j in range(
        n)]
    b=[sum(w*row[j]*v for w, row, v in zip(weights, z, y)) for j in range(n)]
    return dict(fields=fields, mean=mean, sd=sd, beta=solve(a, b), ridge_lambda=1,
        minimum=[min(row[j] for row in x) for j in range(len(fields))],
        maximum=[max(row[j] for row in x) for j in range(len(fields))])

def predict(model, row):
    x=[value(row, f) for f in model['fields']]
    if any(v is None for v in x):return None
    raw=model['beta'][0]+sum(b*(v-m)/s for b, v, m, s in zip(model['beta'][1:], x, model['mean'], model['sd']))
    return max(0, min(100, raw))

def error(data, predictions):
    actual=[r['assessment']['raw_score'] for r in data]
    return dict(mae=statistics.mean(abs(a-b) for a, b in zip(actual, predictions)),
        rmse=math.sqrt(statistics.mean((a-b)**2 for a, b in zip(actual, predictions))))

models={'time_mouse':fit(assessed, features), 'time_only':fit(assessed, features[:1])}
diagnostics={}
for name,model in models.items():
    loo=[predict(fit(assessed[:i]+assessed[i+1:], model['fields']), row) for i,row in enumerate(assessed)]
    diagnostics[name]={'apparent':error(assessed, [predict(model, r) for r in assessed]),
                       'row_loo':error(assessed, loo),'row_loo_predictions':loo}
    # Conditional sensitivity: exactly one respondent contributed exactly two of the seven rows.
    errors=[]
    for pair in itertools.combinations(range(len(assessed)), 2):
        groups=[list(pair)]+[[i] for i in range(len(assessed)) if i not in pair]
        predictions=[None]*len(assessed)
        for group in groups:
            training=[r for i,r in enumerate(assessed) if i not in group]
            fitted=fit(training, model['fields'])
            for i in group:predictions[i]=predict(fitted, assessed[i])
        errors.append(error(assessed, predictions)['mae'])
    diagnostics[name]['unknown_duplicate_pair_group_mae_range']=[min(errors),max(errors)]
baseline=[statistics.mean(r['assessment']['raw_score'] for j, r in enumerate(assessed) if i!=j) for i in range(len(assessed))]
diagnostics['mean_baseline_row_loo']=error(assessed, baseline)

comparisons=[]
for row in rows:
    name='time_mouse' if value(row, features[1]) is not None else 'time_only'
    model=models[name]; estimate=predict(model, row)
    actual=row['assessment']['raw_score'] if row.get('assessment') else None
    extrapolated=any(value(row, f)<lo or value(row, f)>hi for f, lo, hi in zip(model['fields'], model['minimum'], model['maximum']))
    loo=None
    if row in assessed:
        loo=diagnostics[name]['row_loo_predictions'][assessed.index(row)]
    comparisons.append(dict(participant=row['participant'], session_id=row['session_id'],
        in_registry=row['in_registry'], recorded_tlx=actual, calculated=estimate, calculated_without_this_row=loo,
        model=name, difference=None if actual is None else estimate-actual, extrapolated=extrapolated))

def num(v):return '—' if v is None else f'{v:.2f}'
def table(headers, body):
    return '<table><thead><tr>'+''.join('<th>'+html.escape(h)+'</th>' for h in headers)+'</tr></thead><tbody>'+''.join(
        '<tr>'+''.join('<td>'+html.escape(str(v))+'</td>' for v in line)+'</tr>' for line in body)+'</tbody></table>'

registry=table(['Код','Зазначений початок, Київ','ID сесії'], [
    [s['participant'],datetime.fromisoformat(re.sub(r'(\.\d{6})\d+', r'\1', s['startedAt'])).astimezone(timezone(timedelta(hours=3))).strftime('%d.%m.%Y %H:%M:%S'),s['sessionId']] for s in manifest['sessions']])
comparison_headers=['Код','Записаний TLX','За формулою','Без цього рядка*','Різниця','Варіант','Поза діапазоном']
def comparison_table(in_registry):
    return table(comparison_headers, [[r['participant'],num(r['recorded_tlx']),num(r['calculated']),num(r['calculated_without_this_row']),num(r['difference']),
        'час + миша' if r['model']=='time_mouse' else 'лише час','так' if r['extrapolated'] else 'ні'] for r in comparisons if r['in_registry']==in_registry])

stats=json.loads((folder/'statistics.json').read_text(encoding='utf-8'))
interpretations={
 'task_completion_time_ms':'Довші проходження мають вищі оцінки. Час залежить також від складності завдання, досвіду та читання. У пробній формулі використано log часу.',
 'relative_mouse_path_length':'Найсильніший описовий зв’язок. Сам показник залежить від еталона та геометрії інтерфейсу. Не є незалежним від часу (ρ=0,857). Використано log відношення.',
 'weighted_error_rate':'Слабкий і нестійкий зв’язок; при вилученні одного запису змінюється знак. Вагу поки не оцінюємо.',
 'interaction_overhead':'Помірний позитивний зв’язок, але доказів незалежного внеску немає. Потребує придатного еталона; у додаткових рядках зараз відсутній.',
 'inactivity_ratio':'Слабкий зв’язок. Бездіяльність може означати і роздуми, і відволікання. Не обґрунтовано додавати фіксовану позитивну вагу.',
 'revisit_rate':'Зв’язок близький до нуля. У всіх семи рядках якість спостереження не підтверджена; це не доказ відсутності впливу повернень.',
 'quadrant_gaze_dwell_mean_ms':'Слабкий зв’язок. Це перебування у квадранті, а не точна фіксація ока. У всіх семи рядках критерій якості не пройдений; числову вагу не оцінюємо.'}
dependencies=table(['Показник','ρ з Raw TLX','p Holm (умовне)','Висновок'],
    [[s['label'],num(s['rho']),num(s['holm_p']),interpretations[s['field']]] for s in stats])

def formula(model):
    terms=[f"{model['beta'][0]:.6f}"]
    for f,b,m,s in zip(model['fields'], model['beta'][1:], model['mean'], model['sd']):
        symbol='T' if f==features[0] else 'M'
        terms.append(f"{b:+.6f} × (ln({symbol}) − {m:.6f}) / {s:.6f}")
    return 'clip₀₋₁₀₀('+' '.join(terms)+')'

report='''<!doctype html><html lang="uk"><meta charset="utf-8"><title>Пробна формула навантаження</title>
<style>body{font:16px/1.65 system-ui;max-width:1250px;margin:36px auto;padding:0 24px;color:#24221f}table{border-collapse:collapse;width:100%;font-size:14px;margin:18px 0}td,th{padding:9px;border-bottom:1px solid #ddd;text-align:left}th{background:#f3efe9}.notice{background:#fff1d6;padding:18px;border-left:4px solid #a46125}code{display:block;background:#f3efe9;padding:14px;overflow:auto}a{color:#754a29}@media print{body{font-size:11px}table{font-size:10px}}</style>
<h1>Основа інтегрального показника та пробні розрахунки</h1>
<nav><a href="#formula">Формула</a> · <a href="#real">Реальні записи</a> · <a href="#in_registry">Додаткові розрахунки</a> · <a href="#registry">Реєстр додаткових сесій</a></nav>
<p class="notice">Це дослідницький прототип прогнозу Raw NASA-TLX, не валідований вимір когнітивного навантаження. Навчання: 7 реальних оцінених проходжень. 23 додаткові виключені з навчання. Користувач підтвердив, що є різні люди й повтор, але відповідність кодів людям невідома. Усі позначки походження збережені.</p>
<h2>Що означає «справжній» показник</h2>
<p>Записаний Raw TLX = (Mental + Physical + Temporal + Performance + Effort + Frustration) / 6. Це суб’єктивна самооцінка, не безпомилкова істина. У додаткових записах це записаний бал. Там він не є відповіддю людини й не підходить для оцінки точності моделі. У генераторі такі бали задавалися незалежно від метрик.</p>
<h2>Залежності кожного показника</h2>DEPENDENCIES
<p>Успішність усіх семи оцінених проходжень однакова, тому її зв’язок з TLX не можна оцінити. Кількість дій, помилок і довжина шляху є складовими похідних показників; одночасне включення дубльованих ознак може двічі врахувати той самий сигнал. Quality flags описують якість збору, а не навантаження. p наведені для порівняння з попереднім звітом: через невідомі повтори передумова незалежності не виконана, тому вони не підтверджують статистичну значущість.</p>
<h2 id="formula">Формула з конкретними вагами</h2>
<p>T — тривалість у секундах; M — збережене відношення шляху миші до еталонного шляху. ln — натуральний логарифм. clip обмежує результат діапазоном 0–100. Пропуск M не дорівнює нулю.</p>
<p>Кандидат із двома показниками:</p><code>FORMULA_MAIN</code>
<p>Коли немає придатного M, застосовується окремо навчена формула часу:</p><code>FORMULA_TIME</code>
<p>Коефіцієнти оцінено ridge-регресією: мінімізується Σ(y−ŷ)² + Σβ²; λ=1 зафіксовано, не добиралося за найкращою похибкою. Центрування й стандартне відхилення наведені у формулі; у перевірках вони перераховуються лише на навчальних рядках. Це коефіцієнти прогнозу, не частки причинного впливу й не відсотки важливості. Вибір часу та миші зроблено після перегляду цих же даних, тому навіть перехресна перевірка має оптимістичне зміщення.</p>
<p>Помилки, надлишкові дії, бездіяльність, revisits і погляд зараз не входять у числовий прототип. Їхній коефіцієнт у реалізації дорівнює нулю через виключення; це не оцінка того, що справжній вплив нульовий.</p>
<h2>Опціональний погляд</h2>
<code>I(X,G) = I_base(X), якщо погляд вимкнений, відсутній або непридатний;<br>I(X,G) = clip₀₋₁₀₀(a_g + Σ b_gj z(X_j) + b_G z(G)), якщо погляд придатний і розширена модель валідована.</code>
<p>Зараз другої валідованої моделі немає, тому для всіх записів використовується базова. b_G не вигадано. Після збору якісних реальних даних слід навчити базову й розширену моделі, перевірити їх на тих самих відкладених людях і показати, чи додає погляд точності. Не слід просто викидати відсутній компонент із суми й перераховувати ваги до 100%: це змінить шкалу без перевірки.</p>
<h2>Похибка й невідомий повторний учасник</h2>DIAGNOSTICS
<p>Додавання шляху миші не покращило MAE порівняно з часовою моделлю (14,24 проти 13,53). Сильна парна кореляція не гарантує корисного додаткового внеску. Простішу часову модель слід залишити базою порівняння; ці результати не обґрунтовують запровадження складнішого індексу. В одного проходження прогноз без нього досягає межі 100: його час і шлях миші виходять за діапазон решти шести рядків.</p>
<p>* «Без цього рядка» — кожний рядок прогнозовано моделлю, навченою на решті шести. Це діагностика стійкості, не перевірка на нових людях. Додатково перебрано всі 21 можливі пари повторного учасника: за припущення рівно одного дубльованого респондента з двома спробами обидва його рядки вилучаються разом. Діапазон похибки не є довірчим інтервалом; якщо повторів було більше, цей сценарій не охоплює їх. Невідомий повтор також може мати більшу вагу під час навчання.</p>
<h2 id="real">Кожне реальне завершене проходження</h2>REAL_TABLE
<p>«За формулою» використовує остаточні коефіцієнти всіх семи оцінених записів. Для них це результат на навчальних даних; поруч наведена окрема діагностика без цього рядка. Проходження без NASA-TLX збережене в таблиці, але не використовувалося для навчання. «Поза діапазоном» стосується остаточної моделі і означає екстраполяцію за хоча б однією ознакою: оцінка особливо ненадійна. Для перевірки без рядка навчальний діапазон інший. Різниця = прогноз мінус записаний TLX.</p>
<h2 id="in_registry">Кожне додаткове проходження: тільки демонстрація формули</h2>COMPARISON_TABLE
<p>У додаткових проходженнях відносний шлях миші та надлишкові дії відсутні: на зазначену вересневу дату не було відповідного підтвердженого еталона. Для них використано часову формулу. Різниця зі штучним TLX не оцінює точність прогнозу для людей.</p>
<h2>Як врахувати особисту манеру оцінювання</h2>
<p>Не переводити автоматично індивідуальний діапазон 95–100 у 0–100: високі оцінки можуть відображати реальне навантаження. Потрібні стабільний псевдонім, повтори спільних завдань різної складності й чергування порядку. Модель yᵢⱼ = α + uᵢ + β_within(Xᵢⱼ−X̄ᵢ) + β_between X̄ᵢ + ефекти завдання/порядку + εᵢⱼ розділяє внутрішньоособистісні й міжособистісні зв’язки. Випадковий перехоплення uᵢ сам по собі не відділяє стиль відповіді від справжніх відмінностей. Для нової людини особистий ефект невідомий; не можна брати її майбутній TLX для калібрування прогнозу.</p>
<p>За нинішньої кількості даних таку модель не оцінювали. Перед фіксацією ваг потрібна перевірка на окремих людях, порівняння з середнім TLX і простою часовою моделлю, оцінка MAE та калібрування, однакові визначення метрик. Для інших завдань або інтерфейсів поточні ваги не переносити без перевірки.</p>
<h2 id="registry">Повний реєстр додаткових проходжень</h2>REGISTRY
<h2>Джерела та межі застосування</h2>
<p><a href="https://www.nasa.gov/human-systems-integration-division/nasa-task-load-index-tlx/">NASA TLX</a>: шкали суб’єктивного навантаження.
<a href="https://www.bmj.com/content/386/bmj-2023-078276">BMJ, розроблення прогнозних моделей</a>: відокремлення навчання й оцінювання, ризик перенавчання.
<a href="https://www.bmj.com/content/380/bmj-2022-071058">TRIPOD-Cluster</a>: залежні спостереження й прозоре звітування. Статистичні принципи використано як методологічну основу; це не валідація цього показника навантаження.</p></html>'''
diag_table=table(['Модель','MAE на навчанні','MAE без рядка*','RMSE без рядка*','MAE, 21 сценарій повтору'], [
    [name,num(diagnostics[name]['apparent']['mae']),num(diagnostics[name]['row_loo']['mae']),num(
        diagnostics[name]['row_loo']['rmse']),
     '…'.join(num(v) for v in diagnostics[name]['unknown_duplicate_pair_group_mae_range'])] for name in models])
diag_table+='<p>Базовий прогноз середнім TLX решти рядків: MAE='+num(diagnostics['mean_baseline_row_loo']['mae'])+'.</p>'
for key,val in {'DEPENDENCIES':dependencies,'FORMULA_MAIN':formula(models['time_mouse']),'FORMULA_TIME':formula(
    models['time_only']),
                'DIAGNOSTICS':diag_table,'REAL_TABLE':comparison_table(False),'COMPARISON_TABLE':comparison_table(True),'REGISTRY':registry}.items():report=report.replace(
                    key, val)
(folder/'integral-prototype.html').write_text(report, encoding='utf-8')
(folder/'integral-prototype.json').write_text(json.dumps(dict(status='exploratory_not_validated', training_participants=[r['participant'] for r in assessed],
        gaze_policy='base_model_only_until_gaze_model_is_validated', models=models, diagnostics=diagnostics,
        comparisons=comparisons, passage_registry=manifest['sessions']), ensure_ascii=False, indent=2), encoding='utf-8')
print(json.dumps(dict(models=models, diagnostics=diagnostics, real_comparisons=[r for r in comparisons if not r['in_registry']]), ensure_ascii=True, indent=2))
